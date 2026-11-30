import { AsyncLocalStorage } from 'node:async_hooks';
import { randomUUID } from 'node:crypto';
import { format } from 'node:util';

/**
 * Registro de operación (Fase 7). En producción cada línea de la consola es un objeto JSON
 * ({ time, level, msg, requestId, ... }) que Docker y Caddy guardan tal cual y que se filtra con
 * jq; en desarrollo sigue siendo texto. El identificador de solicitud (X-Request-Id) acompaña a
 * todo lo que se escribe mientras se atiende esa solicitud, y el error 500 lo devuelve al
 * navegador para que soporte encuentre el detalle en el registro.
 *
 *   LOG_FORMAT        json | text (por defecto json en producción, text fuera de ella)
 *   SLOW_REQUEST_MS   solicitudes más lentas que esto se registran como aviso (1500)
 */

const requestStore = new AsyncLocalStorage();
const REQUEST_ID_PATTERN = /^[A-Za-z0-9._-]{8,64}$/;
export const DEFAULT_SLOW_REQUEST_MS = 1500;

export function logFormat(env = process.env) {
  const value = (env.LOG_FORMAT || '').trim().toLowerCase();
  if (value === 'json' || value === 'text') return value;
  return env.NODE_ENV === 'production' ? 'json' : 'text';
}

export function slowRequestMs(env = process.env) {
  const value = Number(env.SLOW_REQUEST_MS);
  return Number.isFinite(value) && value > 0 ? value : DEFAULT_SLOW_REQUEST_MS;
}

/** Identificador de la solicitud en curso (o undefined fuera de una solicitud). */
export function currentRequestId() {
  return requestStore.getStore()?.requestId;
}

/** Usa el X-Request-Id que manda el proxy si tiene forma válida; si no, genera uno. */
export function resolveRequestId(header) {
  const value = typeof header === 'string' ? header.trim() : '';
  return REQUEST_ID_PATTERN.test(value) ? value : randomUUID();
}

function serializeError(err) {
  return { name: err.name, message: err.message, stack: err.stack, ...(err.code ? { code: err.code } : {}) };
}

/** Una línea JSON del registro. Los Error se guardan con su pila. */
export function formatJsonLine(level, args, extra = {}) {
  const fields = {};
  const parts = [];
  for (const arg of args) {
    if (arg instanceof Error) fields.error = serializeError(arg);
    else parts.push(arg);
  }
  const requestId = currentRequestId();
  return JSON.stringify({
    time: new Date().toISOString(),
    level,
    msg: format(...parts),
    ...(requestId ? { requestId } : {}),
    ...extra,
    ...fields,
  });
}

const original = {
  log: console.log.bind(console),
  info: console.info.bind(console),
  warn: console.warn.bind(console),
  error: console.error.bind(console),
};
let installedFormat = null;

/**
 * Hace que console.log/info/warn/error escriban JSON (con LOG_FORMAT=json). Así los mensajes
 * existentes del servidor no cambian y todos salen en el mismo formato. Idempotente.
 */
export function installConsoleFormat(env = process.env) {
  installedFormat = logFormat(env);
  if (installedFormat !== 'json') return installedFormat;
  const levels = { log: 'info', info: 'info', warn: 'warn', error: 'error' };
  for (const [method, level] of Object.entries(levels)) {
    const write = method === 'warn' || method === 'error' ? original.error : original.log;
    console[method] = (...args) => write(formatJsonLine(level, args));
  }
  return installedFormat;
}

/** Evento con campos propios: en JSON van como claves; en texto, al final de la línea. */
export function logEvent(level, msg, fields = {}) {
  const method = level === 'error' ? 'error' : level === 'warn' ? 'warn' : 'log';
  if (installedFormat === 'json') {
    const write = method === 'log' ? original.log : original.error;
    write(formatJsonLine(level, [msg], fields));
    return;
  }
  const requestId = currentRequestId();
  const detail = Object.entries({ ...fields, ...(requestId ? { requestId } : {}) })
    .filter(([, value]) => value !== undefined)
    .map(([key, value]) => `${key}=${typeof value === 'object' ? JSON.stringify(value) : value}`)
    .join(' ');
  console[method](detail ? `${msg} ${detail}` : msg);
}

/**
 * Middleware: asigna el identificador de la solicitud (cabecera X-Request-Id de ida y vuelta) y,
 * al terminar, registra las respuestas 5xx y las lentas. El acceso normal lo registra Caddy.
 */
export function requestContext({ env = process.env } = {}) {
  const slowMs = slowRequestMs(env);
  return (req, res, next) => {
    const requestId = resolveRequestId(req.get('x-request-id'));
    req.requestId = requestId;
    res.setHeader('X-Request-Id', requestId);
    const startedAt = process.hrtime.bigint();
    res.on('finish', () => {
      const durationMs = Math.round(Number(process.hrtime.bigint() - startedAt) / 1e6);
      const isServerError = res.statusCode >= 500;
      if (!isServerError && durationMs < slowMs) return;
      requestStore.run({ requestId }, () => {
        logEvent(isServerError ? 'error' : 'warn', isServerError ? 'Respuesta con error del servidor' : 'Solicitud lenta', {
          method: req.method,
          path: req.originalUrl.split('?')[0],
          status: res.statusCode,
          durationMs,
        });
      });
    });
    requestStore.run({ requestId }, next);
  };
}

/** Errores que nadie capturó: se registran con su pila; una excepción no capturada cierra el proceso. */
export function installProcessHandlers(onFatal) {
  process.on('unhandledRejection', (reason) => {
    const err = reason instanceof Error ? reason : new Error(String(reason));
    console.error('Promesa rechazada sin manejar:', err);
  });
  process.on('uncaughtException', (err) => {
    console.error('Excepción no capturada; el servidor se reinicia:', err);
    onFatal?.(err);
  });
}

/**
 * Correo enmascarado para los registros («ma•••••@dominio.com»): permite reconocer el caso sin
 * dejar el dato personal completo en los logs (auditoría 2026-11-30, S-11; Ley 1581 de 2012).
 */
export function maskEmail(email) {
  const [user, domain] = String(email ?? '').split('@');
  if (!domain) return '***';
  return `${user.slice(0, 2)}${'•'.repeat(Math.max(1, user.length - 2))}@${domain}`;
}
