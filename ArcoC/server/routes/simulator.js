import express from 'express';
import crypto from 'crypto';
import { get, withTransaction, getPgPool } from '../config/db.js';
import { authenticateToken } from '../middleware/auth.js';
import { requireOpenAccess } from '../services/access.js';
import { isPracticeStep, previousStepOf } from '../config/curriculum.js';
import { getSimulatorEntry, attemptBlockReason } from '../config/simulatorCatalog.js';
import { isPreviewUser } from '../services/preview.js';
import { parseErrorDetail } from '../services/simulatorErrors.js';
import { drawCases } from '../services/simulatorCases.js';
import { parseInput } from '../validation/index.js';
import { simulatorResultSchema } from '../validation/schemas.js';
import {
  classifyPhaseResult, clampToReserveCap, clampToStepCap, POINTS_BY_TIER, MAX_POINTS_PER_PRACTICE_STEP,
} from '../config/reservePoints.js';

/**
 * Integración con el simulador Unity WebGL (intentos y resultados por fase).
 *
 *   GET  /api/simulator/steps/:stepId              estado del paso para el estudiante
 *   POST /api/simulator/attempts                   { stepId } → { attemptId, scene, phase }
 *   POST /api/simulator/attempts/:attemptId/result resultado de la fase → puntos
 *   POST /api/simulator/attempts/:attemptId/abandon la partida quedó sin terminar → 0 puntos
 *
 * Una sola partida con puntos por fase (decisión del 2026-12-02): la primera partida de cada paso
 * es la que cuenta. Al terminarla, el paso queda completado y se desbloquea el video siguiente;
 * desde ahí se puede repetir sin límite en práctica libre, sin puntos. Si la partida con puntos
 * se abandona (pestaña cerrada, conexión caída, recarga), cuenta como jugada con 0 puntos.
 * El admin puede reabrir el paso (anula la partida) ante una falla técnica.
 *
 * Unity nunca llama a la API: reporta a la página contenedora vía postMessage y
 * es la página (con la sesión del estudiante) la que envía el resultado aquí.
 * La API decide los puntos; el cliente solo informa hechos (puntaje, errores…).
 */
const router = express.Router();

const UUID_PATTERN = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;
// Margen para la verificación de tiempo: el tiempo de juego que reporta Unity no
// puede superar el tiempo real transcurrido desde que la API creó el intento.
const TIME_TOLERANCE_SECONDS = 5;

class HttpError extends Error {
  constructor(status, message) {
    super(message);
    this.status = status;
  }
}

async function isStepCompleted(studentId, stepId, db = { get }) {
  const row = await db.get(
    `SELECT id FROM course_progress WHERE student_id = ? AND module_id = ? AND status = 'completed'`,
    [studentId, stepId]
  );
  return Boolean(row);
}

/** La partida con puntos del paso (la única que cuenta), o null: no anulada y no de práctica. */
async function scoredAttemptOf(db, studentId, stepId) {
  return db.get(
    `SELECT id, status, tier, points_awarded, started_at FROM simulator_attempts
      WHERE student_id = ? AND step_id = ? AND COALESCE(practice, 0) = 0 AND voided_at IS NULL
      ORDER BY started_at DESC LIMIT 1`,
    [studentId, stepId]
  );
}

/** Marca el paso como completado (la fase ya se jugó su única vez). */
async function completeStep(tx, studentId, stepId) {
  await tx.run(
    `INSERT INTO course_progress (student_id, module_id, status) VALUES (?, ?, 'completed')
     ON CONFLICT (student_id, module_id) DO NOTHING`,
    [studentId, stepId]
  );
  await tx.run('INSERT INTO exam_logs (student_id, event_type, detail) VALUES (?, ?, ?)',
    [studentId, 'MODULE_COMPLETED', `Module ${stepId} completed`]);
}

/**
 * Cierra una partida que quedó sin terminar: 0 puntos. Si era la partida con puntos, el paso queda
 * completado igual (la fase se jugó su única vez).
 */
