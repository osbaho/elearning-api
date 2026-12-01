import express from 'express';
import { get, run, all, getPgPool, withTransaction } from '../config/db.js';
import { authenticateToken } from '../middleware/auth.js';
import { requireOpenAccess } from '../services/access.js';
import { generateCertificatePDF, verifyCertificateCode, calculateVerificationCode } from '../utils/certificate.js';
import { TOTAL_COURSE_STEPS, countCompletedCourseSteps, isPracticeStep } from '../config/curriculum.js';
import { MAX_RESERVE_POINTS, clampToReserveCap } from '../config/reservePoints.js';
// (E-3) intentos, (E-4) costo del comodín fijado en el servidor — nunca del cliente
import {
  WILDCARD_COST, EXAM_QUESTION_COUNT, EXAM_TIME_LIMIT_MINUTES, isExamPassingScore, maxAttemptsFor,
  examDeadlineFor, isExamDeadlinePassed,
} from '../config/examRules.js';
import { pickExamQuestionIds, parseQuestionIds } from '../services/examQuestions.js';
// Modo revisión: el admin recorre el curso, pero no presenta el examen
import { rejectPreviewUser } from '../services/preview.js';
// Fase 7: el examen supervisado usa el dato biométrico, que necesita la autorización vigente
import { CONSENT_ERRORS, hasCurrentConsent } from '../services/consent.js';
// Supervisión continua registrada en el servidor (auditoría 2026-11-30)
import { proctoringProblem } from '../services/proctoring.js';
import { isVideoCall, useOpenVideoCall, VIDEO_CALL_ERRORS } from '../services/videoCallExam.js';
import { testEndpointsEnabled } from '../config/testEndpoints.js';

const router = express.Router();

// ─── Constantes de negocio ────────────────────────────────────────────────────
const VALID_ANSWERS = ['a', 'b', 'c', 'd'];
const NO_OPEN_ATTEMPT = 'No tienes un intento de examen en curso. Inicia el examen desde la plataforma.';

let cachedQuestions = null;
let lastCacheTime = 0;
const CACHE_TTL = 60 * 1000; // 1 minuto

async function getQuestionBank() {
  const now = Date.now();
  if (!cachedQuestions || now - lastCacheTime > CACHE_TTL) {
    cachedQuestions = await all(
      'SELECT id, category, text, poison_text, option_a, option_b, option_c, option_d FROM questions'
    );
    lastCacheTime = now;
  }
  return cachedQuestions;
}

/** Preguntas que el estudiante vio en sus intentos anteriores, del más antiguo al más reciente. */
async function previousAttemptQuestionIds(studentId, db = { all }) {
  const rows = await db.all(
    'SELECT question_ids FROM exam_attempts WHERE student_id = ? ORDER BY attempt_number',
    [studentId]
  );
  return rows.map(r => parseQuestionIds(r.question_ids)).filter(Boolean);
}

/** C-3: en producción el examen exige la malla completa. Devuelve el mensaje de bloqueo o null. */
async function courseIncompleteMessage(studentId) {
  if (process.env.NODE_ENV !== 'production') return null;
  const rows = await all(
    `SELECT module_id FROM course_progress WHERE student_id = ? AND status = 'completed'`,
    [studentId]
  );
  const completed = countCompletedCourseSteps(rows.map(r => r.module_id));
  return completed < TOTAL_COURSE_STEPS
    ? `Debes completar todos los módulos del curso antes de acceder al examen. Completados: ${completed}/${TOTAL_COURSE_STEPS}.`
    : null;
}

const EXAM_EXPIRED_MESSAGE = `Se acabó el tiempo del intento (${EXAM_TIME_LIMIT_MINUTES} minutos). El intento quedó cerrado sin calificar.`;

/**
 * Intento abierto del estudiante (set de preguntas fijado por /start-exam), o null.
 * `row` es su fila de exam_attempts (hora límite y supervisión), si existe.
 */
