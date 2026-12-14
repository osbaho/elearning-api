// Análisis de errores por caso clínico (2026-12-02).
//
// Cada partida guarda los casos que sorteó la API (simulator_attempts.case_ids) y cada error que
// reporta Unity lleva el caso en que ocurrió (error_detail[].caseId). Con eso el admin ve, por fase,
// qué casos se juegan, cuántos errores producen y cuáles son los más frecuentes: un caso con muchos
// más errores que los demás es difícil o está mal planteado, y es el primero que debe revisar un
// clínico. Solo cuentan las partidas con puntos (no las de práctica libre ni las anuladas) y no
// cuentan los estudiantes de prueba.
import { all as dbAll } from '../config/db.js';
import { PRACTICE_STEPS } from '../config/curriculum.js';
import { cohortSql } from '../config/cohorts.js';
import { scopeFilter } from './staffScope.js';
import { realStudentsOnly } from './testStudents.js';
import { getSimulatorEntry } from '../config/simulatorCatalog.js';
import { getCasePool, readCaseIds } from './simulatorCases.js';
import { readErrorDetail } from './simulatorErrors.js';

export const TOP_ERRORS_PER_CASE = 3;

/**
 * Agrega las partidas en estadísticas por paso y caso. Pura (sin base): recibe filas con
 * { step_id, case_ids, error_detail, status } y devuelve la estructura de la respuesta.
 */
export function summarizeCaseAnalytics(attempts, { steps = PRACTICE_STEPS, poolOf = getCasePool } = {}) {
  const byStep = new Map();
  for (const stepId of steps) {
    const pool = poolOf(stepId);
    const cases = new Map((pool?.cases || []).map((c) => [c.id, {
      id: c.id, title: c.title, group: c.group ?? null, plays: 0, abandoned: 0, errors: 0, codes: new Map(),
    }]));
    byStep.set(stepId, { stepId, title: getSimulatorEntry(stepId)?.title ?? stepId, plays: 0, cases, unattributedErrors: 0 });
  }

  for (const a of attempts) {
    const step = byStep.get(a.step_id);
    if (!step) continue;
    step.plays += 1;
    const ids = readCaseIds(a.case_ids);
    for (const id of ids) {
      const c = step.cases.get(id);
      if (!c) continue;
      c.plays += 1;
      if (a.status === 'abandoned') c.abandoned += 1;
    }
    for (const err of readErrorDetail(a.error_detail)) {
      const c = err.caseId ? step.cases.get(err.caseId) : null;
      if (!c) { step.unattributedErrors += 1; continue; }
      c.errors += 1;
      const entry = c.codes.get(err.code) || { code: err.code, count: 0, message: err.message || '' };
      entry.count += 1;
      c.codes.set(err.code, entry);
    }
  }

  return [...byStep.values()].map((step) => {
    const cases = [...step.cases.values()].map((c) => ({
      id: c.id,
      title: c.title,
      group: c.group,
      plays: c.plays,
      abandoned: c.abandoned,
      errors: c.errors,
      errorsPerPlay: c.plays > 0 ? Math.round((c.errors / c.plays) * 100) / 100 : null,
      topErrors: [...c.codes.values()].sort((x, y) => y.count - x.count || x.code.localeCompare(y.code)).slice(0, TOP_ERRORS_PER_CASE),
    }));
    const played = cases.filter((c) => c.plays > 0);
    const avg = played.length ? played.reduce((s, c) => s + c.errorsPerPlay, 0) / played.length : null;
    // Un caso se marca cuando tiene al menos 3 partidas y el doble de errores por partida que el promedio de la fase
    for (const c of cases) {
      c.flagged = avg !== null && avg > 0 && c.plays >= 3 && c.errorsPerPlay >= 2 * avg;
    }
    return {
      stepId: step.stepId,
      title: step.title,
      plays: step.plays,
      averageErrorsPerPlay: avg === null ? null : Math.round(avg * 100) / 100,
      unattributedErrors: step.unattributedErrors,
      cases,
    };
  });
}

/** Partidas con puntos de los estudiantes reales (opcionalmente de una promoción) y su resumen. */
export async function loadCaseAnalytics({ cohort = null, scope = null } = {}, db = { all: dbAll }) {
  const params = [];
  let where = `a.voided_at IS NULL AND COALESCE(a.practice, 0) = 0 AND a.status IN ('completed', 'abandoned')
               AND s.role = 'student' AND ${realStudentsOnly('s')}`;
  if (cohort) {
    where += ` AND ${cohortSql('s')} = ?`;
    params.push(cohort);
  }
  const scoped = scopeFilter(scope, 's');
  if (scoped) {
    where += ` AND ${scoped.sql}`;
    params.push(...scoped.params);
  }
  const attempts = await db.all(
    `SELECT a.step_id, a.case_ids, a.error_detail, a.status
       FROM simulator_attempts a JOIN students s ON s.id = a.student_id
      WHERE ${where}`,
    params
  );
  return summarizeCaseAnalytics(attempts);
}
