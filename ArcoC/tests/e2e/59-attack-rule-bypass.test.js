// ATAQUE — Saltarse las reglas llamando a la API directamente, en el orden que quiera el atacante.
// La interfaz nunca ofrece estos caminos; un estudiante con la consola del navegador sí. Después de
// cada intento se comprueba que el estado no cambió (avance, saldo, intentos), no solo el código HTTP.
import crypto from 'crypto';
import { test, expect } from '@playwright/test';
import { API, newApiContext, uniqueSuffix } from '../helpers/adminHelper.js';
import { PERFECT_RESULT } from '../helpers/simulatorHelper.js';

function loginKey() {
  for (;;) {
    const k = crypto.randomBytes(12).toString('base64url');
    if (/[A-Za-z]/.test(k) && /\d/.test(k)) return k;
  }
}

async function student(prefix, resetOptions = {}) {
  const email = `${prefix}_${uniqueSuffix()}@test.com`;
  const key = loginKey();
  const ctx = await newApiContext();
  expect((await ctx.post(`${API}/test-reset`, { data: { email, password: key, ...resetOptions } })).ok()).toBeTruthy();
  expect((await ctx.post(`${API}/login`, { data: { email, password: key } })).status()).toBe(200);
  return ctx;
}

/** Huella del estado del estudiante: si un ataque cambia algo, cambia la huella. */
async function snapshot(ctx) {
  const me = await (await ctx.get(`${API}/student/me`)).json();
  return JSON.stringify({
    points: me.reservePoints,
    attempts: me.exam?.attemptsUsed,
    score: me.examScore,
    completed: (me.completedModules || []).slice().sort(),
  });
}

