import { all, get } from '../config/db.js';
import { cohortSql, cohortOf } from '../config/cohorts.js';
import { idParam } from '../utils/ids.js';

/**
 * Alcance del personal del panel (rol coordinador).
 *
 * Hay dos roles de personal:
 *   - admin:       todo el panel, todas las promociones.
 *   - coordinator: personal de la institución. Solo ve y gestiona a los estudiantes de las
 *                  promociones que el administrador le asignó (tabla coordinator_cohorts).
 *
 * El acceso del coordinador es una lista cerrada: requireAdmin (middleware/auth.js) deja pasar a
 * un coordinador únicamente por las rutas de COORDINATOR_ROUTES. Una ruta nueva del panel queda
 * solo para el administrador hasta que se agregue aquí con su comprobación. Las rutas que
 * apuntan a un estudiante, una promoción, una alerta o un caso se comprueban aquí mismo (404 si
 * está fuera de sus promociones, para no revelar que existe); los listados se filtran en cada
 * ruta con scopeFilter().
 */

export const STAFF_ROLES = Object.freeze(['admin', 'coordinator']);
export const isStaffRole = (role) => STAFF_ROLES.includes(role);

/** Alcance completo (administrador). */
export const FULL_SCOPE = Object.freeze({ all: true, cohorts: null, cohortIds: null });

/** Promociones asignadas a un coordinador: [{ id, name }] ordenadas por nombre. */
export async function coordinatorCohorts(coordinatorId, db = { all }) {
  return db.all(
    `SELECT c.id, c.name
       FROM coordinator_cohorts cc
       JOIN cohorts c ON c.id = cc.cohort_id
      WHERE cc.coordinator_id = ?
      ORDER BY c.name ASC`,
    [coordinatorId]
  );
}

/** Alcance de quien hace la petición. Va después de authenticateToken (rol leído de la base). */
export async function loadScope(user) {
  if (user?.role === 'admin') return FULL_SCOPE;
  if (user?.role !== 'coordinator') return null;
  const rows = await coordinatorCohorts(user.id);
  return { all: false, cohorts: rows.map((r) => r.name), cohortIds: rows.map((r) => r.id) };
}

/**
 * Condición SQL que limita una consulta de estudiantes (alias `alias`) al alcance. Devuelve null
 * para el administrador (sin límite). Un coordinador sin promociones no ve a nadie.
 */
export function scopeFilter(scope, alias = 's') {
  if (!scope || scope.all) return null;
  const a = alias ? `${alias}.` : '';
  if (!scope.cohorts.length) return { sql: '1 = 0', params: [] };
  return {
    sql: `(${a}role = 'student' AND ${cohortSql(alias)} IN (${scope.cohorts.map(() => '?').join(', ')}))`,
    params: [...scope.cohorts],
  };
}

/** true si la promoción (por nombre) está dentro del alcance. */
export function cohortInScope(scope, cohortName) {
  if (!scope) return false;
  if (scope.all) return true;
  return scope.cohorts.includes(cohortOf(cohortName));
}

/** true si el estudiante (fila con role y cohort) está dentro del alcance. */
export function studentInScope(scope, student) {
  if (!scope || !student) return false;
  if (scope.all) return true;
  return student.role === 'student' && cohortInScope(scope, student.cohort);
}

/** ¿El estudiante con ese id está dentro del alcance? */
export async function studentIdInScope(scope, studentId) {
  if (scope?.all) return true;
  const id = idParam(studentId);
  if (!Number.isInteger(id) || id <= 0) return false;
  return studentInScope(scope, await get('SELECT role, cohort FROM students WHERE id = ?', [id]));
}

const NOT_FOUND = Object.freeze({
  student: 'Estudiante no encontrado.',
  cohort: 'Promoción no encontrada.',
  alert: 'La alerta no existe.',
  case: 'Caso no encontrado.',
});

