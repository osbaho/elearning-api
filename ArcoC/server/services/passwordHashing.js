/**
 * Hash y verificación de contraseñas (bcrypt, costo 10) en hilos de trabajo.
 *
 * bcryptjs es JavaScript puro: cada hash ocupa el hilo principal unos 70-100 ms. El día de inicio de
 * un grupo, 50 personas activan su cuenta e inician sesión a la vez, y el servidor dejaba esperando
 * todas las demás solicitudes (también los latidos del examen supervisado) varios segundos
 * (ensayo de producción 2026-12-14). Aquí el cálculo va a un grupo pequeño de hilos
 * (node:worker_threads) y el hilo principal sigue atendiendo.
 *
 * El formato del hash no cambia ($2b$10$…): las contraseñas ya guardadas siguen sirviendo.
 */
import os from 'node:os';
import { Worker } from 'node:worker_threads';

export const BCRYPT_COST = 10;

const WORKER_URL = new URL('./passwordWorker.js', import.meta.url);

/** Hilos: la mitad de los núcleos, entre 1 y 4 (el resto queda para Node, PostgreSQL y Next). */
export function poolSize(cpus = os.availableParallelism?.() ?? os.cpus().length) {
  return Math.max(1, Math.min(4, Math.floor(cpus / 2)));
}

const workers = [];
const pending = new Map();
let nextId = 1;
let cursor = 0;

// Un hilo mantiene vivo el proceso solo mientras tiene trabajo pendiente
const busy = new Map();
function hold(worker) {
  const n = (busy.get(worker) || 0) + 1;
  busy.set(worker, n);
  if (n === 1) worker.ref();
}
function release(worker) {
  const n = (busy.get(worker) || 1) - 1;
  busy.set(worker, n);
  if (n === 0) worker.unref();
}

function spawnWorker(slot) {
  const worker = new Worker(WORKER_URL);
  worker.unref();
  worker.on('message', ({ id, result, error }) => {
    const job = pending.get(id);
    if (!job) return;
    pending.delete(id);
    release(worker);
    if (error) job.reject(new Error(error)); else job.resolve(result);
  });
  const fail = (err) => {
    // Rechaza lo que esperaba a este hilo y lo reemplaza en el próximo uso
    for (const [id, job] of pending) {
      if (job.worker === worker) { pending.delete(id); job.reject(err); }
    }
    busy.delete(worker);
    if (workers[slot] === worker) workers[slot] = null;
  };
  worker.on('error', fail);
  worker.on('exit', (code) => { if (code !== 0) fail(new Error(`El hilo de contraseñas terminó con código ${code}`)); else fail(new Error('El hilo de contraseñas terminó')); });
  workers[slot] = worker;
  return worker;
}

function run(message) {
  const size = poolSize();
  const slot = cursor++ % size;
  const worker = workers[slot] || spawnWorker(slot);
  const id = nextId++;
  return new Promise((resolve, reject) => {
    pending.set(id, { resolve, reject, worker });
    hold(worker);
    worker.postMessage({ id, ...message });
  });
}

/** Hash bcrypt de la contraseña (costo 10). */
export function hashPassword(password) {
  return run({ op: 'hash', password: String(password), cost: BCRYPT_COST });
}

/** true si la contraseña corresponde al hash. Un hash mal formado responde false, como bcryptjs. */
export function comparePassword(password, hash) {
  return run({ op: 'compare', password: String(password), hash: String(hash) });
}

/** Cierra los hilos (pruebas y apagado ordenado). */
export async function closePasswordWorkers() {
  const all = workers.splice(0).filter(Boolean);
  await Promise.all(all.map((w) => w.terminate()));
}
