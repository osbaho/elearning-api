import { all } from '../config/db.js';
import { logAdminAction } from './adminActions.js';

/**
 * Examen por videollamada, la modalidad sin dato biométrico (2026-12-01).
 *
 * La Ley 1581 de 2012 y el Decreto 1377 de 2013 (art. 6) no permiten condicionar una actividad a
 * que el titular entregue un dato sensible. Quien no autoriza el vector facial presenta el examen
 * por videollamada con un auditor: el coordinador la programa dentro de los 30 días siguientes a la
 * solicitud (sujeto a la disponibilidad de quien presta el curso) y, durante la llamada, abre el
 * examen. El intento no usa la cámara de la plataforma (supervision = 'video_call').
 */

export const EXAM_MODALITIES = Object.freeze({ BIOMETRIC: 'biometric', VIDEO_CALL: 'video_call' });
export const VIDEO_CALL_DEADLINE_DAYS = 30;
/** Minutos que el examen queda abierto para empezarlo después de que el coordinador lo abre. */
export const VIDEO_CALL_OPEN_MINUTES = 120;

export const VIDEO_CALL_ERRORS = Object.freeze({
  VIDEO_CALL_NOT_OPEN:
    'Tu examen es por videollamada: el coordinador lo abre durante la llamada con el auditor. Si aún no la tienes programada, el coordinador te contactará.',
});

const text = (value, max) => (typeof value === 'string' ? value.trim().slice(0, max) : '');
const toIso = (value) => (value instanceof Date ? value.toISOString() : value || null);

export function isVideoCall(student) {
  return student?.exam_modality === EXAM_MODALITIES.VIDEO_CALL;
}

/** Fecha límite para programar la videollamada (solicitud + 30 días), en ISO, o null. */
export function videoCallDeadline(requestedAt) {
  if (!requestedAt) return null;
  const t = Date.parse(requestedAt);
  return Number.isNaN(t) ? null : new Date(t + VIDEO_CALL_DEADLINE_DAYS * 86400000).toISOString();
}

/** Valida la programación que envía el admin. Devuelve { value } o { error }. */
export function parseSchedule(body, now = new Date()) {
  const scheduledFor = typeof body?.scheduledFor === 'string' ? body.scheduledFor.trim() : '';
  const t = Date.parse(scheduledFor);
  if (!scheduledFor || Number.isNaN(t)) return { error: 'Indica la fecha y la hora de la videollamada.' };
  // Hasta un día atrás: permite registrar una llamada que se acaba de acordar para hoy
  if (t < now.getTime() - 86400000) return { error: 'La videollamada no puede quedar en el pasado.' };
  const auditor = text(body?.auditor, 120);
  if (auditor.length < 3) return { error: 'Indica el nombre del auditor que acompañará la videollamada.' };
  return { value: { scheduledFor: new Date(t).toISOString(), auditor } };
}

function sessionDto(row, now = Date.now()) {
  const openedAt = toIso(row.opened_at);
  const openUntil = openedAt ? new Date(Date.parse(openedAt) + VIDEO_CALL_OPEN_MINUTES * 60000).toISOString() : null;
  return {
    id: Number(row.id),
    scheduledFor: toIso(row.scheduled_for),
    auditor: row.auditor,
    status: row.status,
    openedAt,
    openUntil,
    isOpen: row.status === 'open' && openUntil !== null && Date.parse(openUntil) > now,
    usedAt: toIso(row.used_at),
    createdAt: toIso(row.created_at),
  };
}

/** Estado de la modalidad para el estudiante y la ficha. */
export async function videoCallStatus(student, db = { all }, now = Date.now()) {
  if (!isVideoCall(student)) return null;
  const rows = await db.all(
    `SELECT id, scheduled_for, auditor, status, opened_at, used_at, created_at FROM video_call_exams
      WHERE student_id = ? ORDER BY id DESC`,
    [student.id]
  );
  const sessions = rows.map((r) => sessionDto(r, now));
  const current = sessions.find((s) => s.status === 'scheduled' || s.status === 'open') || null;
  const deadline = videoCallDeadline(toIso(student.video_call_requested_at));
  const used = sessions.some((s) => s.status === 'used');
  return {
    requestedAt: toIso(student.video_call_requested_at),
    deadline,
    // Venció el plazo de 30 días sin programarla (ni presentarla)
    overdue: !current && !used && deadline !== null && Date.parse(deadline) < now,
    current,
    open: Boolean(current?.isOpen),
    sessions,
  };
}

/** Programa la videollamada (reemplaza la que estuviera pendiente). */
export async function scheduleVideoCall(tx, { studentId, adminId, value }) {
  await tx.run(
    `UPDATE video_call_exams SET status = 'cancelled' WHERE student_id = ? AND status IN ('scheduled', 'open')`,
    [studentId]
  );
  await tx.run(
    'INSERT INTO video_call_exams (student_id, scheduled_for, auditor, status, created_by) VALUES (?, ?, ?, ?, ?)',
    [studentId, value.scheduledFor, value.auditor, 'scheduled', adminId]
  );
  await logAdminAction({
    adminId, action: 'student.video_call_scheduled', targetType: 'student', targetId: studentId,
    details: { scheduledFor: value.scheduledFor, auditor: value.auditor },
  }, tx);
}

/** Abre el examen durante la llamada. Devuelve false si no hay una videollamada programada. */
export async function openVideoCall(tx, { studentId, adminId, now = new Date() }) {
  const current = await tx.get(
    `SELECT id, auditor FROM video_call_exams WHERE student_id = ? AND status IN ('scheduled', 'open') ORDER BY id DESC LIMIT 1`,
    [studentId]
  );
  if (!current) return false;
  await tx.run(`UPDATE video_call_exams SET status = 'open', opened_at = ? WHERE id = ?`, [now.toISOString(), current.id]);
  await logAdminAction({
    adminId, action: 'student.video_call_opened', targetType: 'student', targetId: studentId,
    details: { videoCallExamId: Number(current.id), auditor: current.auditor },
  }, tx);
  return true;
}

/**
 * Al empezar el examen: usa la videollamada abierta (dentro de su ventana) y devuelve su id, o
 * null si no hay una abierta.
 */
export async function useOpenVideoCall(tx, studentId, now = new Date()) {
  const row = await tx.get(
    `SELECT id, opened_at FROM video_call_exams WHERE student_id = ? AND status = 'open' ORDER BY id DESC LIMIT 1`,
    [studentId]
  );
  if (!row?.opened_at) return null;
  const openedAt = Date.parse(toIso(row.opened_at));
  if (Number.isNaN(openedAt) || openedAt + VIDEO_CALL_OPEN_MINUTES * 60000 <= now.getTime()) return null;
  await tx.run(`UPDATE video_call_exams SET status = 'used', used_at = ? WHERE id = ?`, [now.toISOString(), row.id]);
  return Number(row.id);
}
