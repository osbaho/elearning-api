import { all } from '../config/db.js';
import { maxAttemptsFor } from '../config/examRules.js';
import { cohortOf, cohortSql } from '../config/cohorts.js';
import { scopeFilter } from './staffScope.js';

/**
 * Listado de estudiantes del panel del admin (GET /api/admin/students): filtros, paginación y la
 * forma de cada fila. Antes vivía en routes/admin.js con los filtros repetidos en la consulta y en
 * el conteo (PLAN_DE_MEJORAS.md A3).
 */

export const MAX_PAGE_SIZE = 100;

// Filtro por estado de la cuenta (?status=)
const STATUS_FILTERS = {
  active: 'COALESCE(is_active, 1) = 1 AND password_set_at IS NOT NULL',
  pending: 'COALESCE(is_active, 1) = 1 AND password_set_at IS NULL',
  inactive: 'COALESCE(is_active, 1) = 0',
};

/**
 * Página y filtros a partir de la query (?page, ?limit, ?cohort, ?search, ?status). Devuelve la
 * condición WHERE y sus parámetros, iguales para la página y para el total. Solo lista cuentas de
 * estudiante (no al personal) y, para un coordinador, solo las de sus promociones (`scope`).
 */
export function studentListFilter(query = {}, scope = null) {
  const page = Math.max(1, parseInt(query.page, 10) || 1);
  const limit = Math.min(MAX_PAGE_SIZE, Math.max(1, parseInt(query.limit, 10) || MAX_PAGE_SIZE));
  const conditions = ["role = 'student'"];
  const params = [];
  const scoped = scopeFilter(scope, '');
  if (scoped) {
    conditions.push(scoped.sql);
    params.push(...scoped.params);
  }

  const cohort = typeof query.cohort === 'string' && query.cohort !== 'all' ? query.cohort.trim() : '';
  if (cohort) {
    conditions.push(`${cohortSql()} = ?`);
    params.push(cohort);
  }
  const search = typeof query.search === 'string' ? query.search.toLowerCase().trim() : '';
  if (search) {
    const like = `%${search}%`;
    conditions.push('(LOWER(name) LIKE ? OR LOWER(email) LIKE ? OR id_number LIKE ?)');
    params.push(like, like, like);
  }
  const status = STATUS_FILTERS[query.status];
  if (status) conditions.push(status);

  return { page, limit, offset: (page - 1) * limit, where: conditions.join(' AND '), params };
}

/** Una fila del listado. `completedModules` y `certificate` salen de course_progress. */
export function studentListItem(s, completedModules = [], certificate = null) {
  return {
    id: s.id,
    name: s.name,
    username: s.username,
    email: s.email,
    role: s.role,
    cohort: cohortOf(s.cohort),
    startDate: s.start_date || null,
    idNumber: s.id_number || null,
    idType: s.id_type || 'CC',
    institution: s.institution || null,
    isOnboarded: !!s.is_onboarded,
    reservePoints: s.reserve_points || 0,
    examScore: s.exam_score,
    examAttempts: s.exam_attempts || 0,
    // Intentos que tiene: los del reglamento más los que concedió el admin (Fase 4)
    examMaxAttempts: maxAttemptsFor(s.exam_bonus_attempts),
    proctoringIncidents: s.proctoring_incidents || 0,
    focusViolations: s.focus_violations || 0,
    completedModules,
    certificateCode: certificate?.certificate_code || null,
    certifiedAt: certificate?.completed_at || null,
    createdAt: s.created_at,
    // Estado de la cuenta: activa, pendiente de activación (sin contraseña) o desactivada
    isActive: !!Number(s.is_active ?? 1),
    activated: !!s.password_set_at,
    deactivatedAt: s.deactivated_at || null,
    deactivationReason: s.deactivation_reason || null,
    lastLoginAt: s.last_login_at || null,
    // Estudiante de prueba: se lista, pero no cuenta en estadísticas, actas, CSV ni sellos
    isTest: !!Number(s.is_test),
  };
}

/** Página del listado: { students, page, limit, total }. El avance va en una sola consulta (sin N+1). */
export async function listStudents(query, db = { all }, scope = null) {
  const { page, limit, offset, where, params } = studentListFilter(query, scope);
  const students = await db.all(
    `SELECT id, name, username, email, role, id_number, id_type, institution,
            is_onboarded, exam_score, exam_attempts, exam_bonus_attempts, reserve_points,
            proctoring_incidents, focus_violations, cohort, start_date, created_at,
            is_active, deactivated_at, deactivation_reason, password_set_at, last_login_at, is_test
       FROM students
      WHERE ${where}
      ORDER BY id DESC LIMIT ? OFFSET ?`,
    [...params, limit, offset]
  );
  if (students.length === 0) return { students: [], page, limit, total: 0 };

  const ids = students.map((s) => s.id);
  const progress = await db.all(
    `SELECT student_id, module_id, certificate_code, completed_at
       FROM course_progress
      WHERE student_id IN (${ids.map(() => '?').join(',')}) AND status = 'completed'`,
    ids
  );
  const modulesById = new Map();
  const certificateById = new Map();
  for (const p of progress) {
    if (!modulesById.has(p.student_id)) modulesById.set(p.student_id, []);
    modulesById.get(p.student_id).push(p.module_id);
    if (p.module_id === 'exam' && p.certificate_code) certificateById.set(p.student_id, p);
  }

  const [totalRow] = await db.all(`SELECT COUNT(*) AS total FROM students WHERE ${where}`, params);
  return {
    students: students.map((s) => studentListItem(s, modulesById.get(s.id) || [], certificateById.get(s.id))),
    page,
    limit,
    total: totalRow ? parseInt(totalRow.total, 10) : 0,
  };
}
