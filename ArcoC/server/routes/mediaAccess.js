import express from 'express';
import jwt from 'jsonwebtoken';

/**
 * Acceso a los videos de los módulos y al build WebGL en producción (Fase 7). Caddy sirve esos
 * archivos desde la carpeta de medios del servidor (MEDIA_DIR) y, antes de entregar cada uno,
 * pregunta aquí si la petición trae una sesión válida (forward_auth en deploy/Caddyfile).
 *
 * Exige un JWT firmado con JWT_SECRET en la cookie `token` (la misma regla que client/src/proxy.js
 * cuando los sirve Next.js en desarrollo) y, además, que la sesión siga vigente: cuenta activa y
 * sin cerrar sesión ni cambiar la contraseña (auditoría 2026-11-30, S-10). Un video pide muchos
 * rangos y cada uno pasa por aquí, así que esa consulta a la base se guarda unos segundos
 * (SESSION_CACHE_MS) por cuenta y versión de sesión.
 *
 * Va fuera de /api a propósito: Caddy solo publica /api y /socket.io del backend, así que esta
 * ruta no es accesible desde internet, y no consume el límite de solicitudes del estudiante.
 *   GET /internal/media-access   204 con sesión · 401 sin ella · 302 a /login si el archivo se abrió en la pestaña
 */
const router = express.Router();

export const MEDIA_ACCESS_PATH = '/internal/media-access';
export const MEDIA_DENIED_MESSAGE = 'Inicia sesión para acceder al contenido del curso.';

/** Tiempo que se recuerda que una sesión (cuenta + versión de sesión) está vigente. */
export const SESSION_CACHE_MS = 30 * 1000;
const sessionCache = new Map(); // `${id}:${tv}` → { valid, until }

const denied = (fetchDest) => (fetchDest === 'document' ? { status: 302, location: '/login' } : { status: 401 });

/** Verifica la firma del JWT. Devuelve su contenido o null. */
export function verifiedPayload(token, secret) {
  if (!token || !secret) return null;
  try {
    return jwt.verify(token, secret);
  } catch {
    return null; // firma inválida o sesión vencida
  }
}

/**
 * Decide el acceso: { status: 204 } o la respuesta de rechazo (401, o 302 a /login para una pestaña).
 * `sessionValid === false` (cuenta desactivada o sesión cerrada) también se rechaza.
 */
export function mediaAccessDecision({ token, secret, fetchDest, sessionValid = true }) {
  return verifiedPayload(token, secret) && sessionValid !== false ? { status: 204 } : denied(fetchDest);
}

/**
 * Olvida las sesiones recordadas de una cuenta: al cerrar sesión el token deja de servir medios de
 * inmediato. (Desactivar la cuenta o cambiar la contraseña lo hace en a lo sumo SESSION_CACHE_MS.)
 */
export function forgetMediaSessions(studentId) {
  const prefix = `${studentId}:`;
  for (const key of sessionCache.keys()) if (key.startsWith(prefix)) sessionCache.delete(key);
}

/** ¿La sesión sigue vigente? Consulta la base como mucho una vez cada SESSION_CACHE_MS por sesión. */
async function isSessionValid(payload, now = Date.now()) {
  const key = `${payload.id}:${Number(payload.tv) || 0}`;
  const cached = sessionCache.get(key);
  if (cached && cached.until > now) return cached.valid;
  // Import diferido: middleware/auth.js exige JWT_SECRET al cargarse
  const { validateSession } = await import('../middleware/auth.js');
  const valid = !(await validateSession(payload)).error;
  if (sessionCache.size > 5000) sessionCache.clear();
  sessionCache.set(key, { valid, until: now + SESSION_CACHE_MS });
  return valid;
}

router.get(MEDIA_ACCESS_PATH, async (req, res) => {
  const token = req.cookies?.token;
  const secret = process.env.JWT_SECRET;
  const fetchDest = req.get('sec-fetch-dest');
  const payload = verifiedPayload(token, secret);
  let sessionValid = false;
  try {
    sessionValid = !!payload && await isSessionValid(payload);
  } catch (err) {
    console.error('Error validando la sesión de un medio:', err.message);
  }
  const decision = mediaAccessDecision({ token, secret, fetchDest, sessionValid });
  res.set('Cache-Control', 'no-store');
  if (decision.status === 204) return res.sendStatus(204);
  if (decision.status === 302) return res.redirect(302, decision.location);
  res.status(401).type('text/plain; charset=utf-8').send(MEDIA_DENIED_MESSAGE);
});

export default router;