async function getOpenAttempt(studentId, db = { get }) {
  const student = await db.get('SELECT exam_in_progress, exam_question_ids FROM students WHERE id = ?', [studentId]);
  if (!student || !Number(student.exam_in_progress)) return null;
  const questionIds = parseQuestionIds(student.exam_question_ids);
  if (!questionIds) return null;
  const row = await db.get(
    `SELECT id, started_at, deadline_at, proctoring_first_ms, proctoring_last_ms, proctoring_max_gap_ms, proctoring_required, wildcards_used,
            supervision, video_call_exam_id
       FROM exam_attempts WHERE student_id = ? AND status = 'in_progress' ORDER BY id DESC LIMIT 1`,
    [studentId]
  );
  return { questionIds, row: row || null };
}

/** Opciones que elimina el comodín de una pregunta ('ac', 'a,c' o '["a","c"]' → ['a', 'c']). */
function parseWildcardEliminates(value) {
  let options = [];
  if (typeof value === 'string' && value.startsWith('[')) {
    try { options = JSON.parse(value); } catch { options = []; }
  } else if (typeof value === 'string' && value.includes(',')) {
    options = value.split(',').map((s) => s.trim().toLowerCase());
  } else if (typeof value === 'string') {
    options = value.toLowerCase().replace(/[^a-d]/g, '').split('');
  }
  return [...new Set((Array.isArray(options) ? options : []).filter((opt) => VALID_ANSWERS.includes(opt)))];
}

/** Comodines ya usados en el intento: { idPregunta: ['a', 'c'] } (exam_attempts.wildcards_used). */
function parseWildcardsUsed(value) {
  try {
    const parsed = typeof value === 'string' ? JSON.parse(value) : value;
    return parsed && typeof parsed === 'object' && !Array.isArray(parsed) ? parsed : {};
  } catch {
    return {};
  }
}

/** true si el intento abierto ya pasó su hora límite (más el margen de red). */
function isAttemptExpired(attempt) {
  return isExamDeadlinePassed(attempt?.row?.deadline_at);
}

/**
 * Cierra el intento abierto sin calificarlo: 'expired' (se acabó el tiempo) o 'unsupervised'
 * (sin supervisión continua). Deja el registro en exam_logs.
 */
async function closeOpenAttempt(db, studentId, { status, eventType, detail, incident = false }) {
  await db.run(
    `UPDATE students SET exam_in_progress = 0, exam_question_ids = NULL${incident ? ', proctoring_incidents = proctoring_incidents + 1' : ''} WHERE id = ?`,
    [studentId]
  );
  await db.run(
    `UPDATE exam_attempts SET status = ?, finished_at = ? WHERE student_id = ? AND status = 'in_progress'`,
    [status, new Date().toISOString(), studentId]
  );
  await db.run('INSERT INTO exam_logs (student_id, event_type, detail) VALUES (?, ?, ?)', [studentId, eventType, detail]);
}

/** Si el intento abierto venció, lo cierra y devuelve true (para responder 409 EXAM_EXPIRED). */
async function expireIfPastDeadline(studentId, attempt) {
  if (!isAttemptExpired(attempt)) return false;
  await withTransaction((tx) => closeOpenAttempt(tx, studentId, {
    status: 'expired', eventType: 'EXAM_EXPIRED', detail: `Tiempo agotado (${EXAM_TIME_LIMIT_MINUTES} min)`,
  }));
  return true;
}

// GET /api/questions — preguntas del intento en curso. El set lo fija /start-exam, así que
// no se pueden ver preguntas sin consumir un intento y recargar la página no las cambia.
router.get('/questions', authenticateToken, rejectPreviewUser, async (req, res) => {
  try {
    const { id: studentId } = req.user;

    const blocked = await courseIncompleteMessage(studentId);
    if (blocked) return res.status(403).json({ error: blocked });

    const attempt = await getOpenAttempt(studentId);
    if (!attempt) return res.status(409).json({ error: NO_OPEN_ATTEMPT });
    if (await expireIfPastDeadline(studentId, attempt)) {
      return res.status(409).json({ error: EXAM_EXPIRED_MESSAGE, code: 'EXAM_EXPIRED' });
    }

    const byId = new Map((await getQuestionBank()).map(q => [q.id, q]));
    // Comodines ya usados en este intento: la página los restaura al recargar
    const used = parseWildcardsUsed(attempt.row?.wildcards_used);
    res.json(attempt.questionIds.map(id => byId.get(id)).filter(Boolean).map(q => (
      used[q.id] ? { ...q, eliminated_options: used[q.id] } : q
    )));
  } catch (err) {
    res.status(500).json({ error: 'Error del servidor' });
  }
});

