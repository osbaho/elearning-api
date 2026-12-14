// PLAN_DE_MEJORAS.md A3: la lógica que vivía en las rutas grandes pasó a servicios
// (examAttempts, adminStudentList, cohorts). Aquí se prueba la parte pura de cada uno.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import {
  answersMatchAttempt, scoreAnswers, parseWildcardEliminates, parseWildcardsUsed,
} from '../../server/services/examAttempts.js';
import { studentListFilter, studentListItem, listStudents, MAX_PAGE_SIZE } from '../../server/services/adminStudentList.js';
import { validateCohortDates } from '../../server/services/cohorts.js';
import { optionalDateValue, cleanTextValue } from '../../server/validation/schemas.js';
import { DEFAULT_COHORT, cohortOf, cohortSql } from '../../server/config/cohorts.js';
import { realStudentsOnly } from '../../server/services/testStudents.js';

test('examen: las respuestas deben ser exactamente las preguntas del intento que siguen en el banco', () => {
  const bank = new Set([1, 2, 3, 4]);
  assert.ok(answersMatchAttempt([1, 2, 3], bank, [3, 1, 2]));
  assert.ok(answersMatchAttempt([1, 2, 99], bank, [1, 2]), 'una pregunta retirada del banco no se exige');
  assert.ok(!answersMatchAttempt([1, 2, 3], bank, [1, 2]), 'falta una');
  assert.ok(!answersMatchAttempt([1, 2, 3], bank, [1, 2, 4]), 'una que no era del intento');
  assert.ok(!answersMatchAttempt([1, 2], bank, [1, 2, 3]), 'una de más');
});

test('examen: nota en porcentaje con dos decimales', () => {
  const questions = { 1: { correct_answer: 'a' }, 2: { correct_answer: 'b' }, 3: { correct_answer: 'c' } };
  assert.deepEqual(scoreAnswers([{ question_id: 1, answer: 'a' }, { question_id: 2, answer: 'b' }, { question_id: 3, answer: 'a' }], questions), { correct: 2, score: 66.67 });
  assert.deepEqual(scoreAnswers([{ question_id: 1, answer: 'd' }], questions), { correct: 0, score: 0 });
});

test('comodín: opciones eliminadas en sus tres formatos y comodines usados', () => {
  assert.deepEqual(parseWildcardEliminates('ac'), ['a', 'c']);
  assert.deepEqual(parseWildcardEliminates('A, c'), ['a', 'c']);
  assert.deepEqual(parseWildcardEliminates('["b","d","z"]'), ['b', 'd']);
  assert.deepEqual(parseWildcardEliminates('[roto'), []);
  assert.deepEqual(parseWildcardEliminates(null), []);
  assert.deepEqual(parseWildcardsUsed('{"7":["a","c"]}'), { 7: ['a', 'c'] });
  assert.deepEqual(parseWildcardsUsed('[1]'), {});
  assert.deepEqual(parseWildcardsUsed('no-json'), {});
});

test('listado del admin: paginación con topes y los mismos filtros para la página y el total', () => {
  assert.deepEqual(studentListFilter({}), { page: 1, limit: MAX_PAGE_SIZE, offset: 0, where: "role = 'student'", params: [] });
  const f = studentListFilter({ page: '3', limit: '20', cohort: ' Promo 2 ', search: ' ANA ', status: 'pending' });
  assert.equal(f.offset, 40);
  assert.deepEqual(f.params, ['Promo 2', '%ana%', '%ana%', '%ana%']);
  assert.match(f.where, /COALESCE\(cohort, 'Promoción 1'\) = \? AND \(LOWER\(name\) LIKE \?.*password_set_at IS NULL/);
  assert.equal(studentListFilter({ limit: '5000', page: '-2' }).limit, MAX_PAGE_SIZE);
  assert.equal(studentListFilter({ page: '-2' }).page, 1);
  assert.equal(studentListFilter({ cohort: 'all', status: 'otro', search: '   ' }).where, "role = 'student'");
  assert.equal(studentListFilter({ search: ['a', 'b'] }).where, "role = 'student'", 'un parámetro repetido no rompe la consulta');
});

test('listado del admin: una sola consulta de avance para toda la página (sin N+1)', async () => {
  const calls = [];
  const db = {
    all: async (sql, params) => {
      calls.push(sql.replace(/\s+/g, ' ').trim());
      if (sql.includes('FROM students') && sql.includes('LIMIT')) {
        return [{ id: 2, name: 'B', is_active: 1, password_set_at: 'x' }, { id: 1, name: 'A', is_active: 0, is_test: 1 }];
      }
      if (sql.includes('course_progress')) {
        assert.deepEqual(params, [2, 1]);
        return [
          { student_id: 2, module_id: 'm1_v1' },
          { student_id: 2, module_id: 'exam', certificate_code: 'ABC', completed_at: '2026-12-01' },
        ];
      }
      return [{ total: '2' }];
    },
  };
  const result = await listStudents({ status: 'active' }, db);
  assert.equal(calls.length, 3);
  assert.equal(result.total, 2);
  assert.deepEqual(result.students[0].completedModules, ['m1_v1', 'exam']);
  assert.equal(result.students[0].certificateCode, 'ABC');
  assert.equal(result.students[1].isActive, false);
  assert.equal(result.students[1].isTest, true);
  assert.equal(result.students[1].cohort, 'Promoción 1');
  assert.deepEqual(await listStudents({}, { all: async () => [] }), { students: [], page: 1, limit: MAX_PAGE_SIZE, total: 0 });
});

test('listado del admin: forma de una fila con valores por defecto', () => {
  const item = studentListItem({ id: 9, exam_bonus_attempts: 1 });
  assert.equal(item.idType, 'CC');
  assert.equal(item.examMaxAttempts, 4);
  assert.equal(item.isActive, true);
  assert.equal(item.certificateCode, null);
});

test('promociones: fechas válidas, mal escritas y en orden', () => {
  assert.equal(validateCohortDates(null, null), null);
  assert.equal(validateCohortDates(optionalDateValue('2026-02-30'), null), 'La fecha de inicio no es válida (AAAA-MM-DD).');
  assert.equal(validateCohortDates(null, optionalDateValue('x')), 'La fecha de cierre no es válida (AAAA-MM-DD).');
  assert.equal(validateCohortDates('2026-03-01', '2026-02-01'), 'La fecha de cierre debe ser igual o posterior a la de inicio.');
  assert.equal(validateCohortDates('2026-03-01', '2026-03-01'), null);
  assert.equal(cleanTextValue('  Promo   7 ', 80), 'Promo 7');
  assert.equal(cleanTextValue(42), '');
});

test('promoción por defecto y estudiantes reales: una sola definición para consultas, filas y correos', () => {
  assert.equal(DEFAULT_COHORT, 'Promoción 1');
  assert.equal(cohortOf(null), DEFAULT_COHORT);
  assert.equal(cohortOf(''), DEFAULT_COHORT);
  assert.equal(cohortOf('Promo 7'), 'Promo 7');
  // El texto SQL es el mismo que estaba escrito a mano en cada consulta (y que firma el sello de la promoción)
  assert.equal(cohortSql(), "COALESCE(cohort, 'Promoción 1')");
  assert.equal(cohortSql('s'), "COALESCE(s.cohort, 'Promoción 1')");
  assert.equal(realStudentsOnly(), 'COALESCE(is_test, 0) = 0');
  assert.equal(realStudentsOnly('s'), 'COALESCE(s.is_test, 0) = 0');
});
