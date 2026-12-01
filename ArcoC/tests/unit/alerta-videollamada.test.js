// Alerta «Videollamada por programar» (computeAlerts): los días del plazo no se redondean hacia abajo.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { computeAlerts } from '../../server/services/progressTracking.js';

const DAY = 86400000;
const now = new Date('2026-12-10T12:00:00Z');
const base = {
  certified: false, isActive: true, activated: true, accessState: 'open', lastActivityAt: now.toISOString(),
  percent: 50, minigames: {}, completed: new Set(), examAttemptsUsed: 0, examMaxAttempts: 3,
};
const alertFor = (msLeft) => computeAlerts({
  ...base, videoCallDeadline: new Date(now.getTime() + msLeft).toISOString(), videoCallHandled: false,
}, now).find((a) => a.code === 'video_call_pending');

test('con casi 8 días por delante todavía no avisa; con 6,5 dice 7', () => {
  assert.equal(alertFor(7.9 * DAY), undefined);
  assert.match(alertFor(6.5 * DAY).label, /vence en 7 día/);
  assert.match(alertFor(1 * 3600000).label, /vence en 1 día/);
});

test('recién vencido dice «hoy»; después, los días completos', () => {
  const justPassed = alertFor(-3600000);
  assert.match(justPassed.label, /venció hoy/);
  assert.equal(justPassed.overdue, true);
  assert.match(alertFor(-1.5 * DAY).label, /venció hace 1 día/);
  assert.match(alertFor(-3 * DAY - 1000).label, /venció hace 3 día/);
});

test('programada o presentada, no avisa', () => {
  const deadline = new Date(now.getTime() + 2 * DAY).toISOString();
  assert.equal(computeAlerts({ ...base, videoCallDeadline: deadline, videoCallHandled: true }, now)
    .some((a) => a.code === 'video_call_pending'), false);
});
