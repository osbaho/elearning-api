// PLAN_DE_MEJORAS.md A1: las búsquedas por correo (login, recuperación de acceso y matrícula) usan
// WHERE LOWER(email) = ?, que solo aprovecha un índice de expresión sobre LOWER(email) (migración 23).
import { test, before, after } from 'node:test';
import assert from 'node:assert/strict';
import fs from 'fs';
import os from 'os';
import path from 'path';

const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'arcoc-email-'));
process.env.SQLITE_PATH = path.join(dir, 'email.sqlite');
delete process.env.DATABASE_URL;
const db = await import('../../server/config/db.js');

before(async () => {
  await db.initDb();
});

after(async () => {
  await db.closeDb();
  fs.rmSync(dir, { recursive: true, force: true });
});

test('La migración 23 crea el índice de LOWER(email) y queda registrada', async () => {
  const index = await db.get("SELECT name, sql FROM sqlite_master WHERE type = 'index' AND name = 'idx_students_email_lower'");
  assert.ok(index, 'falta idx_students_email_lower');
  assert.match(index.sql, /LOWER\(email\)/i);
  assert.ok(db.getSchemaVersion() >= 23);
});

test('Las consultas por correo del login y la matrícula buscan por el índice en vez de recorrer la tabla', async () => {
  const queries = [
    // routes/auth.js (login y recuperación) y routes/adminManagement.js (matrícula y edición)
    ['SELECT id, password FROM students WHERE LOWER(email) = ?', ['ana@hospital.org']],
    ['SELECT id FROM students WHERE LOWER(email) = ? AND id != ?', ['ana@hospital.org', 1]],
  ];
  for (const [sql, params] of queries) {
    const plan = (await db.all(`EXPLAIN QUERY PLAN ${sql}`, params)).map((row) => row.detail).join(' / ');
    assert.match(plan, /SEARCH students USING (COVERING )?INDEX idx_students_email_lower/, `${sql} → ${plan}`);
    assert.doesNotMatch(plan, /SCAN students/, `${sql} → ${plan}`);
  }
});

test('El índice no cambia el resultado: el correo se encuentra sin importar las mayúsculas', async () => {
  await db.run("INSERT INTO students (name, username, password, email, role) VALUES ('Ana Pérez', 'ana.perez', 'x', 'ana.perez@hospital.org', 'student')");
  const found = await db.get('SELECT name FROM students WHERE LOWER(email) = ?', ['ANA.PEREZ@HOSPITAL.ORG'.toLowerCase()]);
  assert.equal(found?.name, 'Ana Pérez');
});
