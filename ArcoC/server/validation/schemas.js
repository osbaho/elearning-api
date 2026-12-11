import { z } from 'zod';
import { DEFAULT_COHORT } from '../config/cohorts.js';

/**
 * Validación declarativa de las solicitudes (PLAN_DE_MEJORAS.md A4).
 *
 * Cada esquema describe el cuerpo que acepta una ruta y el mensaje en español de cada regla. Las
 * rutas lo aplican con `parseInput` (cuando la validación va después de otra comprobación, como el
 * 409 del examen ya aprobado) o con el middleware `validateBody`. La respuesta de error sigue siendo
 * la de siempre: 400 con `{ error }` y el mensaje de la primera regla que falla.
 */

export const ID_TYPES = ['CC', 'CE', 'Pasaporte'];
export const VALID_ANSWERS = ['a', 'b', 'c', 'd'];
export const INCIDENT_TYPES = ['FOCUS_LOSS', 'PROCTORING_GRACE', 'PROCTORING_EXPIRED', 'AI_TRAP'];

const EMAIL_RE = /^[^\s@]+@[^\s@]+\.[^\s@]{2,}$/;
const DATE_RE = /^\d{4}-\d{2}-\d{2}$/;

/**
 * Valor de entrada cualquiera, también ausente. En zod 4 un campo con `.transform()` deja de ser
 * opcional: sin el `.optional()` previo, un campo que falta daría «expected nonoptional» en vez de
 * pasar por la limpieza y tomar su valor por defecto.
 */
const input = () => z.unknown().optional();

/** Fecha AAAA-MM-DD que existe en el calendario (rechaza 2026-02-30). */
export function isValidIsoDate(value) {
  if (typeof value !== 'string' || !DATE_RE.test(value)) return false;
  const date = new Date(`${value}T00:00:00Z`);
  return !Number.isNaN(date.getTime()) && date.toISOString().slice(0, 10) === value;
}

/** Texto libre: recorta, colapsa espacios y corta en `max`. Lo que no es texto queda en ''. */
export const cleanText = (max = 200) => input().transform((value) => (
  typeof value === 'string' ? value.trim().replace(/\s+/g, ' ').slice(0, max) : ''
));

/** cleanText como función, para las rutas que limpian un campo suelto (edición parcial). */
export function cleanTextValue(value, max = 200) {
  return cleanText(max).parse(value);
}

/** Fecha opcional como función: '' o null → null; fecha válida → la fecha; otra cosa → undefined. */
export function optionalDateValue(value) {
  if (value === null || value === undefined || value === '') return null;
  return isValidIsoDate(value) ? value : undefined;
}

/** Texto opcional: '' → null. */
const optionalText = (max) => cleanText(max).transform((value) => value || null);

/** Fecha opcional: ausente, null o '' → null; fecha válida → la fecha. */
const optionalDate = (message) => input()
  .refine((value) => value === null || value === undefined || value === '' || isValidIsoDate(value), { message })
  .transform((value) => (value === null || value === undefined || value === '' ? null : value));

/** Entero positivo; acepta también su forma de texto ("12"), como hacía parseInt. */
const positiveIntLike = (message) => input()
  .transform((value) => (typeof value === 'number' ? value : Number.parseInt(value, 10)))
  .refine((value) => Number.isInteger(value) && value > 0, { message });

// ─── Autenticación ───────────────────────────────────────────────────────────

const credentialsMessage = 'Correo electrónico y contraseña son requeridos y deben ser cadenas de texto';
export const loginSchema = z.object({
  email: z.string({ error: credentialsMessage }).min(1, credentialsMessage).transform((v) => v.toLowerCase().trim()),
  password: z.string({ error: credentialsMessage }).min(1, credentialsMessage),
});

export const forgotPasswordSchema = z.object({
  email: cleanText(1000)
    .transform((v) => v.toLowerCase())
    .refine((v) => v.length > 0 && v.length <= 254, { message: 'Escribe tu correo electrónico.' }),
});

// ─── Matrícula ───────────────────────────────────────────────────────────────

