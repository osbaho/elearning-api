// PLAN_DE_MEJORAS.md A4: las rutas validan con esquemas de zod (server/validation/schemas.js). Estas
// pruebas fijan que los esquemas aceptan, limpian y rechazan lo mismo que las validaciones a mano de
// antes, con el mismo mensaje.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { parseInput, validateBody } from '../../server/validation/index.js';
import {
  loginSchema, forgotPasswordSchema, newStudentSchema, submitExamSchema, useWildcardSchema,
  logIncidentSchema, addPointsSchema, simulatorResultSchema, isValidIsoDate,
} from '../../server/validation/schemas.js';

test('login: normaliza el correo y exige dos cadenas', () => {
  assert.deepEqual(parseInput(loginSchema, { email: '  Ana@Hospital.ORG ', password: 'x' }).data, { email: 'ana@hospital.org', password: 'x' });
  const message = 'Correo electrónico y contraseña son requeridos y deben ser cadenas de texto';
  for (const body of [{}, { email: 'a@b.co' }, { email: '', password: 'x' }, { email: ['a'], password: 'x' }, { email: 'a@b.co', password: 1 }, null]) {
    assert.equal(parseInput(loginSchema, body).error, message, JSON.stringify(body));
  }
});

test('recuperación: correo en minúsculas, vacío o de más de 254 caracteres no pasa', () => {
  assert.equal(parseInput(forgotPasswordSchema, { email: ' X@Y.CO ' }).data.email, 'x@y.co');
  assert.equal(parseInput(forgotPasswordSchema, {}).error, 'Escribe tu correo electrónico.');
  assert.equal(parseInput(forgotPasswordSchema, { email: `${'a'.repeat(250)}@b.co` }).error, 'Escribe tu correo electrónico.');
});

test('matrícula: limpia el texto, pone los valores por defecto y valida cada campo', () => {
  const { data } = parseInput(newStudentSchema, { name: '  Ana   Pérez ', email: 'ANA@H.ORG', institution: '', startDate: '' });
  assert.deepEqual(data, {
    name: 'Ana Pérez', email: 'ana@h.org', idType: 'CC', idNumber: null, institution: null, cohort: 'Promoción 1', startDate: null,
  });
  assert.equal(parseInput(newStudentSchema, { email: 'a@b.co' }).error, 'El nombre completo del estudiante es requerido.');
  assert.equal(parseInput(newStudentSchema, { name: 'A', email: 'no-es-correo' }).error, 'Un correo electrónico válido es requerido.');
  assert.equal(parseInput(newStudentSchema, { name: 'A', email: 'a@b.co', idType: 'DNI' }).error, 'Tipo de documento inválido (CC, CE, Pasaporte).');
  assert.equal(parseInput(newStudentSchema, { name: 'A', email: 'a@b.co', startDate: '2026-02-30' }).error, 'La fecha de inicio individual no es válida (AAAA-MM-DD).');
  assert.equal(parseInput(newStudentSchema, { name: 'A', email: 'a@b.co', startDate: '2026-03-01' }).data.startDate, '2026-03-01');
  // El primer error que se informa es el del primer campo que falla, como antes
  assert.equal(parseInput(newStudentSchema, { email: 'malo', idType: 'DNI' }).error, 'El nombre completo del estudiante es requerido.');
});

test('fechas: solo días que existen en el calendario', () => {
  assert.ok(isValidIsoDate('2028-02-29'));
  assert.ok(!isValidIsoDate('2026-02-29'));
  assert.ok(!isValidIsoDate('2026-1-01'));
  assert.ok(!isValidIsoDate(20260101));
});

