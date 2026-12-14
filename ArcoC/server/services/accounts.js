import bcrypt from 'bcryptjs';
import crypto from 'crypto';

/**
 * Piezas compartidas para crear cuentas desde el panel (estudiantes y coordinadores).
 */

// Las cuentas creadas por el admin no tienen contraseña hasta que el estudiante la crea con su
// enlace: se guarda el hash de un secreto aleatorio que nadie conoce (se descarta al generarlo).
let unusablePasswordHash = null;
export function getUnusablePasswordHash() {
  if (!unusablePasswordHash) unusablePasswordHash = bcrypt.hashSync(crypto.randomBytes(32).toString('hex'), 10);
  return unusablePasswordHash;
}

export async function uniqueUsername(db, email) {
  const base = email.split('@')[0].toLowerCase().replace(/[^a-z0-9_]/g, '') || 'estudiante';
  let candidate = base;
  for (let i = 0; i < 8; i++) {
    if (!(await db.get('SELECT id FROM students WHERE username = ?', [candidate]))) return candidate;
    candidate = `${base}_${crypto.randomInt(100, 99999)}`;
  }
  throw new Error('No se pudo generar un nombre de usuario único.');
}

