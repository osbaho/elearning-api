#!/usr/bin/env node
/**
 * Verificación tras un despliegue (docs/GUIA_DE_MONTAJE.md paso 9, GUIA_DEL_SERVIDOR.md «El día del
 * despliegue», DOCUMENTATION.md §12.8): revisa desde afuera, como lo vería un estudiante, que el servidor
 * publicado esté bien armado. Solo lee: no inicia sesión, no crea nada y hace unas 15 solicitudes. Sin
 * dependencias.
 *
 *   npm run verify:deploy -- --url https://cursos.midominio.com
 *   npm run verify:deploy -- --url https://cursos.midominio.com --json
 *   npm run verify:deploy -- --url http://localhost:3000 --api http://localhost:5000     (desarrollo)
 *
 * Opciones: --url (la dirección pública), --api (solo en desarrollo, cuando la API no va por la misma
 * dirección), --timeout (ms por solicitud, 10000), --min-cert-days (días mínimos de vigencia del
 * certificado, 14), --json.
 *
 * Cada revisión termina en ok, aviso o falla. Sale con código 1 si alguna falla. Los avisos (documentos
 * legales en borrador, certificado por vencer, revisiones de HTTPS sobre http://) no cambian el código.
 */

import tls from 'node:tls';
import { pathToFileURL } from 'node:url';

const HELP = `Uso: node scripts/verificar-despliegue.mjs --url https://cursos.midominio.com
       [--api http://localhost:5000] [--timeout 10000] [--min-cert-days 14] [--json]`;

export function parseArgs(argv) {
  const opts = { url: null, api: null, timeout: 10000, minCertDays: 14, json: false };
  for (let i = 0; i < argv.length; i++) {
    const arg = argv[i];
    const next = () => {
      const value = argv[++i];
      if (value === undefined) throw new Error(`Falta el valor de ${arg}`);
      return value;
    };
    if (arg === '--url') opts.url = next();
    else if (arg === '--api') opts.api = next();
    else if (arg === '--timeout') opts.timeout = Number(next());
    else if (arg === '--min-cert-days') opts.minCertDays = Number(next());
    else if (arg === '--json') opts.json = true;
    else if (arg === '--help' || arg === '-h') opts.help = true;
    else throw new Error(`Opción desconocida: ${arg}`);
  }
  if (opts.help) return opts;
  if (!opts.url) throw new Error('Indica la dirección con --url');
  for (const key of ['url', 'api']) {
    if (!opts[key]) continue;
    const parsed = new URL(opts[key]);
    if (!['http:', 'https:'].includes(parsed.protocol)) throw new Error(`--${key} debe empezar por http:// o https://`);
    opts[key] = parsed.origin;
  }
  if (!Number.isFinite(opts.timeout) || opts.timeout <= 0) throw new Error('--timeout debe ser un número positivo');
  if (!Number.isFinite(opts.minCertDays) || opts.minCertDays < 0) throw new Error('--min-cert-days debe ser 0 o más');
  return opts;
}

const ok = (name, detail) => ({ name, status: 'ok', detail });
const warn = (name, detail) => ({ name, status: 'aviso', detail });
const fail = (name, detail) => ({ name, status: 'falla', detail });

/** Días de vigencia del certificado TLS de host:port. */
export function certificateDays(host, port = 443, timeout = 10000) {
  return new Promise((resolve, reject) => {
    const socket = tls.connect({ host, port, servername: host, timeout }, () => {
      const cert = socket.getPeerCertificate();
      const authorized = socket.authorized;
      const error = socket.authorizationError;
      socket.end();
      if (!authorized) return reject(new Error(`certificado no válido (${error})`));
      resolve({ days: Math.floor((new Date(cert.valid_to) - Date.now()) / 86400000), issuer: cert.issuer?.O || cert.issuer?.CN || '' });
    });
    socket.on('timeout', () => { socket.destroy(); reject(new Error('sin respuesta')); });
    socket.on('error', reject);
  });
}

/**
 * Corre las revisiones. `deps` permite probarlas sin red: fetch y certificateDays.
 * Devuelve { checks: [{ name, status, detail }], failed, warnings }.
 */
