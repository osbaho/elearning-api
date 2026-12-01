import { test, expect } from '@playwright/test';
import { API, adminSession, newApiContext, uniqueSuffix } from '../helpers/adminHelper.js';
import { performLogin } from '../helpers/loginHelper.js';

/**
 * Práctica presencial en el simulador de realidad virtual (2026-12-01): el coordinador registra su
 * resultado y, sin una práctica aprobada, el estudiante no recibe el certificado ni se verifica.
 */
async function passedStudent(email, password) {
  const ctx = await newApiContext();
  const res = await ctx.post(`${API}/test-reset`, {
    data: { email, password, complete_course: true, pass_exam: true, exam_score: 90, practical: false },
  });
  const { studentId } = await res.json();
  expect((await ctx.post(`${API}/login`, { data: { email, password } })).ok()).toBe(true);
  return { ctx, id: studentId };
}

const today = () => new Date().toISOString().slice(0, 10);

test.describe('Práctica presencial en el simulador de VR', () => {
  test('Sin práctica aprobada no hay certificado ni verificación; el coordinador la registra', async ({ page }) => {
    const admin = await adminSession();
    const email = `practica_${uniqueSuffix()}@test.com`;
    const student = await passedStudent(email, 'Practica2026!');
    try {
      // Pendiente: el estudiante lo ve y el certificado no sale
      const me = await (await student.ctx.get(`${API}/student/me`)).json();
      expect(me.practical).toMatchObject({ status: 'pending', assessedOn: null, hours: 2 });
      const pending = await student.ctx.get(`${API}/certificate`);
      expect(pending.status()).toBe(409);
      expect((await pending.json()).code).toBe('PRACTICAL_PENDING');
      expect((await admin.get(`/admin/certificate/${student.id}`)).status()).toBe(409);

      const detail = async () => (await admin.get(`/admin/students/${student.id}/detail`)).json();
      const code = (await detail()).exam.certificateCode;
      expect(code).toMatch(/^CARM-/);
      expect((await admin.get(`/verify/${code}`)).status()).toBe(404);
      expect((await detail()).practical).toMatchObject({ status: 'pending', latest: null, history: [] });

      // Validación de lo que envía el admin
      const post = (body, id = student.id) => admin.post(`/admin/students/${id}/practical`, body);
      const valid = { result: 'approved', assessedOn: today(), auditor: 'Ana Auditora' };
      expect((await post({ ...valid, result: 'quizas' })).status()).toBe(400);
      expect((await post({ ...valid, auditor: 'A' })).status()).toBe(400);
      expect((await post({ ...valid, assessedOn: '2099-01-01' })).status()).toBe(400);
      expect((await post({ ...valid, assessedOn: '2026-02-30' })).status()).toBe(400);
      expect((await post(valid, 999999999)).status()).toBe(404);
      // Solo el admin la registra
      expect((await student.ctx.post(`${API}/admin/students/${student.id}/practical`, { data: valid })).status()).toBe(403);

      // No aprobada: sigue sin certificado; el estudiante recibe un aviso con las observaciones
      const failed = await post({ ...valid, result: 'not_approved', notes: 'Repetir el posicionamiento lateral' });
      expect(failed.status()).toBe(201);
      expect(await failed.json()).toMatchObject({ status: 'not_approved' });
      expect((await student.ctx.get(`${API}/certificate`)).status()).toBe(409);
      // «Mi progreso» muestra el resultado y las observaciones
      const progress = await (await student.ctx.get(`${API}/student/progress`)).json();
      expect(progress.practical).toMatchObject({ status: 'not_approved', notes: 'Repetir el posicionamiento lateral', hours: 2 });
      expect(progress.examModality).toBe('biometric');
      const notes = await (await student.ctx.get(`${API}/student/notifications`)).json();
      expect(notes.items[0]).toMatchObject({ kind: 'practical_recorded', title: 'Tu práctica presencial no quedó aprobada' });
      expect(notes.items[0].body).toContain('Repetir el posicionamiento lateral');

      // En «Mi progreso»: la práctica no aprobada y la constancia en espera (sin botón de descarga)
      await performLogin(page, email, 'Practica2026!', false);
      await page.goto('/course/progreso');
      await expect(page.locator('#progress-practical')).toHaveAttribute('data-status', 'not_approved', { timeout: 15000 });
      await expect(page.locator('#progress-practical-notes')).toContainText('Repetir el posicionamiento lateral');
      await expect(page.locator('#progress-certificate-pending')).toBeVisible();
      await expect(page.locator('#progress-certificate')).toHaveCount(0);

      // Aprobada: certificado y verificación pública
      expect((await post(valid)).status()).toBe(201);
      expect((await (await student.ctx.get(`${API}/student/me`)).json()).practical).toMatchObject({ status: 'approved', assessedOn: today() });
      const cert = await student.ctx.get(`${API}/certificate`);
      expect(cert.status()).toBe(200);
      expect(cert.headers()['content-type']).toBe('application/pdf');
      expect((await admin.get(`/verify/${code}`)).status()).toBe(200);
      // Aprobada, ya no muestra observaciones
      expect((await (await student.ctx.get(`${API}/student/progress`)).json()).practical).toMatchObject({ status: 'approved', notes: null });

      // Ficha: historial (el último manda), línea de tiempo y bitácora
      const after = await detail();
      expect(after.practical.status).toBe('approved');
      expect(after.practical.history.map((p) => p.result)).toEqual(['approved', 'not_approved']);
      expect(after.practical.history[1]).toMatchObject({ auditor: 'Ana Auditora', notes: 'Repetir el posicionamiento lateral' });
      expect(after.timeline.filter((e) => e.kind === 'practical_recorded')).toHaveLength(2);
      const actions = await (await admin.get(`/admin/actions?targetId=${student.id}`)).json();
      const recorded = (actions.actions || actions).filter((a) => a.action === 'student.practical_recorded');
      expect(recorded.length).toBeGreaterThanOrEqual(2);

      // CSV de auditoría: columna de la práctica
      const csv = await (await admin.get('/admin/export-audit')).text();
      expect(csv).toContain('Práctica Presencial VR');
      const row = csv.split('\n').find((line) => line.includes(email));
      expect(row).toContain(`Aprobada (${today()})`);
    } finally {
      await student.ctx.dispose();
      await admin.dispose();
    }
  });
});