// POST /api/add-points — SOLO pruebas (ENABLE_TEST_ENDPOINTS=1, ver server/config/testEndpoints.js).
// Los puntos reales los decide el servidor en /api/simulator/attempts/:id/result a
// partir del resultado de cada fase; aquí el cliente declara los puntos, así que fuera de
// las pruebas el endpoint no existe.
router.post('/add-points', authenticateToken, async (req, res) => {
  if (!testEndpointsEnabled()) {
    return res.status(404).json({ error: 'Endpoint not found' });
  }
  try {
    const { points, source } = req.body;
    const { id: studentId } = req.user;
    const pts = parseInt(points, 10);
    if (!studentId || isNaN(pts) || pts <= 0 || pts > 100) {
      return res.status(400).json({ error: 'Parámetros inválidos (máximo 100 puntos por evento)' });
    }

    // D-2: `source` es obligatorio, debe ser un minijuego de la malla y no estar completado
    if (!isPracticeStep(source)) {
      return res.status(400).json({ error: 'Fuente de puntos inválida.' });
    }
    const alreadyDone = await get(
      `SELECT id FROM course_progress WHERE student_id = ? AND module_id = ? AND status = 'completed'`,
      [studentId, source]
    );
    if (alreadyDone) {
      return res.status(400).json({ error: 'Este módulo ya fue completado. No se pueden acumular más puntos.' });
    }

    const newBalance = await withTransaction(async (tx) => {
      const student = await tx.get('SELECT id, reserve_points FROM students WHERE id = ?', [studentId]);
      if (!student) {
        const err = new Error('Estudiante no encontrado');
        err.statusCode = 404;
        throw err;
      }

      const currentPoints = student.reserve_points || 0;
      if (currentPoints >= MAX_RESERVE_POINTS) {
        const err = new Error(`Has alcanzado el límite máximo permitido de ${MAX_RESERVE_POINTS} Puntos de Reserva.`);
        err.statusCode = 400;
        throw err;
      }

      const pointsToAdd = clampToReserveCap(pts, currentPoints);
      await tx.run('UPDATE students SET reserve_points = reserve_points + ? WHERE id = ?', [pointsToAdd, studentId]);
      await tx.run(
        'INSERT INTO exam_logs (student_id, event_type, detail) VALUES (?, ?, ?)',
        [studentId, 'POINTS_EARNED', `+${pointsToAdd} pts from ${source}`]
      );

      const updated = await tx.get('SELECT reserve_points FROM students WHERE id = ?', [studentId]);
      return updated.reserve_points;
    });

    res.json({ success: true, newBalance, reservePoints: newBalance });
  } catch (err) {
    if (err.statusCode) {
      return res.status(err.statusCode).json({ error: err.message });
    }
    res.status(500).json({ error: 'Error del servidor' });
  }
});

