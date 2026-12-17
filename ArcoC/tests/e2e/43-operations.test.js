import { test, expect } from '@playwright/test';
import { spawnSync } from 'child_process';
import path from 'path';
import { pathToFileURL } from 'url';
import { API, adminSession } from '../helpers/adminHelper.js';
import { formatJsonLine, logFormat, resolveRequestId, slowRequestMs } from '../../server/services/logger.js';
import { SERVER_CONFIG_RULES, serverConfigReadiness } from '../../server/services/launchReadiness.js';
import { parseArgs, percentile, summarize } from '../../scripts/load-test.mjs';
import { API_ORIGIN } from '../helpers/urls.js';

const BACKEND = API.replace(/\/api$/, '');
const UUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/;

const PRODUCTION_ENV = Object.freeze({
  NODE_ENV: 'production',
  DATABASE_URL: 'postgresql://carm_user:clave@postgres:5432/carm_master',
  JWT_SECRET: 'j'.repeat(48),
  BIOMETRIC_ENCRYPTION_KEY: 'b'.repeat(48),
  APP_PUBLIC_URL: 'https://cursos.ejemplo.co',
  ALLOWED_ORIGINS: 'https://cursos.ejemplo.co',
  SMTP_HOST: 'smtp.ejemplo.co',
  TRUST_PROXY: '1',
});

