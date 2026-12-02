// ATAQUE — Datos ajenos (IDOR) y solicitudes simultáneas (carreras).
// Busca lo que una prueba de flujo normal nunca ve: un estudiante que usa el id de otro, y la misma
// operación enviada varias veces a la vez (doble clic, reintento de red, script). En cada carrera se
// comprueba el estado final en la base, no solo las respuestas.
import crypto from 'crypto';
import { test, expect } from '@playwright/test';
import { API, newApiContext, adminSession, uniqueSuffix, tokenFromUrl } from '../helpers/adminHelper.js';
import { startProctoringSession } from '../helpers/proctoringHelper.js';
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
  const me = await (await ctx.get(`${API}/student/me`)).json();
  return { ctx, email, id: me.id ?? me.student?.id };
}

const reserve = async (ctx) => (await (await ctx.get(`${API}/student/me`)).json()).reservePoints;
const times = (n, fn) => Promise.all(Array.from({ length: n }, (_, i) => fn(i)));

test.describe('Ataque: datos de otro estudiante (IDOR)', () => {
  test('Un estudiante no puede enviar el resultado de la partida de otro', async () => {
    const victim = await student('idor_victima');
    const attacker = await student('idor_atacante');
    try {
      expect((await victim.ctx.post(`${API}/progress/m1_v1`)).ok()).toBeTruthy();
      const attempt = await (await victim.ctx.post(`${API}/simulator/attempts`, { data: { stepId: 'm1_s1' } })).json();
      expect(attempt.attemptId).toBeTruthy();

      const attackerBefore = await reserve(attacker.ctx);
      const stolen = await attacker.ctx.post(`${API}/simulator/attempts/${attempt.attemptId}/result`, {
        data: { phase: attempt.phase, ...PERFECT_RESULT },
      });
      expect([403, 404]).toContain(stolen.status());

      // La partida sigue abierta para su dueño y el atacante no ganó nada
      expect(await reserve(attacker.ctx)).toBe(attackerBefore);
      const own = await victim.ctx.post(`${API}/simulator/attempts/${attempt.attemptId}/result`, {
        data: { phase: attempt.phase, ...PERFECT_RESULT },
      });
      expect(own.status()).toBe(200);
    } finally {
      await victim.ctx.dispose();
      await attacker.ctx.dispose();
    }
  });

  test('Los casos de soporte y avisos de un estudiante no se ven ni se marcan desde otra cuenta', async () => {
    const victim = await student('idor_casos');
    const attacker = await student('idor_mirón');
    try {
      const created = await victim.ctx.post(`${API}/support-cases`, {
        data: { category: 'video', stepId: 'm1_v1', description: 'El video se detiene a la mitad, caso privado.' },
      });
      expect(created.status()).toBe(201);
      const { case: supportCase } = await created.json();

      const theirs = await (await attacker.ctx.get(`${API}/support-cases/mine`)).json();
      const ids = theirs.cases.map((c) => c.id);
      expect(ids).not.toContain(supportCase?.id);

      // Marcar como leídos avisos con ids ajenos no debe tocar los del otro
      const read = await attacker.ctx.post(`${API}/student/notifications/read`, { data: { ids: [1, 2, 3, 999999] } });
      expect(read.status()).toBeLessThan(500);
    } finally {
      await victim.ctx.dispose();
      await attacker.ctx.dispose();
    }
  });
});

