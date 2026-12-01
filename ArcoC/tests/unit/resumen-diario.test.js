// Resumen diario para el admin (services/adminDigest.js): configuración, líneas y correo.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import {
  buildDigestEmail, claimIsStale, digestAttentionCount, digestConfig, digestLines, localDay, localHour, ALERT_NAMES,
} from '../../server/services/adminDigest.js';

const empty = {
  day: '2026-12-01',
  alerts: { pending: 0, postponed: 0, new: 0, byCode: {} },
  supportCases: { open: 0, new: 0, oldestOpenAt: null },
  videoCalls: { today: [], overdue: 0 },
  practicalPending: 0,
  failedEmails: 0,
  lastDay: { examsPassed: 0, practicalsRecorded: 0 },
};

test('configuración: activo a las 7 por defecto; hora y correos se validan', () => {
  assert.deepEqual(digestConfig({}), { enabled: true, hour: 7, emails: [] });
  assert.equal(digestConfig({ ADMIN_DIGEST_ENABLED: '0' }).enabled, false);
  assert.equal(digestConfig({ ADMIN_DIGEST_HOUR: '0' }).hour, 0);
  assert.equal(digestConfig({ ADMIN_DIGEST_HOUR: '25' }).hour, 7);
  assert.equal(digestConfig({ ADMIN_DIGEST_HOUR: 'abc' }).hour, 7);
  assert.deepEqual(digestConfig({ ADMIN_DIGEST_EMAILS: 'A@x.co, no-es-correo, a@x.co,b@y.org' }).emails, ['a@x.co', 'b@y.org']);
});

test('día y hora en la zona de la aplicación (Bogotá, UTC-5)', () => {
  const lateUtc = new Date('2026-12-02T03:30:00Z');
  assert.equal(localDay(lateUtc, 'America/Bogota'), '2026-12-01');
  assert.equal(localHour(lateUtc, 'America/Bogota'), 22);
  assert.equal(localHour(new Date('2026-12-01T05:00:00Z'), 'America/Bogota'), 0);
});

test('sin pendientes: cero y sin líneas', () => {
  assert.equal(digestAttentionCount(empty), 0);
  assert.deepEqual(digestLines(empty), []);
  assert.match(buildDigestEmail(empty).subject, /sin pendientes/);
});

test('las líneas van por urgencia y el correo escapa los nombres', () => {
  const data = {
    ...empty,
    alerts: { pending: 3, postponed: 1, new: 1, byCode: { inactive: 2, video_call_pending: 1 } },
    supportCases: { open: 2, new: 0, oldestOpenAt: '2026-11-20T15:00:00.000Z' },
    videoCalls: { today: [{ studentId: 9, name: 'Ana <b>', scheduledFor: '2026-12-01T15:00:00.000Z', auditor: 'Dr. Ruiz' }], overdue: 1 },
    practicalPending: 1,
    failedEmails: 2,
  };
  assert.equal(digestAttentionCount(data), 3 + 2 + 1 + 1 + 1 + 2);
  const lines = digestLines(data, ALERT_NAMES);
  assert.deepEqual(lines.map((l) => l.key), ['video_call_today', 'video_call_overdue', 'alerts', 'support_cases', 'practical', 'failed_emails']);
  assert.match(lines[0].text, /hoy a las 10:00: Ana <b> \(auditor: Dr\. Ruiz\)/);
  assert.match(lines[2].text, /3 alertas pendientes \(1 nueva desde ayer\) — Inactivo: 2 · Videollamada por programar: 1/);
  assert.match(lines[3].text, /el más antiguo es del 20\/11\/2026/);
  assert.match(lines[4].text, /^1 estudiante aprobó el examen y espera/);

  const email = buildDigestEmail(data);
  assert.match(email.subject, /01\/12\/2026 · 10 pendientes/);
  assert.ok(email.html.includes('Ana &lt;b&gt;'));
  assert.ok(!email.html.includes('Ana <b>'));
  assert.match(email.text, /- Videollamada hoy a las 10:00/);
});

test('una reserva sin terminar vence a los 30 minutos', () => {
  const now = new Date('2026-12-01T12:00:00Z');
  assert.equal(claimIsStale('2026-12-01T11:45:00.000Z', now), false);
  assert.equal(claimIsStale('2026-12-01T11:29:00.000Z', now), true);
  assert.equal(claimIsStale(null, now), true);
});
