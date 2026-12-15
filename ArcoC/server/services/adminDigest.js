import crypto from 'crypto';
import { all, get, run } from '../config/db.js';
import { appUrl } from '../config/appUrls.js';
import { queueEmail } from './mailer.js';
import { formatDate } from './access.js';
import { inboxSummary, syncAlertInbox } from './alertInbox.js';
import { toIso } from './progressTracking.js';
import { PRACTICAL_RESULTS } from './practicalAssessment.js';
import { realStudentsOnly } from './testStudents.js';

/**
 * Resumen diario para el admin (2026-12-01). Cada mañana llega un correo con lo que necesita
 * atención: alertas en la bandeja, casos abiertos, videollamadas de hoy o con el plazo vencido,
 * prácticas presenciales por registrar y correos que no salieron. Solo resume: no decide nada ni
 * escribe a los estudiantes.
 *
 *   ADMIN_DIGEST_ENABLED  0 lo apaga (por defecto activo)
 *   ADMIN_DIGEST_HOUR     hora local (APP_TIMEZONE) desde la que se envía; por defecto 7
 *   ADMIN_DIGEST_EMAILS   destinatarios separados por comas; por defecto, las cuentas de admin activas
 *
 * Un día con todo en cero no se envía. La tabla admin_digests guarda un registro por día: el
 * resumen sale una sola vez aunque el servidor se reinicie o corran varias instancias.
 */

const DAY_MS = 86400000;
export const DIGEST_CHECK_INTERVAL_MS = 15 * 60 * 1000;
const EMAIL_PATTERN = /^[^\s@]+@[^\s@]+\.[^\s@]+$/;

const timeZone = () => process.env.APP_TIMEZONE || 'America/Bogota';

/** Día 'AAAA-MM-DD' de `date` en la zona horaria de la aplicación. */
export function localDay(date = new Date(), tz = timeZone()) {
  return new Intl.DateTimeFormat('en-CA', { timeZone: tz, year: 'numeric', month: '2-digit', day: '2-digit' }).format(date);
}

/** Hora (0-23) de `date` en la zona horaria de la aplicación. */
export function localHour(date = new Date(), tz = timeZone()) {
  const hour = Number(new Intl.DateTimeFormat('en-US', { timeZone: tz, hour: 'numeric', hourCycle: 'h23' }).format(date));
  return hour % 24;
}

/** Hora local 'HH:MM' de un instante ISO. */
function localTime(iso, tz = timeZone()) {
  return new Intl.DateTimeFormat('es-CO', { timeZone: tz, hour: '2-digit', minute: '2-digit', hourCycle: 'h23' }).format(new Date(iso));
}

export function digestConfig(env = process.env) {
  const enabled = !['0', 'false', 'no'].includes(String(env.ADMIN_DIGEST_ENABLED ?? '').trim().toLowerCase());
  const rawHour = String(env.ADMIN_DIGEST_HOUR ?? '').trim();
  const hour = rawHour === '' ? 7 : Number(rawHour);
  const emails = String(env.ADMIN_DIGEST_EMAILS || '')
    .split(',')
    .map((e) => e.trim().toLowerCase())
    .filter((e) => EMAIL_PATTERN.test(e));
  return {
    enabled,
    hour: Number.isInteger(hour) && hour >= 0 && hour <= 23 ? hour : 7,
    emails: [...new Set(emails)],
  };
}

/** Destinatarios: ADMIN_DIGEST_EMAILS o, sin ella, el correo de cada cuenta de admin activa. */
export async function digestRecipients(env = process.env, db = { all }) {
  const { emails } = digestConfig(env);
  if (emails.length) return emails;
  const rows = await db.all(
    `SELECT email FROM students WHERE role = 'admin' AND COALESCE(is_active, 1) = 1 AND email IS NOT NULL ORDER BY id ASC`
  );
  return [...new Set(rows.map((r) => String(r.email).trim().toLowerCase()).filter((e) => EMAIL_PATTERN.test(e)))];
}

// Estudiantes reales: ni admins, ni de prueba, ni anonimizados
const REAL_STUDENT = `s.role = 'student' AND ${realStudentsOnly('s')} AND s.anonymized_at IS NULL`;