// POST /api/use-wildcard
router.post('/use-wildcard', authenticateToken, rejectPreviewUser, requireOpenAccess, async (req, res) => {
  try {
    const { question_id } = req.body; // E-4: `cost` ignorado — siempre se usa WILDCARD_COST
    const { id: studentId } = req.user;
    const qId = parseInt(question_id, 10);
    if (!Number.isInteger(qId) || qId <= 0) {
      return res.status(400).json({ error: 'question_id debe ser un entero positivo.' });
    }

    const lockClause = getPgPool() ? ' FOR UPDATE' : '';
    const result = await withTransaction(async (tx) => {
      // Fila del estudiante bloqueada (PostgreSQL): dos comodines simultáneos no leen el mismo saldo
      // ni lo dejan en negativo (auditoría 2026-11-30, S-06)
      const student = await tx.get(`SELECT id, reserve_points FROM students WHERE id = ?${lockClause}`, [studentId]);
      if (!student) throw new Error('Estudiante no encontrado');

      const question = await tx.get('SELECT wildcard_eliminates FROM questions WHERE id = ?', [qId]);
      if (!question) throw new Error('Pregunta no encontrada');

      // Idempotente: repetir el comodín sobre una pregunta ya resuelta en el intento abierto (doble
      // clic, reintento de red) devuelve las mismas opciones sin volver a cobrar, aunque ya no
      // queden puntos
      const attempt = await getOpenAttempt(studentId, tx);
      const used = parseWildcardsUsed(attempt?.row?.wildcards_used);
      if (attempt && !isAttemptExpired(attempt) && used[qId]) {
        return { eliminate_options: used[qId], reservePoints: student.reserve_points, alreadyUsed: true };
      }

      if (student.reserve_points < WILDCARD_COST) {
        throw new Error(`Puntos insuficientes. Actual: ${student.reserve_points}, Requerido: ${WILDCARD_COST}`);
      }

      // El comodín solo se usa dentro de un intento y sobre una de sus preguntas: fuera del examen
      // serviría para descubrir opciones incorrectas de cualquier pregunta del banco.
      if (!attempt) {
        const err = new Error(NO_OPEN_ATTEMPT);
        err.statusCode = 409;
        throw err;
      }
      if (isAttemptExpired(attempt)) {
        const err = new Error(EXAM_EXPIRED_MESSAGE);
        err.statusCode = 409;
        throw err;
      }
      if (!attempt.questionIds.includes(qId)) {
        const err = new Error('La pregunta no pertenece a tu intento de examen.');
        err.statusCode = 400;
        throw err;
      }

      // El descuento exige saldo suficiente también en la propia sentencia: nunca queda negativo
      await tx.run(
        'UPDATE students SET reserve_points = reserve_points - ? WHERE id = ? AND reserve_points >= ?',
        [WILDCARD_COST, studentId, WILDCARD_COST]
      );
      const updated = await tx.get('SELECT reserve_points FROM students WHERE id = ?', [studentId]);
      if (Number(updated.reserve_points) !== Number(student.reserve_points) - WILDCARD_COST) {
        throw new Error(`Puntos insuficientes. Actual: ${updated.reserve_points}, Requerido: ${WILDCARD_COST}`);
      }
      await tx.run(
        'INSERT INTO exam_logs (student_id, event_type, detail) VALUES (?, ?, ?)',
        [studentId, 'WILDCARD_USED', `50/50 on question ${qId}, -${WILDCARD_COST} pts`]
      );

      const eliminateOptions = parseWildcardEliminates(question.wildcard_eliminates);
      if (attempt.row) {
        await tx.run(
          `UPDATE exam_attempts SET wildcards_used = ? WHERE id = ?`,
          [JSON.stringify({ ...used, [qId]: eliminateOptions }), attempt.row.id]
        );
      }

      return { eliminate_options: eliminateOptions, reservePoints: updated.reserve_points, alreadyUsed: false };
    });

    res.json({
      success: true, eliminate_options: result.eliminate_options, newBalance: result.reservePoints,
      reservePoints: result.reservePoints, alreadyUsed: result.alreadyUsed,
    });
  } catch (err) {
    if (err.statusCode) {
      return res.status(err.statusCode).json({ error: err.message });
    }
    if (err.message.includes('Estudiante no encontrado') || err.message.includes('Pregunta no encontrada') || err.message.includes('Puntos insuficientes')) {
      return res.status(400).json({ error: err.message });
    }
    res.status(500).json({ error: 'Error del servidor' });
  }
});

