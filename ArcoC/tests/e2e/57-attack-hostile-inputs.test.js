// ATAQUE — Entradas hostiles en todas las rutas. No importa qué responda cada ruta, sino que:
//   - nunca responda 5xx (un 500 es una excepción no controlada: hay un error de validación o de SQL);
//   - los errores salgan como JSON con `error` (nada de páginas HTML ni pilas de llamadas);
//   - la contaminación de prototipo no convierta a nadie en admin.
// Cada ruta se ataca con la sesión que le corresponde (admin, estudiante o ninguna), para pasar el
// control de acceso y llegar a la validación.
import { test, expect } from '@playwright/test';
import { listApiRoutes, fillPath, HOSTILE_BODIES, HOSTILE_PARAMS } from '../helpers/apiRoutes.js';
import { adminSession, newApiContext } from '../helpers/adminHelper.js';
import { API_ORIGIN } from '../helpers/urls.js';

const BASE = `${API_ORIGIN}`;
const ROUTES = listApiRoutes();
// Cerrar sesión revoca la sesión que usan las demás llamadas; se ataca aparte
const SKIP = new Set(['POST /api/logout']);
const WITH_BODY = ROUTES.filter((r) => ['POST', 'PUT', 'PATCH'].includes(r.method) && !SKIP.has(`${r.method} ${r.path}`));
const WITH_PARAMS = ROUTES.filter((r) => r.path.includes(':') && !SKIP.has(`${r.method} ${r.path}`));

async function studentContext(email) {
  const ctx = await newApiContext();
  await ctx.post(`${BASE}/api/test-reset`, { data: { email, password: 'Atacante2026!' } });
  const login = await ctx.post(`${BASE}/api/login`, { data: { email, password: 'Atacante2026!' } });
  expect(login.ok()).toBeTruthy();
  return ctx;
}

async function send(ctx, method, url, body, raw = false) {
  const opts = { failOnStatusCode: false, maxRedirects: 0 };
  if (method === 'GET') return ctx.get(url, opts);
  if (method === 'DELETE') return ctx.delete(url, opts);
  return ctx.fetch(url, raw
    ? { method, headers: { 'Content-Type': 'application/json' }, data: body, ...opts }
    : { method, data: body, ...opts });
}

/** Problema de la respuesta o null si está bien. */
async function problemOf(res) {
  const status = res.status();
  if (status >= 500) return `${status} ${(await res.text()).slice(0, 160)}`;
  if (status >= 400) {
    const type = res.headers()['content-type'] || '';
    if (!type.includes('json')) return `${status} sin JSON (${type || 'sin content-type'})`;
    const body = await res.json().catch(() => null);
    if (!body || typeof body.error !== 'string') return `${status} sin campo error`;
    if (/at \w+ \(|node_modules|SQLITE_|syntax error at or near/i.test(JSON.stringify(body))) return `${status} filtra detalles internos`;
  }
  return null;
}

test.describe('Ataque: entradas hostiles en todas las rutas', () => {
  test.setTimeout(300000);

  let admin;
  let student;
  let anon;

  test.beforeAll(async () => {
    admin = await adminSession();
    student = await studentContext('ataque_entradas@test.com');
    anon = await newApiContext();
  });

  test.afterAll(async () => {
    await admin?.dispose();
    await student?.dispose();
    await anon?.dispose();
  });

  const contextFor = (route) => (route.guard === 'admin' ? admin.ctx : route.guard === 'student' ? student : anon);

  test('Cuerpos hostiles en cada ruta con cuerpo: nunca 5xx y errores en JSON', async () => {
    const failures = [];
    for (const route of WITH_BODY) {
      const url = BASE + fillPath(route.path);
      for (const [label, body] of HOSTILE_BODIES) {
        const res = await send(contextFor(route), route.method, url, body);
        const problem = await problemOf(res);
        if (problem) failures.push(`${route.method} ${route.path} [${label}] → ${problem}`);
      }
    }
    expect(failures).toEqual([]);
  });

  test('JSON malformado o con el tipo equivocado: 400 controlado, nunca 5xx', async () => {
    const malformed = ['{', '{"a":', 'null', '"texto"', '[1,2', '{"a":1}}', '\u0000\u0001'];
    const failures = [];
    for (const route of WITH_BODY.slice(0, 40)) {
      const url = BASE + fillPath(route.path);
      for (const raw of malformed) {
        const res = await send(contextFor(route), route.method, url, raw, true);
        const problem = await problemOf(res);
        if (problem) failures.push(`${route.method} ${route.path} [${JSON.stringify(raw)}] → ${problem}`);
      }
    }
    expect(failures).toEqual([]);
  });

  test('Parámetros de ruta hostiles: nunca 5xx', async () => {
    const failures = [];
    for (const route of WITH_PARAMS) {
      for (const value of HOSTILE_PARAMS) {
        const res = await send(contextFor(route), route.method, BASE + fillPath(route.path, value), {});
        const problem = await problemOf(res);
        if (problem) failures.push(`${route.method} ${route.path} [${value.slice(0, 20)}] → ${problem}`);
      }
    }
    expect(failures).toEqual([]);
  });

  test('Consultas hostiles en los listados (paginación, búsqueda, filtros): nunca 5xx', async () => {
    const queries = [
      'page=-1&limit=-5', 'page=1e9&limit=1e9', 'page=abc&limit=xyz',
      "search=%27%20OR%201%3D1--", 'search=%25%25%25%25', 'search=' + 'x'.repeat(3000),
      'status[]=a&status[]=b', 'cohort[$ne]=x', 'search[]=a&search[]=b', 'sort=__proto__',
    ];
    const listRoutes = ROUTES.filter((r) => r.method === 'GET' && !r.path.includes(':'));
    const failures = [];
    for (const route of listRoutes) {
      for (const q of queries) {
        const res = await send(contextFor(route), 'GET', `${BASE}${route.path}?${q}`);
        const problem = await problemOf(res);
        if (problem) failures.push(`GET ${route.path}?${q.slice(0, 30)} → ${problem}`);
      }
    }
    expect(failures).toEqual([]);
  });

  test('La contaminación de prototipo no da privilegios de admin', async () => {
    const polluted = JSON.parse('{"__proto__":{"role":"admin","isAdmin":true},"constructor":{"prototype":{"role":"admin"}}}');
    for (const path of ['/api/student/onboarding', '/api/support-cases', '/api/student/consent']) {
      await student.post(BASE + path, { data: polluted, failOnStatusCode: false });
    }
    const after = await student.get(`${BASE}/api/admin/students`, { failOnStatusCode: false });
    expect(after.status()).toBe(403);
    const me = await (await student.get(`${BASE}/api/student/me`)).json();
    expect(me.student?.role ?? me.role).not.toBe('admin');
  });
});
