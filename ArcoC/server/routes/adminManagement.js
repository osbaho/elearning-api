import express from 'express';
import { get, all, withTransaction } from '../config/db.js';
import { authenticateToken, requireAdmin } from '../middleware/auth.js';
import { logAdminAction, listAdminActions } from '../services/adminActions.js';
import { issueToken, TOKEN_PURPOSES } from '../services/authTokens.js';
import { sendWelcomeInductionEmail, sendPasswordResetEmail } from '../services/emailService.js';
import { retryEmail } from '../services/mailer.js';
import { getStudentAccess } from '../services/access.js';
import { parseStudentsCsv, STUDENTS_CSV_TEMPLATE, idNumberError, formulaTextError } from '../utils/csv.js';
import { getLaunchReadiness } from '../services/launchReadiness.js';
import { parseInput } from '../validation/index.js';
import {
  newStudentSchema, cleanTextValue as cleanText, optionalDateValue as optionalDate, ID_TYPES,
} from '../validation/schemas.js';
import { getSealedCohorts } from '../services/cohorts.js';
import { DEFAULT_COHORT } from '../config/cohorts.js';
import { idParam } from '../utils/ids.js';
import { isUniqueViolation } from '../utils/dbErrors.js';
import { cohortInScope } from '../services/staffScope.js';
import { getUnusablePasswordHash, uniqueUsername } from '../services/accounts.js';

/**
 * Gestión del administrador: matrícula (individual y por CSV), edición, estado de la cuenta y
 * enlaces de acceso. Las promociones están en adminCohorts.js. Toda modificación queda en
 * admin_actions.
 */
const router = express.Router();
router.use(authenticateToken, requireAdmin);

const EMAIL_RE = /^[^\s@]+@[^\s@]+\.[^\s@]{2,}$/;
const MAX_IMPORT_ROWS = 500;

async function insertStudent(db, { name, email, idType, idNumber, institution, cohort, startDate, isTest = false }) {
  const username = await uniqueUsername(db, email);
  await db.run(
    `INSERT INTO students (name, username, password, email, role, id_number, id_type, institution, cohort, start_date, password_set_at, is_active, is_test)
     VALUES (?, ?, ?, ?, 'student', ?, ?, ?, ?, ?, NULL, 1, ?)`,
    [name, username, getUnusablePasswordHash(), email, idNumber || null, idType || 'CC', institution || null, cohort, startDate || null, isTest ? 1 : 0]
  );
  const created = await db.get('SELECT id FROM students WHERE LOWER(email) = ?', [email]);
  return { id: created.id, username };
}

// ─── Estudiantes ─────────────────────────────────────────────────────────────

/**
 * Límites del coordinador al matricular o editar (services/staffScope.js): solo en sus promociones
 * (no crea promociones nuevas) y sin estudiantes de prueba, que son una herramienta del
 * administrador. `cohort` es la promoción de destino (null si no cambia) e `isTest` si se pide
 * crear o cambiar la marca de prueba. Devuelve el error o null.
 */
function coordinatorStudentError(scope, { cohort, isTest }) {
  if (!scope || scope.all) return null;
  if (isTest) return 'Los estudiantes de prueba solo los gestiona el administrador.';
  if (cohort !== null && cohort !== undefined && !cohortInScope(scope, cohort)) {
    return `La promoción "${cohort}" no está asignada a tu cuenta.`;
  }
  return null;
}

/**
 * Campos que van al CSV de auditoría y a las actas: sin fórmulas de hoja de cálculo y con un
 * número de documento bien formado (auditoría 2026-11-30, S-03). Devuelve el error o null.
 */
function exportedFieldsError({ name, idNumber, institution, cohort }) {
  return formulaTextError(name, 'El nombre')
    || (idNumber ? idNumberError(idNumber) : null)
    || formulaTextError(institution, 'La institución')
    || formulaTextError(cohort, 'La promoción');
}

/** Valida los datos de un estudiante nuevo (matrícula individual y CSV). Devuelve { data } o { error }. */
function validateNewStudent(input) {
  const parsed = parseInput(newStudentSchema, input);
  if (parsed.error) return parsed;
  const fieldError = exportedFieldsError(parsed.data);
  return fieldError ? { error: fieldError } : parsed;
}

