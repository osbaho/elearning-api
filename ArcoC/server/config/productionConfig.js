/**
 * Requisitos de producción que impiden arrancar si faltan (auditoría 2026-11-30, S-09 y A-02).
 *
 *   - PostgreSQL (DATABASE_URL): SQLite (sql.js) mantiene la base en memoria y la reescribe completa
 *     en cada guardado; sirve para desarrollo y pruebas, no para producción.
 *   - BIOMETRIC_ENCRYPTION_KEY propia (32+ caracteres, distinta de JWT_SECRET): cifra los vectores
 *     faciales. Sin ella se derivaba de JWT_SECRET, y rotar ese secreto dejaba ilegibles los vectores.
 *
 * Fuera de producción no exige nada. Devuelve la lista de problemas (vacía si todo está bien).
 */
export const MIN_BIOMETRIC_KEY_LENGTH = 32;

export function productionConfigProblems(env = process.env) {
  if (env.NODE_ENV !== 'production') return [];
  const problems = [];
  if (!/^postgres(ql)?:\/\//i.test(String(env.DATABASE_URL || '').trim())) {
    problems.push('En producción la base debe ser PostgreSQL: define DATABASE_URL (postgresql://...). SQLite es solo para desarrollo y pruebas.');
  }
  const key = env.BIOMETRIC_ENCRYPTION_KEY || '';
  if (key.length < MIN_BIOMETRIC_KEY_LENGTH || key === env.JWT_SECRET) {
    problems.push(`En producción define BIOMETRIC_ENCRYPTION_KEY propia (${MIN_BIOMETRIC_KEY_LENGTH}+ caracteres, distinta de JWT_SECRET).`);
  }
  return problems;
}