// POST /api/submit-exam
router.post('/submit-exam', authenticateToken, rejectPreviewUser, requireOpenAccess, async (req, res) => {
  try {
    const { answers } = req.body;
    const { id: studentId } = req.user;

    // E-5: Bloquear si el estudiante ya aprobó el examen
    const examRecord = await get(
      `SELECT id FROM course_progress WHERE student_id = ? AND module_id = 'exam' AND status = 'completed'`,
      [studentId]
    );
    if (examRecord) {
      return res.status(409).json({ error: 'Ya has completado y aprobado el examen. No es posible volver a enviarlo.' });
    }
    if (!studentId || !Array.isArray(answers) || answers.length === 0) {
      return res.status(400).json({ error: 'El cuerpo de la solicitud debe contener un array válido de respuestas.' });
    }

    // Validación contra fraude: no permitir preguntas duplicadas
    const seenQuestionIds = new Set();
    for (const item of answers) {
      if (!Number.isInteger(item.question_id) || item.question_id <= 0) {
        return res.status(400).json({ error: 'question_id debe ser un entero positivo.' });
      }
      if (!item.answer || typeof item.answer !== 'string') {
        return res.status(400).json({ error: 'Cada respuesta debe contener question_id (entero) y answer (string).' });
      }
      if (!VALID_ANSWERS.includes(item.answer)) {
        return res.status(400).json({ error: 'Cada respuesta debe ser una de las opciones a, b, c o d.' });
      }
      if (seenQuestionIds.has(item.question_id)) {
        return res.status(400).json({ error: 'Se detectaron preguntas duplicadas en el envío del examen.' });
      }
      seenQuestionIds.add(item.question_id);
    }

    // Validación de cantidad mínima de preguntas
    const qCountRow = await get('SELECT COUNT(*) as c FROM questions');
    const totalInDb = parseInt(qCountRow?.c || 0, 10);
    const expectedMinimum = Math.min(5, totalInDb); // Mínimo reglamentario

    if (answers.length < expectedMinimum) {
      return res.status(400).json({ 
        error: `Debes responder la totalidad del examen (mínimo ${expectedMinimum} preguntas). Recibidas: ${answers.length}` 
      });
    }

    let correct = 0;
    const questionIds = answers.map(a => a.question_id);
    const placeholders = questionIds.map(() => '?').join(',');
    const dbQuestions = await all(`SELECT id, correct_answer FROM questions WHERE id IN (${placeholders})`, questionIds);
    const questionMap = Object.fromEntries(dbQuestions.map(q => [q.id, q]));

    for (const { question_id } of answers) {
      if (!questionMap[question_id]) {
        return res.status(400).json({ error: `La pregunta con ID ${question_id} no existe.` });
      }
    }

    // C-3: en producción, la malla completa también se exige al enviar (no solo al ver preguntas)
    const blocked = await courseIncompleteMessage(studentId);
    if (blocked) return res.status(403).json({ error: blocked });

    // Solo se califica un intento abierto con /start-exam y exactamente sus preguntas:
    // así rige el límite de 3 intentos y no se puede elegir qué preguntas responder.
    const attempt = await getOpenAttempt(studentId);
    if (!attempt) return res.status(409).json({ error: NO_OPEN_ATTEMPT });
    const bankIds = new Set((await getQuestionBank()).map(q => q.id));
    const expectedIds = attempt.questionIds.filter(id => bankIds.has(id));
    const submittedIds = new Set(questionIds);
    if (expectedIds.length !== submittedIds.size || !expectedIds.every(id => submittedIds.has(id))) {
      return res.status(400).json({
        error: 'Las respuestas no corresponden a las preguntas de tu intento. Recarga el examen e inténtalo de nuevo.'
      });
    }

    for (const { question_id, answer } of answers) {
      if (questionMap[question_id].correct_answer === answer) correct++;
    }

    const score = Math.round((correct / answers.length) * 10000) / 100;

    const lockClause = getPgPool() ? ' FOR UPDATE' : '';
    const outcome = await withTransaction(async (tx) => {
      // Fila del estudiante bloqueada (PostgreSQL): dos envíos simultáneos no califican dos veces
      const student = await tx.get(`SELECT exam_score, exam_in_progress FROM students WHERE id = ?${lockClause}`, [studentId]);
      const current = await getOpenAttempt(studentId, tx);
      if (!student || !current) return { status: 409, body: { error: NO_OPEN_ATTEMPT } };

      // Tiempo máximo del intento (auditoría 2026-11-30, S-04)
      if (isAttemptExpired(current)) {
        await closeOpenAttempt(tx, studentId, {
          status: 'expired', eventType: 'EXAM_EXPIRED', detail: `Envío fuera de tiempo (${EXAM_TIME_LIMIT_MINUTES} min)`,
        });
        return { status: 409, body: { error: EXAM_EXPIRED_MESSAGE, code: 'EXAM_EXPIRED' } };
      }

      // Supervisión continua desde el inicio hasta el envío (auditoría 2026-11-30, S-01)
      const problem = proctoringProblem(current.row);
      if (problem) {
        await closeOpenAttempt(tx, studentId, {
          status: 'unsupervised',
          eventType: 'PROCTORING_UNSUPERVISED',
          detail: problem.code === 'PROCTORING_MISSING'
            ? 'Intento enviado sin latidos de supervisión'
            : `Intento enviado con una interrupción de la supervisión de ${problem.maxGapSeconds} s`,
          incident: true,
        });
        return { status: 409, body: { error: problem.error, code: problem.code } };
      }

      const prevScore = student && student.exam_score !== null ? student.exam_score : 0;
      const finalScore = Math.max(score, prevScore);

      // Califica y cierra el intento (el siguiente /start-exam asigna un set nuevo)
      await tx.run(
        'UPDATE students SET exam_score = ?, exam_in_progress = 0, exam_question_ids = NULL WHERE id = ?',
        [finalScore, studentId]
      );
      await tx.run(
        `UPDATE exam_attempts SET status = 'submitted', score = ?, correct_count = ?, finished_at = ?
          WHERE student_id = ? AND status = 'in_progress'`,
        [score, correct, new Date().toISOString(), studentId]
      );

      // Registrar módulo 'exam' y certificate_code indexado ÚNICAMENTE si aprueba
      if (isExamPassingScore(finalScore)) {
        const studentRow = await tx.get('SELECT email FROM students WHERE id = ?', [studentId]);
        const email = studentRow?.email || '';
        const nowIso = new Date().toISOString();
        const certCode = calculateVerificationCode(studentId, email, finalScore, nowIso);

        await tx.run(`
          INSERT INTO course_progress (student_id, module_id, status, completed_at, certificate_code)
          VALUES (?, 'exam', 'completed', ?, ?)
          ON CONFLICT (student_id, module_id)
          DO UPDATE SET status = 'completed', completed_at = ?, certificate_code = ?
        `, [studentId, nowIso, certCode, nowIso, certCode]);
      }

      await tx.run(
        'INSERT INTO exam_logs (student_id, event_type, detail) VALUES (?, ?, ?)',
        [studentId, 'EXAM_SUBMITTED', `Score: ${score}% (${correct}/${answers.length})`]
      );
      return null;
    });
    if (outcome) return res.status(outcome.status).json(outcome.body);

    // Sin detalle por pregunta: revelaría qué respuestas son correctas
    res.json({ success: true, score, correct, total: answers.length });
  } catch (err) {
    res.status(500).json({ error: 'Error del servidor' });
  }
});

