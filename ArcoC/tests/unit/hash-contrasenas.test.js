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

test('el hilo principal sigue libre mientras se calculan varios hashes', async () => {
  // Utilización del bucle de eventos del hilo principal: cerca de 0 si el cálculo va en los hilos de
  // trabajo, cerca de 1 si lo hiciera bcryptjs aquí. No depende de la carga de la máquina.
  const { performance } = await import('node:perf_hooks');
  await hashPassword('calentar'); // el primer uso crea el hilo
  const start = performance.eventLoopUtilization();
  await Promise.all(Array.from({ length: 8 }, (_, i) => hashPassword(`Clave-${i}`)));
  const { utilization } = performance.eventLoopUtilization(start);
  assert.ok(utilization < 0.5, `utilización del hilo principal: ${utilization.toFixed(2)}`);
});

test('un grupo que activa su cuenta a la vez se atiende en orden: los primeros no esperan a los últimos', async () => {
  // Con bcrypt.hash asíncrono, bcryptjs se turnaba entre los pendientes de cada hilo y todos
  // terminaban juntos (60 activaciones: ~2,2 s cada una en el ensayo del montaje con carga).
  await hashPassword('calentar');
  const inicio = Date.now();
  const fines = await Promise.all(Array.from({ length: poolSize() * 6 }, (_, i) => hashPassword(`Grupo-${i}`).then(() => Date.now() - inicio)));
  fines.sort((a, b) => a - b);
  const primero = fines[0];
  const ultimo = fines.at(-1);
  assert.ok(primero < ultimo / 3, `el primero terminó a los ${primero} ms y el último a los ${ultimo} ms`);
});

test('el grupo de hilos usa la mitad de los núcleos, entre 1 y 4', () => {
  assert.equal(poolSize(1), 1);
  assert.equal(poolSize(4), 2);
  assert.equal(poolSize(16), 4);
});
