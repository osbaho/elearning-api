// Export con nombre: el export por defecto está obsoleto desde express-rate-limit 8.7 (WRN_ERL_DEPRECATED_DEFAULT_EXPORT)
import { rateLimit, ipKeyGenerator } from 'express-rate-limit';
import jwt from 'jsonwebtoken';
import { hasValidTestSecret } from '../config/testEndpoints.js';

// La suite E2E se salta los límites solo con los endpoints de prueba habilitados y el secreto correcto
const skipForTests = (req) => hasValidTestSecret(req);

/**
 * Clave del límite global: el estudiante autenticado (cookie de sesión válida) o, sin sesión, su IP.
 * Con la IP sola, todos los estudiantes detrás de un mismo NAT de hospital o de un proxy inverso
 * compartirían el cupo y la plataforma respondería 429 a todos a la vez.
 */
export function studentOrIpKey(req) {
  const token = req.cookies?.token;
  if (token && process.env.JWT_SECRET) {
    try {
      const { id } = jwt.verify(token, process.env.JWT_SECRET);
      if (id) return `student:${id}`;
    } catch {
      // token inválido o vencido: se limita por IP
    }
  }
  return ipKeyGenerator(req.ip);
}

// Guardado de la posición de un video (cada 10 s mientras se reproduce: 90 por cada 15 min de
// video). Va con su propio límite y no consume el general, que si no se agotaba viendo videos
// (auditoría 2026-11-30, A-03). Rutas relativas a /api.
const VIDEO_POSITION_PATH = /^\/progress\/[^/]+\/position$/;
export const isVideoPositionPath = (path) => VIDEO_POSITION_PATH.test(path);

/**
 * Cupo del límite global: 300 por estudiante autenticado; sin sesión, 1000 por IP, porque un
 * grupo completo abre el inicio de sesión y la activación desde la misma red.
 */
export function globalLimitFor(req, production = process.env.NODE_ENV === 'production') {
  if (!production) return 5000;
  return studentOrIpKey(req).startsWith('student:') ? 300 : 1000;
}

export const globalLimiter = rateLimit({
  windowMs: 15 * 60 * 1000,
  max: (req) => globalLimitFor(req),
  keyGenerator: studentOrIpKey,
  skip: (req) => skipForTests(req) || (req.method === 'POST' && isVideoPositionPath(req.path)),
  standardHeaders: true,
  legacyHeaders: false,
  message: { error: 'Demasiadas solicitudes, por favor intenta nuevamente más tarde.' },
});

const PROD = process.env.NODE_ENV === 'production';

/** Correo del cuerpo, normalizado como lo guarda la base (minúsculas, sin espacios). */
function bodyEmail(req) {
  const email = req.body?.email;
  return typeof email === 'string' ? email.trim().toLowerCase().slice(0, 254) : '';
}

/** Clave por IP y correo: un error de una persona no frena a las demás de la misma red. */
export function ipAndEmailKey(req) {
  return `${ipKeyGenerator(req.ip)}|${bodyEmail(req)}`;
}

/** Clave por correo: frena el envío repetido de enlaces a una misma bandeja, venga de donde venga. */
export function emailKey(req) {
  const email = bodyEmail(req);
  return email ? `email:${email}` : ipKeyGenerator(req.ip);
}

/*
 * Un curso se dicta a grupos completos que entran desde la misma red (el NAT del hospital): el día
 * de inicio, 40 o 50 personas activan su cuenta e inician sesión desde una sola IP. Por eso los
 * límites por IP sola son holgados y los estrictos van por persona (ensayo de producción 2026-12-14).
 */

/**
 * Enlaces de activación y restablecimiento (ver el enlace y crear la contraseña). Los tokens son
 * de 256 bits, imposibles de adivinar: el límite solo frena el abuso desde una IP.
 */
export const tokenLinkLimiter = rateLimit({
  windowMs: 15 * 60 * 1000,
  max: PROD ? 300 : 1000,
  skip: skipForTests,
  standardHeaders: true,
  legacyHeaders: false,
  message: { error: 'Demasiadas solicitudes de acceso. Espera 15 minutos e inténtalo de nuevo.' },
});

/** «¿Olvidaste tu contraseña?», por IP: frena el envío masivo de correos desde una red. */
export const forgotPasswordIpLimiter = rateLimit({
  windowMs: 15 * 60 * 1000,
  max: PROD ? 100 : 1000,
  skip: skipForTests,
  standardHeaders: true,
  legacyHeaders: false,
  message: { error: 'Demasiadas solicitudes de acceso. Espera 15 minutos e inténtalo de nuevo.' },
});

/** «¿Olvidaste tu contraseña?», por correo: hasta 3 enlaces cada 15 min a la misma persona. */
export const forgotPasswordEmailLimiter = rateLimit({
  windowMs: 15 * 60 * 1000,
  max: PROD ? 3 : 1000,
  keyGenerator: emailKey,
  skip: skipForTests,
  standardHeaders: true,
  legacyHeaders: false,
  message: { error: 'Ya te enviamos varios enlaces. Revisa tu correo (también el no deseado) o espera 15 minutos.' },
});

/** Inicio de sesión: 10 intentos fallidos por persona (IP y correo) cada 15 min. */
export const loginLimiter = rateLimit({
  windowMs: 15 * 60 * 1000,
  max: PROD ? 10 : 500,
  keyGenerator: ipAndEmailKey,
  skip: skipForTests,
  standardHeaders: true,
  legacyHeaders: false,
  message: { error: 'Demasiados intentos de inicio de sesión. Espera 15 minutos.' },
  skipSuccessfulRequests: true,
});

/** Inicio de sesión: tope de intentos fallidos por IP, holgado para un grupo detrás de un NAT. */
export const loginIpLimiter = rateLimit({
  windowMs: 15 * 60 * 1000,
  max: PROD ? 100 : 5000,
  skip: skipForTests,
  standardHeaders: true,
  legacyHeaders: false,
  message: { error: 'Demasiados intentos de inicio de sesión desde esta red. Espera 15 minutos.' },
  skipSuccessfulRequests: true,
});

/**
 * Guardado de la posición de los videos: hasta 360 por estudiante cada 15 min (el reproductor
 * guarda cada 10 s, unas 90; deja margen para pausas, saltos hacia atrás y varias pestañas).
 */
export const videoPositionLimiter = rateLimit({
  windowMs: 15 * 60 * 1000,
  max: process.env.NODE_ENV === 'production' ? 360 : 5000,
  keyGenerator: studentOrIpKey,
  skip: skipForTests,
  standardHeaders: true,
  legacyHeaders: false,
  message: { error: 'Demasiados guardados de la posición del video. Espera unos minutos.' },
});
