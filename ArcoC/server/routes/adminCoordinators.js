import express from 'express';
import { get, all, withTransaction } from '../config/db.js';
import { authenticateToken, requireAdmin } from '../middleware/auth.js';
import { logAdminAction } from '../services/adminActions.js';
import { issueToken, TOKEN_PURPOSES } from '../services/authTokens.js';
import { sendCoordinatorInviteEmail, sendPasswordResetEmail } from '../services/emailService.js';
import { getUnusablePasswordHash, uniqueUsername } from '../services/accounts.js';
import { coordinatorCohorts } from '../services/staffScope.js';
import { cleanTextValue as cleanText } from '../validation/schemas.js';
import { formulaTextError } from '../utils/csv.js';
import { idParam } from '../utils/ids.js';
import { isUniqueViolation } from '../utils/dbErrors.js';

/**
 * Coordinadores (solo el administrador; services/staffScope.js no abre estas rutas al coordinador):
 *   GET  /api/admin/coordinators                     cuentas de coordinador con sus promociones
 *   POST /api/admin/coordinators                     { name, email, cohortIds }: crea la cuenta y envía la invitación
 *   PATCH /api/admin/coordinators/:id                { name?, email?, cohortIds?, reason? }
 *   POST /api/admin/coordinators/:id/deactivate      { reason }
 *   POST /api/admin/coordinators/:id/reactivate      { reason? }
 *   POST /api/admin/coordinators/:id/access-link     { sendEmail? = true }
 * Como con los estudiantes, nunca se envían contraseñas: la cuenta se activa con un enlace de un
 * solo uso. Todo cambio queda en admin_actions (target_type 'coordinator').
 */
const router = express.Router();
router.use('/coordinators', authenticateToken, requireAdmin);

const EMAIL_RE = /^[^\s@]+@[^\s@]+\.[^\s@]{2,}$/;
const MAX_COHORTS = 50;

const COORDINATOR_COLUMNS = `id, name, email, role, is_active, deactivated_at, deactivation_reason,
  password_set_at, last_login_at, created_at`;

async function coordinatorDto(row) {
  const cohorts = await coordinatorCohorts(row.id);
  return {
    id: row.id,
    name: row.name,
    email: row.email,
    isActive: !!Number(row.is_active ?? 1),
    deactivatedAt: row.deactivated_at || null,
    deactivationReason: row.deactivation_reason || null,
    activated: !!row.password_set_at,
    lastLoginAt: row.last_login_at || null,
    createdAt: row.created_at || null,
    cohorts: cohorts.map((c) => ({ id: Number(c.id), name: c.name })),
  };
}

async function getCoordinatorOr404(req, res) {
  const id = idParam(req.params.id);
  const row = Number.isInteger(id) && id > 0
    ? await get(`SELECT ${COORDINATOR_COLUMNS} FROM students WHERE id = ?`, [id])
    : null;
  if (!row || row.role !== 'coordinator') {
    res.status(404).json({ error: 'Coordinador no encontrado.' });
    return null;
  }
  return row;
}

/**
 * Valida la lista de promociones { cohortIds }: enteros de promociones que existen.
 * Devuelve { ids, names } o { error }.
 */
async function parseCohortIds(value) {
  if (!Array.isArray(value)) return { error: 'Indica las promociones del coordinador (cohortIds).' };
  const ids = [...new Set(value.map(Number))];
  if (ids.some((id) => !Number.isInteger(id) || id <= 0)) return { error: 'Promoción inválida.' };
  if (ids.length > MAX_COHORTS) return { error: `Un coordinador puede tener hasta ${MAX_COHORTS} promociones.` };
  if (!ids.length) return { ids: [], names: [] };
  const rows = await all(`SELECT id, name FROM cohorts WHERE id IN (${ids.map(() => '?').join(', ')})`, ids);
  if (rows.length !== ids.length) return { error: 'Alguna de las promociones no existe.' };
  return { ids, names: rows.map((r) => r.name).sort((a, b) => a.localeCompare(b, 'es')) };
}

function validateIdentity({ name, email }) {
  if (name.length < 3) return 'El nombre es requerido (mínimo 3 caracteres).';
  if (!EMAIL_RE.test(email)) return 'Un correo electrónico válido es requerido.';
  return formulaTextError(name, 'El nombre');
}

async function replaceCohorts(tx, coordinatorId, cohortIds, adminId) {
  await tx.run('DELETE FROM coordinator_cohorts WHERE coordinator_id = ?', [coordinatorId]);
  for (const cohortId of cohortIds) {
    await tx.run(
      'INSERT INTO coordinator_cohorts (coordinator_id, cohort_id, assigned_at, assigned_by_admin_id) VALUES (?, ?, ?, ?)',
      [coordinatorId, cohortId, new Date().toISOString(), adminId]
    );
  }
}