// POST /api/admin/students — matrícula individual. La cuenta queda pendiente de activación y
// el estudiante recibe un enlace para crear su contraseña (nunca se envían contraseñas).
// Si la promoción no existe se crea sin fechas.
router.post('/students', async (req, res) => {
  try {
    const body = req.body || {};
    const validation = validateNewStudent({
      name: body.name, email: body.email, idType: body.id_type ?? body.idType,
      idNumber: body.id_number ?? body.idNumber, institution: body.institution,
      cohort: body.cohort, startDate: body.start_date ?? body.startDate,
    });
    if (validation.error) return res.status(400).json({ error: validation.error });
    // Estudiante de prueba: no cuenta en estadísticas, actas, CSV ni sellos (sección 10.12)
    const student = { ...validation.data, isTest: body.isTest === true };
    const scopeError = coordinatorStudentError(req.staffScope, { cohort: student.cohort, isTest: student.isTest });
    if (scopeError) return res.status(403).json({ error: scopeError });

    if (await get('SELECT id FROM students WHERE LOWER(email) = ?', [student.email])) {
      return res.status(409).json({ error: 'Ya existe un estudiante registrado con este correo electrónico.' });
    }
    if ((await getSealedCohorts()).has(student.cohort)) {
      return res.status(409).json({ error: `La promoción "${student.cohort}" está cerrada y sellada: no admite nuevas matrículas.` });
    }

    const { created, activation, cohortCreated } = await withTransaction(async (tx) => {
      let cohortCreated = false;
      if (!(await tx.get('SELECT id FROM cohorts WHERE name = ?', [student.cohort]))) {
        await tx.run('INSERT INTO cohorts (name, created_by_admin_id) VALUES (?, ?) ON CONFLICT (name) DO NOTHING', [student.cohort, req.user.id]);
        const cohortRow = await tx.get('SELECT id FROM cohorts WHERE name = ?', [student.cohort]);
        await logAdminAction({
          adminId: req.user.id, action: 'cohort.create', targetType: 'cohort', targetId: cohortRow.id,
          details: { name: student.cohort, createdFrom: 'student.create' },
        }, tx);
        cohortCreated = true;
      }
      const created = await insertStudent(tx, student);
      const activation = await issueToken({ studentId: created.id, purpose: TOKEN_PURPOSES.ACTIVATION, adminId: req.user.id }, tx);
      await logAdminAction({
        adminId: req.user.id, action: 'student.create', targetType: 'student', targetId: created.id,
        details: { name: student.name, email: student.email, cohort: student.cohort, startDate: student.startDate, isTest: student.isTest },
      }, tx);
      return { created, activation, cohortCreated };
    });

    const email = await sendWelcomeInductionEmail({
      studentId: created.id, name: student.name, email: student.email, cohort: student.cohort,
      startDate: student.startDate, activationUrl: activation.url, adminId: req.user.id,
    });

    res.status(201).json({
      success: true,
      student: {
        id: created.id, name: student.name, username: created.username, email: student.email,
        cohort: student.cohort, startDate: student.startDate, activated: false, isTest: student.isTest,
      },
      cohortCreated,
      // Solo para el admin, por si el correo no llega: el enlace también va en el correo
      activationUrl: activation.url,
      activationExpiresAt: activation.expiresAt,
      emailStatus: email.status,
      emailTransport: email.transport,
      emailDispatched: true,
    });
  } catch (err) {
    // Dos matrículas simultáneas del mismo correo pasan la comprobación previa: la segunda choca
    // con la clave única y debe recibir el mismo 409 que una matrícula repetida (suite 58)
    if (isUniqueViolation(err)) {
      return res.status(409).json({ error: 'Ya existe un estudiante registrado con este correo electrónico.' });
    }
    console.error('Error creating student in admin:', err);
    res.status(500).json({ error: 'Error del servidor al registrar estudiante.' });
  }
});

// GET /api/admin/students/import/template — plantilla CSV
router.get('/students/import/template', (req, res) => {
  res.setHeader('Content-Type', 'text/csv; charset=utf-8');
  res.setHeader('Content-Disposition', 'attachment; filename="plantilla_estudiantes.csv"');
  res.send(STUDENTS_CSV_TEMPLATE);
});

