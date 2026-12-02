// Análisis de errores por caso clínico (services/caseAnalytics.js).
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { summarizeCaseAnalytics, TOP_ERRORS_PER_CASE } from '../../server/services/caseAnalytics.js';

const pool = {
  cases: [
    { id: 'c1', title: 'Caso 1' }, { id: 'c2', title: 'Caso 2' }, { id: 'c3', title: 'Caso 3' },
    { id: 'c4', title: 'Caso 4' }, { id: 'c5', title: 'Caso 5' }, { id: 'c6', title: 'Caso 6' },
  ],
};
const opts = { steps: ['m9_s1'], poolOf: () => pool };
const err = (code, caseId, message = '') => ({ code, message, atSeconds: 1, caseId });
const attempt = (ids, errors = [], status = 'completed') => ({
  step_id: 'm9_s1', case_ids: JSON.stringify(ids), error_detail: JSON.stringify(errors), status,
});

test('cuenta partidas y errores por caso, con los errores más frecuentes primero', () => {
  const [step] = summarizeCaseAnalytics([
    attempt(['c1', 'c2', 'c3'], [err('A', 'c1', 'msg A'), err('A', 'c1'), err('B', 'c1'), err('C', 'c2')]),
    attempt(['c1', 'c4', 'c5'], [err('B', 'c1'), err('B', 'c1')], 'abandoned'),
  ], opts);
  assert.equal(step.plays, 2);
  const c1 = step.cases.find((c) => c.id === 'c1');
  assert.deepEqual({ plays: c1.plays, abandoned: c1.abandoned, errors: c1.errors, errorsPerPlay: c1.errorsPerPlay },
    { plays: 2, abandoned: 1, errors: 5, errorsPerPlay: 2.5 });
  assert.deepEqual(c1.topErrors.map((e) => [e.code, e.count]), [['B', 3], ['A', 2]]);
  assert.equal(c1.topErrors.find((e) => e.code === 'A').message, 'msg A');
  // Un caso que nunca salió no tiene promedio
  assert.equal(step.cases.find((c) => c.id === 'c6').errorsPerPlay, null);
});

test('los errores sin caso (builds anteriores) o de un caso que no está en el banco no se pierden en silencio', () => {
  const [step] = summarizeCaseAnalytics([
    attempt(['c1', 'c2', 'c3'], [{ code: 'X', message: '', atSeconds: 1 }, err('Y', 'otro')]),
  ], opts);
  assert.equal(step.unattributedErrors, 2);
  assert.equal(step.cases.reduce((s, c) => s + c.errors, 0), 0);
});

test('marca el caso con el doble de errores que el promedio de la fase y al menos 3 partidas', () => {
  const attempts = [];
  for (let i = 0; i < 3; i++) {
    attempts.push(attempt(['c1', 'c2', 'c3'], [err('A', 'c1'), err('A', 'c1'), err('A', 'c1'), err('A', 'c1'), err('B', 'c2')]));
  }
  const [step] = summarizeCaseAnalytics(attempts, opts);
  assert.equal(step.cases.find((c) => c.id === 'c1').flagged, true);
  assert.equal(step.cases.find((c) => c.id === 'c2').flagged, false);
  assert.equal(step.cases.find((c) => c.id === 'c3').flagged, false);
  // Con menos de 3 partidas no se marca aunque tenga muchos errores
  const [few] = summarizeCaseAnalytics([attempt(['c1', 'c2', 'c3'], [err('A', 'c1'), err('A', 'c1'), err('A', 'c1')])], opts);
  assert.equal(few.cases.find((c) => c.id === 'c1').flagged, false);
});

test('a lo sumo los errores más frecuentes de cada caso, y filas de otros pasos se ignoran', () => {
  const many = ['A', 'B', 'C', 'D', 'E'].map((code) => err(code, 'c1'));
  const [step] = summarizeCaseAnalytics([attempt(['c1', 'c2', 'c3'], many), { ...attempt(['c1']), step_id: 'otro' }], opts);
  assert.equal(step.cases.find((c) => c.id === 'c1').topErrors.length, TOP_ERRORS_PER_CASE);
  assert.equal(step.plays, 1);
});
