import { get } from '../config/db.js';
import { VIDEO_STEPS, PRACTICE_STEPS, isVideoPublished } from '../config/curriculum.js';
import { isSimulatorStepReady } from '../config/simulatorCatalog.js';
import { EXAM_QUESTION_BANK_TARGET, EXAM_QUESTION_COUNT, MAX_EXAM_ATTEMPTS } from '../config/examRules.js';
import { LEGAL_DRAFT, LEGAL_VERSION, missingLegalSettings } from '../config/legalDocuments.js';
import { mailTransportMode } from './mailer.js';

/**
 * Preparación para el lanzamiento: la plataforma sale con los 5 módulos completos (3 videos y
 * 3 minijuegos cada uno), el banco oficial de preguntas, los documentos legales revisados y el
 * servidor configurado para producción (Fase 7).
 * El panel del admin muestra esta lista y el servidor la advierte al arrancar en producción.
 */

/** Contenido de la malla que aún no está publicado. */
export function pendingCourseContent() {
  return {
    videos: VIDEO_STEPS.filter((step) => !isVideoPublished(step)),
    minigames: PRACTICE_STEPS.filter((step) => !isSimulatorStepReady(step)),
  };
}

/** Documentos legales: revisados por un abogado (no borrador) y con los datos del responsable. */
export function legalReadiness(env = process.env) {
  const missing = missingLegalSettings(env).map((m) => m.env);
  const parts = [];
  if (LEGAL_DRAFT) parts.push(`Borrador pendiente de revisión legal (versión ${LEGAL_VERSION})`);
  if (missing.length) parts.push(`faltan en el entorno: ${missing.join(', ')}`);
  const detail = parts.length ? parts.join('; ') : `Versión ${LEGAL_VERSION} vigente`;
  return {
    id: 'legal',
    label: 'Documentos legales',
    ok: !LEGAL_DRAFT && missing.length === 0,
    detail: detail.charAt(0).toUpperCase() + detail.slice(1),
    missing,
    pending: [],
  };
}

const isHttps = (value) => /^https:\/\/[^\s/]+/i.test((value || '').trim());

/**
 * Configuración del servidor para producción. Cada punto dice qué variable revisar; los valores
 * nunca salen en la respuesta. Fuera de producción no se cumple (es lo esperado en desarrollo).
 */
export const SERVER_CONFIG_RULES = Object.freeze([
  { key: 'NODE_ENV', label: 'NODE_ENV=production', ok: (env) => env.NODE_ENV === 'production' },
  { key: 'DATABASE_URL', label: 'PostgreSQL (DATABASE_URL)', ok: (env) => /^postgres(ql)?:\/\//i.test((env.DATABASE_URL || '').trim()) },
  { key: 'JWT_SECRET', label: 'JWT_SECRET de 32 caracteres o más', ok: (env) => (env.JWT_SECRET || '').length >= 32 },
  {
    key: 'BIOMETRIC_ENCRYPTION_KEY',
    label: 'BIOMETRIC_ENCRYPTION_KEY propia (32+ caracteres, distinta de JWT_SECRET)',
    ok: (env) => (env.BIOMETRIC_ENCRYPTION_KEY || '').length >= 32 && env.BIOMETRIC_ENCRYPTION_KEY !== env.JWT_SECRET,
  },
  { key: 'APP_PUBLIC_URL', label: 'APP_PUBLIC_URL con https://', ok: (env) => isHttps(env.APP_PUBLIC_URL) },
  {
    key: 'ALLOWED_ORIGINS',
    label: 'ALLOWED_ORIGINS solo con https://',
    ok: (env) => {
      const origins = (env.ALLOWED_ORIGINS || '').split(',').map((o) => o.trim()).filter(Boolean);
      return origins.length > 0 && origins.every(isHttps);
    },
  },
  { key: 'SMTP_HOST', label: 'Correo real (SMTP)', ok: (env) => mailTransportMode(env) === 'smtp' && Boolean(env.SMTP_HOST) },
  { key: 'TRUST_PROXY', label: 'TRUST_PROXY (detrás de Caddy)', ok: (env) => Boolean((env.TRUST_PROXY || '').trim()) },
]);

export function serverConfigReadiness(env = process.env) {
  const failing = SERVER_CONFIG_RULES.filter((rule) => !rule.ok(env));
  return {
    id: 'server_config',
    label: 'Configuración del servidor',
    ok: failing.length === 0,
    detail: failing.length === 0
      ? 'Lista para producción'
      : `Falta: ${failing.map((rule) => rule.label).join('; ')}`,
    missing: failing.map((rule) => rule.key),
    pending: [],
  };
}

export async function getLaunchReadiness(db = { get }, env = process.env) {
  const pending = pendingCourseContent();
  const row = await db.get('SELECT COUNT(*) AS c FROM questions');
  const questionCount = Number(row?.c || 0);
  const minForNoRepeats = MAX_EXAM_ATTEMPTS * EXAM_QUESTION_COUNT;

  const checks = [
    {
      id: 'videos',
      label: 'Videos del curso',
      ok: pending.videos.length === 0,
      detail: `${VIDEO_STEPS.length - pending.videos.length} de ${VIDEO_STEPS.length} publicados`,
      pending: pending.videos,
    },
    {
      id: 'minigames',
      label: 'Minijuegos en el simulador',
      ok: pending.minigames.length === 0,
      detail: `${PRACTICE_STEPS.length - pending.minigames.length} de ${PRACTICE_STEPS.length} disponibles`,
      pending: pending.minigames,
    },
    {
      id: 'question_bank',
      label: 'Banco de preguntas del examen',
      ok: questionCount >= EXAM_QUESTION_BANK_TARGET,
      count: questionCount,
      target: EXAM_QUESTION_BANK_TARGET,
      detail: `${questionCount} de ${EXAM_QUESTION_BANK_TARGET} preguntas` +
        (questionCount < minForNoRepeats
          ? ` (con menos de ${minForNoRepeats}, los ${MAX_EXAM_ATTEMPTS} intentos repiten preguntas)`
          : ''),
      pending: [],
    },
    legalReadiness(env),
    serverConfigReadiness(env),
  ];
  return { ready: checks.every((check) => check.ok), checks };
}
