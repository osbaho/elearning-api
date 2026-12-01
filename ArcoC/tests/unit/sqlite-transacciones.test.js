// Auditoría A-02: las transacciones de SQLite (sql.js, una sola conexión) van en fila y una escritura
// de fuera no queda dentro de la transacción abierta de otra solicitud.
import { test, before, after } from 'node:test';
import assert from 'node:assert/strict';
import fs from 'fs';
import os from 'os';
import path from 'path';

const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'arcoc-tx-'));
process.env.SQLITE_PATH = path.join(dir, 'tx.sqlite');
delete process.env.DATABASE_URL;
const db = await import('../../server/config/db.js');

const tick = () => new Promise((resolve) => setTimeout(resolve, 5));

before(async () => {
  await db.initDb();
  await db.run('CREATE TABLE IF NOT EXISTS tx_prueba (v TEXT)');
});

after(async () => {
  await db.closeDb();
  fs.rmSync(dir, { recursive: true, force: true });
});

test('dos transacciones que esperan E/S no se mezclan ni fallan con un BEGIN anidado', async () => {
  const order = [];
  const tx = (name) => db.withTransaction(async (t) => {
    order.push(`${name}:inicio`);
    await t.run('INSERT INTO tx_prueba (v) VALUES (?)', [name]);
    await tick(); // E/S real dentro de la transacción
    order.push(`${name}:fin`);
  });
  await Promise.all([tx('a'), tx('b'), tx('c')]);
  assert.deepEqual(order, ['a:inicio', 'a:fin', 'b:inicio', 'b:fin', 'c:inicio', 'c:fin']);
  const rows = await db.all("SELECT v FROM tx_prueba WHERE v IN ('a', 'b', 'c') ORDER BY v");
  assert.deepEqual(rows.map((r) => r.v), ['a', 'b', 'c']);
});

test('una escritura de fuera espera y no se pierde con el ROLLBACK de la transacción abierta', async () => {
  const failing = db.withTransaction(async (t) => {
    await t.run("INSERT INTO tx_prueba (v) VALUES ('deshecha')");
    await tick();
    throw new Error('falla a propósito');
  });
  const outside = db.run("INSERT INTO tx_prueba (v) VALUES ('de-fuera')");
  await assert.rejects(failing, /falla a propósito/);
  await outside;
  const rows = await db.all("SELECT v FROM tx_prueba WHERE v IN ('deshecha', 'de-fuera')");
  assert.deepEqual(rows.map((r) => r.v), ['de-fuera']);
});

test('una transacción anidada se une a la del contexto', async () => {
  await db.withTransaction(async (t) => {
    await t.run("INSERT INTO tx_prueba (v) VALUES ('externa')");
    await db.withTransaction(async (inner) => inner.run("INSERT INTO tx_prueba (v) VALUES ('anidada')"));
    await db.run("INSERT INTO tx_prueba (v) VALUES ('run-dentro')");
  });
  const rows = await db.all("SELECT v FROM tx_prueba WHERE v IN ('externa', 'anidada', 'run-dentro') ORDER BY v");
  assert.deepEqual(rows.map((r) => r.v), ['anidada', 'externa', 'run-dentro']);
});
