// Errores de la base que no son fallos del servidor sino conflictos que el cliente debe conocer.

/**
 * Violación de una clave única. Pasa cuando dos solicitudes simultáneas superan la misma
 * comprobación previa («¿ya existe?») e intentan insertar a la vez: la segunda debe recibir un 409,
 * no un 500. SQLite: «UNIQUE constraint failed»; PostgreSQL: código 23505.
 */
export function isUniqueViolation(err) {
  return err?.code === '23505' || /unique constraint/i.test(err?.message || '');
}