router.get('/coordinators', async (req, res) => {
  try {
    const rows = await all(`SELECT ${COORDINATOR_COLUMNS} FROM students WHERE role = 'coordinator' ORDER BY name ASC`);
    res.json({ success: true, coordinators: await Promise.all(rows.map(coordinatorDto)) });
  } catch (err) {
    console.error('Error listing coordinators:', err);
    res.status(500).json({ error: 'Error al consultar los coordinadores.' });
  }
});

router.post('/coordinators', async (req, res) => {
  try {
    const body = req.body || {};
    const name = cleanText(body.name, 120);
    const email = cleanText(body.email, 254).toLowerCase();
    const identityError = validateIdentity({ name, email });
    if (identityError) return res.status(400).json({ error: identityError });
    const cohorts = await parseCohortIds(body.cohortIds ?? []);
    if (cohorts.error) return res.status(400).json({ error: cohorts.error });
    if (await get('SELECT id FROM students WHERE LOWER(email) = ?', [email])) {
      return res.status(409).json({ error: 'Ya existe una cuenta con este correo electrónico.' });
    }

    const { created, activation } = await withTransaction(async (tx) => {
      const username = await uniqueUsername(tx, email);
      await tx.run(
        `INSERT INTO students (name, username, password, email, role, password_set_at, is_active, is_test)
         VALUES (?, ?, ?, ?, 'coordinator', NULL, 1, 0)`,
        [name, username, getUnusablePasswordHash(), email]
      );
      const row = await tx.get(`SELECT ${COORDINATOR_COLUMNS} FROM students WHERE LOWER(email) = ?`, [email]);
      await replaceCohorts(tx, row.id, cohorts.ids, req.user.id);
      const activation = await issueToken({ studentId: row.id, purpose: TOKEN_PURPOSES.ACTIVATION, adminId: req.user.id }, tx);
      await logAdminAction({
        adminId: req.user.id, action: 'coordinator.create', targetType: 'coordinator', targetId: row.id,
        details: { name, email, cohorts: cohorts.names },
      }, tx);
      return { created: row, activation };
    });

    const sent = await sendCoordinatorInviteEmail({
      coordinatorId: created.id, name, email, cohorts: cohorts.names, activationUrl: activation.url, adminId: req.user.id,
    });
    res.status(201).json({
      success: true,
      coordinator: await coordinatorDto(created),
      // Solo para el admin, por si el correo no llega: el enlace también va en el correo
      activationUrl: activation.url,
      activationExpiresAt: activation.expiresAt,
      emailStatus: sent.status,
    });
  } catch (err) {
    if (isUniqueViolation(err)) return res.status(409).json({ error: 'Ya existe una cuenta con este correo electrónico.' });
    console.error('Error creating coordinator:', err);
    res.status(500).json({ error: 'Error del servidor al crear el coordinador.' });
  }
});

router.patch('/coordinators/:id', async (req, res) => {
  try {
    const row = await getCoordinatorOr404(req, res);
    if (!row) return;
    const body = req.body || {};
    const name = body.name !== undefined ? cleanText(body.name, 120) : row.name;
    const email = body.email !== undefined ? cleanText(body.email, 254).toLowerCase() : row.email;
    const identityError = validateIdentity({ name, email });
    if (identityError) return res.status(400).json({ error: identityError });
    const cohorts = body.cohortIds !== undefined ? await parseCohortIds(body.cohortIds) : null;
    if (cohorts?.error) return res.status(400).json({ error: cohorts.error });
    if (email !== row.email && await get('SELECT id FROM students WHERE LOWER(email) = ? AND id != ?', [email, row.id])) {
      return res.status(409).json({ error: 'Ya existe otra cuenta con este correo electrónico.' });
    }

    const before = (await coordinatorCohorts(row.id)).map((c) => c.name);
    const changed = {};
    if (name !== row.name) changed.name = [row.name, name];
    if (email !== row.email) changed.email = [row.email, email];
    if (cohorts && cohorts.names.join('\n') !== before.join('\n')) changed.cohorts = [before, cohorts.names];
    if (!Object.keys(changed).length) return res.json({ success: true, coordinator: await coordinatorDto(row), unchanged: true });

    await withTransaction(async (tx) => {
      await tx.run('UPDATE students SET name = ?, email = ? WHERE id = ?', [name, email, row.id]);
      if (changed.cohorts) await replaceCohorts(tx, row.id, cohorts.ids, req.user.id);
      await logAdminAction({
        adminId: req.user.id, action: 'coordinator.update', targetType: 'coordinator', targetId: row.id,
        reason: cleanText(body.reason, 500) || null,
        details: {
          before: Object.fromEntries(Object.entries(changed).map(([k, v]) => [k, v[0]])),
          after: Object.fromEntries(Object.entries(changed).map(([k, v]) => [k, v[1]])),
        },
      }, tx);
    });
    const updated = await get(`SELECT ${COORDINATOR_COLUMNS} FROM students WHERE id = ?`, [row.id]);
    res.json({ success: true, coordinator: await coordinatorDto(updated) });
  } catch (err) {
    if (isUniqueViolation(err)) return res.status(409).json({ error: 'Ya existe otra cuenta con este correo electrónico.' });
    console.error('Error updating coordinator:', err);
    res.status(500).json({ error: 'Error del servidor al actualizar el coordinador.' });
  }
});

