// Pruebas unitarias de la lógica pura del servidor (auditoría 2026-11-30, Q-04).
// Corren en segundos, sin levantar el backend ni Next.js: npm run test:unit
import { test } from 'node:test';
import assert from 'node:assert/strict';
import {
  classifyPhaseResult, clampToReserveCap, clampToStepCap, MAX_RESERVE_POINTS, MAX_POINTS_PER_PRACTICE_STEP,
} from '../../server/config/reservePoints.js';
import { pickExamQuestionIds, parseQuestionIds } from '../../server/services/examQuestions.js';
import { accessStateFor, formatDate } from '../../server/services/access.js';
import {
  COURSE_STEPS, TOTAL_COURSE_STEPS, isCourseStep, isPracticeStep, previousStepOf, countCompletedCourseSteps,
} from '../../server/config/curriculum.js';
import {
  examDeadlineFor, isExamDeadlinePassed, isExamPassingScore, maxAttemptsFor,
  EXAM_TIME_LIMIT_MINUTES, EXAM_SUBMIT_GRACE_SECONDS, EXAM_PASS_SCORE_PERCENT, MAX_EXAM_ATTEMPTS,
} from '../../server/config/examRules.js';
import { parseVideoPosition } from '../../server/services/videoResume.js';
import { parseErrorDetail } from '../../server/services/simulatorErrors.js';

/** Generador determinístico en [0, 1) para las selecciones aleatorias. */
function seeded(seed) {
  let t = seed >>> 0;
  return () => {
    t = (t + 0x6d2b79f5) >>> 0;
    let r = Math.imul(t ^ (t >>> 15), 1 | t);
    r ^= r + Math.imul(r ^ (r >>> 7), 61 | r);
    return ((r ^ (r >>> 14)) >>> 0) / 4294967296;
  };
}

test('Puntos de Reserva: niveles por fase (10/5/0)', () => {
  assert.equal(classifyPhaseResult({ score: 100, maxScore: 100, passed: true, errorCount: 0 }), 'perfect');
  assert.equal(classifyPhaseResult({ score: 80, maxScore: 100, passed: true, errorCount: 2 }), 'intermediate');
  assert.equal(classifyPhaseResult({ score: 69, maxScore: 100, passed: true, errorCount: 0 }), 'failed');
  assert.equal(classifyPhaseResult({ score: 100, maxScore: 100, passed: false, errorCount: 0 }), 'failed');
  assert.equal(classifyPhaseResult({ score: 0, maxScore: 0, passed: true, errorCount: 0 }), 'failed');
});

test('Puntos de Reserva: techo global y tope por minijuego', () => {
  assert.equal(clampToReserveCap(10, MAX_RESERVE_POINTS - 4), 4);
  assert.equal(clampToReserveCap(10, MAX_RESERVE_POINTS), 0);
  assert.equal(clampToReserveCap(10, null), 10);
  assert.equal(clampToStepCap(10, MAX_POINTS_PER_PRACTICE_STEP - 5), 5);
  assert.equal(clampToStepCap(10, MAX_POINTS_PER_PRACTICE_STEP + 20), 0);
});

test('Examen: los intentos no repiten preguntas mientras el banco alcance', () => {
  const bank = Array.from({ length: 50 }, (_, i) => i + 1);
  const random = seeded(7);
  const attempts = [];
  for (let i = 0; i < 3; i++) attempts.push(pickExamQuestionIds(bank, attempts, 10, random));
  assert.equal(new Set(attempts.flat()).size, 30);
  for (const ids of attempts) assert.equal(new Set(ids).size, 10);

  // Banco agotado: repite primero las que vio hace más intentos (1–4 antes que 5–6)
  const small = [1, 2, 3, 4, 5, 6];
  const repeat = pickExamQuestionIds(small, [[1, 2, 3, 4], [5, 6]], 4, seeded(3));
  assert.deepEqual([...repeat].sort(), [1, 2, 3, 4]);
  // Banco menor que el intento: todas las del banco
  assert.deepEqual(pickExamQuestionIds([9, 8], [], 10, seeded(1)).sort(), [8, 9]);
});

