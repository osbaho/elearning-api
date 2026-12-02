import { API_ORIGIN } from './helpers/urls.js';
// Mismo valor que pasa playwright.config.js al backend y que envían los helpers
const TEST_RESET_SECRET = process.env.TEST_RESET_SECRET || 'test-reset-secret-local';

/**
 * Antes de la suite: el backend en :5000 debe tener los endpoints de prueba habilitados.
 * Playwright los habilita en el servidor que levanta (playwright.config.js), pero fuera del CI
 * puede reutilizar uno de desarrollo que ya estaba corriendo sin ellos: en ese caso todas las
 * pruebas fallarían con errores confusos, así que se corta aquí con el motivo y la solución.
 */
export default async function globalSetup() {
  let res;
  try {
    res = await fetch(`${API_ORIGIN}/api/test-endpoints`, { headers: { 'x-test-secret': TEST_RESET_SECRET } });
  } catch (err) {
    throw new Error(`No se pudo contactar al backend en ${API_ORIGIN} (${err.message}).`);
  }
  if (res.status === 200) return;
  throw new Error(
    `El backend en ${API_ORIGIN} no tiene habilitados los endpoints de prueba (o usa otro TEST_RESET_SECRET). ` +
    'Probablemente es un servidor de desarrollo que ya estaba corriendo: detenlo y vuelve a ejecutar «npm test» ' +
    '(la suite levanta su propio backend con ENABLE_TEST_ENDPOINTS=1), o arráncalo con ENABLE_TEST_ENDPOINTS=1.'
  );
}
