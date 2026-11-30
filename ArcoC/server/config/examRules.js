// Reglas del examen final de certificación: única fuente para el API, el estándar IES, los PDF,
// los correos y lo que ve el estudiante (GET /api/student/me → exam). Cambiar un valor aquí
// cambia el comportamiento y todos los textos que lo mencionan.

export const EXAM_QUESTION_COUNT = 10;        // Preguntas por intento (o todas, si el banco tiene menos)
export const EXAM_PASS_SCORE_PERCENT = 90;    // Nota mínima para aprobar y certificar
export const MAX_EXAM_ATTEMPTS = 3;           // Intentos por estudiante
export const WILDCARD_COST = 100;             // Puntos de Reserva por comodín 50/50
// Banco oficial (npm run seed:questions). Cada intento evita las preguntas que el estudiante ya
// vio: con 50 preguntas, los 3 intentos (30 preguntas) nunca repiten una.
export const EXAM_QUESTION_BANK_TARGET = 50;

// Tiempo máximo de un intento, contado desde /start-exam. Pasado el límite (más el margen de red),
// el envío se rechaza y el intento queda 'expired'.
export const EXAM_TIME_LIMIT_MINUTES = 30;
export const EXAM_SUBMIT_GRACE_SECONDS = 60;

// Supervisión continua: para calificar, el intento debe tener latidos de la cámara desde su inicio
// hasta el envío sin huecos mayores que este valor (recarga de la página y carga de los modelos
// incluidas). El monitor en vivo suspende antes, a los 30 s, si el socket sigue conectado.
export const PROCTORING_MAX_GAP_SECONDS = 60;

/** Hora límite (ISO) de un intento que empezó en `startedAtIso`. */
export function examDeadlineFor(startedAtIso) {
  return new Date(Date.parse(startedAtIso) + EXAM_TIME_LIMIT_MINUTES * 60 * 1000).toISOString();
}

/** true si el intento ya no se puede enviar (límite más el margen de red). */
export function isExamDeadlinePassed(deadlineIso, nowMs = Date.now()) {
  if (!deadlineIso) return false;
  return nowMs > Date.parse(deadlineIso) + EXAM_SUBMIT_GRACE_SECONDS * 1000;
}

/**
 * Intentos que tiene un estudiante: los del reglamento más los adicionales que le concedió el
 * admin tras una revisión (Fase 4, students.exam_bonus_attempts, quedan en la bitácora).
 */
export function maxAttemptsFor(bonusAttempts = 0) {
  return MAX_EXAM_ATTEMPTS + Math.max(0, Number(bonusAttempts) || 0);
}

/** true si la nota (0–100) aprueba el examen. */
export function isExamPassingScore(score) {
  return score !== null && score !== undefined && Number(score) >= EXAM_PASS_SCORE_PERCENT;
}