test.describe('Ataque: saltarse las reglas por la API', () => {
  test('Finalizar pasos fuera de orden o sin jugar no cambia el avance', async () => {
    const ctx = await student('salto_avance');
    try {
      const before = await snapshot(ctx);
      const attempts = [
        ['minijuego sin partida', 'm1_s1'],
        ['video siguiente sin el anterior', 'm1_v2'],
        ['módulo 2 sin el 1', 'm2_v1'],
        ['último paso', 'm5_s3'],
        ['examen como paso', 'exam'],
      ];
      for (const [label, step] of attempts) {
        const res = await ctx.post(`${API}/progress/${step}`);
        expect([400, 403, 404], `${label} → ${res.status()}`).toContain(res.status());
      }
      for (const step of ['m9_v9', 'm1_v1;DROP', '../m1_v1', 'M1_V1']) {
        const res = await ctx.post(`${API}/progress/${encodeURIComponent(step)}`);
        expect(res.status(), step).toBeGreaterThanOrEqual(400);
        expect(res.status(), step).toBeLessThan(500);
      }
      expect(await snapshot(ctx)).toBe(before);
    } finally {
      await ctx.dispose();
    }
  });

  test('Partidas: paso no alcanzado, fase cambiada, puntaje imposible y reenvío con otro puntaje', async () => {
    const ctx = await student('salto_partida', { reserve_points: 0 });
    try {
      // Paso no alcanzado
      expect((await ctx.post(`${API}/simulator/attempts`, { data: { stepId: 'm1_s2' } })).status()).toBe(403);

      await ctx.post(`${API}/progress/m1_v1`);
      const attempt = await (await ctx.post(`${API}/simulator/attempts`, { data: { stepId: 'm1_s1' } })).json();
      const url = `${API}/simulator/attempts/${attempt.attemptId}/result`;
      const before = await snapshot(ctx);

      const bad = [
        ['fase de otro paso', { ...PERFECT_RESULT, phase: attempt.phase + 1 }],
        ['puntaje mayor al máximo', { ...PERFECT_RESULT, phase: attempt.phase, score: 101, maxScore: 100 }],
        ['puntaje negativo', { ...PERFECT_RESULT, phase: attempt.phase, score: -5 }],
        ['aprobado con 0', { ...PERFECT_RESULT, phase: attempt.phase, score: 0, passed: true }],
        ['tiempo negativo', { ...PERFECT_RESULT, phase: attempt.phase, timeSeconds: -10 }],
        ['errores negativos', { ...PERFECT_RESULT, phase: attempt.phase, errorCount: -3 }],
      ];
      for (const [label, data] of bad) {
        const res = await ctx.post(url, { data });
        // «aprobado con 0» es contradictorio: aceptarlo como aprobado sería un hallazgo
        if (label === 'aprobado con 0' && res.ok()) {
          const body = await res.json();
          expect(body.pointsAwarded ?? 0, 'un 0/100 no debe sumar puntos aunque diga passed').toBe(0);
          continue;
        }
        expect([400, 422], `${label} → ${res.status()}`).toContain(res.status());
      }
      expect(await snapshot(ctx)).toBe(before);

      // Resultado válido y luego el mismo intento con un puntaje distinto: no se reescribe
      const ok = await ctx.post(url, { data: { ...PERFECT_RESULT, phase: attempt.phase, score: 40, passed: false } });
      expect(ok.status(), 'el resultado legítimo de 40/100 se acepta').toBe(200);
      const afterFirst = await snapshot(ctx);
      const rewrite = await ctx.post(url, { data: { ...PERFECT_RESULT, phase: attempt.phase } });
      expect(rewrite.status()).toBeLessThan(500);
      expect(await snapshot(ctx), 'reenviar el intento con 100 no debe cambiar el saldo ni el avance').toBe(afterFirst);
    } finally {
      await ctx.dispose();
    }
  });

  test('Examen: enviar sin empezar, preguntas ajenas, respuestas parciales o repetidas', async () => {
    const ctx = await student('salto_examen', { complete_course: true });
    try {
      // Sin intento abierto: se rechaza (400 por las respuestas o 409 por no haber intento)
      expect([400, 409]).toContain((await ctx.post(`${API}/submit-exam`, { data: { answers: [{ question_id: 1, answer: 'a' }] } })).status());
      expect((await ctx.post(`${API}/use-wildcard`, { data: { question_id: 1 } })).status()).toBeGreaterThanOrEqual(400);

      expect((await ctx.post(`${API}/start-exam`)).status()).toBe(200);
      const questions = await (await ctx.get(`${API}/questions`)).json();
      const ids = questions.map((q) => q.id);
      const foreign = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15].filter((id) => !ids.includes(id)).slice(0, ids.length);
      // Abrir el intento sí lo gasta; desde aquí ningún envío inválido debe cambiar nada
      const before = await snapshot(ctx);

      const bad = [
        ['solo la mitad', questions.slice(0, Math.ceil(questions.length / 2)).map((q) => ({ question_id: q.id, answer: 'a' }))],
        ['preguntas de otro intento', foreign.map((id) => ({ question_id: id, answer: 'a' }))],
        ['la misma pregunta repetida', ids.map(() => ({ question_id: ids[0], answer: 'a' }))],
        ['respuesta fuera de a–d', ids.map((id) => ({ question_id: id, answer: 'e' }))],
        ['una de más', [...ids.map((id) => ({ question_id: id, answer: 'a' })), { question_id: foreign[0] ?? 99999, answer: 'a' }]],
      ];
      for (const [label, answers] of bad) {
        const res = await ctx.post(`${API}/submit-exam`, { data: { answers } });
        expect(res.status(), `${label} → ${res.status()}`).toBe(400);
      }
      expect(await snapshot(ctx), 'ningún envío inválido gasta un intento ni pone nota').toBe(before);

      // El comodín sobre una pregunta que no es del intento no cobra
      const foreignWildcard = await ctx.post(`${API}/use-wildcard`, { data: { question_id: foreign[0] ?? 99999 } });
      expect(foreignWildcard.status()).toBeGreaterThanOrEqual(400);
      expect(await snapshot(ctx)).toBe(before);
    } finally {
      await ctx.dispose();
    }
  });

  test('Posición de video imposible: negativa, enorme, de un video ajeno o de un minijuego', async () => {
    const ctx = await student('salto_video');
    try {
      await ctx.post(`${API}/progress/m1_v1/start`);
      for (const [step, positionSeconds] of [['m1_v1', -50], ['m1_v1', 1e9], ['m1_v1', 'NaN'], ['m1_s1', 30], ['m9_v9', 30]]) {
        const res = await ctx.post(`${API}/progress/${step}/position`, { data: { positionSeconds } });
        expect(res.status(), `${step} ${positionSeconds} → ${res.status()}`).toBeLessThan(500);
        if (res.ok()) {
          const saved = await (await ctx.get(`${API}/progress/${step}/position`)).json();
          const value = saved.positionSeconds ?? saved.position ?? 0;
          expect(value, `${step} guardó ${value}`).toBeGreaterThanOrEqual(0);
          expect(value, `${step} guardó ${value}`).toBeLessThan(1e6);
        }
      }
    } finally {
      await ctx.dispose();
    }
  });
});
