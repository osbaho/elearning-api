import crypto from 'crypto';
import { test, expect } from '@playwright/test';
import { API, newApiContext, uniqueSuffix } from '../helpers/adminHelper.js';
import { WILDCARD_COST } from '../../server/config/examRules.js';

/**
 * Auditoría 2026-11-30, S-06: el comodín 50/50 cobra una sola vez por pregunta (repetirlo devuelve
 * las mismas opciones), sus usos se restauran al recargar y el saldo nunca queda negativo.
 */
function generatedLoginKey() {
  for (;;) {
    const candidate = crypto.randomBytes(12).toString('base64url');
    if (/[A-Za-z]/.test(candidate) && /\d/.test(candidate)) return candidate;
  }
}

async function studentWithOpenAttempt(reservePoints) {
  const email = `comodin_${uniqueSuffix()}@test.com`;
  const key = generatedLoginKey();
  const ctx = await newApiContext();
  await ctx.post(`${API}/test-reset`, { data: { email, password: key, complete_course: true, reserve_points: reservePoints } });
  expect((await ctx.post(`${API}/login`, { data: { email, password: key } })).status()).toBe(200);
  expect((await ctx.post(`${API}/start-exam`)).status()).toBe(200);
  const questions = await (await ctx.get(`${API}/questions`)).json();
  return { ctx, questions };
}

const balance = async (ctx) => (await (await ctx.get(`${API}/student/me`)).json()).reservePoints;

test.describe('Comodín 50/50 idempotente (S-06)', () => {
  test('Repetirlo sobre la misma pregunta no vuelve a cobrar y se restaura al recargar', async () => {
    const { ctx, questions } = await studentWithOpenAttempt(WILDCARD_COST);
    try {
      const qId = questions[0].id;
      const first = await ctx.post(`${API}/use-wildcard`, { data: { question_id: qId } });
      expect(first.status()).toBe(200);
      const firstBody = await first.json();
      expect(firstBody).toMatchObject({ alreadyUsed: false, reservePoints: 0 });
      expect(firstBody.eliminate_options).toHaveLength(2);

      // Doble clic o reintento: mismas opciones, sin cobrar (aunque ya no queden puntos)
      const again = await ctx.post(`${API}/use-wildcard`, { data: { question_id: qId } });
      expect(again.status()).toBe(200);
      expect(await again.json()).toMatchObject({ alreadyUsed: true, reservePoints: 0, eliminate_options: firstBody.eliminate_options });
      expect(await balance(ctx)).toBe(0);

      // Otra pregunta sin saldo: se rechaza
      expect((await ctx.post(`${API}/use-wildcard`, { data: { question_id: questions[1].id } })).status()).toBe(400);

      // Al recargar, las preguntas traen el comodín ya usado
      const reloaded = await (await ctx.get(`${API}/questions`)).json();
      expect(reloaded.find((q) => q.id === qId).eliminated_options).toEqual(firstBody.eliminate_options);
      expect(reloaded.find((q) => q.id === questions[1].id)).not.toHaveProperty('eliminated_options');

      // Reiniciar el intento (mismas preguntas) conserva lo ya pagado
      expect((await ctx.post(`${API}/start-exam`)).status()).toBe(200);
      const afterRestart = await (await ctx.get(`${API}/questions`)).json();
      expect(afterRestart.find((q) => q.id === qId).eliminated_options).toEqual(firstBody.eliminate_options);
    } finally {
      await ctx.dispose();
    }
  });

  test('Usos simultáneos no dejan el saldo en negativo', async () => {
    // Saldo para 2 comodines; se piden 4 a la vez sobre preguntas distintas
    const { ctx, questions } = await studentWithOpenAttempt(WILDCARD_COST * 2 + WILDCARD_COST / 2);
    try {
      const responses = await Promise.all(
        questions.slice(0, 4).map((q) => ctx.post(`${API}/use-wildcard`, { data: { question_id: q.id } }))
      );
      const ok = responses.filter((r) => r.status() === 200).length;
      expect(ok).toBe(2);
      expect(responses.filter((r) => r.status() === 400).length).toBe(2);
      expect(await balance(ctx)).toBe(WILDCARD_COST / 2);
    } finally {
      await ctx.dispose();
    }
  });
});