/**
 * Reúne lo que necesita atención el día `day` (por defecto, hoy en APP_TIMEZONE). Revisa antes la
 * bandeja de alertas, con la hora real, para que los números coincidan con el panel.
 */
export async function collectDigest({ now = new Date(), day = localDay(now) } = {}) {
  const since = now.getTime() - DAY_MS;
  const recent = (value) => {
    const iso = toIso(value);
    return iso !== null && Date.parse(iso) >= since;
  };

  await syncAlertInbox();
  const inbox = await inboxSummary();
  const newAlerts = await get(
    `SELECT COUNT(*) AS n FROM alert_inbox WHERE status = 'pending' AND first_seen_at >= ?`,
    [new Date(since).toISOString()]
  );
  const overdueVideoCalls = (await all(
    `SELECT e.details FROM alert_inbox e JOIN students s ON s.id = e.student_id
      WHERE e.alert_code = 'video_call_pending' AND e.status IN ('pending', 'postponed') AND ${REAL_STUDENT}`
  )).filter((r) => {
    try {
      const details = JSON.parse(r.details);
      // «Venció hoy» llega con daysLeft 0 y overdue true
      return details?.overdue === true || Number(details?.daysLeft) < 0;
    } catch {
      return false;
    }
  }).length;

  const openCases = await all(
    `SELECT c.created_at FROM support_cases c JOIN students s ON s.id = c.student_id
      WHERE c.status = 'open' AND ${realStudentsOnly('s')}`
  );
  const openCaseDates = openCases.map((c) => toIso(c.created_at)).filter(Boolean).sort();

  const calls = await all(
    `SELECT v.student_id, v.scheduled_for, v.auditor, v.status, s.name
       FROM video_call_exams v JOIN students s ON s.id = v.student_id
      WHERE v.status IN ('scheduled', 'open') AND ${REAL_STUDENT}
      ORDER BY v.scheduled_for ASC`
  );
  const todayCalls = calls
    .map((c) => ({ studentId: Number(c.student_id), name: c.name, scheduledFor: toIso(c.scheduled_for), auditor: c.auditor }))
    .filter((c) => c.scheduledFor && localDay(new Date(c.scheduledFor)) === day);

  const practical = await get(
    `SELECT COUNT(*) AS n FROM students s
       JOIN course_progress cp ON cp.student_id = s.id AND cp.module_id = 'exam' AND cp.status = 'completed'
      WHERE ${REAL_STUDENT} AND COALESCE(s.is_active, 1) = 1
        AND COALESCE((SELECT p.result FROM practical_assessments p WHERE p.student_id = s.id ORDER BY p.id DESC LIMIT 1), '') <> ?`,
    [PRACTICAL_RESULTS.APPROVED]
  );

  const failedEmails = await get(
    `SELECT COUNT(*) AS n FROM email_logs WHERE status = 'failed' AND payload_encrypted IS NOT NULL`
  );

  const passedRows = await all(
    `SELECT cp.completed_at FROM course_progress cp JOIN students s ON s.id = cp.student_id
      WHERE cp.module_id = 'exam' AND cp.status = 'completed' AND ${REAL_STUDENT}`
  );
  const practicalRows = await all(
    `SELECT p.created_at, p.result FROM practical_assessments p JOIN students s ON s.id = p.student_id WHERE ${REAL_STUDENT}`
  );

  return {
    day,
    generatedAt: now.toISOString(),
    alerts: {
      pending: inbox.pending,
      postponed: inbox.postponed,
      new: Number(newAlerts?.n) || 0,
      byCode: inbox.byCode,
    },
    supportCases: {
      open: openCases.length,
      new: openCases.filter((c) => recent(c.created_at)).length,
      oldestOpenAt: openCaseDates[0] || null,
    },
    videoCalls: { today: todayCalls, overdue: overdueVideoCalls },
    practicalPending: Number(practical?.n) || 0,
    failedEmails: Number(failedEmails?.n) || 0,
    lastDay: {
      examsPassed: passedRows.filter((r) => recent(r.completed_at)).length,
      practicalsRecorded: practicalRows.filter((r) => recent(r.created_at)).length,
    },
  };
}