async function abandonAttempt(tx, attempt, studentId) {
  // Quien llama ya leyó la partida en 'started' dentro de la misma transacción bloqueada
  await tx.run(
    `UPDATE simulator_attempts SET status = 'abandoned', completed_at = ?, tier = 'failed', points_awarded = 0
      WHERE id = ? AND status = 'started'`,
    [new Date().toISOString(), attempt.id]
  );
  const practice = Boolean(Number(attempt.practice));
  await tx.run('INSERT INTO exam_logs (student_id, event_type, detail) VALUES (?, ?, ?)', [
    studentId, 'SIM_ABANDONED',
    `${attempt.step_id} fase ${attempt.phase}${practice ? ' (práctica libre)' : ''}: partida sin terminar, 0 pts`,
  ]);
  if (!practice) await completeStep(tx, studentId, attempt.step_id);
  return true;
}

/** Resultado de una partida: simulatorResultSchema y, aparte, el detalle de cada error (Fase 4). */
function parseResultBody(body) {
  const parsed = parseInput(simulatorResultSchema, body);
  if (parsed.error) return parsed;
  const errors = parseErrorDetail(parsed.data.errors);
  if (errors.error) return { error: errors.error };
  return { value: { ...parsed.data, errors: errors.value } };
}

// GET /api/simulator/steps/:stepId
router.get('/steps/:stepId', authenticateToken, async (req, res) => {
  try {
    const { stepId } = req.params;
    if (!isPracticeStep(stepId)) {
      return res.status(404).json({ available: false, error: 'Paso práctico inexistente.' });
    }
    const studentId = req.user.id;
    const entry = getSimulatorEntry(stepId);
    if (!entry) {
      return res.status(404).json({ available: false, error: 'Paso práctico sin entrada en el catálogo del simulador.' });
    }
    const stats = await get(
      `SELECT COUNT(*) AS completed_attempts, COALESCE(SUM(points_awarded), 0) AS points_earned
         FROM simulator_attempts
        WHERE student_id = ? AND step_id = ? AND status = 'completed' AND voided_at IS NULL
          AND COALESCE(practice, 0) = 0`,
      [studentId, stepId]
    );
    const practiceStats = await get(
      `SELECT COUNT(*) AS n FROM simulator_attempts
        WHERE student_id = ? AND step_id = ? AND status = 'completed' AND voided_at IS NULL AND COALESCE(practice, 0) = 1`,
      [studentId, stepId]
    );
    const scored = isPreviewUser(req) ? null : await scoredAttemptOf({ get }, studentId, stepId);
    res.json({
      stepId,
      // available: la escena está en el build y se juega en Unity. Un minijuego pendiente
      // (ready: false) se muestra "en desarrollo"; fuera de producción admite partidas por API
      // (canSimulate), para pruebas y para recorrer el curso en desarrollo.
      available: entry.ready,
      inDevelopment: !entry.ready,
      canSimulate: attemptBlockReason(stepId) === null,
      // Modo revisión del admin: las partidas no suman puntos ni avance
      ...(isPreviewUser(req) ? { preview: true } : {}),
      scene: entry.scene,
      phase: entry.phase,
      title: entry.title,
      completedAttempts: parseInt(stats?.completed_attempts || 0, 10),
      // Partidas de práctica libre (con el minijuego ya finalizado; no suman puntos)
      practiceAttempts: parseInt(practiceStats?.n || 0, 10),
      pointsEarned: Number(stats?.points_earned || 0),
      maxPoints: MAX_POINTS_PER_PRACTICE_STEP,
      stepCompleted: await isStepCompleted(studentId, stepId),
      // La partida que da puntos: null si aún no se jugó; status started | completed | abandoned
      scoredAttempt: scored
        ? { attemptId: scored.id, status: scored.status, tier: scored.tier, pointsAwarded: Number(scored.points_awarded || 0) }
        : null,
    });
  } catch (err) {
    console.error('Simulator step error:', err);
    res.status(500).json({ error: 'Error del servidor' });
  }
});

