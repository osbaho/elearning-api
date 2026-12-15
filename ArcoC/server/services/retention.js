import crypto from 'crypto';
import { all, run } from '../config/db.js';
import { RETENTION } from '../config/retention.js';

/**
 * Retención de los datos personales (2026-12-01): aplica los plazos que promete la política de
 * datos (server/config/retention.js, legalDocuments.js «Cuánto tiempo los conservamos»).
 *
 *   A. Vector facial: se borra 30 días después de aprobar el examen o del cierre de la promoción.
 *      Si el estudiante no aprobó, además vuelve al registro (is_onboarded = 0): sin vector no se
 *      podría verificar su identidad si la promoción se reabre.
 *   B. Datos del curso: 2 años después del cierre de la promoción se borra la actividad (partidas,
 *      videos, intentos, registros de supervisión, correos, avisos, reportes, alertas). Sin constancia,
 *      la identidad se anonimiza; con constancia se conserva lo mínimo para verificarla.
 *   C. Registro de la constancia: 10 años después de emitida se borra y la identidad se anonimiza.
 *   D. Personal (administradores y coordinadores): 2 años después de desactivada la cuenta se
 *      anonimizan el nombre y el correo; la bitácora queda con el identificador (auditoría legal L-21).
 *
 * Corre al arrancar y una vez al día. Es idempotente: cada paso marca lo que ya hizo.
 */

const DAY_MS = 86400000;
export const RETENTION_INTERVAL_MS = DAY_MS;

const ACTIVITY_TABLES = [
  'simulator_attempts', 'video_views', 'exam_logs', 'exam_attempts', 'student_notifications',
  'email_logs', 'support_cases', 'alert_inbox', 'video_call_exams', 'auth_tokens',
];

const toMs = (value) => {
  if (!value) return null;
  if (value instanceof Date) return value.getTime();
  const text = String(value);
  // Fechas de día (AAAA-MM-DD): cuentan hasta el final de ese día
  const ms = Date.parse(/^\d{4}-\d{2}-\d{2}$/.test(text) ? `${text}T23:59:59.999Z` : text.includes('T') ? text : `${text.replace(' ', 'T')}Z`);
  return Number.isNaN(ms) ? null : ms;
};

const addYears = (ms, years) => {
  const d = new Date(ms);
  d.setUTCFullYear(d.getUTCFullYear() + years);
  return d.getTime();
};

async function anonymizeIdentity(db, studentId, nowIso) {
  const filler = crypto.randomBytes(24).toString('hex');
  await db.run(
    `UPDATE students
        SET name = 'Estudiante anonimizado', email = ?, username = ?, id_number = NULL, institution = NULL,
            face_descriptor = NULL, password = ?, is_active = 0, deactivated_at = COALESCE(deactivated_at, ?),
            deactivation_reason = 'Datos anonimizados al vencer el plazo de conservación',
            token_version = COALESCE(token_version, 0) + 1, anonymized_at = ?
      WHERE id = ?`,
    [`anonimizado-${studentId}@retencion.invalid`, `anonimizado-${studentId}`, filler, nowIso, nowIso, studentId]
  );
}

/**
 * Aplica los plazos de conservación. `now` y `studentIds` (solo esos estudiantes) permiten probarlo
 * sin tocar al resto. Devuelve lo que hizo.
 */