async function targetInScope(kind, raw, scope) {
  if (kind === 'student') return studentIdInScope(scope, raw);
  if (kind === 'cohort') {
    let name;
    try { name = decodeURIComponent(raw); } catch { return false; }
    return cohortInScope(scope, name);
  }
  const id = idParam(raw);
  if (!Number.isInteger(id) || id <= 0) return false;
  const table = kind === 'alert' ? 'alert_inbox' : 'support_cases';
  const row = await get(`SELECT student_id FROM ${table} WHERE id = ?`, [id]);
  return row ? studentIdInScope(scope, row.student_id) : false;
}

const S = '([^/]+)';
/**
 * Rutas del panel abiertas al coordinador: [método, patrón sobre la ruta completa, objetivo].
 * El objetivo (si lo hay) es lo que captura el patrón y se comprueba contra su alcance.
 */
export const COORDINATOR_ROUTES = Object.freeze([
  // Estudiantes: listado, matrícula (la ruta valida que la promoción sea suya) y ficha
  ['GET', '/api/admin/students', null],
  ['POST', '/api/admin/students', null],
  ['GET', '/api/admin/students/import/template', null],
  ['POST', '/api/admin/students/import', null],
  ['GET', `/api/admin/students/${S}`, 'student'],
  ['PATCH', `/api/admin/students/${S}`, 'student'],
  ['POST', `/api/admin/students/${S}/(?:deactivate|reactivate|access-link|reopen|practical|biometric-revocation)`, 'student'],
  ['GET', `/api/admin/students/${S}/(?:detail|practical|video-call)`, 'student'],
  ['POST', `/api/admin/students/${S}/video-call/(?:schedule|open)`, 'student'],
  ['GET', `/api/admin/(?:compliance|certificate)/${S}`, 'student'],
  ['POST', `/api/admin/(?:resend-email|send-reminder)/${S}`, 'student'],
  // Promociones: solo consultar las suyas (crear, editar y cerrar es del administrador)
  ['GET', '/api/admin/cohorts', null],
  ['GET', `/api/admin/cohort-acta/${S}`, 'cohort'],
  ['GET', `/api/admin/cohorts/${S}/seal/verify`, 'cohort'],
  // Seguimiento y exportación (filtrados por sus promociones)
  ['GET', '/api/admin/progress', null],
  ['GET', '/api/admin/analytics/cases', null],
  ['GET', '/api/admin/export-audit', null],
  // Alertas y correos de refuerzo (las plantillas solo se consultan)
  ['GET', '/api/admin/alerts', null],
  ['GET', '/api/admin/alerts/summary', null],
  ['GET', `/api/admin/alerts/${S}/preview`, 'alert'],
  ['POST', '/api/admin/alerts/decide', null],
  ['GET', '/api/admin/reinforcement-templates', null],
  ['POST', `/api/admin/reinforcement-templates/${S}/preview`, null],
  // Reportes de problemas
  ['GET', '/api/admin/support-cases', null],
  ['POST', `/api/admin/support-cases/${S}/resolve`, 'case'],
].map(([method, pattern, target]) => ({ method, re: new RegExp(`^${pattern}/?$`), target })));

/**
 * Decide si un coordinador puede usar la ruta pedida. Devuelve null si puede, o
 * { status, error } si no: 403 para una ruta que no es suya y 404 para un objetivo fuera de su
 * alcance.
 */
export async function coordinatorRouteCheck(req, scope) {
  const path = String(req.originalUrl || '').split('?')[0];
  // Las rutas fijas (import/template, alerts/summary) se prueban antes que las de parámetro
  const matches = COORDINATOR_ROUTES.filter((r) => r.method === req.method && r.re.test(path));
  if (!matches.length) {
    return { status: 403, error: 'Esta función es solo para el administrador del curso.', code: 'ADMIN_ONLY' };
  }
  const route = matches.find((r) => !r.target) || matches[0];
  if (!route.target) return null;
  const raw = path.match(route.re)[1];
  if (!(await targetInScope(route.target, raw, scope))) {
    return { status: 404, error: NOT_FOUND[route.target] };
  }
  return null;
}