// POST /api/simulator/attempts
router.post('/attempts', authenticateToken, requireOpenAccess, async (req, res) => {
  try {
    const stepId = req.body?.stepId;
    const entry = getSimulatorEntry(stepId);
    const blockReason = attemptBlockReason(stepId);
    if (blockReason) {
      return res.status(entry ? 409 : 404).json({ error: blockReason });
    }
    const studentId = req.user.id;
    const preview = isPreviewUser(req);
    // Práctica libre (Fase 6): con el minijuego finalizado se puede seguir jugando, sin puntos
    const practice = !preview && req.body?.practice === true;

    // Modo revisión: el admin juega cualquier minijuego sin seguir el orden
    const completed = !preview && await isStepCompleted(studentId, stepId);
    if (practice && !completed) {
      return res.status(409).json({ error: 'La práctica libre se habilita al finalizar el minijuego.' });
    }
    if (!practice && completed) {
      return res.status(409).json({
        code: 'SCORED_ATTEMPT_USED',
        error: 'Ya jugaste la partida que da puntos de esta fase. Puedes seguir en práctica libre, sin puntos.',
      });
    }

    const previous = previousStepOf(stepId);
    if (!preview && previous && !(await isStepCompleted(studentId, previous))) {
      return res.status(403).json({
        error: `Secuencia requerida: Debes completar el paso previo (${previous}) antes de jugar ${stepId}.`,
      });
    }

    const attemptId = crypto.randomUUID();
    // Casos clínicos de esta partida: 3 de los 6 del banco, sorteados aquí (también en práctica libre)
    const cases = drawCases(stepId);
    const lockClause = getPgPool() ? ' FOR UPDATE' : '';
    // En una transacción y con la fila del estudiante bloqueada (PostgreSQL; SQLite ya las pone en
    // fila): dos clics o dos pestañas a la vez no pueden abrir dos partidas con puntos.
    const conflict = await withTransaction(async (tx) => {
      await tx.get(`SELECT id FROM students WHERE id = ?${lockClause}`, [studentId]);
      if (!preview && !practice) {
        const scored = await scoredAttemptOf(tx, studentId, stepId);
        if (scored) {
          // Una partida con puntos abierta y otra que empieza: la anterior se abandonó (0 puntos)
          const abandoned = scored.status === 'started'
            && await abandonAttempt(tx, { ...scored, step_id: stepId, phase: entry.phase, practice: 0 }, studentId);
          return {
            code: abandoned ? 'SCORED_ATTEMPT_ABANDONED' : 'SCORED_ATTEMPT_USED',
            error: abandoned
              ? 'Tu partida con puntos quedó sin terminar y se registró con 0 puntos. Puedes seguir en práctica libre, sin puntos.'
              : 'Ya jugaste la partida que da puntos de esta fase. Puedes seguir en práctica libre, sin puntos.',
          };
        }
      }
      await tx.run(
        `INSERT INTO simulator_attempts (id, student_id, step_id, scene, phase, status, started_at, practice, case_ids)
         VALUES (?, ?, ?, ?, ?, 'started', ?, ?, ?)`,
        [attemptId, studentId, stepId, entry.scene, entry.phase, new Date().toISOString(), practice ? 1 : 0,
          JSON.stringify(cases.map((c) => c.id))]
      );
      return null;
    });
    if (conflict) return res.status(409).json(conflict);

    res.status(201).json({
      attemptId, stepId, scene: entry.scene, phase: entry.phase, cases,
      ...(preview ? { preview: true } : {}),
      ...(practice ? { practice: true } : {}),
    });
  } catch (err) {
    console.error('Simulator attempt error:', err);
    res.status(500).json({ error: 'Error del servidor' });
  }
});

