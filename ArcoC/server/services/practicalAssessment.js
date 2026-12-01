import { all, get } from '../config/db.js';
import { logAdminAction } from './adminActions.js';

/**
 * Práctica presencial en el simulador de realidad virtual (2026-12-01).
 *
 * El curso tiene una parte práctica que hoy se presenta en persona, con el visor de VR y un auditor.
 * Todavía no está integrada en la plataforma: el coordinador registra aquí su resultado. El
 * estudiante no recibe la constancia (ni se verifica en público) hasta tener una práctica aprobada,
 * además del examen. Cada registro queda en el historial y en la bitácora: el último manda.
 */

export const PRACTICAL_RESULTS = Object.freeze({ APPROVED: 'approved', NOT_APPROVED: 'not_approved' });
export const PRACTICAL_HOURS = 2;

export const PRACTICAL_ERRORS = Object.freeze({
  PRACTICAL_PENDING:
    'Aprobaste el examen. Para recibir tu constancia falta la práctica presencial en el simulador de realidad virtual: el coordinador del curso la registra cuando la presentes.',
});

const text = (value, max) => (typeof value === 'string' ? value.trim().slice(0, max) : '');

function isIsoDay(value) {
  if (typeof value !== 'string' || !/^\d{4}-\d{2}-\d{2}$/.test(value)) return false;
  const d = new Date(`${value}T00:00:00Z`);
  return !Number.isNaN(d.getTime()) && d.toISOString().slice(0, 10) === value;
}

/** Valida lo que envía el admin. Devuelve { value } o { error }. */
export function parsePracticalInput(body, today = new Date().toISOString().slice(0, 10)) {
  const result = body?.result;
  if (!Object.values(PRACTICAL_RESULTS).includes(result)) {
    return { error: 'Indica el resultado de la práctica: aprobada o no aprobada.' };
  }
  const assessedOn = body?.assessedOn;
  if (!isIsoDay(assessedOn)) return { error: 'Indica la fecha de la práctica (AAAA-MM-DD).' };
  if (assessedOn > today) return { error: 'La fecha de la práctica no puede ser futura.' };
  const auditor = text(body?.auditor, 120);
  if (auditor.length < 3) return { error: 'Indica el nombre del auditor que acompañó la práctica.' };
  const notes = text(body?.notes, 1000);
  return { value: { result, assessedOn, auditor, notes: notes || null } };
}

function toDto(row) {
  if (!row) return null;
  return {
    id: Number(row.id),
    result: row.result,
    approved: row.result === PRACTICAL_RESULTS.APPROVED,
    assessedOn: row.assessed_on,
    auditor: row.auditor,
    notes: row.notes || null,
    recordedBy: row.recorded_by_name || null,
    recordedAt: row.created_at instanceof Date ? row.created_at.toISOString() : row.created_at || null,
  };
}

/** Historial de prácticas del estudiante, la más reciente primero. */
export async function practicalHistory(studentId, db = { all }) {
  const rows = await db.all(
    `SELECT p.id, p.result, p.assessed_on, p.auditor, p.notes, p.created_at, a.name AS recorded_by_name
       FROM practical_assessments p LEFT JOIN students a ON a.id = p.recorded_by
      WHERE p.student_id = ? ORDER BY p.id DESC`,
    [studentId]
  );
  return rows.map(toDto);
}

/** Último registro de la práctica, o null si no tiene. */
export async function latestPractical(studentId, db = { get }) {
  const row = await db.get(
    `SELECT id, result, assessed_on, auditor, notes, created_at FROM practical_assessments
      WHERE student_id = ? ORDER BY id DESC LIMIT 1`,
    [studentId]
  );
  return toDto(row);
}

/** Resumen para el estudiante y el panel: { status: 'pending' | 'approved' | 'not_approved', latest }. */
export function practicalStatus(latest) {
  if (!latest) return { status: 'pending', latest: null };
  return { status: latest.result, latest };
}

/** Registra un resultado (en la transacción `tx`) y lo deja en la bitácora. */
export async function recordPractical(tx, { studentId, adminId, value }) {
  await tx.run(
    `INSERT INTO practical_assessments (student_id, result, assessed_on, auditor, notes, recorded_by)
     VALUES (?, ?, ?, ?, ?, ?)`,
    [studentId, value.result, value.assessedOn, value.auditor, value.notes, adminId]
  );
  await logAdminAction({
    adminId,
    action: 'student.practical_recorded',
    targetType: 'student',
    targetId: studentId,
    reason: value.notes,
    details: { result: value.result, assessedOn: value.assessedOn, auditor: value.auditor },
  }, tx);
}

/** SQL: condición «el estudiante `alias` tiene la práctica aprobada» (su último registro). */
export function practicalApprovedSql(alias = 's') {
  return `(SELECT p.result FROM practical_assessments p WHERE p.student_id = ${alias}.id ORDER BY p.id DESC LIMIT 1) = '${PRACTICAL_RESULTS.APPROVED}'`;
}
