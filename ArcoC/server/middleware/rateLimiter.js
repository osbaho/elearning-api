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
function studentOrIpKey(req) {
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

export const globalLimiter = rateLimit({
  windowMs: 15 * 60 * 1000,
  max: process.env.NODE_ENV === 'production' ? 300 : 5000,
  keyGenerator: studentOrIpKey,
  skip: (req) => skipForTests(req) || (req.method === 'POST' && isVideoPositionPath(req.path)),
  standardHeaders: true,
  legacyHeaders: false,
  message: { error: 'Demasiadas solicitudes, por favor intenta nuevamente más tarde.' },
});

/** Activación de cuenta y recuperación de contraseña: por IP, para frenar el envío masivo de correos y la prueba de tokens. */
export const accountRecoveryLimiter = rateLimit({
  windowMs: 15 * 60 * 1000,
  max: process.env.NODE_ENV === 'production' ? 20 : 1000,
  skip: skipForTests,
  standardHeaders: true,
  legacyHeaders: false,
  message: { error: 'Demasiadas solicitudes de acceso. Espera 15 minutos e inténtalo de nuevo.' },
});

export const loginLimiter = rateLimit({
  windowMs: 15 * 60 * 1000,
  max: process.env.NODE_ENV === 'production' ? 10 : 500,
  skip: skipForTests,
  standardHeaders: true,
  legacyHeaders: false,
  message: { error: 'Demasiados intentos de inicio de sesión. Espera 15 minutos.' },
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