// POST /api/simulator/attempts/:attemptId/result
router.post('/attempts/:attemptId/result', authenticateToken, requireOpenAccess, async (req, res) => {
  const { attemptId } = req.params;
  if (!UUID_PATTERN.test(attemptId)) {
    return res.status(400).json({ error: 'Identificador de intento inválido.' });
  }
  const parsed = parseResultBody(req.body);
  if (parsed.error) {
    return res.status(400).json({ error: parsed.error });
  }
  const result = parsed.value;
  const studentId = req.user.id;
  // Modo revisión: la partida del admin se registra con su nivel, pero no suma puntos ni avance
  const preview = isPreviewUser(req);
  const lockClause = getPgPool() ? ' FOR UPDATE' : '';

  try {
    const outcome = await withTransaction(async (tx) => {
      const attempt = await tx.get(
        `SELECT * FROM simulator_attempts WHERE id = ? AND student_id = ?${lockClause}`,
        [attemptId, studentId]
      );
      if (!attempt) throw new HttpError(404, 'Intento no encontrado.');
      // Reabierto por el admin mientras se jugaba (Fase 4): la partida anulada ya no cuenta
      if (attempt.voided_at) throw new HttpError(409, 'Esta partida fue anulada al reabrir el minijuego. Inicia una nueva.');

      // Idempotente: reenviar el mismo resultado no vuelve a sumar puntos.
      if (attempt.status === 'completed') {
        const student = await tx.get('SELECT reserve_points FROM students WHERE id = ?', [studentId]);
        return {
          attemptId,
          stepId: attempt.step_id,
          phase: attempt.phase,
          tier: attempt.tier,
          pointsAwarded: attempt.points_awarded,
          reservePoints: student?.reserve_points ?? 0,
          duplicate: true,
        };
      }

      if (attempt.status === 'abandoned') {
        throw new HttpError(409, 'Esta partida quedó sin terminar y se registró con 0 puntos.');
      }
      if (result.phase !== Number(attempt.phase)) {
        throw new HttpError(422, 'La fase reportada no corresponde a este intento.');
      }
      const practice = Boolean(Number(attempt.practice));
      if (!preview && !practice && await isStepCompleted(studentId, attempt.step_id, tx)) {
        throw new HttpError(409, 'Este minijuego ya fue finalizado. El resultado no suma puntos.');
      }
      const elapsedSeconds = (Date.now() - Date.parse(attempt.started_at)) / 1000;
      if (result.timeSeconds > elapsedSeconds + TIME_TOLERANCE_SECONDS) {
        throw new HttpError(422, 'El tiempo reportado supera el tiempo transcurrido del intento.');
      }
      // Producción: una partida real dura al menos minSeconds (carga de Unity incluida). Un resultado
      // anterior solo puede venir de un envío automatizado. En desarrollo no se aplica.
      const minSeconds = getSimulatorEntry(attempt.step_id)?.minSeconds || 0;
      if (process.env.NODE_ENV === 'production' && elapsedSeconds < minSeconds) {
        throw new HttpError(422, `Partida demasiado corta para ser válida (mínimo ${minSeconds} s).`);
      }

      const tier = classifyPhaseResult(result);
      const student = await tx.get('SELECT reserve_points FROM students WHERE id = ?', [studentId]);
      if (!student) throw new HttpError(404, 'Estudiante no encontrado');
      // Tope por minijuego (siempre) y techo global de 500
      const earned = await tx.get(
        `SELECT COALESCE(SUM(points_awarded), 0) AS earned FROM simulator_attempts
          WHERE student_id = ? AND step_id = ? AND status = 'completed' AND voided_at IS NULL
            AND COALESCE(practice, 0) = 0`,
        [studentId, attempt.step_id]
      );
      const earnedInStep = Number(earned?.earned || 0);
      const tierPoints = POINTS_BY_TIER[tier];
      const pointsAwarded = preview || practice
        ? 0
        : clampToReserveCap(clampToStepCap(tierPoints, earnedInStep), student.reserve_points);
      const stepCapReached = !preview && !practice && tierPoints > 0 && earnedInStep + tierPoints > MAX_POINTS_PER_PRACTICE_STEP;

      if (pointsAwarded > 0) {
        await tx.run('UPDATE students SET reserve_points = reserve_points + ? WHERE id = ?', [pointsAwarded, studentId]);
      }
      await tx.run(
        `UPDATE simulator_attempts
            SET status = 'completed', completed_at = ?, score = ?, max_score = ?, passed = ?,
                error_count = ?, dose_msv = ?, time_seconds = ?, tier = ?, points_awarded = ?, error_detail = ?
          WHERE id = ?`,
        [
          new Date().toISOString(), result.score, result.maxScore, result.passed ? 1 : 0,
          result.errorCount, result.doseMsv, result.timeSeconds, tier, pointsAwarded,
          result.errors ? JSON.stringify(result.errors) : null, attemptId,
        ]
      );
      if (!preview) {
        await tx.run(
          'INSERT INTO exam_logs (student_id, event_type, detail) VALUES (?, ?, ?)',
          [
            studentId,
            practice ? 'SIM_PRACTICE' : 'SIM_RESULT',
            `${attempt.step_id} fase ${attempt.phase}${practice ? ' (práctica libre)' : ''}: ${tier} +${pointsAwarded} pts ` +
              `(score ${result.score}/${result.maxScore}, errores ${result.errorCount}, ${result.timeSeconds.toFixed(1)} s)`,
          ]
        );
      }

      // La partida con puntos es la única de la fase: al terminarla, el paso queda completado
      if (!preview && !practice) await completeStep(tx, studentId, attempt.step_id);

      const updated = await tx.get('SELECT reserve_points FROM students WHERE id = ?', [studentId]);
      return {
        attemptId,
        stepId: attempt.step_id,
        phase: Number(attempt.phase),
        tier,
        pointsAwarded,
        reservePoints: updated.reserve_points,
        stepPointsEarned: earnedInStep + pointsAwarded,
        stepPointsMax: MAX_POINTS_PER_PRACTICE_STEP,
        stepCapReached,
        duplicate: false,
        stepCompleted: !preview && !practice,
        ...(preview ? { preview: true } : {}),
        ...(practice ? { practice: true } : {}),
      };
    });

    res.json(outcome);
  } catch (err) {
    if (err instanceof HttpError) {
      return res.status(err.status).json({ error: err.message });
    }
    console.error('Simulator result error:', err);
    res.status(500).json({ error: 'Error del servidor' });
  }
});