test('Examen: lectura de los ids guardados', () => {
  assert.deepEqual(parseQuestionIds('[3,1,2]'), [3, 1, 2]);
  assert.deepEqual(parseQuestionIds([4]), [4]);
  for (const bad of ['', '[]', '["a"]', '{', null, '[1.5]']) assert.equal(parseQuestionIds(bad), null);
});

test('Examen: reglas, intentos y hora límite', () => {
  assert.equal(maxAttemptsFor(), MAX_EXAM_ATTEMPTS);
  assert.equal(maxAttemptsFor(2), MAX_EXAM_ATTEMPTS + 2);
  assert.equal(maxAttemptsFor(-5), MAX_EXAM_ATTEMPTS);
  assert.equal(isExamPassingScore(EXAM_PASS_SCORE_PERCENT), true);
  assert.equal(isExamPassingScore(EXAM_PASS_SCORE_PERCENT - 0.01), false);
  assert.equal(isExamPassingScore(null), false);

  const start = '2026-11-30T10:00:00.000Z';
  const deadline = examDeadlineFor(start);
  assert.equal(Date.parse(deadline) - Date.parse(start), EXAM_TIME_LIMIT_MINUTES * 60000);
  assert.equal(isExamDeadlinePassed(deadline, Date.parse(deadline)), false);
  assert.equal(isExamDeadlinePassed(deadline, Date.parse(deadline) + EXAM_SUBMIT_GRACE_SECONDS * 1000), false);
  assert.equal(isExamDeadlinePassed(deadline, Date.parse(deadline) + EXAM_SUBMIT_GRACE_SECONDS * 1000 + 1), true);
  assert.equal(isExamDeadlinePassed(null), false);
});

test('Malla: 30 pasos, orden y conteo', () => {
  assert.equal(TOTAL_COURSE_STEPS, 30);
  assert.equal(previousStepOf(COURSE_STEPS[0]), null);
  assert.equal(previousStepOf('m1_s1'), 'm1_v1');
  assert.equal(previousStepOf('m2_v1'), 'm1_s3');
  assert.equal(isPracticeStep('m3_s2'), true);
  assert.equal(isPracticeStep('m3_v2'), false);
  assert.equal(isCourseStep('exam'), false);
  assert.equal(countCompletedCourseSteps(['m1_v1', 'm1_v1', 'exam', 'm1_vr', 'm1_s1']), 2);
});

test('Promociones: ventana de acceso por fechas de calendario', () => {
  assert.equal(accessStateFor({ startsOn: '2026-12-01' }, '2026-11-30'), 'not_started');
  assert.equal(accessStateFor({ startsOn: '2026-12-01' }, '2026-12-01'), 'open');
  assert.equal(accessStateFor({ endsOn: '2026-12-31' }, '2026-12-31'), 'open');
  assert.equal(accessStateFor({ endsOn: '2026-12-31' }, '2027-01-01'), 'closed');
  assert.equal(accessStateFor({}, '2026-11-30'), 'open');
  assert.equal(formatDate('2026-03-09'), '09/03/2026');
});

test('Videos: posición para retomar', () => {
  assert.deepEqual(parseVideoPosition({ position: 12.34 }), { value: { position: 12.3, maxWatched: 12.3 } });
  assert.deepEqual(parseVideoPosition({ position: 5, maxWatched: 3 }), { value: { position: 5, maxWatched: 5 } });
  for (const bad of [{}, { position: -1 }, { position: 'x' }, { position: 1, maxWatched: Infinity }, null]) {
    assert.ok(parseVideoPosition(bad).error);
  }
});

test('Simulador: detalle de errores de la partida', () => {
  assert.deepEqual(parseErrorDetail(undefined), { value: null });
  assert.deepEqual(parseErrorDetail([{ code: 'IC_FAIL', message: ' Disparo ', atSeconds: 4.26 }]).value,
    [{ code: 'IC_FAIL', message: 'Disparo', atSeconds: 4.3 }]);
  assert.ok(parseErrorDetail('x').error);
  assert.ok(parseErrorDetail([{ code: 'con espacio' }]).error);
  assert.ok(parseErrorDetail(Array(51).fill({ code: 'A' })).error);
});
