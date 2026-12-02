import { get, all, withTransaction } from '../config/db.js';
import { TOTAL_COURSE_STEPS, countCompletedCourseSteps } from '../config/curriculum.js';
import { EXAM_TIME_LIMIT_MINUTES, isExamDeadlinePassed, isExamPassingScore } from '../config/examRules.js';
import { calculateVerificationCode } from '../utils/certificate.js';
import { parseQuestionIds } from './examQuestions.js';
import { VALID_ANSWERS } from '../validation/schemas.js';

/**
 * Intentos del examen: banco de preguntas en caché, intento abierto, hora límite, comodines usados y
 * cierre sin calificar. Lo usan las rutas de routes/exam.js (antes vivía allí; PLAN_DE_MEJORAS.md A3).
 */

export const NO_OPEN_ATTEMPT = 'No tienes un intento de examen en curso. Inicia el examen desde la plataforma.';

let cachedQuestions = null;
let lastCacheTime = 0;
const CACHE_TTL = 60 * 1000; // 1 minuto

export async function getQuestionBank() {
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
export async function previousAttemptQuestionIds(studentId, db = { all }) {
  const rows = await db.all(
    'SELECT question_ids FROM exam_attempts WHERE student_id = ? ORDER BY attempt_number',
    [studentId]
  );
  return rows.map(r => parseQuestionIds(r.question_ids)).filter(Boolean);
}

/** C-3: en producción el examen exige la malla completa. Devuelve el mensaje de bloqueo o null. */
export async function courseIncompleteMessage(studentId) {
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

export const EXAM_EXPIRED_MESSAGE = `Se acabó el tiempo del intento (${EXAM_TIME_LIMIT_MINUTES} minutos). El intento quedó cerrado sin calificar.`;

/**
 * Intento abierto del estudiante (set de preguntas fijado por /start-exam), o null.
 * `row` es su fila de exam_attempts (hora límite y supervisión), si existe.
 */
export async function getOpenAttempt(studentId, db = { get }) {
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
export function parseWildcardEliminates(value) {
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
export function parseWildcardsUsed(value) {
  try {
    const parsed = typeof value === 'string' ? JSON.parse(value) : value;
    return parsed && typeof parsed === 'object' && !Array.isArray(parsed) ? parsed : {};
  } catch {
    return {};
  }
}

/** true si el intento abierto ya pasó su hora límite (más el margen de red). */
export function isAttemptExpired(attempt) {
  return isExamDeadlinePassed(attempt?.row?.deadline_at);
}

/**
 * Cierra el intento abierto sin calificarlo: 'expired' (se acabó el tiempo) o 'unsupervised'
 * (sin supervisión continua). Deja el registro en exam_logs.
 */
export async function closeOpenAttempt(db, studentId, { status, eventType, detail, incident = false }) {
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
export async function expireIfPastDeadline(studentId, attempt) {
  if (!isAttemptExpired(attempt)) return false;
  await withTransaction((tx) => closeOpenAttempt(tx, studentId, {
    status: 'expired', eventType: 'EXAM_EXPIRED', detail: `Tiempo agotado (${EXAM_TIME_LIMIT_MINUTES} min)`,
  }));
  return true;
}

/**
 * true si las respuestas son exactamente las preguntas del intento abierto (las que siguen en el
 * banco): así rige el límite de intentos y no se puede elegir qué preguntas responder.
 */
export function answersMatchAttempt(attemptQuestionIds, bankIds, submittedQuestionIds) {
  const expectedIds = attemptQuestionIds.filter((id) => bankIds.has(id));
  const submittedIds = new Set(submittedQuestionIds);
  return expectedIds.length === submittedIds.size && expectedIds.every((id) => submittedIds.has(id));
}

/** Aciertos y nota (porcentaje con dos decimales). `questionsById` trae correct_answer de cada pregunta. */
export function scoreAnswers(answers, questionsById) {
  const correct = answers.filter(({ question_id, answer }) => questionsById[question_id]?.correct_answer === answer).length;
  return { correct, score: Math.round((correct / answers.length) * 10000) / 100 };
}

/**
 * Califica y cierra el intento dentro de la transacción del envío: guarda la mejor nota, cierra el
 * intento (el siguiente /start-exam asigna un set nuevo) y, solo si aprueba, registra el paso
 * 'exam' con su código de verificación.
 */
export async function recordGradedAttempt(tx, { studentId, score, correct, total, previousScore }) {
  const finalScore = Math.max(score, previousScore ?? 0);
  await tx.run(
    'UPDATE students SET exam_score = ?, exam_in_progress = 0, exam_question_ids = NULL WHERE id = ?',
    [finalScore, studentId]
  );
  await tx.run(
    `UPDATE exam_attempts SET status = 'submitted', score = ?, correct_count = ?, finished_at = ?
      WHERE student_id = ? AND status = 'in_progress'`,
    [score, correct, new Date().toISOString(), studentId]
  );

  if (isExamPassingScore(finalScore)) {
    const studentRow = await tx.get('SELECT email FROM students WHERE id = ?', [studentId]);
    const nowIso = new Date().toISOString();
    const certCode = calculateVerificationCode(studentId, studentRow?.email || '', finalScore, nowIso);
    await tx.run(`
      INSERT INTO course_progress (student_id, module_id, status, completed_at, certificate_code)
      VALUES (?, 'exam', 'completed', ?, ?)
      ON CONFLICT (student_id, module_id)
      DO UPDATE SET status = 'completed', completed_at = ?, certificate_code = ?
    `, [studentId, nowIso, certCode, nowIso, certCode]);
  }

  await tx.run(
    'INSERT INTO exam_logs (student_id, event_type, detail) VALUES (?, ?, ?)',
    [studentId, 'EXAM_SUBMITTED', `Score: ${score}% (${correct}/${total})`]
  );
  return finalScore;
}
