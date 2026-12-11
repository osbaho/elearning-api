import { test, expect } from '@playwright/test';
import { API, ADMIN_PASSWORD, adminSession, newApiContext, uniqueSuffix } from '../helpers/adminHelper.js';
import { performLogin } from '../helpers/loginHelper';

/**
 * Resumen diario para el admin (services/adminDigest.js). El backend de pruebas no lo envía solo
 * (ADMIN_DIGEST_ENABLED=0 en playwright.config.js): /api/test-digest lo prepara para un día dado,
 * y la suite usa días lejanos y distintos en cada corrida para no chocar con otros.
 *
 * La base de desarrollo guarda los días de todas las corridas anteriores, y un día repetido responde
 * already_done. Con 3000 días posibles los choques llegaban (54 días usados el 2026-12-11, cerca de un 2 %
 * por día); entre los años 2100 y 9999 son unos 2,8 millones.
 */
const farDay = () => {
  const n = Math.floor(Math.random() * 2_800_000);
  const d = new Date(Date.UTC(2100, 0, 1) + n * 86400000);
  return d.toISOString().slice(0, 10);
};

test.describe('Resumen diario para el admin', () => {
  test('Sale una sola vez por día, con lo pendiente, y queda en la bitácora de correos', async () => {
    const ctx = await newApiContext();
    const admin = await adminSession();
    try {
      // Un estudiante con el examen aprobado y la práctica presencial sin registrar: hay algo pendiente
      await ctx.post(`${API}/test-reset`, {
        data: { email: `digest_${uniqueSuffix()}@test.com`, complete_course: true, pass_exam: true, exam_score: 95, practical: false },
      });

      const day = farDay();
      const to = `resumen_${uniqueSuffix()}@test.com`;
      const first = await (await ctx.post(`${API}/test-digest`, { data: { day, emails: to } })).json();
      expect(first).toMatchObject({ success: true, status: 'sent', day, recipients: 1 });
      expect(first.attention).toBeGreaterThan(0);
      expect(first.data.practicalPending).toBeGreaterThan(0);

      // El mismo día no vuelve a salir
      const again = await (await ctx.post(`${API}/test-digest`, { data: { day, emails: to } })).json();
      expect(again).toMatchObject({ status: 'already_done', previous: 'sent' });

      // Día mal escrito
      expect((await ctx.post(`${API}/test-digest`, { data: { day: '2100-1-1' } })).status()).toBe(400);

      // Queda en la bitácora de correos con su asunto
      const [y, m, d] = day.split('-');
      await expect.poll(async () => {
        const logs = (await (await admin.get('/admin/email-logs')).json()).logs;
        return logs.find((l) => l.recipient_email === to)?.subject || null;
      }).toContain(`Resumen diario de C-Arm Master · ${d}/${m}/${y}`);

      // La vista previa del panel lo lista entre los últimos envíos
      const preview = await (await admin.get('/admin/digest/preview')).json();
      expect(preview.success).toBe(true);
      expect(preview.attention).toBeGreaterThan(0);
      expect(preview.lines.some((l) => l.key === 'practical')).toBe(true);
      expect(preview.html).toContain('Abrir el panel');
    } finally {
      await ctx.dispose();
      await admin.dispose();
    }
  });

  test('Un intento que falla o se corta se retoma sin repetir a quien ya lo recibió', async () => {
    const ctx = await newApiContext();
    const admin = await adminSession();
    try {
      await ctx.post(`${API}/test-reset`, {
        data: { email: `digest_retry_${uniqueSuffix()}@test.com`, complete_course: true, pass_exam: true, exam_score: 95, practical: false },
      });
      const first = `resumen_a_${uniqueSuffix()}@test.com`;
      const second = `resumen_b_${uniqueSuffix()}@test.com`;
      const emails = `${first},${second}`;

      // Falla después de encolar al primero: la reserva queda libre y el reintento solo encola al segundo
      const day = farDay();
      expect((await ctx.post(`${API}/test-digest`, { data: { day, emails, failAfterQueued: 1 } })).status()).toBe(500);
      const retried = await (await ctx.post(`${API}/test-digest`, { data: { day, emails } })).json();
      expect(retried).toMatchObject({ status: 'sent', recipients: 2 });
      await expect.poll(async () => {
        const logs = (await (await admin.get('/admin/email-logs')).json()).logs;
        return [first, second].map((to) => logs.filter((l) => l.recipient_email === to && l.template === 'admin_digest').length);
      }).toEqual([1, 1]);

      // Un proceso que se cortó a mitad dejó una reserva vieja: la siguiente revisión la retoma
      const cut = await (await ctx.post(`${API}/test-digest`, { data: { day: farDay(), emails: first, staleClaim: true } })).json();
      expect(cut).toMatchObject({ status: 'sent', recipients: 1 });
    } finally {
      await ctx.dispose();
      await admin.dispose();
    }
  });

  test('Solo el admin ve la vista previa', async () => {
    const ctx = await newApiContext();
    try {
      expect((await ctx.get(`${API}/admin/digest/preview`)).status()).toBe(401);
      const email = `digest_student_${uniqueSuffix()}@test.com`;
      await ctx.post(`${API}/test-reset`, { data: { email, password: 'student123' } });
      expect((await ctx.post(`${API}/login`, { data: { email, password: 'student123' } })).ok()).toBe(true);
      expect((await ctx.get(`${API}/admin/digest/preview`)).status()).toBe(403);
    } finally {
      await ctx.dispose();
    }
  });

  test('El panel muestra el resumen de hoy, a quién llega y desde qué hora', async ({ page }) => {
    await page.request.post(`${API}/test-reset`, {
      data: { email: `digest_ui_${uniqueSuffix()}@test.com`, complete_course: true, pass_exam: true, exam_score: 95, practical: false },
    });
    await performLogin(page, 'admin@admin.com', ADMIN_PASSWORD, false);
    await expect(page).toHaveURL(/\/admin/);
    await page.click('#btn-open-daily-digest');
    const modal = page.locator('#daily-digest');
    await expect(modal).toBeVisible();
    // El servidor de pruebas lo tiene apagado
    await expect(modal.locator('#daily-digest-config')).toHaveAttribute('data-enabled', 'false');
    await expect(modal.locator('#daily-digest-recipients')).toContainText('admin@admin.com');
    await expect(modal.locator('#daily-digest-lines li[data-line="practical"]')).toContainText('práctica presencial');
    await expect(modal.locator('#daily-digest-subject')).toContainText('Resumen diario de C-Arm Master');
    await modal.getByRole('button', { name: 'Cerrar' }).click();
    await expect(modal).toBeHidden();
  });
});
