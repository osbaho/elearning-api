/** Hash de contraseñas en hilos de trabajo: mismo formato que bcryptjs y sin bloquear el hilo principal. */
import { test, after } from 'node:test';
import assert from 'node:assert/strict';
import bcrypt from 'bcryptjs';
import { hashPassword, comparePassword, poolSize, closePasswordWorkers } from '../../server/services/passwordHashing.js';

after(closePasswordWorkers);

test('el hash es bcrypt de costo 10 y es compatible en los dos sentidos con bcryptjs', async () => {
  const hash = await hashPassword('Clave-de-prueba-1');
  assert.match(hash, /^\$2[ab]\$10\$/);
  assert.equal(await bcrypt.compare('Clave-de-prueba-1', hash), true);
  const viejo = bcrypt.hashSync('Clave-guardada', 10);
  assert.equal(await comparePassword('Clave-guardada', viejo), true);
  assert.equal(await comparePassword('otra', viejo), false);
});

test('un hash mal formado responde false, como el que se usa contra la enumeración de correos', async () => {
  assert.equal(await comparePassword('x', '$2b$10$invalidhashtopreventtiming......'), false);
});

test('el hilo principal sigue atendiendo mientras se calculan varios hashes', async () => {
  let ticks = 0;
  const timer = setInterval(() => { ticks++; }, 5);
  const t0 = Date.now();
  await Promise.all(Array.from({ length: 8 }, (_, i) => hashPassword(`Clave-${i}`)));
  clearInterval(timer);
  const elapsed = Date.now() - t0;
  // Con el hash en el hilo principal el temporizador casi no corre; aquí debe correr la mayor parte del tiempo
  assert.ok(ticks >= elapsed / 5 / 3, `ticks=${ticks} en ${elapsed} ms`);
});

test('el grupo de hilos usa la mitad de los núcleos, entre 1 y 4', () => {
  assert.equal(poolSize(1), 1);
  assert.equal(poolSize(4), 2);
  assert.equal(poolSize(16), 4);
});