// GET /api/certificate (Student download)
router.get('/certificate', authenticateToken, async (req, res) => {
  try {
    await generateCertificatePDF(req.user.id, res);
  } catch (err) {
    console.error('Certificate route error:', err);
    if (!res.headersSent) res.status(500).json({ error: 'Error del servidor al generar certificado.' });
  }
});

// POST /api/start-exam
router.post('/start-exam', authenticateToken, rejectPreviewUser, requireOpenAccess, async (req, res) => {
  try {
    const { id: studentId } = req.user;

    const passed = await get(
      `SELECT id FROM course_progress WHERE student_id = ? AND module_id = 'exam' AND status = 'completed'`,
      [studentId]
    );
    if (passed) {
      return res.status(409).json({ error: 'Ya aprobaste el examen. No es posible presentarlo de nuevo.' });
    }

    if (!(await hasCurrentConsent(studentId))) {
      return res.status(403).json({ error: CONSENT_ERRORS.CONSENT_NOT_CURRENT, code: 'CONSENT_REQUIRED' });
    }
    // Modalidad sin dato biométrico: el examen solo empieza con la videollamada abierta por el coordinador
    const videoCall = isVideoCall(await get('SELECT exam_modality FROM students WHERE id = ?', [studentId]));

    const blocked = await courseIncompleteMessage(studentId);
    if (blocked) return res.status(403).json({ error: blocked });

    const bankIds = (await getQuestionBank()).map(q => q.id);
    const lockClause = getPgPool() ? ' FOR UPDATE' : '';

    const started = await withTransaction(async (tx) => {
      // Fila del estudiante bloqueada (PostgreSQL): dos inicios simultáneos no consumen el mismo
      // intento ni superan el límite
      const studentData = await tx.get(`SELECT exam_attempts, exam_bonus_attempts FROM students WHERE id = ?${lockClause}`, [studentId]);
      // E-3: límite de intentos (los del reglamento más los que concedió el admin, Fase 4)
      const maxAttempts = maxAttemptsFor(studentData?.exam_bonus_attempts);
      if (studentData && studentData.exam_attempts >= maxAttempts) {
        const err = new Error(`Has alcanzado el límite máximo de ${maxAttempts} intentos de examen. Contacta con el administrador.`);
        err.statusCode = 403;
        throw err;
      }

      // Cada inicio consume un intento. Si ya había uno abierto (p. ej. recargó la página),
      // conserva sus preguntas para no regalar un set nuevo. Si no, elige preguntas que el
      // estudiante no haya visto en intentos anteriores.
      let open = await getOpenAttempt(studentId, tx);
      const nowIso = new Date().toISOString();
      // Un intento abierto que ya venció se cierra como 'expired' y el nuevo recibe otro set
      if (open && isAttemptExpired(open)) {
        await closeOpenAttempt(tx, studentId, {
          status: 'expired', eventType: 'EXAM_EXPIRED', detail: `Tiempo agotado (${EXAM_TIME_LIMIT_MINUTES} min)`,
        });
        open = null;
      }
      const questionIds = open
        ? open.questionIds
        : pickExamQuestionIds(bankIds, await previousAttemptQuestionIds(studentId, tx), EXAM_QUESTION_COUNT);
      // Reiniciar no da más tiempo ni borra la supervisión: el intento nuevo hereda la hora de
      // inicio, la hora límite y los latidos del abierto (el tiempo de la recarga cuenta como hueco)
      const inherited = open?.row || null;
      // Por videollamada: recargar un intento abierto lo conserva; uno nuevo usa la videollamada abierta
      let videoCallExamId = null;
      if (videoCall) {
        videoCallExamId = inherited?.supervision === 'video_call'
          ? inherited.video_call_exam_id ?? null
          : await useOpenVideoCall(tx, studentId);
        if (!videoCallExamId && inherited?.supervision !== 'video_call') {
          const err = new Error(VIDEO_CALL_ERRORS.VIDEO_CALL_NOT_OPEN);
          err.statusCode = 403;
          err.code = 'VIDEO_CALL_NOT_OPEN';
          throw err;
        }
      }
      const startedAt = inherited?.started_at || nowIso;
      const deadlineAt = inherited?.deadline_at || examDeadlineFor(startedAt);
      if (questionIds.length === 0) {
        const err = new Error('El banco de preguntas está vacío. Contacta con el administrador.');
        err.statusCode = 503;
        throw err;
      }

      await tx.run(
        'UPDATE students SET exam_attempts = exam_attempts + 1, exam_in_progress = 1, exam_question_ids = ? WHERE id = ?',
        [JSON.stringify(questionIds), studentId]
      );
      // El intento abierto que se reinicia queda en el historial como abandonado
      await tx.run(
        `UPDATE exam_attempts SET status = 'abandoned', finished_at = ? WHERE student_id = ? AND status = 'in_progress'`,
        [nowIso, studentId]
      );
      const last = await tx.get(
        'SELECT COALESCE(MAX(attempt_number), 0) AS n FROM exam_attempts WHERE student_id = ?',
        [studentId]
      );
      await tx.run(
        `INSERT INTO exam_attempts (student_id, attempt_number, question_ids, question_count, status, started_at,
                                    deadline_at, proctoring_first_ms, proctoring_last_ms, proctoring_max_gap_ms, proctoring_required,
                                    wildcards_used, supervision, video_call_exam_id)
         VALUES (?, ?, ?, ?, 'in_progress', ?, ?, ?, ?, ?, ?, ?, ?, ?)`,
        [
          studentId, Number(last?.n || 0) + 1, JSON.stringify(questionIds), questionIds.length, startedAt, deadlineAt,
          inherited?.proctoring_first_ms ?? null, inherited?.proctoring_last_ms ?? null, inherited?.proctoring_max_gap_ms ?? null,
          // Un intento exento por la migración 15 lo sigue siendo al reiniciarlo (mismo plazo). Por
          // videollamada la supervisión la hace el auditor: no se exigen latidos de la cámara.
          videoCall || (inherited && Number(inherited.proctoring_required) === 0) ? 0 : 1,
          // Los comodines ya pagados siguen valiendo en las mismas preguntas
          inherited?.wildcards_used ?? null,
          videoCall ? 'video_call' : 'biometric',
          videoCallExamId,
        ]
      );
      await tx.run(
        'INSERT INTO exam_logs (student_id, event_type, detail) VALUES (?, ?, ?)',
        [studentId, 'EXAM_STARTED', `Started exam attempt (${questionIds.length} preguntas)`]
      );
      return {
        questionCount: questionIds.length, attemptsUsed: (studentData?.exam_attempts || 0) + 1, maxAttempts,
        timeLimitMinutes: EXAM_TIME_LIMIT_MINUTES, deadlineAt,
      };
    });
    res.json({ success: true, ...started });
  } catch (err) {
    if (err.statusCode) {
      return res.status(err.statusCode).json({ error: err.message, ...(err.code ? { code: err.code } : {}) });
    }
    res.status(500).json({ error: 'Error del servidor' });
  }
});