test('examen: respuestas a–d, ids enteros positivos y sin preguntas repetidas', () => {
  const ok = { answers: [{ question_id: 3, answer: 'a' }, { question_id: 7, answer: 'd' }] };
  assert.deepEqual(parseInput(submitExamSchema, ok).data, ok);
  const cases = [
    [{}, 'El cuerpo de la solicitud debe contener un array válido de respuestas.'],
    [{ answers: [] }, 'El cuerpo de la solicitud debe contener un array válido de respuestas.'],
    [{ answers: 'a' }, 'El cuerpo de la solicitud debe contener un array válido de respuestas.'],
    [{ answers: [{ question_id: '3', answer: 'a' }] }, 'question_id debe ser un entero positivo.'],
    [{ answers: [{ question_id: 0, answer: 'a' }] }, 'question_id debe ser un entero positivo.'],
    [{ answers: [{ question_id: 3 }] }, 'Cada respuesta debe contener question_id (entero) y answer (string).'],
    [{ answers: [{ question_id: 3, answer: 'e' }] }, 'Cada respuesta debe ser una de las opciones a, b, c o d.'],
    [{ answers: [null] }, 'Cada respuesta debe contener question_id (entero) y answer (string).'],
    [{ answers: [{ question_id: 3, answer: 'a' }, { question_id: 3, answer: 'b' }] }, 'Se detectaron preguntas duplicadas en el envío del examen.'],
  ];
  for (const [body, message] of cases) assert.equal(parseInput(submitExamSchema, body).error, message, JSON.stringify(body));
});

test('comodín: question_id entero positivo, también como texto; el costo del cuerpo se ignora', () => {
  assert.deepEqual(parseInput(useWildcardSchema, { question_id: '12', cost: 0 }).data, { question_id: 12 });
  for (const question_id of [undefined, 0, -1, 'abc', null]) {
    assert.equal(parseInput(useWildcardSchema, { question_id }).error, 'question_id debe ser un entero positivo.');
  }
});

test('incidentes y puntos de prueba', () => {
  assert.equal(parseInput(logIncidentSchema, { type: 'FOCUS_LOSS' }).data.type, 'FOCUS_LOSS');
  assert.equal(parseInput(logIncidentSchema, { type: 'OTRO' }).error, 'Tipo inválido');
  assert.equal(parseInput(addPointsSchema, { points: '50', source: 'm1_s2' }).data.points, 50);
  for (const points of [0, 101, 'x', undefined]) {
    assert.equal(parseInput(addPointsSchema, { points }).error, 'Parámetros inválidos (máximo 100 puntos por evento)');
  }
});

test('resultado del simulador: rangos, score ≤ maxScore y dosis opcional', () => {
  const base = { phase: 1, score: 8, maxScore: 10, passed: true, errorCount: 2, timeSeconds: 61.5 };
  assert.deepEqual(parseInput(simulatorResultSchema, base).data, { ...base, doseMsv: null });
  assert.equal(parseInput(simulatorResultSchema, { ...base, doseMsv: 0.4 }).data.doseMsv, 0.4);
  const cases = [
    [{ phase: 0 }, 'phase debe ser un entero entre 1 y 99.'],
    [{ maxScore: 0 }, 'maxScore debe ser un entero positivo.'],
    [{ score: 11 }, 'score debe ser un entero entre 0 y maxScore.'],
    [{ score: -1 }, 'score debe ser un entero entre 0 y maxScore.'],
    [{ passed: 'true' }, 'passed debe ser booleano.'],
    [{ errorCount: 1.5 }, 'errorCount debe ser un entero mayor o igual a 0.'],
    [{ timeSeconds: 90000 }, 'timeSeconds debe ser un número entre 0 y 86400.'],
    [{ doseMsv: -1 }, 'doseMsv debe ser un número mayor o igual a 0.'],
  ];
  for (const [change, message] of cases) {
    assert.equal(parseInput(simulatorResultSchema, { ...base, ...change }).error, message, JSON.stringify(change));
  }
});

test('el middleware responde 400 con el mensaje y deja los datos limpios en req.valid', () => {
  const respond = (body, options) => {
    const out = {};
    const res = { status(code) { out.status = code; return this; }, json(payload) { out.body = payload; return this; } };
    const req = { body };
    validateBody(loginSchema, options)(req, res, () => { out.next = true; });
    return { ...out, valid: req.valid };
  };
  assert.deepEqual(respond({ email: 'A@B.CO', password: 'x' }), { next: true, valid: { email: 'a@b.co', password: 'x' } });
  const failed = respond({}, { code: 'BAD_INPUT' });
  assert.equal(failed.status, 400);
  assert.equal(failed.body.code, 'BAD_INPUT');
  assert.match(failed.body.error, /requeridos/);
});
