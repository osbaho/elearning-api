import { test, expect } from '@playwright/test';
import { API, ADMIN_PASSWORD, adminSession, newApiContext, uniqueSuffix } from '../helpers/adminHelper.js';
import { performLogin } from '../helpers/loginHelper.js';
import {
  LEGAL_DRAFT, LEGAL_VERSION, fillPlaceholders, legalInfo, missingLegalSettings,
} from '../../server/config/legalDocuments.js';
import { EXAM_PASS_SCORE_PERCENT } from '../../server/config/examRules.js';
import { consentProblem } from '../../server/services/consent.js';

const PASSWORD = 'Legal2026!';
const ACCEPT = { accept_terms: true, accept_biometric: true, legal_version: LEGAL_VERSION };
const FULL_ENV = {
  LEGAL_ENTITY_NAME: 'Formación Quirúrgica S.A.S.',
  LEGAL_ENTITY_ID: 'NIT 900.123.456-7',
  LEGAL_ENTITY_ADDRESS: 'Calle 100 # 10-20, Bogotá',
  LEGAL_CONTACT_EMAIL: 'datos@formacion.example',
  LEGAL_CONTACT_PHONE: '+57 601 555 0000',
  LEGAL_HOSTING_PROVIDER: 'Hospedaje Ejemplo (Estados Unidos)',
  LEGAL_EMAIL_PROVIDER: 'Correo Ejemplo (Irlanda)',
  LEGAL_VIDEOCALL_PROVIDER: 'Videollamada Ejemplo (Estados Unidos)',
  EXAM_LOG_RETENTION_DAYS: '365',
};

/** Estudiante con su propio contexto de API. `reset` va a /test-reset (consent, is_onboarded...). */
async function studentApi(email, reset = {}) {
  const ctx = await newApiContext();
  const res = await ctx.post(`${API}/test-reset`, { data: { email, password: PASSWORD, ...reset } });
  const { studentId } = await res.json();
  expect((await ctx.post(`${API}/login`, { data: { email, password: PASSWORD } })).ok()).toBe(true);
  return {
    ctx,
    id: studentId,
    me: async () => (await ctx.get(`${API}/student/me`)).json(),
    post: (path, data) => ctx.post(`${API}${path}`, { data }),
    get: (path) => ctx.get(`${API}${path}`),
  };
}

const allText = (doc) => doc.sections.flatMap((s) => [s.title, ...s.content.flatMap((b) => (typeof b === 'string' ? [b] : b.list))]).join('\n');