// POST /api/log-incident
router.post('/log-incident', authenticateToken, async (req, res) => {
  try {
    const { type, detail } = req.body;
    const { id: studentId } = req.user;
    const validTypes = ['FOCUS_LOSS', 'PROCTORING_GRACE', 'PROCTORING_EXPIRED', 'AI_TRAP'];
    if (!validTypes.includes(type)) return res.status(400).json({ error: 'Tipo inválido' });

    if (type === 'FOCUS_LOSS') {
      await run('UPDATE students SET focus_violations = focus_violations + 1 WHERE id = ?', [studentId]);
    }
    if (type === 'PROCTORING_EXPIRED') {
      await run('UPDATE students SET proctoring_incidents = proctoring_incidents + 1 WHERE id = ?', [studentId]);
    }
    await run(
      'INSERT INTO exam_logs (student_id, event_type, detail) VALUES (?, ?, ?)',
      [studentId, type, detail || '']
    );

    res.json({ success: true });
  } catch (err) {
    res.status(500).json({ error: 'Error del servidor' });
  }
});

// GET /api/verify/:code — Verificación pública de certificado digital (I-2)
router.get('/verify/:code', async (req, res) => {
  try {
    const { code } = req.params;
    const certInfo = await verifyCertificateCode(code);
    if (!certInfo) {
      return res.status(404).json({
        valid: false,
        error: 'El código proporcionado no corresponde a ningún certificado válido o emitido en la plataforma.'
      });
    }
    res.json(certInfo);
  } catch (err) {
    console.error('Error al verificar certificado:', err);
    res.status(500).json({ error: 'Error al consultar la validez del certificado.' });
  }
});

export default router;
