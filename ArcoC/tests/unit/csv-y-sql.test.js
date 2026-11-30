// Pruebas unitarias: CSV (importación y exportación segura) y traducción de SQL a PostgreSQL.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { parseCsvRows, parseStudentsCsv, csvCell, startsLikeFormula, idNumberError } from '../../server/utils/csv.js';
import { convertSqlForPg } from '../../server/config/db.js';

test('CSV: separador, comillas, BOM y saltos de línea', () => {
  assert.deepEqual(parseCsvRows('﻿a;b\r\n"x;y";"di ""hola"""\n'), [['a', 'b'], ['x;y', 'di "hola"']]);
  assert.deepEqual(parseCsvRows('a,b\n1,2'), [['a', 'b'], ['1', '2']]);
  assert.deepEqual(parseCsvRows('a;b\n\n;\n1;2'), [['a', 'b'], ['1', '2']]);
});

test('CSV: importación de estudiantes con cabeceras flexibles', () => {
  const { records } = parseStudentsCsv('Nombre Completo;Correo Electrónico;Promoción\nAna;ANA@X.CO;P1\n');
  assert.deepEqual(records[0], {
    line: 2, name: 'Ana', email: 'ana@x.co', idType: '', idNumber: '', institution: '', cohort: 'P1', startDate: '',
  });
  assert.match(parseStudentsCsv('nombre;otra\nAna;x').error, /correo/);
  assert.match(parseStudentsCsv('').error, /vacío/);
});

test('CSV: exportación sin fórmulas', () => {
  assert.equal(csvCell('=1+1'), `"'=1+1"`);
  assert.equal(csvCell('@SUMA(A1)'), `"'@SUMA(A1)"`);
  assert.equal(csvCell('texto "citado"'), '"texto ""citado"""');
  assert.equal(csvCell(null), '""');
  assert.equal(csvCell(-3), '-3');
  assert.equal(startsLikeFormula('\t=1'), true);
  assert.equal(idNumberError('CE-12.345'), null);
  assert.ok(idNumberError('ab'));
});

test('SQL: los ? pasan a $n fuera de los textos', () => {
  assert.equal(convertSqlForPg('SELECT * FROM t WHERE a = ? AND b = ?'), 'SELECT * FROM t WHERE a = $1 AND b = $2');
  assert.equal(convertSqlForPg("SELECT '?' AS q, ? AS v"), "SELECT '?' AS q, $1 AS v");
  assert.equal(convertSqlForPg("SELECT 'it''s ?' , ?"), "SELECT 'it''s ?' , $1");
});
