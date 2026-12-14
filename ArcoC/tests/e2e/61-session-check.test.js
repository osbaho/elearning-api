// COMPROBACIÓN DE SESIÓN — /api/auth/session responde 200 también sin sesión, para que las páginas
// públicas no dejen un 401 en la consola del navegador (Lighthouse, pulido de producción 2026-12-14).
// Con una sesión vigente devuelve el mismo estudiante que /student/me; con una cuenta desactivada,
// loggedIn: false.
import { test, expect } from '@playwright/test';
import { API, newApiContext, adminSession, uniqueSuffix, tokenFromUrl, enrollStudent } from '../helpers/adminHelper.js';

const KEY = 'SesionPrueba2026';

test.describe('Comprobación de sesión', () => {
  test('sin sesión, con sesión y con la cuenta desactivada', async () => {
    const anon = await newApiContext();
    const none = await anon.get(`${API}/auth/session`);
    expect(none.status()).toBe(200);
    expect(await none.json()).toEqual({ loggedIn: false });
    await anon.dispose();

    const admin = await adminSession();
    const email = `sesion_${uniqueSuffix()}@test.com`;
    const enrolled = await enrollStudent(admin, { name: 'Estudiante Sesión', email });
    const ctx = await newApiContext();
    expect((await ctx.post(`${API}/auth/activate`, { data: { token: tokenFromUrl(enrolled.activationUrl), password: KEY } })).status()).toBe(200);
    expect((await ctx.post(`${API}/login`, { data: { email, password: KEY } })).status()).toBe(200);

    const session = await (await ctx.get(`${API}/auth/session`)).json();
    const me = await (await ctx.get(`${API}/student/me`)).json();
    expect(session.loggedIn).toBe(true);
    expect(session.student).toEqual(me);

    expect((await admin.post(`/admin/students/${me.id}/deactivate`, { reason: 'Prueba de la comprobación de sesión' })).status()).toBe(200);
    const after = await ctx.get(`${API}/auth/session`);
    expect(after.status()).toBe(200);
    expect(await after.json()).toMatchObject({ loggedIn: false, code: 'ACCOUNT_DISABLED' });
    await ctx.dispose();
    await admin.dispose();
  });

  test('las páginas públicas no dejan errores en la consola', async ({ page }) => {
    const errors = [];
    page.on('console', (msg) => { if (msg.type() === 'error') errors.push(msg.text()); });
    for (const path of ['/', '/login', '/privacidad']) {
      await page.goto(path);
      await page.waitForLoadState('networkidle');
    }
    expect(errors).toEqual([]);
  });
});
