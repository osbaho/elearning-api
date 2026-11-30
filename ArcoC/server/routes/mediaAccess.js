import express from 'express';
import jwt from 'jsonwebtoken';

/**
 * Acceso a los videos de los módulos y al build WebGL en producción (Fase 7). Caddy sirve esos
 * archivos desde la carpeta de medios del servidor (MEDIA_DIR) y, antes de entregar cada uno,
 * pregunta aquí si la petición trae una sesión válida (forward_auth en deploy/Caddyfile).
 *
 * Es la misma regla que aplica client/src/proxy.js cuando los sirve Next.js (en desarrollo):
 * un JWT firmado con JWT_SECRET en la cookie `token`. Solo verifica la firma, sin consultar la
 * base: un video pide muchos rangos y cada uno pasa por aquí.
 *
 * Va fuera de /api a propósito: Caddy solo publica /api y /socket.io del backend, así que esta
 * ruta no es accesible desde internet, y no consume el límite de solicitudes del estudiante.
 *   GET /internal/media-access   204 con sesión · 401 sin ella · 302 a /login si el archivo se abrió en la pestaña
 */
const router = express.Router();

export const MEDIA_ACCESS_PATH = '/internal/media-access';
export const MEDIA_DENIED_MESSAGE = 'Inicia sesión para acceder al contenido del curso.';

/** Decide el acceso: { status: 204 } o la respuesta de rechazo (401, o 302 a /login para una pestaña). */
export function mediaAccessDecision({ token, secret, fetchDest }) {
  if (token && secret) {
    try {
      jwt.verify(token, secret);
      return { status: 204 };
    } catch {
      // firma inválida o sesión vencida
    }
  }
  return fetchDest === 'document' ? { status: 302, location: '/login' } : { status: 401 };
}

router.get(MEDIA_ACCESS_PATH, (req, res) => {
  const decision = mediaAccessDecision({
    token: req.cookies?.token,
    secret: process.env.JWT_SECRET,
    fetchDest: req.get('sec-fetch-dest'),
  });
  res.set('Cache-Control', 'no-store');
  if (decision.status === 204) return res.sendStatus(204);
  if (decision.status === 302) return res.redirect(302, decision.location);
  res.status(401).type('text/plain; charset=utf-8').send(MEDIA_DENIED_MESSAGE);
});

export default router;
