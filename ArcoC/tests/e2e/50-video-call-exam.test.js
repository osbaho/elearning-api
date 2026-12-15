import { test, expect } from '@playwright/test';
import { API, adminSession, newApiContext, uniqueSuffix } from '../helpers/adminHelper.js';
import { LEGAL_VERSION } from '../../server/config/legalDocuments.js';

/**
 * Examen por videollamada, la modalidad sin dato biométrico (2026-12-01): quien no autoriza el
 * vector facial termina el registro sin él, y el examen solo empieza cuando el coordinador abre la
 * videollamada programada. El intento no exige latidos de la cámara.
 */
async function studentSession(email, password, reset) {
  const ctx = await newApiContext();
  const res = await ctx.post(`${API}/test-reset`, { data: { email, password, ...reset } });
  const { studentId } = await res.json();
  expect((await ctx.post(`${API}/login`, { data: { email, password } })).ok()).toBe(true);
  return { ctx, id: studentId, email };
}

const DAY = 86400000;
const onboardingData = { id_number: '1020304050', id_type: 'CC', institution: 'Hospital de Prueba', accept_terms: true, legal_version: LEGAL_VERSION };

test.describe('Examen por videollamada (sin dato biométrico)', () => {
  test('El registro sin dato biométrico deja la videollamada por programar con un plazo de 20 días hábiles', async () => {
    const s = await studentSession(`vc_onb_${uniqueSuffix()}@test.com`, 'Videollamada2026!', { is_onboarded: 0 });
    try {
      const onboard = (body) => s.ctx.post(`${API}/student/onboarding`, { data: { ...onboardingData, ...body } });
      // Por videollamada no se puede autorizar a la vez el dato biométrico
      expect((await onboard({ exam_modality: 'video_call', accept_biometric: true })).status()).toBe(400);
      // Con verificación facial la autorización sigue siendo obligatoria
      expect((await onboard({ exam_modality: 'biometric', accept_biometric: false, face_descriptor: Array(128).fill(0.1) })).status()).toBe(400);

      const before = Date.now();
      expect((await onboard({ exam_modality: 'video_call', accept_biometric: false, face_descriptor: Array(128).fill(0.1) })).status()).toBe(200);
      const me = await (await s.ctx.get(`${API}/student/me`)).json();
      expect(me).toMatchObject({ isOnboarded: true, hasFaceDescriptor: false, examModality: 'video_call' });
      expect(me.consent).toMatchObject({ upToDate: true, biometric: false });
      expect(me.videoCall).toMatchObject({ current: null, open: false, overdue: false, sessions: [] });
      const deadline = Date.parse(me.videoCall.deadline);
      // 20 días hábiles = 4 semanas exactas, a la misma hora
      expect(deadline - Date.parse(me.videoCall.requestedAt)).toBe(28 * DAY);
      expect(Date.parse(me.videoCall.requestedAt)).toBeGreaterThanOrEqual(before - 1000);
    } finally {
      await s.ctx.dispose();
    }
  });

  test('El examen solo empieza con la videollamada abierta y no exige la cámara', async () => {
    const admin = await adminSession();
    const s = await studentSession(`vc_exam_${uniqueSuffix()}@test.com`, 'Videollamada2026!', {
      exam_modality: 'video_call', complete_course: true,
    });
    const bio = await studentSession(`vc_bio_${uniqueSuffix()}@test.com`, 'Biometrico2026!', {});
    try {
      // Sin videollamada abierta, no empieza
      const blocked = await s.ctx.post(`${API}/start-exam`);
      expect(blocked.status()).toBe(403);
      expect((await blocked.json()).code).toBe('VIDEO_CALL_NOT_OPEN');

      // Validación y alcance de la programación
      const schedule = (body, id = s.id) => admin.post(`/admin/students/${id}/video-call/schedule`, body);
      const when = new Date(Date.now() + 2 * DAY).toISOString();
      expect((await schedule({ scheduledFor: when, auditor: 'A' })).status()).toBe(400);
      expect((await schedule({ scheduledFor: 'mañana', auditor: 'Ana Auditora' })).status()).toBe(400);
      expect((await schedule({ scheduledFor: new Date(Date.now() - 3 * DAY).toISOString(), auditor: 'Ana Auditora' })).status()).toBe(400);
      expect((await schedule({ scheduledFor: when, auditor: 'Ana Auditora' }, bio.id)).status()).toBe(409);
      expect((await admin.post(`/admin/students/${s.id}/video-call/open`)).status()).toBe(409); // aún sin programar

      expect((await schedule({ scheduledFor: when, auditor: 'Ana Auditora' })).status()).toBe(201);
      // «Mi progreso» muestra la videollamada programada
      const progress = await (await s.ctx.get(`${API}/student/progress`)).json();
      expect(progress.examModality).toBe('video_call');
      expect(progress.videoCall).toMatchObject({ auditor: 'Ana Auditora', open: false, presented: false });
      expect(Date.parse(progress.videoCall.scheduledFor)).toBe(Date.parse(when));
      const notes = await (await s.ctx.get(`${API}/student/notifications`)).json();
      expect(notes.items[0]).toMatchObject({ kind: 'video_call_scheduled', title: 'Se programó tu examen por videollamada' });
      expect(notes.items[0].body).toContain('Ana Auditora');
      // Programada pero no abierta: sigue sin empezar
      expect((await s.ctx.post(`${API}/start-exam`)).status()).toBe(403);

      // Durante la llamada el coordinador lo abre
      const opened = await admin.post(`/admin/students/${s.id}/video-call/open`);
      expect(opened.status()).toBe(200);
      expect(await opened.json()).toMatchObject({ open: true, current: { status: 'open', auditor: 'Ana Auditora' } });
      const started = await s.ctx.post(`${API}/start-exam`);
      expect(started.status()).toBe(200);

      // Sin socket ni latidos de la cámara: el intento se califica igual
      const questions = await (await s.ctx.get(`${API}/questions`)).json();
      const answers = questions.map((q) => ({ question_id: q.id, answer: 'a' }));
      const submitted = await s.ctx.post(`${API}/submit-exam`, { data: { answers } });
      expect(submitted.status()).toBe(200);

      // La videollamada quedó usada; otro intento necesita otra
      const detail = await (await admin.get(`/admin/students/${s.id}/detail`)).json();
      expect(detail.examModality).toBe('video_call');
      expect(detail.videoCall.sessions[0]).toMatchObject({ status: 'used', auditor: 'Ana Auditora' });
      expect(detail.videoCall.current).toBe(null);
      expect((await s.ctx.post(`${API}/start-exam`)).status()).toBe(403);
      const actions = await (await admin.get(`/admin/actions?targetId=${s.id}`)).json();
      const kinds = actions.actions.map((a) => a.action);
      expect(kinds).toEqual(expect.arrayContaining(['student.video_call_scheduled', 'student.video_call_opened']));

      // Un estudiante con verificación facial no puede usar este camino
      expect((await admin.get(`/admin/students/${bio.id}/video-call`)).status()).toBe(409);
    } finally {
      await s.ctx.dispose();
      await bio.ctx.dispose();
      await admin.dispose();
    }
  });

  test('La bandeja avisa cuando se acerca o vence el plazo de 20 días hábiles para programarla', async () => {
    const admin = await adminSession();
    const email = `vc_alert_${uniqueSuffix()}@test.com`;
    const s = await studentSession(email, 'Videollamada2026!', {
      exam_modality: 'video_call',
      // Solicitud de hace 24 días: el plazo (28 días calendario) vence en 4
      video_call_requested_at: new Date(Date.now() - 24 * DAY).toISOString(),
    });
    const s2 = await studentSession(`vc_fresh_${uniqueSuffix()}@test.com`, 'Videollamada2026!', { exam_modality: 'video_call' });
    try {
      const inbox = async (search) => (await (await admin.get(
        `/admin/alerts?${new URLSearchParams({ view: 'pending', code: 'video_call_pending', search })}`
      )).json()).entries;
      const [entry] = await inbox(email);
      expect(entry).toBeTruthy();
      expect(JSON.stringify(entry)).toContain('el plazo vence en');
      // Una solicitud reciente todavía no avisa
      expect(await inbox(s2.email)).toHaveLength(0);
      // El correo de refuerzo de esta alerta tiene su plantilla
      const preview = await admin.get(`/admin/alerts/${entry.id}/preview`);
      expect(preview.status()).toBe(200);
      expect(JSON.stringify(await preview.json())).toContain('Programemos tu examen por videollamada');

      // Al programarla, la alerta deja de estar pendiente
      const when = new Date(Date.now() + 2 * DAY).toISOString();
      expect((await admin.post(`/admin/students/${s.id}/video-call/schedule`, { scheduledFor: when, auditor: 'Ana Auditora' })).status()).toBe(201);
      expect(await inbox(email)).toHaveLength(0);
    } finally {
      await s.ctx.dispose();
      await s2.ctx.dispose();
      await admin.dispose();
    }
  });

  test('La renovación de la autorización por videollamada no pide el dato biométrico', async () => {
    const s = await studentSession(`vc_renew_${uniqueSuffix()}@test.com`, 'Videollamada2026!', {
      exam_modality: 'video_call', consent: false,
    });
    try {
      const consent = (body) => s.ctx.post(`${API}/student/consent`, { data: { accept_terms: true, legal_version: LEGAL_VERSION, ...body } });
      expect((await consent({ accept_biometric: true })).status()).toBe(400);
      const renewed = await consent({ accept_biometric: false });
      expect(renewed.status()).toBe(200);
      expect((await renewed.json()).consent).toMatchObject({ upToDate: true, biometric: false });
    } finally {
      await s.ctx.dispose();
    }
  });
});