// POST /api/admin/students/import — { csv, defaultCohort?, dryRun? }
// Con dryRun (por defecto) solo valida y devuelve la vista previa. Con dryRun: false matricula
// las filas válidas (las que tienen errores se omiten) y envía sus enlaces de activación.
router.post('/students/import', async (req, res) => {
  try {
    const { csv } = req.body || {};
    const dryRun = req.body?.dryRun !== false;
    if (typeof csv !== 'string' || !csv.trim()) return res.status(400).json({ error: 'Adjunta un archivo CSV con estudiantes.' });

    const parsed = parseStudentsCsv(csv);
    if (parsed.error) return res.status(400).json({ error: parsed.error });
    if (parsed.records.length === 0) return res.status(400).json({ error: 'El archivo no tiene filas de estudiantes.' });
    if (parsed.records.length > MAX_IMPORT_ROWS) {
      return res.status(400).json({ error: `Máximo ${MAX_IMPORT_ROWS} estudiantes por archivo (tiene ${parsed.records.length}).` });
    }

    const defaultCohort = cleanText(req.body?.defaultCohort, 80) || DEFAULT_COHORT;
    const cohorts = new Set((await all('SELECT name FROM cohorts')).map((r) => r.name));
    const sealed = await getSealedCohorts();
    const existingEmails = new Set((await all('SELECT LOWER(email) AS email FROM students')).map((r) => r.email));
    const seen = new Map();

    const rows = parsed.records.map((record) => {
      const errors = [];
      const validation = validateNewStudent({ ...record, cohort: record.cohort || defaultCohort });
      if (validation.error) errors.push(validation.error);
      const data = validation.data || { ...record, cohort: record.cohort || defaultCohort };
      if (data.email && EMAIL_RE.test(data.email)) {
        if (existingEmails.has(data.email)) errors.push('Ya existe un estudiante con este correo.');
        if (seen.has(data.email)) errors.push(`Correo repetido en el archivo (línea ${seen.get(data.email)}).`);
        else seen.set(data.email, record.line);
      }
      if (!cohorts.has(data.cohort)) errors.push(`La promoción "${data.cohort}" no existe: créala antes de importar.`);
      else if (!cohortInScope(req.staffScope, data.cohort)) errors.push(`La promoción "${data.cohort}" no está asignada a tu cuenta.`);
      else if (sealed.has(data.cohort)) errors.push(`La promoción "${data.cohort}" está sellada.`);
      return { line: record.line, ...data, status: errors.length ? 'error' : 'ok', errors };
    });

    const valid = rows.filter((r) => r.status === 'ok');
    const summary = { total: rows.length, valid: valid.length, invalid: rows.length - valid.length };
    if (dryRun) return res.json({ success: true, dryRun: true, defaultCohort, summary, rows });
    if (valid.length === 0) return res.status(400).json({ error: 'No hay filas válidas para importar.', summary, rows });

    const created = await withTransaction(async (tx) => {
      const result = [];
      for (const row of valid) {
        const student = await insertStudent(tx, row);
        const activation = await issueToken({ studentId: student.id, purpose: TOKEN_PURPOSES.ACTIVATION, adminId: req.user.id }, tx);
        result.push({ ...row, id: student.id, activationUrl: activation.url });
      }
      await logAdminAction({
        adminId: req.user.id, action: 'student.import', targetType: 'cohort', targetId: defaultCohort,
        details: {
          created: result.map((r) => ({ id: r.id, email: r.email, cohort: r.cohort })),
          skipped: rows.filter((r) => r.status === 'error').map((r) => ({ line: r.line, email: r.email, errors: r.errors })),
        },
      }, tx);
      return result;
    });

    for (const student of created) {
      await sendWelcomeInductionEmail({
        studentId: student.id, name: student.name, email: student.email, cohort: student.cohort,
        startDate: student.startDate, activationUrl: student.activationUrl, adminId: req.user.id,
      });
    }

    res.status(201).json({
      success: true,
      dryRun: false,
      summary: { total: rows.length, created: created.length, skipped: rows.length - created.length },
      created: created.map(({ id, name, email, cohort }) => ({ id, name, email, cohort })),
      skipped: rows.filter((r) => r.status === 'error'),
    });
  } catch (err) {
    console.error('Error importing students:', err);
    res.status(500).json({ error: 'Error del servidor al importar estudiantes.' });
  }
});