export async function applyRetention({ now = new Date(), db = { all, run }, studentIds = null } = {}) {
  const ids = Array.isArray(studentIds) ? studentIds.map(Number).filter((n) => Number.isInteger(n) && n > 0) : null;
  const empty = { biometricDeleted: 0, activityPurged: 0, identitiesAnonymized: 0, certificatesExpired: 0, staffAnonymized: 0 };
  if (ids && ids.length === 0) return empty;
  const nowMs = now.getTime();
  const nowIso = now.toISOString();
  const result = { ...empty };

  const students = await db.all(
    `SELECT s.id, s.face_descriptor IS NOT NULL AS has_vector, s.exam_in_progress, s.retention_purged_at, s.anonymized_at,
            c.ends_on, cp.completed_at AS certified_at
       FROM students s
       LEFT JOIN cohorts c ON c.name = s.cohort
       LEFT JOIN course_progress cp ON cp.student_id = s.id AND cp.module_id = 'exam' AND cp.status = 'completed'
      WHERE s.role = 'student' AND s.anonymized_at IS NULL${ids ? ` AND s.id IN (${ids.map(() => '?').join(', ')})` : ''}`,
    ids || []
  );

  for (const s of students) {
    const endsMs = toMs(s.ends_on);
    const certifiedMs = toMs(s.certified_at);

    // C. La constancia venció su plazo: se borra su registro y la identidad
    if (certifiedMs !== null && addYears(certifiedMs, RETENTION.certificateRecordYears) < nowMs) {
      for (const table of ACTIVITY_TABLES) await db.run(`DELETE FROM ${table} WHERE student_id = ?`, [s.id]);
      await db.run('DELETE FROM course_progress WHERE student_id = ?', [s.id]);
      await db.run('DELETE FROM practical_assessments WHERE student_id = ?', [s.id]);
      await anonymizeIdentity(db, s.id, nowIso);
      result.certificatesExpired += 1;
      continue;
    }

    // B. Dos años después del cierre de la promoción: fuera la actividad
    if (!s.retention_purged_at && endsMs !== null && addYears(endsMs, RETENTION.courseDataYearsAfterCohort) < nowMs) {
      for (const table of ACTIVITY_TABLES) await db.run(`DELETE FROM ${table} WHERE student_id = ?`, [s.id]);
      await db.run(`DELETE FROM course_progress WHERE student_id = ? AND module_id <> 'exam'`, [s.id]);
      await db.run('UPDATE students SET retention_purged_at = ?, face_descriptor = NULL WHERE id = ?', [nowIso, s.id]);
      result.activityPurged += 1;
      if (certifiedMs === null) {
        await db.run('DELETE FROM practical_assessments WHERE student_id = ?', [s.id]);
        await anonymizeIdentity(db, s.id, nowIso);
        result.identitiesAnonymized += 1;
      }
      continue;
    }

    // A. Vector facial: 30 días después de aprobar o del cierre de la promoción
    if (Number(s.has_vector) && !Number(s.exam_in_progress)) {
      const limit = RETENTION.biometricDaysAfterExam * DAY_MS;
      const afterExam = certifiedMs !== null && certifiedMs + limit < nowMs;
      const afterCohort = endsMs !== null && endsMs + limit < nowMs;
      if (afterExam || afterCohort) {
        await db.run(
          `UPDATE students SET face_descriptor = NULL${certifiedMs === null ? ', is_onboarded = 0' : ''} WHERE id = ?`,
          [s.id]
        );
        result.biometricDeleted += 1;
      }
    }
  }

  // D. Personal desactivado hace más de 2 años
  const staff = await db.all(
    `SELECT id, deactivated_at FROM students
      WHERE role IN ('admin', 'coordinator') AND anonymized_at IS NULL AND COALESCE(is_active, 1) = 0
        AND deactivated_at IS NOT NULL${ids ? ` AND id IN (${ids.map(() => '?').join(', ')})` : ''}`,
    ids || []
  );
  for (const member of staff) {
    const deactivatedMs = toMs(member.deactivated_at);
    if (deactivatedMs === null || addYears(deactivatedMs, RETENTION.staffYearsAfterDeactivation) >= nowMs) continue;
    const filler = crypto.randomBytes(24).toString('hex');
    await db.run('DELETE FROM auth_tokens WHERE student_id = ?', [member.id]);
    await db.run('DELETE FROM coordinator_cohorts WHERE coordinator_id = ?', [member.id]);
    await db.run(
      `UPDATE students
          SET name = 'Personal anonimizado', email = ?, username = ?, password = ?,
              token_version = COALESCE(token_version, 0) + 1, anonymized_at = ?
        WHERE id = ?`,
      [`personal-${member.id}@retencion.invalid`, `personal-${member.id}`, filler, nowIso, member.id]
    );
    result.staffAnonymized += 1;
  }
  return result;
}

let retentionTimer = null;

/** Programa la retención: ahora y cada 24 horas. */
export function startRetentionJob() {
  const runOnce = () => applyRetention()
    .then((r) => {
      const total = r.biometricDeleted + r.activityPurged + r.identitiesAnonymized + r.certificatesExpired;
      if (total > 0) console.log(`🗑️  Retención de datos: ${JSON.stringify(r)}`);
    })
    .catch((err) => console.error('Error aplicando la retención de datos:', err));
  runOnce();
  retentionTimer = setInterval(runOnce, RETENTION_INTERVAL_MS);
  retentionTimer.unref?.();
}

export function stopRetentionJob() {
  if (retentionTimer) clearInterval(retentionTimer);
  retentionTimer = null;
}
