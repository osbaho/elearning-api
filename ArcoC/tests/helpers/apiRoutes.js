// Catálogo de rutas de la API leído del código del servidor (server.js + server/routes/*.js).
//
// Las suites de ataque (56–59) recorren TODAS las rutas en vez de una lista escrita a mano: una
// ruta nueva entra sola en las matrices de autorización y de entradas hostiles. Si una ruta no se
// puede clasificar, la suite 56 falla y obliga a revisarla.
import fs from 'fs';
import path from 'path';

const ROOT = path.resolve('.');

/** Valores de ejemplo para los parámetros de ruta (existan o no: lo que importa es la respuesta). */
const PARAM_SAMPLES = {
  id: '999999',
  studentId: '999999',
  cohort: 'Promoción inexistente',
  code: 'ZZZZ-0000-0000',
  version: '1900-01-01',
  moduleId: 'm1_v1',
  stepId: 'm1_s1',
  attemptId: '00000000-0000-4000-8000-000000000000',
};

/** Sustituye :param por un valor de ejemplo (o por `override` si se da). */
export function fillPath(routePath, override) {
  return routePath.replace(/:(\w+)/g, (_, name) => encodeURIComponent(override ?? PARAM_SAMPLES[name] ?? '1'));
}

/**
 * Rutas montadas: { file, method, path, guard } con guard = 'public' | 'student' | 'admin'.
 * 'student' = exige sesión (authenticateToken); 'admin' = además requireAdmin o prefijo /api/admin.
 */
export function listApiRoutes() {
  const server = fs.readFileSync(path.join(ROOT, 'server.js'), 'utf8');
  const imports = Object.fromEntries(
    [...server.matchAll(/import (\w+) from '\.\/server\/routes\/(\w+)\.js'/g)].map((m) => [m[1], m[2]])
  );
  const mounts = [...server.matchAll(/app\.use\(\s*(?:'([^']+)',\s*)?(\w+Routes)\)/g)]
    .map((m) => ({ prefix: m[1] || '', file: imports[m[2]] }))
    .filter((m) => m.file);

  const routes = [];
  for (const { prefix, file } of mounts) {
    const src = fs.readFileSync(path.join(ROOT, 'server/routes', `${file}.js`), 'utf8');
    const routerGuards = [...src.matchAll(/router\.use\(([^)]*)\)/g)].map((m) => m[1]).join(' ');
    for (const m of src.matchAll(/router\.(get|post|put|patch|delete)\(\s*'([^']+)'\s*,([^\n]*)/g)) {
      const fullPath = prefix + m[2];
      if (!fullPath.startsWith('/api/')) continue;
      const guards = `${routerGuards} ${m[3]}`;
      const admin = /requireAdmin|checkAdmin/.test(guards) || fullPath.startsWith('/api/admin/');
      const student = admin || /authenticateToken/.test(guards);
      routes.push({ file, method: m[1].toUpperCase(), path: fullPath, guard: admin ? 'admin' : student ? 'student' : 'public' });
    }
  }
  return routes;
}

/** Rutas públicas a propósito: cualquier otra ruta sin sesión es un hallazgo. */
export const INTENTIONALLY_PUBLIC = new Set([
  'POST /api/login',
  'POST /api/logout',
  // Responde { loggedIn: false } sin sesión: solo dice si hay una sesión vigente (suite 61)
  'GET /api/auth/session',
  'GET /api/auth/token-info',
  'POST /api/auth/activate',
  'POST /api/auth/reset-password',
  'POST /api/auth/forgot-password',
  'GET /api/verify/:code',
  'GET /api/legal',
]);

/** Cuerpos hostiles para las rutas que reciben JSON. */
export const HOSTILE_BODIES = [
  ['arreglo en vez de objeto', []],
  ['texto suelto', 'hola'],
  ['número suelto', 42],
  ['objeto vacío', {}],
  ['todo null', { email: null, password: null, name: null, id: null, answers: null, reason: null }],
  ['tipos cruzados', { email: 123, password: ['x'], name: { a: 1 }, answers: 'a', phase: '1', score: '100', points: { $gt: 0 } }],
  ['operadores tipo NoSQL', { email: { $ne: null }, password: { $gt: '' }, id: { $in: [1, 2] } }],
  ['contaminación de prototipo', JSON.parse('{"__proto__":{"isAdmin":true,"role":"admin"},"constructor":{"prototype":{"role":"admin"}}}')],
  ['inyección SQL', { email: "' OR '1'='1' --", name: "Robert'); DROP TABLE students;--", cohort: "x' OR 1=1--", reason: "'; DELETE FROM exam_logs; --" }],
  ['fórmulas y HTML', { name: '=HYPERLINK("http://x")', reason: '<script>alert(1)</script>', description: '<img src=x onerror=alert(1)>' }],
  ['texto muy largo', { name: 'A'.repeat(9000), reason: 'B'.repeat(9000), description: 'C'.repeat(9000) }],
  ['números extremos', { phase: 1e308, score: -1e308, maxScore: Number.MAX_SAFE_INTEGER, points: -999999, question_id: -1, positionSeconds: 1e20 }],
  ['anidado profundo', JSON.parse('{"a":'.repeat(200) + '1' + '}'.repeat(200))],
];

/** Parámetros de ruta hostiles (recorrido, nulos, SQL, enormes). */
export const HOSTILE_PARAMS = [
  '../../etc/passwd',
  "1' OR '1'='1",
  '%00',
  '-1',
  '1.5',
  'NaN',
  '9'.repeat(400),
  '<script>',
];