async function getStudentOr404(req, res) {
  const studentId = idParam(req.params.id);
  const student = Number.isInteger(studentId) && studentId > 0
    ? await get(
      `SELECT id, name, username, email, role, cohort, start_date, id_type, id_number, institution,
              is_active, deactivated_at, deactivation_reason, password_set_at, last_login_at, created_at,
              reserve_points, exam_score, exam_attempts, is_onboarded, is_test
         FROM students WHERE id = ?`,
      [studentId]
    )
    : null;
  if (!student || student.role !== 'student') {
    res.status(404).json({ error: 'Estudiante no encontrado.' });
    return null;
  }
  return student;
}

function studentDto(s) {
  return {
    id: s.id,
    name: s.name,
    username: s.username,
    email: s.email,
    cohort: s.cohort,
    startDate: s.start_date || null,
    idType: s.id_type || 'CC',
    idNumber: s.id_number || null,
    institution: s.institution || null,
    isActive: !!Number(s.is_active ?? 1),
    deactivatedAt: s.deactivated_at || null,
    deactivationReason: s.deactivation_reason || null,
    activated: !!s.password_set_at,
    lastLoginAt: s.last_login_at || null,
    createdAt: s.created_at,
    isOnboarded: !!s.is_onboarded,
    reservePoints: s.reserve_points || 0,
    examScore: s.exam_score ?? null,
    examAttempts: s.exam_attempts || 0,
    isTest: !!Number(s.is_test),
  };
}

// GET /api/admin/students/:id — ficha básica: datos, acceso, historial de acciones y correos
router.get('/students/:id', async (req, res) => {
  try {
    const student = await getStudentOr404(req, res);
    if (!student) return;
    const [access, actions, emails] = await Promise.all([
      getStudentAccess(student.id),
      listAdminActions({ targetType: 'student', targetId: student.id, limit: 50 }),
      all(
        `SELECT id, subject, template, status, sent_at, attempts, last_error
           FROM email_logs WHERE student_id = ? ORDER BY id DESC LIMIT 20`,
        [student.id]
      ),
    ]);
    res.json({ success: true, student: studentDto(student), access, actions, emails });
  } catch (err) {
    console.error('Error fetching student detail:', err);
    res.status(500).json({ error: 'Error del servidor.' });
  }
});