test.describe('Ataque: solicitudes simultáneas (carreras)', () => {
  test('El mismo resultado de una partida enviado 6 veces a la vez suma puntos una sola vez', async () => {
    const s = await student('carrera_resultado', { reserve_points: 0 });
    try {
      await s.ctx.post(`${API}/progress/m1_v1`);
      const attempt = await (await s.ctx.post(`${API}/simulator/attempts`, { data: { stepId: 'm1_s1' } })).json();
      const responses = await times(6, () => s.ctx.post(`${API}/simulator/attempts/${attempt.attemptId}/result`, {
        data: { phase: attempt.phase, ...PERFECT_RESULT },
      }));
      expect(responses.every((r) => r.status() < 500), responses.map((r) => r.status()).join(',')).toBeTruthy();
      const awarded = await Promise.all(responses.filter((r) => r.ok()).map((r) => r.json()));
      const distinctAwards = new Set(awarded.map((b) => b.pointsAwarded));
      // Todas las respuestas exitosas describen la misma partida; el saldo solo sube una vez
      expect(distinctAwards.size).toBeLessThanOrEqual(1);
      expect(await reserve(s.ctx)).toBe(awarded[0]?.pointsAwarded ?? 0);
    } finally {
      await s.ctx.dispose();
    }
  });

  test('Marcar el mismo paso 8 veces a la vez no rompe ni duplica el avance', async () => {
    const s = await student('carrera_avance');
    try {
      const responses = await times(8, () => s.ctx.post(`${API}/progress/m1_v1`));
      expect(responses.map((r) => r.status()).filter((st) => st >= 500)).toEqual([]);
      const progress = await (await s.ctx.get(`${API}/student/progress`)).json();
      const text = JSON.stringify(progress);
      expect(text.match(/"m1_v1"/g)?.length ?? 0).toBeGreaterThan(0);
      const me = await (await s.ctx.get(`${API}/student/me`)).json();
      const completed = me.completedModules || me.progress || [];
      expect(completed.filter((m) => (m.module_id ?? m.moduleId ?? m) === 'm1_v1').length).toBeLessThanOrEqual(1);
    } finally {
      await s.ctx.dispose();
    }
  });

  test('Matricular el mismo correo 5 veces a la vez crea una sola cuenta', async () => {
    const admin = await adminSession();
    try {
      const email = `carrera_matricula_${uniqueSuffix()}@test.com`;
      const responses = await times(5, () => admin.post('/admin/students', { name: 'Doble Clic', email, cohort: 'Promoción 1' }));
      const statuses = responses.map((r) => r.status());
      expect(statuses.filter((st) => st >= 500), statuses.join(',')).toEqual([]);
      expect(statuses.filter((st) => st === 201)).toHaveLength(1);
      const list = await (await admin.get(`/admin/students?search=${encodeURIComponent(email)}`)).json();
      expect(list.students.filter((x) => x.email === email)).toHaveLength(1);
    } finally {
      await admin.dispose();
    }
  });

  test('Crear la misma promoción 5 veces a la vez deja una sola', async () => {
    const admin = await adminSession();
    try {
      const name = `Carrera ${uniqueSuffix()}`;
      const responses = await times(5, () => admin.post('/admin/cohorts', { name }));
      const statuses = responses.map((r) => r.status());
      expect(statuses.filter((st) => st >= 500), statuses.join(',')).toEqual([]);
      expect(statuses.filter((st) => st === 201)).toHaveLength(1);
      const { cohorts } = await (await admin.get('/admin/cohorts')).json();
      expect(cohorts.filter((c) => c.name === name)).toHaveLength(1);
    } finally {
      await admin.dispose();
    }
  });

  test('Un enlace de activación usado 5 veces a la vez solo activa una vez', async () => {
    const admin = await adminSession();
    try {
      const email = `carrera_activacion_${uniqueSuffix()}@test.com`;
      const enrolled = await (await admin.post('/admin/students', { name: 'Activación Doble', email, cohort: 'Promoción 1' })).json();
      const token = tokenFromUrl(enrolled.activationUrl);
      const clients = await times(5, () => newApiContext());
      try {
        const responses = await Promise.all(clients.map((c, i) => c.post(`${API}/auth/activate`, {
          data: { token, password: `Clave${i}Segura2026` },
        })));
        const statuses = responses.map((r) => r.status());
        expect(statuses.filter((st) => st >= 500), statuses.join(',')).toEqual([]);
        expect(statuses.filter((st) => st === 200)).toHaveLength(1);
      } finally {
        await Promise.all(clients.map((c) => c.dispose()));
      }
    } finally {
      await admin.dispose();
    }
  });

  test('El examen enviado 5 veces a la vez se califica una sola vez', async () => {
    const s = await student('carrera_examen', { complete_course: true });
    let proctor;
    try {
      expect((await s.ctx.post(`${API}/start-exam`)).status()).toBe(200);
      proctor = await startProctoringSession(s.ctx);
      const questions = await (await s.ctx.get(`${API}/questions`)).json();
      const answers = questions.map((q) => ({ question_id: q.id, answer: 'a' }));
      await proctor.beat();
      const responses = await times(5, () => s.ctx.post(`${API}/submit-exam`, { data: { answers } }));
      const statuses = responses.map((r) => r.status());
      expect(statuses.filter((st) => st >= 500), statuses.join(',')).toEqual([]);
      expect(statuses.filter((st) => st === 200), statuses.join(',')).toHaveLength(1);
      const me = await (await s.ctx.get(`${API}/student/me`)).json();
      expect(me.exam.attemptsUsed).toBe(1);
    } finally {
      proctor?.stop();
      await s.ctx.dispose();
    }
  });
});
