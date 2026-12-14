import { test } from 'node:test';
import assert from 'node:assert/strict';
import {
  scopeFilter, cohortInScope, studentInScope, FULL_SCOPE, COORDINATOR_ROUTES,
} from '../../server/services/staffScope.js';

const coord = { all: false, cohorts: ['Promo A', 'Promoción 1'], cohortIds: [3, 1] };

test('alcance: el administrador no tiene filtro; el coordinador, solo sus promociones', () => {
  assert.equal(scopeFilter(FULL_SCOPE), null);
  assert.equal(scopeFilter(null), null);
  const f = scopeFilter(coord, 's');
  assert.match(f.sql, /s\.role = 'student' AND COALESCE\(s\.cohort, 'Promoción 1'\) IN \(\?, \?\)/);
  assert.deepEqual(f.params, ['Promo A', 'Promoción 1']);
  assert.deepEqual(scopeFilter({ all: false, cohorts: [], cohortIds: [] }), { sql: '1 = 0', params: [] });
  assert.match(scopeFilter(coord, '').sql, /^\(role = 'student' AND COALESCE\(cohort,/);
});

test('alcance: promoción y estudiante dentro o fuera', () => {
  assert.ok(cohortInScope(coord, 'Promo A'));
  assert.ok(cohortInScope(coord, null), 'sin promoción cuenta como la promoción por defecto');
  assert.ok(!cohortInScope(coord, 'Promo B'));
  assert.ok(studentInScope(coord, { role: 'student', cohort: 'Promo A' }));
  assert.ok(!studentInScope(coord, { role: 'coordinator', cohort: 'Promo A' }), 'el personal no es un estudiante');
  assert.ok(!studentInScope(coord, { role: 'student', cohort: 'Promo B' }));
  assert.ok(studentInScope(FULL_SCOPE, { role: 'admin', cohort: null }));
  assert.ok(!studentInScope(null, { role: 'student', cohort: 'Promo A' }));
});

test('alcance: la lista de rutas del coordinador es cerrada', () => {
  const allowed = (method, path) => COORDINATOR_ROUTES.some((r) => r.method === method && r.re.test(path));
  assert.ok(allowed('GET', '/api/admin/students'));
  assert.ok(allowed('GET', '/api/admin/students/12/detail'));
  assert.ok(allowed('POST', '/api/admin/alerts/decide'));
  for (const [method, path] of [
    ['GET', '/api/admin/email-logs'], ['GET', '/api/admin/actions'], ['POST', '/api/admin/cohorts'],
    ['PATCH', '/api/admin/cohorts/3'], ['POST', '/api/admin/cohorts/Promo%20A/close'], ['GET', '/api/admin/coordinators'],
    ['PUT', '/api/admin/reinforcement-templates/inactive'], ['POST', '/api/admin/students/12/test-tools/reset'],
    ['GET', '/api/admin/students/12/detail/extra'], ['DELETE', '/api/admin/students/12'],
  ]) {
    assert.ok(!allowed(method, path), `${method} ${path}`);
  }
});