// PATCH /api/admin/students/:id — { name?, email?, idType?, idNumber?, institution?, cohort?, startDate?, reason? }
router.patch('/students/:id', async (req, res) => {
  try {
    const student = await getStudentOr404(req, res);
    if (!student) return;
    const body = req.body || {};

    const next = {
      name: body.name !== undefined ? cleanText(body.name, 120) : student.name,
      email: body.email !== undefined ? cleanText(body.email, 254).toLowerCase() : student.email,
      id_type: body.idType !== undefined ? (cleanText(body.idType, 20) || 'CC') : student.id_type,
      id_number: body.idNumber !== undefined ? (cleanText(body.idNumber, 40) || null) : student.id_number,
      institution: body.institution !== undefined ? (cleanText(body.institution, 160) || null) : student.institution,
      cohort: body.cohort !== undefined ? cleanText(body.cohort, 80) : student.cohort,
      start_date: body.startDate !== undefined ? optionalDate(body.startDate) : student.start_date,
      is_test: body.isTest !== undefined ? (body.isTest === true ? 1 : 0) : Number(student.is_test || 0),
    };
    if (!next.name) return res.status(400).json({ error: 'El nombre es requerido.' });
    if (!EMAIL_RE.test(next.email)) return res.status(400).json({ error: 'Un correo electrónico válido es requerido.' });
    if (next.id_type && !ID_TYPES.includes(next.id_type)) return res.status(400).json({ error: `Tipo de documento inválido (${ID_TYPES.join(', ')}).` });
    if (next.start_date === undefined) return res.status(400).json({ error: 'La fecha de inicio individual no es válida (AAAA-MM-DD).' });
    // Solo se validan los campos que cambian: un dato antiguo no bloquea otras ediciones
    const fieldError = exportedFieldsError({
      name: body.name !== undefined ? next.name : '',
      idNumber: body.idNumber !== undefined ? next.id_number : null,
      institution: body.institution !== undefined ? next.institution : '',
      cohort: body.cohort !== undefined ? next.cohort : '',
    });
    if (fieldError) return res.status(400).json({ error: fieldError });
    const scopeError = coordinatorStudentError(req.staffScope, {
      cohort: body.cohort !== undefined ? next.cohort : null,
      isTest: body.isTest !== undefined && next.is_test !== Number(student.is_test || 0),
    });
    if (scopeError) return res.status(403).json({ error: scopeError });

    const current = { ...student, is_test: Number(student.is_test || 0) };
    const changed = Object.keys(next).filter((k) => (next[k] ?? null) !== (current[k] ?? null));
    if (changed.length === 0) return res.json({ success: true, student: studentDto(student), unchanged: true });

    if (changed.includes('email') && await get('SELECT id FROM students WHERE LOWER(email) = ? AND id != ?', [next.email, student.id])) {
      return res.status(409).json({ error: 'Ya existe otro estudiante con este correo electrónico.' });
    }
    if (changed.includes('cohort')) {
      if (!(await get('SELECT id FROM cohorts WHERE name = ?', [next.cohort]))) {
        return res.status(404).json({ error: `La promoción "${next.cohort}" no existe.` });
      }
      const sealed = await getSealedCohorts();
      if (sealed.has(student.cohort) || sealed.has(next.cohort)) {
        return res.status(409).json({ error: 'No se puede mover a un estudiante desde o hacia una promoción sellada.' });
      }
    }

    const updated = await withTransaction(async (tx) => {
      await tx.run(
        `UPDATE students SET name = ?, email = ?, id_type = ?, id_number = ?, institution = ?, cohort = ?, start_date = ?, is_test = ? WHERE id = ?`,
        [next.name, next.email, next.id_type, next.id_number, next.institution, next.cohort, next.start_date, next.is_test, student.id]
      );
      await logAdminAction({
        adminId: req.user.id,
        action: changed.includes('cohort') ? 'student.move_cohort' : 'student.update',
        targetType: 'student', targetId: student.id,
        reason: cleanText(body.reason, 500) || null,
        details: {
          before: Object.fromEntries(changed.map((k) => [k, current[k] ?? null])),
          after: Object.fromEntries(changed.map((k) => [k, next[k] ?? null])),
        },
      }, tx);
      return tx.get(
        `SELECT id, name, username, email, role, cohort, start_date, id_type, id_number, institution,
                is_active, deactivated_at, deactivation_reason, password_set_at, last_login_at, created_at,
                reserve_points, exam_score, exam_attempts, is_onboarded, is_test
           FROM students WHERE id = ?`,
        [student.id]
      );
    });
    res.json({ success: true, student: studentDto(updated) });
  } catch (err) {
    console.error('Error updating student:', err);
    res.status(500).json({ error: 'Error del servidor al actualizar el estudiante.' });
  }
});

// POST /api/admin/students/:id/deactivate — { reason } (obligatorio). Corta el acceso y cierra
// sus sesiones abiertas. No borra nada: su avance y su historial se conservan.
router.post('/students/:id/deactivate', async (req, res) => {
  try {
    const student = await getStudentOr404(req, res);
    if (!student) return;
    const reason = cleanText(req.body?.reason, 500);
    if (reason.length < 3) return res.status(400).json({ error: 'Indica el motivo de la desactivación.' });
    if (!Number(student.is_active ?? 1)) return res.status(409).json({ error: 'La cuenta ya está desactivada.' });

    await withTransaction(async (tx) => {
      await tx.run(
        `UPDATE students SET is_active = 0, deactivated_at = ?, deactivation_reason = ?, token_version = token_version + 1 WHERE id = ?`,
        [new Date().toISOString(), reason, student.id]
      );
      await logAdminAction({ adminId: req.user.id, action: 'student.deactivate', targetType: 'student', targetId: student.id, reason }, tx);
    });
    res.json({ success: true, message: `La cuenta de ${student.name} quedó desactivada.` });
  } catch (err) {
    console.error('Error deactivating student:', err);
    res.status(500).json({ error: 'Error del servidor al desactivar la cuenta.' });
  }
});