router.post('/coordinators/:id/deactivate', async (req, res) => {
  try {
    const row = await getCoordinatorOr404(req, res);
    if (!row) return;
    const reason = cleanText(req.body?.reason, 500);
    if (reason.length < 3) return res.status(400).json({ error: 'Indica el motivo de la desactivación.' });
    if (!Number(row.is_active ?? 1)) return res.status(409).json({ error: 'La cuenta ya está desactivada.' });
    await withTransaction(async (tx) => {
      // token_version + 1 cierra sus sesiones abiertas
      await tx.run(
        'UPDATE students SET is_active = 0, deactivated_at = ?, deactivation_reason = ?, token_version = token_version + 1 WHERE id = ?',
        [new Date().toISOString(), reason, row.id]
      );
      await logAdminAction({ adminId: req.user.id, action: 'coordinator.deactivate', targetType: 'coordinator', targetId: row.id, reason }, tx);
    });
    res.json({ success: true, message: `La cuenta de ${row.name} quedó desactivada.` });
  } catch (err) {
    console.error('Error deactivating coordinator:', err);
    res.status(500).json({ error: 'Error del servidor al desactivar la cuenta.' });
  }
});

router.post('/coordinators/:id/reactivate', async (req, res) => {
  try {
    const row = await getCoordinatorOr404(req, res);
    if (!row) return;
    if (Number(row.is_active ?? 1)) return res.status(409).json({ error: 'La cuenta ya está activa.' });
    await withTransaction(async (tx) => {
      await tx.run('UPDATE students SET is_active = 1, deactivated_at = NULL, deactivation_reason = NULL WHERE id = ?', [row.id]);
      await logAdminAction({
        adminId: req.user.id, action: 'coordinator.reactivate', targetType: 'coordinator', targetId: row.id,
        reason: cleanText(req.body?.reason, 500) || null,
      }, tx);
    });
    res.json({ success: true, message: `La cuenta de ${row.name} quedó activa de nuevo.` });
  } catch (err) {
    console.error('Error reactivating coordinator:', err);
    res.status(500).json({ error: 'Error del servidor al reactivar la cuenta.' });
  }
});

router.post('/coordinators/:id/access-link', async (req, res) => {
  try {
    const row = await getCoordinatorOr404(req, res);
    if (!row) return;
    if (!Number(row.is_active ?? 1)) {
      return res.status(409).json({ error: 'La cuenta está desactivada: reactívala antes de enviar un enlace de acceso.' });
    }
    const purpose = row.password_set_at ? TOKEN_PURPOSES.PASSWORD_RESET : TOKEN_PURPOSES.ACTIVATION;
    const sendEmail = req.body?.sendEmail !== false;
    const link = await withTransaction(async (tx) => {
      const issued = await issueToken({ studentId: row.id, purpose, adminId: req.user.id }, tx);
      await logAdminAction({
        adminId: req.user.id, action: 'coordinator.access_link', targetType: 'coordinator', targetId: row.id,
        details: { purpose, emailed: sendEmail },
      }, tx);
      return issued;
    });
    let emailStatus = null;
    if (sendEmail) {
      const sent = purpose === TOKEN_PURPOSES.ACTIVATION
        ? await sendCoordinatorInviteEmail({
          coordinatorId: row.id, name: row.name, email: row.email,
          cohorts: (await coordinatorCohorts(row.id)).map((c) => c.name), activationUrl: link.url, adminId: req.user.id,
        })
        : await sendPasswordResetEmail({ studentId: row.id, name: row.name, email: row.email, resetUrl: link.url, adminId: req.user.id });
      emailStatus = sent.status;
    }
    res.json({ success: true, purpose, url: link.url, expiresAt: link.expiresAt, emailStatus });
  } catch (err) {
    console.error('Error issuing coordinator access link:', err);
    res.status(500).json({ error: 'Error del servidor al generar el enlace.' });
  }
});

export default router;
