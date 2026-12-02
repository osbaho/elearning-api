// Identificadores de la URL y conflictos de clave única (hallazgos de las suites de ataque 57 y 58).
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { idParam } from '../../server/utils/ids.js';
import { isUniqueViolation } from '../../server/utils/dbErrors.js';

test('idParam acepta solo enteros positivos escritos con dígitos y dentro de INTEGER', () => {
  assert.equal(idParam('1'), 1);
  assert.equal(idParam('2147483647'), 2147483647);
  for (const bad of ['0', '-1', '1.5', '1abc', 'abc', '', ' 1', '1e3', '0x10', '2147483648',
    '99999999999999999999', '../../etc/passwd', '%00', 'NaN', undefined, null, 5, ['1']]) {
    assert.ok(Number.isNaN(idParam(bad)), `debió rechazar ${JSON.stringify(bad)}`);
  }
});

test('isUniqueViolation reconoce SQLite y PostgreSQL, y nada más', () => {
  assert.ok(isUniqueViolation(new Error('SQLITE_CONSTRAINT: UNIQUE constraint failed: students.email')));
  assert.ok(isUniqueViolation(Object.assign(new Error('duplicate key value violates unique constraint "students_email_key"'), { code: '23505' })));
  assert.ok(isUniqueViolation({ code: '23505' }));
  assert.ok(!isUniqueViolation(new Error('NOT NULL constraint failed: students.name')));
  assert.ok(!isUniqueViolation({ code: '22003' })); // fuera de rango
  assert.ok(!isUniqueViolation(null));
  assert.ok(!isUniqueViolation(undefined));
});
