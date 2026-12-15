import { test, expect } from '@playwright/test';
import { API, adminSession, ensureCohort, isoDay, newApiContext, uniqueSuffix } from '../helpers/adminHelper.js';

/**
 * Plazos de conservación de la política de datos (2026-12-01, services/retention.js). El backend de
 * pruebas aplica la retención con un «ahora» simulado y solo sobre los estudiantes indicados.
 */
const DAY = 86400000;
const inDays = (days) => new Date(Date.now() + days * DAY).toISOString();

async function resetStudent(ctx, email, data) {
  const res = await ctx.post(`${API}/test-reset`, { data: { email, ...data } });
  return (await res.json()).studentId;
}

test.describe('Retención de datos personales', () => {
  test('Vector facial: se borra 30 días después de aprobar o del cierre de la promoción', async () => {
    const ctx = await newApiContext();
    const admin = await adminSession();
    try {
      const closed = `Retención cerrada ${uniqueSuffix()}`;
      await ensureCohort(admin, { name: closed, startsOn: isoDay(-60), endsOn: isoDay(-1) });
      const passed = await resetStudent(ctx, `ret_pass_${uniqueSuffix()}@test.com`, { complete_course: true, pass_exam: true, exam_score: 95 });
      const pending = await resetStudent(ctx, `ret_pend_${uniqueSuffix()}@test.com`, { cohort: closed });
      const retain = (now) => ctx.post(`${API}/test-retention`, { data: { now, studentIds: [passed, pending] } });
      const detail = async (id) => (await (await admin.get(`/admin/students/${id}/detail`)).json()).student;

      // A los 29 días todavía no
      expect(await (await retain(inDays(29))).json()).toMatchObject({ biometricDeleted: 0 });
      expect((await detail(passed)).hasFaceDescriptor).toBe(true);

      // A los 31: el aprobado conserva su registro; el que no aprobó vuelve al registro
      expect(await (await retain(inDays(31))).json()).toMatchObject({ biometricDeleted: 2, activityPurged: 0 });
      expect(await detail(passed)).toMatchObject({ hasFaceDescriptor: false, isOnboarded: true });
      expect(await detail(pending)).toMatchObject({ hasFaceDescriptor: false, isOnboarded: false });
      // Idempotente
      expect(await (await retain(inDays(31))).json()).toMatchObject({ biometricDeleted: 0 });
      // Sin estudiantes indicados no toca a nadie
      expect(await (await ctx.post(`${API}/test-retention`, { data: { now: inDays(4000) } })).json())
        .toMatchObject({ biometricDeleted: 0, activityPurged: 0, identitiesAnonymized: 0, certificatesExpired: 0 });
    } finally {
      await ctx.dispose();
      await admin.dispose();
    }
  });

  test('Dos años después del cierre: actividad borrada; sin constancia, identidad anonimizada', async () => {
    const ctx = await newApiContext();
    const admin = await adminSession();
    try {
      const closed = `Retención antigua ${uniqueSuffix()}`;
      await ensureCohort(admin, { name: closed, startsOn: isoDay(-60), endsOn: isoDay(-1) });
      const emailCert = `ret_cert_${uniqueSuffix()}@test.com`;
      const certified = await resetStudent(ctx, emailCert, { cohort: closed, complete_course: true, pass_exam: true, exam_score: 95 });
      const plain = await resetStudent(ctx, `ret_plain_${uniqueSuffix()}@test.com`, { cohort: closed, complete_course: true });
      const code = (await (await admin.get(`/admin/students/${certified}/detail`)).json()).exam.certificateCode;
      expect((await admin.get(`/verify/${code}`)).status()).toBe(200);

      const twoYears = inDays(2 * 366 + 2);
      const done = await (await ctx.post(`${API}/test-retention`, { data: { now: twoYears, studentIds: [certified, plain] } })).json();
      expect(done).toMatchObject({ activityPurged: 2, identitiesAnonymized: 1 });

      // Con constancia: se conserva lo mínimo y se sigue verificando
      const cert = await (await admin.get(`/admin/students/${certified}/detail`)).json();
      expect(cert.student.email).toBe(emailCert);
      expect(cert.steps.filter((s) => s.completedAt)).toHaveLength(0);
      expect((await admin.get(`/verify/${code}`)).status()).toBe(200);

      // Sin constancia: identidad anonimizada y cuenta inactiva
      const anon = await (await admin.get(`/admin/students/${plain}/detail`)).json();
      expect(anon.student.name).toBe('Estudiante anonimizado');
      expect(anon.student.email).toBe(`anonimizado-${plain}@retencion.invalid`);
      expect(anon.student.idNumber).toBeNull();
      expect(anon.student.deactivatedAt).toBeTruthy();

      // Diez años después de emitida, la constancia vence y la identidad se anonimiza
      const tenYears = new Date(Date.now() + (10 * 366 + 2) * DAY).toISOString();
      const later = await (await ctx.post(`${API}/test-retention`, { data: { now: tenYears, studentIds: [certified] } })).json();
      expect(later).toMatchObject({ certificatesExpired: 1 });
      expect((await admin.get(`/verify/${code}`)).status()).toBe(404);
      expect((await (await admin.get(`/admin/students/${certified}/detail`)).json()).student.name).toBe('Estudiante anonimizado');
    } finally {
      await ctx.dispose();
      await admin.dispose();
    }
  });

  test('Personal: dos años después de desactivada la cuenta se anonimizan su nombre y su correo', async () => {
    const ctx = await newApiContext();
    const admin = await adminSession();
    try {
      const email = `ret_staff_${uniqueSuffix()}@test.com`;
      const created = await admin.post('/admin/coordinators', { name: 'Coordinadora Retención', email, cohortIds: [] });
      expect(created.status()).toBe(201);
      const staffId = (await created.json()).coordinator.id;
      const retain = (now) => ctx.post(`${API}/test-retention`, { data: { now, studentIds: [staffId] } });

      // Activa: no se toca nunca
      expect(await (await retain(inDays(4000))).json()).toMatchObject({ staffAnonymized: 0 });
      expect((await admin.post(`/admin/coordinators/${staffId}/deactivate`, { reason: 'Terminó su vinculación' })).status()).toBe(200);
      // Desactivada hace menos de 2 años: todavía no
      expect(await (await retain(inDays(700))).json()).toMatchObject({ staffAnonymized: 0 });
      expect(await (await retain(inDays(2 * 366 + 2))).json()).toMatchObject({ staffAnonymized: 1 });
      const row = (await (await admin.get('/admin/coordinators')).json()).coordinators.find((c) => c.id === staffId);
      expect(row).toMatchObject({ name: 'Personal anonimizado', isActive: false });
      expect(row.email).not.toBe(email);
      // Idempotente
      expect(await (await retain(inDays(2 * 366 + 3))).json()).toMatchObject({ staffAnonymized: 0 });
    } finally {
      await ctx.dispose();
      await admin.dispose();
    }
  });
});
