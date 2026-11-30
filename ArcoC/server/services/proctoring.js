import { get, run } from '../config/db.js';
import { PROCTORING_MAX_GAP_SECONDS } from '../config/examRules.js';

/**
 * Supervisión del examen registrada en el servidor (auditoría 2026-11-30, hallazgo S-01).
 *
 * El monitor en vivo de server.js suspende el examen si se pierde la señal, pero solo vigila los
 * sockets que abrió el navegador: un intento presentado sin abrir el socket, o tras emitir
 * 'end_exam', quedaba sin supervisión. Ahora cada latido de la cámara se registra en el intento
 * (exam_attempts.proctoring_*) y /api/submit-exam solo califica un intento con latidos desde su
 * inicio hasta el envío, sin huecos mayores que PROCTORING_MAX_GAP_SECONDS.
 *
 * Límite conocido: la detección del rostro y la comparación con el descriptor siguen ocurriendo en
 * el navegador; el servidor confía en { faceDetected, isMatch } que declara el cliente.
 */

/** Cada cuánto se escribe en la base un latido del mismo socket (los latidos llegan cada 3 s). */
export const PROCTORING_PERSIST_EVERY_MS = 5000;

export const PROCTORING_ERRORS = Object.freeze({
  PROCTORING_MISSING:
    'Tu intento no tuvo supervisión de la cámara, así que no se puede calificar. Presenta el examen desde la plataforma con la cámara activa.',
  PROCTORING_GAP:
    'Tu intento tuvo una interrupción prolongada de la supervisión de la cámara, así que no se puede calificar. Si fue un problema técnico, repórtalo al administrador del curso.',
});

/**
 * Registra un latido en el intento abierto del estudiante. Devuelve true si había un intento
 * abierto (y se registró), false si no.
 */
export async function recordProctoringBeat(studentId, nowMs = Date.now(), db = { get, run }) {
  const attempt = await db.get(
    `SELECT id, started_at, proctoring_last_ms, proctoring_max_gap_ms
       FROM exam_attempts WHERE student_id = ? AND status = 'in_progress' ORDER BY id DESC LIMIT 1`,
    [studentId]
  );
  if (!attempt) return false;
  // El primer hueco se mide desde el inicio del intento: el tiempo sin cámara antes del primer
  // latido también cuenta.
  const previousMs = attempt.proctoring_last_ms !== null && attempt.proctoring_last_ms !== undefined
    ? Number(attempt.proctoring_last_ms)
    : Date.parse(attempt.started_at);
  const gapMs = Math.max(0, nowMs - previousMs);
  const maxGapMs = Math.max(Number(attempt.proctoring_max_gap_ms) || 0, gapMs);
  await db.run(
    `UPDATE exam_attempts
        SET proctoring_first_ms = COALESCE(proctoring_first_ms, ?), proctoring_last_ms = ?, proctoring_max_gap_ms = ?
      WHERE id = ? AND status = 'in_progress'`,
    [nowMs, nowMs, maxGapMs, attempt.id]
  );
  return true;
}

/**
 * Revisa la supervisión de un intento al enviarlo. Devuelve null si fue continua, o
 * { code, error, maxGapSeconds } si no se puede calificar.
 */
export function proctoringProblem(attempt, nowMs = Date.now()) {
  // Intento abierto por la versión anterior al desplegar (migración 15): no tiene latidos
  // registrados desde su inicio, así que no se le exige la supervisión registrada
  if (attempt && attempt.proctoring_required !== null && attempt.proctoring_required !== undefined
      && Number(attempt.proctoring_required) === 0) {
    return null;
  }
  if (!attempt || attempt.proctoring_last_ms === null || attempt.proctoring_last_ms === undefined) {
    return { code: 'PROCTORING_MISSING', error: PROCTORING_ERRORS.PROCTORING_MISSING, maxGapSeconds: null };
  }
  const sinceLastMs = Math.max(0, nowMs - Number(attempt.proctoring_last_ms));
  const maxGapMs = Math.max(Number(attempt.proctoring_max_gap_ms) || 0, sinceLastMs);
  if (maxGapMs > PROCTORING_MAX_GAP_SECONDS * 1000) {
    return { code: 'PROCTORING_GAP', error: PROCTORING_ERRORS.PROCTORING_GAP, maxGapSeconds: Math.round(maxGapMs / 1000) };
  }
  return null;
}