// POST /api/simulator/attempts/:attemptId/abandon — la página detecta una partida que quedó abierta
// (el estudiante recargó o volvió después de cerrar la pestaña): se cierra con 0 puntos.
router.post('/attempts/:attemptId/abandon', authenticateToken, async (req, res) => {
  const { attemptId } = req.params;
  if (!UUID_PATTERN.test(attemptId)) {
    return res.status(400).json({ error: 'Identificador de intento inválido.' });
  }
  const studentId = req.user.id;
  try {
    const lockClause = getPgPool() ? ' FOR UPDATE' : '';
    const outcome = await withTransaction(async (tx) => {
      const attempt = await tx.get(
        `SELECT * FROM simulator_attempts WHERE id = ? AND student_id = ?${lockClause}`,
        [attemptId, studentId]
      );
      if (!attempt) throw new HttpError(404, 'Intento no encontrado.');
      if (attempt.voided_at) throw new HttpError(409, 'Esta partida fue anulada al reabrir el minijuego.');
      if (attempt.status !== 'started') {
        return { attemptId, status: attempt.status, abandoned: false };
      }
      // Modo revisión del admin: la partida se cierra, pero no completa ningún paso
      const preview = isPreviewUser(req);
      if (preview) {
        await tx.run(`UPDATE simulator_attempts SET status = 'abandoned', completed_at = ? WHERE id = ?`, [new Date().toISOString(), attemptId]);
      } else {
        await abandonAttempt(tx, attempt, studentId);
      }
      return {
        attemptId, status: 'abandoned', abandoned: true, pointsAwarded: 0,
        stepCompleted: !Number(attempt.practice) && !preview,
      };
    });
    res.json(outcome);
  } catch (err) {
    if (err instanceof HttpError) return res.status(err.status).json({ error: err.message });
    console.error('Simulator abandon error:', err);
    res.status(500).json({ error: 'Error del servidor' });
  }
});

export default router;