export const newStudentSchema = z.object({
  name: cleanText(120).refine(Boolean, { message: 'El nombre completo del estudiante es requerido.' }),
  email: cleanText(254)
    .transform((v) => v.toLowerCase())
    .refine((v) => EMAIL_RE.test(v), { message: 'Un correo electrónico válido es requerido.' }),
  idType: cleanText(20)
    .transform((v) => v || 'CC')
    .refine((v) => ID_TYPES.includes(v), { message: `Tipo de documento inválido (${ID_TYPES.join(', ')}).` }),
  idNumber: optionalText(40),
  institution: optionalText(160),
  cohort: cleanText(80).transform((v) => v || DEFAULT_COHORT),
  startDate: optionalDate('La fecha de inicio individual no es válida (AAAA-MM-DD).'),
});

// ─── Examen ──────────────────────────────────────────────────────────────────

const answersMessage = 'El cuerpo de la solicitud debe contener un array válido de respuestas.';
export const submitExamSchema = z.object({
  answers: z.array(z.object({
    question_id: z.unknown().refine((v) => Number.isInteger(v) && v > 0, { message: 'question_id debe ser un entero positivo.' }),
    answer: z.unknown()
      .refine((v) => typeof v === 'string' && v.length > 0, { message: 'Cada respuesta debe contener question_id (entero) y answer (string).' })
      .refine((v) => VALID_ANSWERS.includes(v), { message: 'Cada respuesta debe ser una de las opciones a, b, c o d.' }),
  }, { error: 'Cada respuesta debe contener question_id (entero) y answer (string).' }), { error: answersMessage })
    .min(1, answersMessage)
    // Contra fraude: la misma pregunta dos veces sumaría dos aciertos
    .refine((answers) => new Set(answers.map((a) => a.question_id)).size === answers.length, {
      message: 'Se detectaron preguntas duplicadas en el envío del examen.',
    }),
});

export const useWildcardSchema = z.object({
  // E-4: el costo lo fija el servidor (WILDCARD_COST); un `cost` en el cuerpo se ignora
  question_id: positiveIntLike('question_id debe ser un entero positivo.'),
});

export const logIncidentSchema = z.object({
  type: z.enum(INCIDENT_TYPES, { error: 'Tipo inválido' }),
  detail: z.unknown().optional(),
});

export const addPointsSchema = z.object({
  points: input()
    .transform((value) => Number.parseInt(value, 10))
    .refine((value) => !Number.isNaN(value) && value > 0 && value <= 100, { message: 'Parámetros inválidos (máximo 100 puntos por evento)' }),
  source: z.unknown().optional(),
});

// ─── Simulador ───────────────────────────────────────────────────────────────

const int = (min, message) => z.unknown().refine((v) => Number.isInteger(v) && v >= min, { message });
const num = (min, max, message) => z.unknown().refine((v) => typeof v === 'number' && Number.isFinite(v) && v >= min && v <= max, { message });

export const simulatorResultSchema = z.object({
  phase: z.unknown().refine((v) => Number.isInteger(v) && v >= 1 && v <= 99, { message: 'phase debe ser un entero entre 1 y 99.' }),
  maxScore: z.unknown().refine((v) => Number.isInteger(v) && v >= 1 && v <= 100000, { message: 'maxScore debe ser un entero positivo.' }),
  score: int(0, 'score debe ser un entero entre 0 y maxScore.'),
  passed: z.boolean({ error: 'passed debe ser booleano.' }),
  errorCount: z.unknown().refine((v) => Number.isInteger(v) && v >= 0 && v <= 100000, { message: 'errorCount debe ser un entero mayor o igual a 0.' }),
  timeSeconds: num(0, 86400, 'timeSeconds debe ser un número entre 0 y 86400.'),
  doseMsv: input()
    .refine((v) => v === undefined || v === null || (typeof v === 'number' && Number.isFinite(v) && v >= 0 && v <= 1e6), {
      message: 'doseMsv debe ser un número mayor o igual a 0.',
    })
    .transform((v) => (v === undefined ? null : v)),
  errors: z.unknown().optional(),
}).superRefine(({ score, maxScore }, ctx) => {
  // score ≤ maxScore depende de dos campos: se comprueba con el objeto ya validado
  if (score > maxScore) ctx.addIssue({ code: 'custom', message: 'score debe ser un entero entre 0 y maxScore.', path: ['score'] });
});