test.describe('Operación en producción: registro, configuración y carga', () => {
  test('Registro estructurado: JSON en producción con el identificador de la solicitud', async () => {
    // Formato por entorno
    expect(logFormat({ NODE_ENV: 'production' })).toBe('json');
    expect(logFormat({})).toBe('text');
    expect(logFormat({ NODE_ENV: 'production', LOG_FORMAT: 'text' })).toBe('text');
    expect(slowRequestMs({})).toBe(1500);
    expect(slowRequestMs({ SLOW_REQUEST_MS: '300' })).toBe(300);

    // X-Request-Id: se respeta uno válido del proxy; si no, se genera
    expect(resolveRequestId('caddy-req-12345678')).toBe('caddy-req-12345678');
    expect(resolveRequestId('corto')).toMatch(UUID);
    expect(resolveRequestId('con espacios y <html> 1234')).toMatch(UUID);
    expect(resolveRequestId(undefined)).toMatch(UUID);

    // Una línea: nivel, mensaje con formato y el error con su pila
    const line = JSON.parse(formatJsonLine('error', ['Falló %s:', 'el correo', new Error('SMTP caído')], { path: '/api/x' }));
    expect(line).toMatchObject({ level: 'error', msg: 'Falló el correo:', path: '/api/x' });
    expect(line.error).toMatchObject({ name: 'Error', message: 'SMTP caído' });
    expect(line.error.stack).toContain('SMTP caído');
    expect(Date.parse(line.time)).not.toBeNaN();

    // En un proceso con LOG_FORMAT=json, console.* escribe JSON (stdout para log, stderr para error)
    const loggerUrl = pathToFileURL(path.resolve('server/services/logger.js')).href;
    const script = `
      const { installConsoleFormat } = await import(${JSON.stringify(loggerUrl)});
      installConsoleFormat();
      console.log('Servidor en el puerto %d', 5000);
      console.error('Error revisando:', new Error('boom'));
    `;
    const child = spawnSync(process.execPath, ['--input-type=module', '-e', script], {
      env: { ...process.env, LOG_FORMAT: 'json' },
      encoding: 'utf8',
    });
    expect(child.status, child.stderr).toBe(0);
    expect(JSON.parse(child.stdout.trim())).toMatchObject({ level: 'info', msg: 'Servidor en el puerto 5000' });
    const errorLine = JSON.parse(child.stderr.trim());
    expect(errorLine).toMatchObject({ level: 'error', msg: 'Error revisando:', error: { message: 'boom' } });
  });

  test('El backend devuelve X-Request-Id y responde 400 a un JSON mal formado', async ({ request }) => {
    const health = await request.get(`${BACKEND}/health`);
    expect(health.status()).toBe(200);
    expect(health.headers()['x-request-id']).toMatch(UUID);

    const echoed = await request.get(`${BACKEND}/health`, { headers: { 'X-Request-Id': 'caddy-abcdef123456' } });
    expect(echoed.headers()['x-request-id']).toBe('caddy-abcdef123456');

    const notFound = await request.get(`${API}/no-existe-${Date.now()}`);
    expect(notFound.status()).toBe(404);
    expect(notFound.headers()['x-request-id']).toMatch(UUID);

    // Antes el manejador global convertía el error de express.json en 500
    const malformed = await request.post(`${API}/login`, {
      headers: { 'Content-Type': 'application/json' },
      data: '{"email": "a@b.co", ',
    });
    expect(malformed.status()).toBe(400);
    expect(await malformed.json()).toEqual({ error: 'El cuerpo de la solicitud no es JSON válido.' });
  });

  test('Preparación del lanzamiento: la configuración del servidor para producción', async () => {
    // Todo bien
    expect(serverConfigReadiness(PRODUCTION_ENV)).toMatchObject({ id: 'server_config', ok: true, missing: [], detail: 'Lista para producción' });

    // Cada regla falla sola con su variable
    const broken = {
      NODE_ENV: 'development',
      DATABASE_URL: '',
      JWT_SECRET: 'corto',
      BIOMETRIC_ENCRYPTION_KEY: PRODUCTION_ENV.JWT_SECRET, // la misma clave que las sesiones
      APP_PUBLIC_URL: 'http://cursos.ejemplo.co',
      ALLOWED_ORIGINS: 'https://cursos.ejemplo.co,http://localhost:3000',
      SMTP_HOST: '',
      TRUST_PROXY: '',
    };
    for (const rule of SERVER_CONFIG_RULES) {
      const result = serverConfigReadiness({ ...PRODUCTION_ENV, [rule.key]: broken[rule.key] });
      expect(result.ok, rule.key).toBe(false);
      expect(result.missing, rule.key).toEqual([rule.key]);
      expect(result.detail).toBe(`Falta: ${rule.label}`);
    }
    // MAIL_TRANSPORT=log desactiva el correo aunque haya SMTP_HOST
    expect(serverConfigReadiness({ ...PRODUCTION_ENV, MAIL_TRANSPORT: 'log' }).missing).toEqual(['SMTP_HOST']);

    // El panel la incluye y nunca expone valores (en desarrollo no está lista)
    const admin = await adminSession();
    const res = await admin.get('/admin/launch-readiness');
    expect(res.status()).toBe(200);
    const body = await res.json();
    const check = body.checks.find((c) => c.id === 'server_config');
    expect(check).toMatchObject({ label: 'Configuración del servidor', ok: false });
    expect(check.missing).toContain('NODE_ENV');
    expect(body.ready).toBe(false);
    const raw = JSON.stringify(body);
    for (const key of ['JWT_SECRET', 'BIOMETRIC_ENCRYPTION_KEY', 'DATABASE_URL', 'SMTP_PASS']) {
      if (process.env[key]) expect(raw).not.toContain(process.env[key]);
    }
    await admin.dispose();
  });

  test('Prueba de carga: reglas del script y una corrida corta contra /health', async () => {
    // Opciones y protecciones. La URL por defecto es la del script (npm run load-test contra el backend
    // de desarrollo), no la del backend de esta corrida: con E2E_API_PORT son distintas
    expect(parseArgs([])).toMatchObject({ url: 'http://localhost:5000', paths: ['/health'], duration: 10, concurrency: 10 });
    expect(parseArgs(['--path', 'api/legal', '--header', 'X-Test: 1']).paths).toEqual(['/api/legal']);
    expect(parseArgs(['--header', 'X-Test: 1']).headers).toEqual({ 'x-test': '1' });
    expect(() => parseArgs(['--url', 'https://cursos.ejemplo.co'])).toThrow(/no es local/);
    expect(parseArgs(['--url', 'https://cursos.ejemplo.co', '--allow-remote']).allowRemote).toBe(true);
    expect(() => parseArgs(['--concurrency', '2.5'])).toThrow(/entero/);
    expect(() => parseArgs(['--nada'])).toThrow(/desconocida/);

    // Percentiles y umbrales (los 429 del límite de solicitudes van aparte)
    expect(percentile([1, 2, 3, 4, 5, 6, 7, 8, 9, 10], 50)).toBe(5);
    expect(percentile([1, 2, 3, 4, 5, 6, 7, 8, 9, 10], 95)).toBe(10);
    expect(percentile([], 95)).toBeNull();
    const opts = { url: `${API_ORIGIN}`, paths: ['/health'], concurrency: 2, maxErrorRate: 1, maxP95: 50 };
    const summary = summarize({ latencies: [10, 20, 30, 40], statuses: { 200: 2, 429: 1, 500: 1 }, failures: 0, elapsedMs: 1000, opts });
    expect(summary).toMatchObject({ requests: 4, rateLimited: 1, errorRatePercent: 33.3, ok: false });
    expect(summary.latencyMs).toMatchObject({ p50: 20, p95: 40, max: 40 });

    // Corrida real: 2 s con 4 clientes contra /health (fuera de /api, sin límite)
    const run = spawnSync(process.execPath, [
      'scripts/load-test.mjs', '--url', BACKEND, '--duration', '2', '--concurrency', '4', '--max-p95', '2000', '--json',
    ], { encoding: 'utf8', timeout: 30000 });
    expect(run.status, run.stderr || run.stdout).toBe(0);
    const result = JSON.parse(run.stdout);
    expect(result.ok).toBe(true);
    expect(result.requests).toBeGreaterThan(10);
    expect(result.statuses['200']).toBe(result.requests);
    expect(result.latencyMs.p95).toBeGreaterThan(0);
  });

  test('PostgreSQL corta las conexiones inactivas: el backend sigue en pie y vuelve a consultar', async ({ request }) => {
    // Pasa al reiniciar PostgreSQL o Docker. El ensayo del montaje en ARM64 (2026-12-17) lo encontró:
    // sin manejador de 'error' en el pool, cada conexión cortada era una excepción no capturada y el
    // backend entero se apagaba, con la supervisión de los exámenes en curso.
    test.skip(!process.env.DATABASE_URL, 'Solo con PostgreSQL (npm run test:pg; el CI lo corre)');
    const { default: pg } = await import('pg');
    let intento = 0;
    // Un inicio de sesión con un correo que no existe consulta la base y responde 401; un 500 sería
    // una consulta fallida y un error de conexión, el backend caído
    const consultar = () => request.post(`${API}/login`, {
      data: { email: `sin.cuenta.${intento++}@conexiones.test`, password: 'no-es-la-clave-123' },
    });
    // Varias a la vez: el pool del backend queda con clientes inactivos (los cierra a los 10 s)
    for (const respuesta of await Promise.all([1, 2, 3, 4].map(consultar))) expect(respuesta.status()).toBe(401);

    const admin = new pg.Client({ connectionString: process.env.DATABASE_URL });
    await admin.connect();
    try {
      const { rows } = await admin.query(`SELECT pg_terminate_backend(pid) AS cortada FROM pg_stat_activity
        WHERE application_name = 'carm-backend' AND state = 'idle' AND pid <> pg_backend_pid()`);
      expect(rows.length, 'el backend debía tener conexiones inactivas que cortar').toBeGreaterThan(0);
      expect(rows.every((row) => row.cortada)).toBe(true);
    } finally {
      await admin.end();
    }

    // El mismo proceso sigue respondiendo y abre conexiones nuevas
    await expect.poll(async () => (await consultar()).status(), { timeout: 10_000 }).toBe(401);
    const salud = await (await request.get(`${BACKEND}/health`)).json();
    expect(salud).toMatchObject({ status: 'healthy', database: 'postgresql' });
  });
});
