/** Hilo de trabajo de passwordHashing.js: calcula y verifica hashes bcrypt fuera del hilo principal. */
import { parentPort } from 'node:worker_threads';
import bcrypt from 'bcryptjs';

// Versión síncrona a propósito: el hilo existe solo para esto y atiende los trabajos en orden de
// llegada. Con bcrypt.hash asíncrono, bcryptjs se turna entre todos los pendientes y terminan
// todos juntos al final: 60 activaciones a la vez tardaban ~2,2 s cada una (ensayo del montaje
// con carga, 2026-12-17). En orden, la primera persona entra en una fracción y el promedio baja a la mitad.
parentPort.on('message', ({ id, op, password, hash, cost }) => {
  try {
    const result = op === 'hash' ? bcrypt.hashSync(password, cost) : bcrypt.compareSync(password, hash);
    parentPort.postMessage({ id, result });
  } catch (err) {
    parentPort.postMessage({ id, error: err.message });
  }
});