/** Cuántas cosas piden atención (lo que decide si el resumen se envía). */
export function digestAttentionCount(data) {
  return data.alerts.pending + data.supportCases.open + data.videoCalls.today.length + data.videoCalls.overdue
    + data.practicalPending + data.failedEmails;
}

function escapeHtml(value) {
  return String(value ?? '').replace(/[&<>"']/g, (ch) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[ch]));
}

const plural = (n, one, many) => `${n} ${n === 1 ? one : many}`;

/** Líneas del resumen: [{ key, text }] con lo que pide atención, en orden de urgencia. */
export function digestLines(data, labels = {}) {
  const lines = [];
  for (const call of data.videoCalls.today) {
    lines.push({ key: 'video_call_today', text: `Videollamada hoy a las ${localTime(call.scheduledFor)}: ${call.name} (auditor: ${call.auditor})` });
  }
  if (data.videoCalls.overdue) {
    lines.push({ key: 'video_call_overdue', text: `${plural(data.videoCalls.overdue, 'videollamada', 'videollamadas')} con el plazo de 20 días hábiles vencido sin programar` });
  }
  if (data.alerts.pending) {
    const detail = Object.entries(data.alerts.byCode)
      .sort((a, b) => b[1] - a[1])
      .map(([code, n]) => `${labels[code] || code}: ${n}`)
      .join(' · ');
    const fresh = data.alerts.new ? ` (${plural(data.alerts.new, 'nueva', 'nuevas')} desde ayer)` : '';
    lines.push({ key: 'alerts', text: `${plural(data.alerts.pending, 'alerta pendiente', 'alertas pendientes')}${fresh}${detail ? ` — ${detail}` : ''}` });
  }
  if (data.supportCases.open) {
    const fresh = data.supportCases.new ? ` (${plural(data.supportCases.new, 'nuevo', 'nuevos')} desde ayer)` : '';
    const oldest = data.supportCases.oldestOpenAt ? `; el más antiguo es del ${formatDate(localDay(new Date(data.supportCases.oldestOpenAt)))}` : '';
    lines.push({ key: 'support_cases', text: `${plural(data.supportCases.open, 'caso reportado abierto', 'casos reportados abiertos')}${fresh}${oldest}` });
  }
  if (data.practicalPending) {
    lines.push({ key: 'practical', text: `${plural(data.practicalPending, 'estudiante aprobó', 'estudiantes aprobaron')} el examen y ${data.practicalPending === 1 ? 'espera' : 'esperan'} el registro de la práctica presencial para su constancia` });
  }
  if (data.failedEmails) {
    lines.push({ key: 'failed_emails', text: `${plural(data.failedEmails, 'correo no salió', 'correos no salieron')} y se ${data.failedEmails === 1 ? 'puede' : 'pueden'} reintentar desde la bitácora de correos` });
  }
  return lines;
}

// Nombres de las alertas en el correo (los mismos del panel: client/.../adminLabels.js)
export const ALERT_NAMES = Object.freeze({
  not_activated: 'Sin activar',
  inactive: 'Inactivo',
  behind_schedule: 'Atrasado',
  cohort_closing: 'Cierre cercano',
  minigame_struggling: 'Minijuego no aprobado',
  exam_exhausted: 'Sin intentos de examen',
  video_call_pending: 'Videollamada por programar',
});

/** Correo del resumen: { subject, html, text }. */
export function buildDigestEmail(data) {
  const lines = digestLines(data, ALERT_NAMES);
  const count = digestAttentionCount(data);
  const subject = `Resumen diario de C-Arm Master · ${formatDate(data.day)} · ${count === 0 ? 'sin pendientes' : plural(count, 'pendiente', 'pendientes')}`;
  const panelUrl = appUrl('/admin');
  const activity = `En las últimas 24 horas: ${plural(data.lastDay.examsPassed, 'examen aprobado', 'exámenes aprobados')} y ${plural(data.lastDay.practicalsRecorded, 'práctica registrada', 'prácticas registradas')}.`;

  const items = lines.length
    ? lines.map((l) => `<li style="margin-bottom: 10px;" data-line="${l.key}">${escapeHtml(l.text)}</li>`).join('')
    : '<li>No hay nada pendiente.</li>';
  const html = `<!DOCTYPE html>
<html lang="es">
<head><meta charset="utf-8"><title>${escapeHtml(subject)}</title></head>
<body style="font-family: -apple-system, 'Segoe UI', Roboto, Helvetica, Arial, sans-serif; background: #050814; color: #f1f5f9; margin: 0; padding: 24px;">
  <div style="max-width: 650px; margin: 0 auto; background: #0b1120; border: 1px solid rgba(0, 240, 255, 0.3); border-radius: 12px; padding: 32px;">
    <div style="font-size: 22px; font-weight: bold; color: #00f0ff;">🏥 C-Arm Master · Resumen diario</div>
    <div style="color: #94a3b8; font-size: 14px; margin: 6px 0 24px;">${escapeHtml(formatDate(data.day))}</div>
    <div style="font-size: 15px; line-height: 1.6; color: #cbd5e1;">
      <p style="margin-top: 0;"><strong>Lo que necesita atención hoy</strong></p>
      <ul style="padding-left: 20px;">${items}</ul>
      <p style="color: #94a3b8; font-size: 14px;">${escapeHtml(activity)}</p>
      <a href="${escapeHtml(panelUrl)}" style="display: block; text-align: center; background: #00f0ff; color: #050814; font-weight: bold; text-decoration: none; padding: 14px 28px; border-radius: 8px; margin: 28px 0;">Abrir el panel</a>
      <p style="font-size: 12px; color: #94a3b8;">Correo automático para la administración. Solo resume: nada se envía a los estudiantes sin tu decisión. Se configura con ADMIN_DIGEST_ENABLED, ADMIN_DIGEST_HOUR y ADMIN_DIGEST_EMAILS.</p>
    </div>
  </div>
</body>
</html>`;
  const text = [
    `RESUMEN DIARIO DE C-ARM MASTER · ${formatDate(data.day)}`,
    '',
    'LO QUE NECESITA ATENCIÓN HOY',
    ...(lines.length ? lines.map((l) => `- ${l.text}`) : ['- No hay nada pendiente.']),
    '',
    activity,
    '',
    `Abrir el panel: ${panelUrl}`,
  ].join('\n');
  return { subject, html, text };
}

// Una reserva sin terminar después de este tiempo es de un proceso que se cortó: se puede retomar
export const DIGEST_STALE_CLAIM_MS = 30 * 60 * 1000;

export function claimIsStale(claimedAt, now = new Date()) {
  const iso = toIso(claimedAt);
  return iso === null || now.getTime() - Date.parse(iso) > DIGEST_STALE_CLAIM_MS;
}

function parseList(text) {
  try {
    const value = JSON.parse(text || '[]');
    return Array.isArray(value) ? value : [];
  } catch {
    return [];
  }
}

/**
 * Envía el resumen del día `day` si no salió ya. Reserva el día en admin_digests antes de encolar
 * los correos, así dos instancias o un reinicio no lo duplican. Si un intento falla, libera la
 * reserva; si el proceso se corta, la reserva vence a los 30 minutos. En ambos casos la siguiente
 * revisión lo retoma y no vuelve a encolar a quien ya lo recibió (queued_to). Devuelve { status, ... }:
 *   already_done    ya había un registro para ese día
 *   nothing         todo estaba en cero: no se envió
 *   no_recipients   no hay a quién enviarlo
 *   sent            encolado para `recipients` destinatarios
 */
export async function runDailyDigest({ now = new Date(), day = localDay(now), env = process.env, failAfterQueued = null } = {}) {
  const existing = await get('SELECT status, claim_token, created_at FROM admin_digests WHERE digest_date = ?', [day]);
  if (existing && existing.status !== 'running') return { status: 'already_done', day, previous: existing.status };
  // Otra instancia lo está preparando ahora mismo
  if (existing && existing.claim_token && !claimIsStale(existing.created_at, now)) {
    return { status: 'already_done', day, previous: 'running' };
  }

  const claim = crypto.randomBytes(12).toString('hex');
  if (!existing) {
    await run(
      `INSERT INTO admin_digests (digest_date, status, claim_token, created_at) VALUES (?, 'running', ?, ?)
       ON CONFLICT (digest_date) DO NOTHING`,
      [day, claim, now.toISOString()]
    );
  } else {
    // Retoma un intento que falló (reserva liberada) o que se cortó sin terminar (reserva vieja)
    await run(
      `UPDATE admin_digests SET claim_token = ?, created_at = ?
        WHERE digest_date = ? AND status = 'running' AND COALESCE(claim_token, '') = ?`,
      [claim, now.toISOString(), day, existing.claim_token || '']
    );
  }
  const mine = await get('SELECT claim_token, queued_to FROM admin_digests WHERE digest_date = ?', [day]);
  if (mine?.claim_token !== claim) return { status: 'already_done', day };
  // Destinatarios que ya recibieron el resumen de este día en un intento anterior
  const queuedTo = new Set(parseList(mine.queued_to));

  try {
    const data = await collectDigest({ now, day });
    const attention = digestAttentionCount(data);
    const recipients = await digestRecipients(env);
    let status = 'sent';
    if (attention === 0) status = 'nothing';
    else if (recipients.length === 0) status = 'no_recipients';

    if (status === 'sent') {
      const email = buildDigestEmail(data);
      for (const to of recipients) {
        if (queuedTo.has(to)) continue;
        if (failAfterQueued !== null && queuedTo.size >= failAfterQueued) throw new Error('Fallo simulado al encolar el resumen.');
        await queueEmail({ to, subject: email.subject, html: email.html, text: email.text, template: 'admin_digest' });
        queuedTo.add(to);
        await run('UPDATE admin_digests SET queued_to = ? WHERE digest_date = ? AND claim_token = ?', [JSON.stringify([...queuedTo]), day, claim]);
      }
    }
    await run(
      'UPDATE admin_digests SET status = ?, recipients = ?, attention = ?, summary = ? WHERE digest_date = ?',
      [status, status === 'sent' ? recipients.length : 0, attention, JSON.stringify(data), day]
    );
    return { status, day, attention, recipients: status === 'sent' ? recipients.length : 0, data };
  } catch (err) {
    // Libera la reserva (sin borrar a quién ya se encoló) para que la próxima revisión lo retome
    await run('UPDATE admin_digests SET claim_token = NULL WHERE digest_date = ? AND claim_token = ?', [day, claim]);
    throw err;
  }
}

/** Últimos resúmenes registrados (para el panel). */
export async function recentDigests(limit = 7) {
  const rows = await all(
    `SELECT digest_date, status, recipients, attention, created_at FROM admin_digests
      WHERE status <> 'running' ORDER BY digest_date DESC LIMIT ?`,
    [limit]
  );
  return rows.map((r) => ({
    day: r.digest_date,
    status: r.status,
    recipients: Number(r.recipients) || 0,
    attention: Number(r.attention) || 0,
    createdAt: toIso(r.created_at),
  }));
}

let digestTimer = null;

/** Revisa cada 15 minutos si ya es la hora del resumen de hoy y, si no salió, lo envía. */
export function startDigestJob(env = process.env) {
  const config = digestConfig(env);
  if (!config.enabled) {
    console.log('📬 Resumen diario para el admin: desactivado (ADMIN_DIGEST_ENABLED=0).');
    return;
  }
  const tick = () => {
    const now = new Date();
    if (localHour(now) < config.hour) return;
    runDailyDigest({ now, env })
      .then((r) => {
        if (r.status === 'sent') console.log(`📬 Resumen diario ${r.day}: ${r.attention} pendiente(s), enviado a ${r.recipients} destinatario(s).`);
        else if (r.status === 'no_recipients') console.warn(`⚠️  Resumen diario ${r.day}: no hay destinatarios (define ADMIN_DIGEST_EMAILS o el correo del admin).`);
      })
      .catch((err) => console.error('Error preparando el resumen diario:', err));
  };
  tick();
  digestTimer = setInterval(tick, DIGEST_CHECK_INTERVAL_MS);
  digestTimer.unref?.();
}

export function stopDigestJob() {
  if (digestTimer) clearInterval(digestTimer);
  digestTimer = null;
}
