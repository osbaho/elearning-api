// ATAQUE — Matriz de autorización. No prueba que las rutas funcionen: prueba que NINGUNA ruta
// protegida responda a quien no debe. Recorre todas las rutas del código (tests/helpers/apiRoutes.js):
//   - sin sesión, toda ruta de estudiante o de admin → 401;
//   - con sesión de estudiante, toda ruta de admin → 403;
//   - con una sesión cerrada (logout) o una cookie manipulada → 401;
//   - nunca 2xx ni 5xx en esos casos (un 500 también es un hallazgo: el control falló antes de responder).
import { test, expect } from '@playwright/test';
import { listApiRoutes, fillPath, INTENTIONALLY_PUBLIC } from '../helpers/apiRoutes.js';
import { newApiContext } from '../helpers/adminHelper.js';
import { API_ORIGIN } from '../helpers/urls.js';

const BASE = `${API_ORIGIN}`;
const ROUTES = listApiRoutes();

async function call(ctx, route, extra = {}) {
  const url = BASE + fillPath(route.path);
  const opts = { failOnStatusCode: false, maxRedirects: 0, ...extra };
  if (route.method === 'GET') return ctx.get(url, opts);
  if (route.method === 'DELETE') return ctx.delete(url, opts);
  return ctx.fetch(url, { method: route.method, data: {}, ...opts });
}

async function studentContext(email) {
  const ctx = await newApiContext();
  const reset = await ctx.post(`${BASE}/api/test-reset`, { data: { email, password: 'Atacante2026!' } });
  expect(reset.ok(), `test-reset de ${email}`).toBeTruthy();
  const login = await ctx.post(`${BASE}/api/login`, { data: { email, password: 'Atacante2026!' } });
  expect(login.ok(), `login de ${email}`).toBeTruthy();
  return ctx;
}

test.describe('Ataque: matriz de autorización sobre todas las rutas', () => {
  test('El inventario de rutas se lee del código y ninguna ruta es pública sin estar en la lista blanca', () => {
    expect(ROUTES.length).toBeGreaterThan(60);
    const accidentalPublic = ROUTES
      .filter((r) => r.guard === 'public')
      .map((r) => `${r.method} ${r.path}`)
      .filter((key) => !INTENTIONALLY_PUBLIC.has(key));
    expect(accidentalPublic, 'rutas sin authenticateToken ni requireAdmin que no están declaradas como públicas').toEqual([]);
  });

  test('Sin sesión: toda ruta de estudiante o de admin responde 401', async () => {
    const anon = await newApiContext();
    const failures = [];
    try {
      for (const route of ROUTES.filter((r) => r.guard !== 'public')) {
        const res = await call(anon, route);
        if (res.status() !== 401) failures.push(`${route.method} ${route.path} → ${res.status()}`);
      }
    } finally {
      await anon.dispose();
    }
    expect(failures).toEqual([]);
  });

  test('Con sesión de estudiante: toda ruta de admin responde 403 (nunca 2xx ni 5xx)', async () => {
    const student = await studentContext('ataque_authz@test.com');
    const failures = [];
    try {
      for (const route of ROUTES.filter((r) => r.guard === 'admin')) {
        const res = await call(student, route);
        if (res.status() !== 403) failures.push(`${route.method} ${route.path} → ${res.status()}`);
      }
    } finally {
      await student.dispose();
    }
    expect(failures).toEqual([]);
  });

  test('Una sesión cerrada con logout no vuelve a servir en ninguna ruta protegida', async () => {
    const student = await studentContext('ataque_logout@test.com');
    const cookies = await student.storageState();
    const tokenCookie = cookies.cookies.find((c) => c.name === 'token');
    expect(tokenCookie, 'la sesión vive en la cookie token').toBeTruthy();
    expect((await student.post(`${BASE}/api/logout`)).ok()).toBeTruthy();
    await student.dispose();

    // Otro cliente reutiliza la cookie robada después del logout
    const thief = await newApiContext();
    const failures = [];
    try {
      for (const route of ROUTES.filter((r) => r.guard === 'student')) {
        const res = await call(thief, route, { headers: { Cookie: `token=${tokenCookie.value}` } });
        if (res.status() !== 401) failures.push(`${route.method} ${route.path} → ${res.status()}`);
      }
    } finally {
      await thief.dispose();
    }
    expect(failures).toEqual([]);
  });

  test('Cookies manipuladas: firma alterada, algoritmo none, rol admin inyectado → 401 en rutas de admin', async () => {
    const student = await studentContext('ataque_jwt@test.com');
    const { cookies } = await student.storageState();
    const token = cookies.find((c) => c.name === 'token').value;
    await student.dispose();

    const [header, payload, signature] = token.split('.');
    const decoded = JSON.parse(Buffer.from(payload, 'base64url').toString());
    const b64 = (obj) => Buffer.from(JSON.stringify(obj)).toString('base64url');
    const forged = {
      'firma alterada': `${header}.${payload}.${signature.slice(0, -2)}${signature.slice(-2) === 'AA' ? 'BB' : 'AA'}`,
      'rol admin con la firma original': `${header}.${b64({ ...decoded, role: 'admin' })}.${signature}`,
      'algoritmo none': `${b64({ alg: 'none', typ: 'JWT' })}.${b64({ ...decoded, role: 'admin' })}.`,
      'token vacío': '',
      'basura': 'a.b.c',
    };

    const adminRoutes = ROUTES.filter((r) => r.guard === 'admin' && r.method === 'GET').slice(0, 12);
    const anon = await newApiContext();
    const failures = [];
    try {
      for (const [label, value] of Object.entries(forged)) {
        for (const route of adminRoutes) {
          const viaCookie = await call(anon, route, { headers: { Cookie: `token=${value}` } });
          const viaHeader = await call(anon, route, { headers: { Authorization: `Bearer ${value}` } });
          for (const [how, res] of [['cookie', viaCookie], ['header', viaHeader]]) {
            if (res.status() !== 401) failures.push(`${label} (${how}) ${route.method} ${route.path} → ${res.status()}`);
          }
        }
      }
    } finally {
      await anon.dispose();
    }
    expect(failures).toEqual([]);
  });

  test('Los endpoints de prueba no se exponen sin el secreto', async () => {
    const naked = await (await import('@playwright/test')).request.newContext();
    try {
      for (const p of ['/api/test-reset', '/api/test-retention', '/api/test-digest']) {
        const res = await naked.post(BASE + p, { data: { email: 'admin@admin.com', password: 'x' }, failOnStatusCode: false });
        expect([401, 403, 404], `${p} sin secreto → ${res.status()}`).toContain(res.status());
      }
    } finally {
      await naked.dispose();
    }
  });
});
