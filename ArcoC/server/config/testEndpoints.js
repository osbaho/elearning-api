import crypto from 'crypto';

/**
 * Endpoints y atajos que solo existen para la suite E2E (auditoría 2026-11-30, hallazgo S-02).
 *
 * Antes bastaba con que NODE_ENV no fuera 'production' para exponer /api/test-reset (que cambia
 * la contraseña de cualquier cuenta, incluida la del admin, y crea certificados aprobados) y para
 * saltarse los límites de solicitudes con el secreto por defecto. Un despliegue sin NODE_ENV
 * quedaba abierto. Ahora hacen falta las tres cosas:
 *   - NODE_ENV distinto de 'production';
 *   - ENABLE_TEST_ENDPOINTS=1 (opt-in explícito);
 *   - TEST_RESET_SECRET de al menos 16 caracteres, que cada solicitud envía en `x-test-secret`.
 */
export const MIN_TEST_SECRET_LENGTH = 16;

export function testEndpointsEnabled(env = process.env) {
  return env.NODE_ENV !== 'production'
    && env.ENABLE_TEST_ENDPOINTS === '1'
    && typeof env.TEST_RESET_SECRET === 'string'
    && env.TEST_RESET_SECRET.length >= MIN_TEST_SECRET_LENGTH;
}

/** true si la solicitud trae el secreto de pruebas correcto (comparación de tiempo constante). */
export function hasValidTestSecret(req, env = process.env) {
  if (!testEndpointsEnabled(env)) return false;
  const provided = req.headers?.['x-test-secret'];
  if (typeof provided !== 'string') return false;
  const expected = Buffer.from(env.TEST_RESET_SECRET);
  const actual = Buffer.from(provided);
  return actual.length === expected.length && crypto.timingSafeEqual(actual, expected);
}

/**
 * Configuración que no debe arrancar. Devuelve la lista de problemas (vacía si todo está bien).
 *   - Endpoints de prueba pedidos en producción.
 *   - Endpoints de prueba sin un secreto suficiente.
 *   - Una URL pública con https sin NODE_ENV=production: es un despliegue real en modo desarrollo,
 *     sin las defensas que solo rigen en producción (malla completa para el examen, tiempo de los
 *     videos, duración de las partidas, límites de solicitudes).
 */
export function unsafeRuntimeConfig(env = process.env) {
  const problems = [];
  const production = env.NODE_ENV === 'production';
  if (env.ENABLE_TEST_ENDPOINTS === '1') {
    if (production) {
      problems.push('ENABLE_TEST_ENDPOINTS=1 no se permite con NODE_ENV=production.');
    } else if (!env.TEST_RESET_SECRET || env.TEST_RESET_SECRET.length < MIN_TEST_SECRET_LENGTH) {
      problems.push(`ENABLE_TEST_ENDPOINTS=1 exige TEST_RESET_SECRET de al menos ${MIN_TEST_SECRET_LENGTH} caracteres.`);
    }
  }
  if (!production && /^https:\/\//i.test(String(env.APP_PUBLIC_URL || '').trim())) {
    problems.push('APP_PUBLIC_URL usa https:// (despliegue real) pero NODE_ENV no es "production": defínelo.');
  }
  return problems;
}