export async function runChecks(opts, deps = {}) {
  const doFetch = deps.fetch || fetch;
  const certDays = deps.certificateDays || certificateDays;
  const base = opts.url;
  const api = opts.api || base;
  const https = base.startsWith('https:');
  const checks = [];

  const get = async (url, init = {}) => {
    const started = performance.now();
    const res = await doFetch(url, { redirect: 'manual', signal: AbortSignal.timeout(opts.timeout), ...init });
    return { res, ms: Math.round(performance.now() - started) };
  };
  // Cada revisión aislada: un error de red en una no detiene las demás
  const check = async (name, fn) => {
    try {
      checks.push(await fn());
    } catch (err) {
      checks.push(fail(name, `no respondió: ${err.cause?.code || err.message}`));
    }
  };
  const isLoginRedirect = (res) => [302, 303, 307, 308].includes(res.status) && /\/login\b/.test(res.headers.get('location') || '');

  // 1. HTTPS y certificado
  if (https) {
    const { hostname, port } = new URL(base);
    await check('Certificado HTTPS', async () => {
      const { days, issuer } = await certDays(hostname, Number(port) || 443, opts.timeout);
      const detail = `vence en ${days} días${issuer ? ` (${issuer})` : ''}`;
      if (days < 0) return fail('Certificado HTTPS', 'vencido');
      return days < opts.minCertDays ? warn('Certificado HTTPS', `${detail}: Caddy lo renueva solo; si no, revisa sus registros`) : ok('Certificado HTTPS', detail);
    });
    await check('http:// lleva a https://', async () => {
      const { res } = await get(base.replace(/^https:/, 'http:') + '/');
      const location = res.headers.get('location') || '';
      return [301, 302, 307, 308].includes(res.status) && location.startsWith('https://')
        ? ok('http:// lleva a https://', `${res.status} → ${location}`)
        : fail('http:// lleva a https://', `respondió ${res.status} sin redirigir a https://`);
    });
  } else {
    checks.push(warn('Certificado HTTPS', 'la dirección es http://: en producción debe ser https://'));
  }

  // 2. Servicio en pie
  await check('La API responde', async () => {
    const { res, ms } = await get(`${api}/api/health`);
    const body = res.ok ? await res.json().catch(() => null) : null;
    if (body?.status !== 'healthy') return fail('La API responde', `/api/health respondió ${res.status}`);
    return ms > 1500 ? warn('La API responde', `sana, pero tardó ${ms} ms`) : ok('La API responde', `sana en ${ms} ms`);
  });
  await check('Detalle interno oculto', async () => {
    const { res } = await get(`${base}/health`);
    const body = await res.text();
    return /schemaVersion|"database"/.test(body)
      ? fail('Detalle interno oculto', '/health es público: muestra la base y la migración (en producción solo se consulta desde el servidor)')
      : ok('Detalle interno oculto', `/health no expone el detalle (${res.status})`);
  });

  // 3. Portada y cabeceras de seguridad
  await check('Portada', async () => {
    const { res, ms } = await get(`${base}/`);
    if (res.status !== 200) return fail('Portada', `respondió ${res.status}`);
    const problems = [];
    if (https && !/max-age=\d{7,}/.test(res.headers.get('strict-transport-security') || '')) problems.push('falta HSTS');
    if ((res.headers.get('x-content-type-options') || '').toLowerCase() !== 'nosniff') problems.push('falta X-Content-Type-Options');
    if (res.headers.get('x-powered-by')) problems.push(`expone X-Powered-By (${res.headers.get('x-powered-by')})`);
    if (/caddy|express|next/i.test(res.headers.get('server') || '')) problems.push(`expone Server (${res.headers.get('server')})`);
    if (!problems.length) return ok('Portada', `200 en ${ms} ms, cabeceras de seguridad presentes`);
    return (https ? fail : warn)('Portada', problems.join('; '));
  });
  await check('robots.txt', async () => {
    const { res } = await get(`${base}/robots.txt`);
    const body = res.ok ? await res.text() : '';
    return /Disallow:\s*\/course/i.test(body) && /Disallow:\s*\/admin/i.test(body)
      ? ok('robots.txt', 'no indexa el curso ni el panel')
      : warn('robots.txt', `respondió ${res.status} sin excluir /course y /admin`);
  });

  // 4. Lo privado sigue privado sin sesión
  await check('Sesión anónima', async () => {
    const { res } = await get(`${api}/api/auth/session`);
    const body = await res.json().catch(() => null);
    return res.status === 200 && body?.loggedIn === false
      ? ok('Sesión anónima', '/api/auth/session dice que no hay sesión')
      : fail('Sesión anónima', `respondió ${res.status}`);
  });
  await check('Panel cerrado sin sesión', async () => {
    const { res } = await get(`${api}/api/admin/students?limit=1`);
    return [401, 403].includes(res.status)
      ? ok('Panel cerrado sin sesión', `la API del panel responde ${res.status}`)
      : fail('Panel cerrado sin sesión', `la API del panel respondió ${res.status}`);
  });
  for (const [name, path] of [
    ['Curso cerrado sin sesión', '/course'],
    ['Videos cerrados sin sesión', '/videos/modulo1/verificacion.mp4'],
    ['Simulador cerrado sin sesión', '/webgl/index.html'],
  ]) {
    await check(name, async () => {
      // Como un navegador que abre el enlace en la pestaña: debe llevar al inicio de sesión
      const page = (await get(`${base}${path}`, { headers: { accept: 'text/html' } })).res;
      // Como el reproductor de video o el simulador: debe negarse (401/403), nunca entregar el archivo
      const asset = (await get(`${base}${path}`, { headers: { accept: '*/*' } })).res;
      const pageOk = isLoginRedirect(page) || [401, 403].includes(page.status);
      const assetOk = isLoginRedirect(asset) || [401, 403].includes(asset.status);
      return pageOk && assetOk
        ? ok(name, `sin sesión: ${page.status} al abrirlo, ${asset.status} al pedirlo como archivo`)
        : fail(name, `sin sesión respondió ${page.status} / ${asset.status}: debería llevar al inicio de sesión o negarse`);
    });
  }

  // 5. Documentos legales completos
  await check('Documentos legales', async () => {
    const { res } = await get(`${api}/api/legal`);
    const body = await res.json().catch(() => null);
    if (!res.ok || !body?.documents) return fail('Documentos legales', `/api/legal respondió ${res.status}`);
    const pending = [...new Set(JSON.stringify(body.documents).match(/\[pendiente:[^\]]*\]/g) || [])];
    if (pending.length) return fail('Documentos legales', `faltan datos del responsable: ${pending.slice(0, 3).join(', ')}${pending.length > 3 ? '…' : ''}`);
    return body.draft
      ? warn('Documentos legales', `versión ${body.version} todavía en borrador (falta la revisión del abogado)`)
      : ok('Documentos legales', `versión ${body.version}`);
  });

  return {
    url: base,
    checkedAt: new Date().toISOString(),
    checks,
    failed: checks.filter((c) => c.status === 'falla').length,
    warnings: checks.filter((c) => c.status === 'aviso').length,
  };
}

export function formatReport(report) {
  const icon = { ok: '✅', aviso: '⚠️ ', falla: '❌' };
  const lines = [`Verificación de ${report.url}`, ''];
  for (const c of report.checks) lines.push(`${icon[c.status]} ${c.name}: ${c.detail}`);
  lines.push('');
  lines.push(report.failed
    ? `${report.failed} falla(s) y ${report.warnings} aviso(s). Corrige las fallas antes de abrir a estudiantes.`
    : `Sin fallas${report.warnings ? ` (${report.warnings} aviso(s))` : ''}.`);
  return lines.join('\n');
}

async function main() {
  let opts;
  try {
    opts = parseArgs(process.argv.slice(2));
  } catch (err) {
    console.error(`${err.message}\n${HELP}`);
    process.exit(2);
  }
  if (opts.help) {
    console.log(HELP);
    return;
  }
  const report = await runChecks(opts);
  console.log(opts.json ? JSON.stringify(report, null, 2) : formatReport(report));
  process.exitCode = report.failed ? 1 : 0;
}

if (import.meta.url === pathToFileURL(process.argv[1] || '').href) main();