// POST /api/admin/students/:id/reactivate — { reason? }
router.post('/students/:id/reactivate', async (req, res) => {
  try {
    const student = await getStudentOr404(req, res);
    if (!student) return;
    if (Number(student.is_active ?? 1)) return res.status(409).json({ error: 'La cuenta ya está activa.' });

    await withTransaction(async (tx) => {
      await tx.run(
        'UPDATE students SET is_active = 1, deactivated_at = NULL, deactivation_reason = NULL WHERE id = ?',
        [student.id]
      );
      await logAdminAction({
        adminId: req.user.id, action: 'student.reactivate', targetType: 'student', targetId: student.id,
        reason: cleanText(req.body?.reason, 500) || null,
        details: { previousReason: student.deactivation_reason || null },
      }, tx);
    });
    res.json({ success: true, message: `La cuenta de ${student.name} quedó activa de nuevo.` });
  } catch (err) {
    console.error('Error reactivating student:', err);
    res.status(500).json({ error: 'Error del servidor al reactivar la cuenta.' });
  }
});

// POST /api/admin/students/:id/access-link — { sendEmail? = true }
// Cuenta sin activar → nuevo enlace de activación; activada → enlace para restablecer la
// contraseña. Invalida el enlace anterior y lo devuelve al admin (por si el correo no llega).
router.post('/students/:id/access-link', async (req, res) => {
  try {
    const student = await getStudentOr404(req, res);
    if (!student) return;
    if (!Number(student.is_active ?? 1)) {
      return res.status(409).json({ error: 'La cuenta está desactivada: reactívala antes de enviar un enlace de acceso.' });
    }
    const purpose = student.password_set_at ? TOKEN_PURPOSES.PASSWORD_RESET : TOKEN_PURPOSES.ACTIVATION;
    const sendEmail = req.body?.sendEmail !== false;

    const link = await withTransaction(async (tx) => {
      const issued = await issueToken({ studentId: student.id, purpose, adminId: req.user.id }, tx);
      await logAdminAction({
        adminId: req.user.id, action: 'student.access_link', targetType: 'student', targetId: student.id,
        details: { purpose, emailed: sendEmail },
      }, tx);
      return issued;
    });

    let emailStatus = null;
    if (sendEmail) {
      const sent = purpose === TOKEN_PURPOSES.ACTIVATION
        ? await sendWelcomeInductionEmail({
          studentId: student.id, name: student.name, email: student.email, cohort: student.cohort,
          startDate: student.start_date, activationUrl: link.url, adminId: req.user.id,
        })
        : await sendPasswordResetEmail({ studentId: student.id, name: student.name, email: student.email, resetUrl: link.url, adminId: req.user.id });
      emailStatus = sent.status;
    }
    res.json({ success: true, purpose, url: link.url, expiresAt: link.expiresAt, emailStatus });
  } catch (err) {
    console.error('Error issuing access link:', err);
    res.status(500).json({ error: 'Error del servidor al generar el enlace.' });
  }
});

// ─── Bitácora y correos ──────────────────────────────────────────────────────

// GET /api/admin/actions?targetType=student&targetId=12&limit=100
router.get('/actions', async (req, res) => {
  try {
    const actions = await listAdminActions({
      targetType: req.query.targetType ? String(req.query.targetType) : null,
      targetId: req.query.targetId ? String(req.query.targetId) : null,
      limit: req.query.limit,
    });
    res.json({ success: true, actions });
  } catch (err) {
    console.error('Error fetching admin actions:', err);
    res.status(500).json({ error: 'Error al consultar la bitácora de acciones.' });
  }
});

// GET /api/admin/launch-readiness — qué falta para el lanzamiento: videos y minijuegos sin
// publicar y tamaño del banco de preguntas (services/launchReadiness.js)
router.get('/launch-readiness', async (req, res) => {
  try {
    res.json({ success: true, ...(await getLaunchReadiness()) });
  } catch (err) {
    console.error('Error checking launch readiness:', err);
    res.status(500).json({ error: 'Error al revisar la preparación del lanzamiento.' });
  }
});

// POST /api/admin/email-logs/:id/retry — vuelve a encolar un correo fallido
router.post('/email-logs/:id/retry', async (req, res) => {
  try {
    const emailId = idParam(req.params.id);
    if (!Number.isInteger(emailId) || !(await retryEmail(emailId))) {
      return res.status(409).json({ error: 'Solo se pueden reintentar correos fallidos que conservan su contenido.' });
    }
    await logAdminAction({ adminId: req.user.id, action: 'email.retry', targetType: 'email', targetId: emailId });
    res.json({ success: true });
  } catch (err) {
    console.error('Error retrying email:', err);
    res.status(500).json({ error: 'Error al reintentar el correo.' });
  }
});

export default router;