test.describe('Documentos legales y autorización del tratamiento de datos', () => {
  test('Los documentos tienen las secciones de ley y los datos del responsable salen del entorno', async () => {
    const empty = legalInfo({});
    const privacyIds = empty.documents.privacy.sections.map((s) => s.id);
    for (const id of ['responsable', 'datos', 'finalidades', 'biometria', 'derechos', 'procedimiento', 'vigencia']) {
      expect(privacyIds, id).toContain(id);
    }
    for (const doc of Object.values(empty.documents)) {
      for (const section of doc.sections) {
        expect(section.title.length, section.id).toBeGreaterThan(3);
        expect(section.content.length, section.id).toBeGreaterThan(0);
      }
    }
    // Sin entorno: marcadores visibles y la lista de lo que falta
    expect(allText(empty.documents.privacy)).toContain('[pendiente: nombre o razón social del responsable]');
    expect(missingLegalSettings({}).map((m) => m.env)).toEqual([
      'LEGAL_ENTITY_NAME', 'LEGAL_ENTITY_ID', 'LEGAL_ENTITY_ADDRESS', 'LEGAL_CONTACT_EMAIL', 'LEGAL_CONTACT_PHONE',
      'LEGAL_HOSTING_PROVIDER', 'LEGAL_EMAIL_PROVIDER', 'LEGAL_VIDEOCALL_PROVIDER', 'EXAM_LOG_RETENTION_DAYS',
    ]);
    expect(allText(empty.documents.privacy)).toContain('hospedaje del servidor y de la base de datos ([pendiente: proveedor y país del hospedaje])');
    expect(empty.contact.email).toBeNull();

    // Con el entorno completo: los datos reales en el texto y nada pendiente del entorno
    const full = legalInfo(FULL_ENV);
    const privacy = allText(full.documents.privacy);
    expect(privacy).toContain('Formación Quirúrgica S.A.S., identificado con NIT 900.123.456-7');
    expect(privacy).toContain('Registros de supervisión del examen: durante 365 días; después se eliminan');
    // Encargados que se conocen el día del montaje: salen del entorno, no del código
    expect(privacy).toContain('envío de correos (Correo Ejemplo (Irlanda))');
    expect(privacy).toContain('la plataforma de videollamada (Videollamada Ejemplo (Estados Unidos))');
    expect(privacy).not.toContain('[pendiente');
    // Revisión legal 2026-12-01: modalidad sin dato biométrico, incidentes, plazos y alcance de la constancia
    expect(privacy).toContain('Por videollamada, sin dato biométrico');
    expect(privacy).toContain('Superintendencia de Industria y Comercio dentro de los 15 días hábiles');
    expect(privacy).toContain('no muestra tu nota');
    const terms = allText(full.documents.terms);
    expect(terms).toContain('Resolución 1811 de 2025');
    expect(terms).toContain('Incumplimientos y debido proceso');
    expect(terms).toContain('ninguna suspensión es definitiva sin la revisión de una persona');
    expect(terms).not.toContain('{');
    expect(privacy).not.toContain('[pendiente: correo de contacto]');
    expect(missingLegalSettings(FULL_ENV)).toEqual([]);
    expect(full.contact.email).toBe('datos@formacion.example');
    expect(legalInfo({ ...FULL_ENV, LEGAL_CONTACT_EMAIL: 'no-es-un-correo' }).contact.email).toBeNull();
    // Las reglas del examen vienen de examRules
    expect(allText(full.documents.terms)).toContain(`Necesitas ${EXAM_PASS_SCORE_PERCENT}% para aprobar`);
    expect(() => fillPlaceholders('Hola {desconocido}', {})).toThrow();

    // Lo que acepta el estudiante
    expect(consentProblem(ACCEPT)).toBeNull();
    expect(consentProblem({ ...ACCEPT, accept_biometric: false })).toMatchObject({ status: 400, code: 'CONSENT_REQUIRED' });
    expect(consentProblem({ ...ACCEPT, accept_terms: 'true' })).toMatchObject({ status: 400 });
    expect(consentProblem({ ...ACCEPT, legal_version: 'vieja' })).toMatchObject({ status: 409, code: 'LEGAL_VERSION_OUTDATED' });

    // GET /api/legal es público
    const anon = await newApiContext();
    const res = await anon.get(`${API}/legal`);
    expect(res.status()).toBe(200);
    const body = await res.json();
    expect(body).toMatchObject({ version: LEGAL_VERSION, draft: LEGAL_DRAFT });
    expect(body.documents.terms.sections.length).toBeGreaterThan(5);
    expect(body.consent.biometric).toContain('dato biométrico');
    await anon.dispose();
  });

  test('El onboarding y la renovación registran la autorización con su versión', async () => {
    const id = uniqueSuffix();
    const s = await studentApi(`legal_a_${id}@test.com`, { is_onboarded: 0 });
    const admin = await adminSession();
    try {
      const data = { id_type: 'CC', id_number: '1012345678', institution: 'Hospital E2E', face_descriptor: Array(128).fill(0.07) };
      const missing = await s.post('/student/onboarding', data);
      expect(missing.status()).toBe(400);
      expect((await missing.json()).code).toBe('CONSENT_REQUIRED');
      expect((await s.post('/student/onboarding', { ...data, accept_terms: true })).status()).toBe(400);
      const outdated = await s.post('/student/onboarding', { ...data, ...ACCEPT, legal_version: '2020-01-01' });
      expect(outdated.status()).toBe(409);
      expect((await outdated.json()).code).toBe('LEGAL_VERSION_OUTDATED');
      expect((await s.post('/student/onboarding', { ...data, ...ACCEPT })).status()).toBe(200);
      expect((await s.me()).consent).toMatchObject({ upToDate: true, acceptedVersion: LEGAL_VERSION, requiredVersion: LEGAL_VERSION });

      // Registrado antes de que se guardara la autorización (o con una versión anterior)
      const t = await studentApi(`legal_b_${id}@test.com`, { consent: false });
      expect((await t.me()).consent).toMatchObject({ upToDate: false, acceptedVersion: null });
      const exam = await t.post('/start-exam', {});
      expect(exam.status()).toBe(403);
      expect((await exam.json()).code).toBe('CONSENT_REQUIRED');

      expect((await t.post('/student/consent', { ...ACCEPT, accept_biometric: false })).status()).toBe(400);
      const renewed = await t.post('/student/consent', ACCEPT);
      expect(renewed.status()).toBe(200);
      const first = (await renewed.json()).consent;
      expect(first).toMatchObject({ upToDate: true, acceptedVersion: LEGAL_VERSION });
      // Aceptar otra vez no deja otro registro
      expect((await (await t.post('/student/consent', ACCEPT)).json()).consent.acceptedAt).toBe(first.acceptedAt);

      // En la ficha: estado, historial y línea de tiempo
      const detail = await (await admin.get(`/admin/students/${t.id}/detail`)).json();
      expect(detail.student.consent).toMatchObject({ upToDate: true, acceptedVersion: LEGAL_VERSION });
      expect(detail.student.consent.history).toEqual([
        expect.objectContaining({ version: LEGAL_VERSION, source: 'renewal', revokedAt: null }),
      ]);
      expect(detail.timeline.some((e) => e.kind === 'consent_accepted' && e.source === 'renewal')).toBe(true);

      // Solo los estudiantes dan la autorización
      expect((await admin.post('/student/consent', ACCEPT)).status()).toBe(403);
      await t.ctx.dispose();
    } finally {
      await admin.dispose();
      await s.ctx.dispose();
    }
  });

  test('El admin elimina el dato biométrico: la autorización queda revocada y el estudiante vuelve al registro', async ({ page }) => {
    const email = `legal_r_${uniqueSuffix()}@test.com`;
    const s = await studentApi(email);
    const admin = await adminSession();
    try {
      expect((await admin.post(`/admin/students/${s.id}/biometric-revocation`, { reason: '' })).status()).toBe(400);
      expect((await admin.post('/admin/students/999999/biometric-revocation', { reason: 'Solicitud' })).status()).toBe(404);
      expect((await s.post(`/admin/students/${s.id}/biometric-revocation`, { reason: 'Yo mismo' })).status()).toBe(403);

      // Desde la ficha
      await performLogin(page, 'admin@admin.com', ADMIN_PASSWORD, false);
      await page.goto(`/admin/estudiantes/${s.id}`);
      await expect(page.locator('#detail-consent-status')).toContainText('Vigente', { timeout: 15000 });
      await expect(page.locator('#detail-biometric')).toContainText('registrado (vector facial cifrado)');
      await page.click('#btn-biometric-revoke');
      await expect(page.locator('#btn-biometric-revoke-confirm')).toBeDisabled();
      await page.fill('#biometric-revoke-reason', 'Solicitud del estudiante por correo del 30/11');
      await page.click('#btn-biometric-revoke-confirm');
      await expect(page.locator('#detail-consent-status')).toContainText('Revocada');
      await expect(page.locator('#detail-biometric')).toContainText('no registrado');
      await expect(page.locator('#detail-consent-history')).toContainText('revocada el');
      await expect(page.locator('#btn-biometric-revoke')).toHaveCount(0);

      const detail = await (await admin.get(`/admin/students/${s.id}/detail`)).json();
      expect(detail.student).toMatchObject({ hasFaceDescriptor: false, isOnboarded: false });
      expect(detail.student.consent).toMatchObject({ upToDate: false, acceptedVersion: null });
      expect(detail.student.consent.revokedAt).toBeTruthy();
      const action = detail.adminActions.find((a) => a.action === 'student.biometric_revoked');
      expect(action).toMatchObject({ reason: 'Solicitud del estudiante por correo del 30/11' });
      expect(detail.timeline.some((e) => e.kind === 'consent_revoked')).toBe(true);
      // Ya no hay nada que revocar
      expect((await admin.post(`/admin/students/${s.id}/biometric-revocation`, { reason: 'Otra vez' })).status()).toBe(409);

      // El estudiante vuelve al registro y no puede presentar el examen
      expect(await s.me()).toMatchObject({ isOnboarded: false, consent: { upToDate: false } });
      expect((await s.post('/start-exam', {})).status()).toBe(403);
    } finally {
      await admin.dispose();
      await s.ctx.dispose();
    }
  });

  test('El estudiante retira su autorización biométrica desde «Mi progreso» y pasa a videollamada (L-22)', async ({ page }) => {
    const email = `legal_w_${uniqueSuffix()}@test.com`;
    const s = await studentApi(email);
    const admin = await adminSession();
    try {
      // Solo estudiantes
      expect((await admin.post('/student/biometric-withdrawal', {})).status()).toBe(403);

      await performLogin(page, email, PASSWORD, true);
      await page.goto('/course/progreso');
      await expect(page.locator('#progress-exam-modality')).toHaveAttribute('data-modality', 'biometric', { timeout: 15000 });
      await page.click('#btn-biometric-withdrawal');
      await page.click('#btn-biometric-withdrawal-confirm');
      await expect(page.locator('#biometric-withdrawal-done')).toContainText('videollamada');
      await expect(page.locator('#progress-exam-modality')).toHaveAttribute('data-modality', 'video_call');
      await expect(page.locator('#btn-biometric-withdrawal')).toHaveCount(0);
      await expect(page.locator('#progress-video-call')).toContainText('Por programar');

      // Sin vector, con los términos aceptados y sin dato biométrico; plazo contado desde hoy
      const me = await s.me();
      expect(me).toMatchObject({ isOnboarded: true, hasFaceDescriptor: false, examModality: 'video_call' });
      expect(me.consent).toMatchObject({ upToDate: true, biometric: false });
      expect(me.videoCall.deadline).toBeTruthy();
      expect(Date.now() - Date.parse(me.videoCall.requestedAt)).toBeLessThan(60000);

      const detail = await (await admin.get(`/admin/students/${s.id}/detail`)).json();
      expect(detail.adminActions.some((a) => a.action === 'student.biometric_withdrawn')).toBe(true);
      // Ya no hay nada que retirar
      expect((await s.post('/student/biometric-withdrawal', {})).status()).toBe(409);
    } finally {
      await admin.dispose();
      await s.ctx.dispose();
    }
  });

  test('El texto de la versión vigente queda archivado con su hash (L-13)', async () => {
    const admin = await adminSession();
    try {
      const list = await (await admin.get('/admin/legal/versions')).json();
      expect(list.versions.map((v) => v.version)).toContain(LEGAL_VERSION);
      const archived = await admin.get(`/admin/legal/versions/${encodeURIComponent(LEGAL_VERSION)}`);
      expect(archived.status()).toBe(200);
      const body = await archived.json();
      expect(body.sha256).toMatch(/^[0-9a-f]{64}$/);
      expect(body.content.version).toBe(LEGAL_VERSION);
      expect(body.content.documents.privacy.title).toBe('Política de tratamiento de datos personales');
      expect((await admin.get('/admin/legal/versions/1999-01-01')).status()).toBe(404);
      // Solo el admin
      const anon = await newApiContext();
      expect((await anon.get(`${API}/admin/legal/versions`)).status()).toBe(401);
      await anon.dispose();
    } finally {
      await admin.dispose();
    }
  });

  test('Páginas legales: el pie de página lleva a la política y a los términos', async ({ page }) => {
    const anon = await newApiContext();
    const legal = await (await anon.get(`${API}/legal`)).json();
    await anon.dispose();

    await page.goto('/login');
    await page.click('#footer-privacy');
    await page.waitForURL('**/privacidad');
    await expect(page.locator('h1')).toHaveText('Política de tratamiento de datos personales', { timeout: 15000 });
    await expect(page.locator('#legal-version')).toContainText(LEGAL_VERSION);
    await expect(page.locator('#legal-draft-banner')).toHaveCount(LEGAL_DRAFT ? 1 : 0);
    await expect(page.locator('.legal-section')).toHaveCount(legal.documents.privacy.sections.length);
    await expect(page.locator('#biometria')).toContainText(/no estás obligado\(a\) a autorizar/i);

    await page.click('#legal-other-document');
    await page.waitForURL('**/terminos');
    await expect(page.locator('h1')).toHaveText('Términos de uso');
    await expect(page.locator('#curso')).toContainText(`Necesitas ${EXAM_PASS_SCORE_PERCENT}% para aprobar`);

    // Contacto de la página de inicio: el correo configurado (LEGAL_CONTACT_EMAIL) o nada
    await page.goto('/');
    await expect(page.locator('#footer-terms')).toHaveAttribute('href', '/terminos');
    if (legal.contact.email) await expect(page.locator('#contact-email')).toContainText(legal.contact.email);
    else await expect(page.locator('#contact-email')).toHaveCount(0);
  });

  test('En el curso: sin la autorización vigente, el aviso de renovación bloquea hasta aceptarla', async ({ page }) => {
    const email = `legal_ui_${uniqueSuffix()}@test.com`;
    const s = await studentApi(email, { consent: false });
    await s.ctx.dispose();

    await performLogin(page, email, PASSWORD, false);
    const modal = page.locator('#consent-renewal');
    await expect(modal).toBeVisible({ timeout: 15000 });
    await expect(modal).toContainText('Autoriza el tratamiento de tus datos');
    const accept = page.locator('#btn-consent-accept');
    await expect(accept).toBeDisabled();
    await page.check('#consent-terms');
    await expect(accept).toBeDisabled();
    await page.check('#consent-biometric');
    await expect(page.locator('#consent-link-privacy')).toHaveAttribute('target', '_blank');
    await accept.click();
    await expect(modal).toHaveCount(0);

    // Queda registrada: al recargar no vuelve a aparecer, y el soporte del curso lleva a la ayuda
    await page.reload();
    await expect(page.locator('#footer-support')).toHaveAttribute('href', '/course/ayuda', { timeout: 15000 });
    await expect(page.locator('#consent-renewal')).toHaveCount(0);
  });
});
