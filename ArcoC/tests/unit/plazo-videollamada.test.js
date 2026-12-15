import { test } from 'node:test';
import assert from 'node:assert/strict';
import { addBusinessDays, videoCallDeadline, VIDEO_CALL_DEADLINE_BUSINESS_DAYS } from '../../server/services/videoCallExam.js';

// Plazo de la videollamada: 20 días hábiles (lunes a viernes, hora de Colombia) desde la solicitud
const DAY = 86400000;

test('el plazo es de 20 días hábiles', () => {
  assert.equal(VIDEO_CALL_DEADLINE_BUSINESS_DAYS, 20);
});

test('un lunes más 20 días hábiles es el lunes cuatro semanas después, a la misma hora', () => {
  const monday = Date.parse('2026-12-07T15:00:00.000Z'); // lunes 10:00 en Colombia
  assert.equal(addBusinessDays(monday, 20) - monday, 28 * DAY);
  assert.equal(videoCallDeadline('2026-12-07T15:00:00.000Z'), '2027-01-04T15:00:00.000Z');
});

test('una solicitud del sábado empieza a contar el lunes', () => {
  const saturday = Date.parse('2026-12-12T15:00:00.000Z');
  // 1 día hábil desde el sábado = lunes
  assert.equal(new Date(addBusinessDays(saturday, 1)).toISOString(), '2026-12-14T15:00:00.000Z');
  // 20 hábiles desde el sábado = viernes de la cuarta semana
  assert.equal(new Date(addBusinessDays(saturday, 20)).toISOString(), '2027-01-08T15:00:00.000Z');
});

test('el fin de semana se cuenta en la hora de Colombia, no en UTC', () => {
  // Viernes 21:00 en Colombia = sábado 02:00 UTC: el día siguiente hábil es el lunes
  const fridayNight = Date.parse('2026-12-12T02:00:00.000Z');
  assert.equal(new Date(addBusinessDays(fridayNight, 1)).toISOString(), '2026-12-15T02:00:00.000Z');
});

test('sin solicitud o con una fecha inválida no hay plazo', () => {
  assert.equal(videoCallDeadline(null), null);
  assert.equal(videoCallDeadline('no es fecha'), null);
});
