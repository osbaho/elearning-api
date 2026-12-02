import crypto from 'crypto';
import { test, expect } from '@playwright/test';
import { API, newApiContext, uniqueSuffix } from '../helpers/adminHelper.js';
import { sessionTokenFrom } from '../helpers/loginHelper.js';
import { MEDIA_ACCESS_PATH } from '../../server/routes/mediaAccess.js';
import { API_ORIGIN } from '../helpers/urls.js';

/**
 * Auditoría 2026-11-30:
 *   S-05 el token no viaja en el cuerpo del login y cerrar sesión lo revoca de verdad
 *   S-10 el acceso a los medios también exige que la sesión siga vigente
 */
const BACKEND = `${API_ORIGIN}`;

/** Clave aleatoria que cumple la política (letras y números), generada en cada corrida. */
function generatedLoginKey() {
  for (;;) {
    const candidate = crypto.randomBytes(12).toString('base64url');
    if (/[A-Za-z]/.test(candidate) && /\d/.test(candidate)) return candidate;
  }
}

test.describe('Sesión: token solo en la cookie y cierre de sesión que revoca', () => {
  test('El login no devuelve el token y el cierre de sesión lo invalida (también para los medios)', async () => {
    const email = `sesion_${uniqueSuffix()}@test.com`;
    const key = generatedLoginKey();
    const ctx = await newApiContext();
    const other = await newApiContext();
    try {
      await ctx.post(`${API}/test-reset`, { data: { email, password: key } });
      const login = await ctx.post(`${API}/login`, { data: { email, password: key } });
      expect(login.status()).toBe(200);
      const body = await login.json();
      expect(body).not.toHaveProperty('token');
      expect(body.student.email).toBe(email);

      // La sesión vive solo en la cookie HttpOnly
      const cookie = login.headersArray().find((h) => h.name.toLowerCase() === 'set-cookie' && /^token=/.test(h.value));
      expect(cookie.value).toMatch(/HttpOnly/i);
      const token = sessionTokenFrom(login);
      expect(token).toBeTruthy();

      // Mismo token desde otro cliente (p. ej. copiado): funciona mientras la sesión está abierta
      const bearer = { Authorization: `Bearer ${token}` };
      expect((await other.get(`${API}/student/me`, { headers: bearer })).status()).toBe(200);
      expect((await ctx.get(`${BACKEND}${MEDIA_ACCESS_PATH}`)).status()).toBe(204);

      // Cerrar sesión revoca el token en todas partes
      expect((await ctx.post(`${API}/logout`)).status()).toBe(200);
      const after = await other.get(`${API}/student/me`, { headers: bearer });
      expect(after.status()).toBe(401);
      expect((await after.json()).code).toBe('SESSION_REVOKED');
      const media = await other.get(`${BACKEND}${MEDIA_ACCESS_PATH}`, { headers: { Cookie: `token=${token}` } });
      expect(media.status()).toBe(401);

      // Cerrar sesión sin sesión (o con un token ya revocado) no falla
      expect((await other.post(`${API}/logout`, { headers: bearer })).status()).toBe(200);

      // Volver a entrar abre una sesión nueva que sí vale
      const relogin = await ctx.post(`${API}/login`, { data: { email, password: key } });
      expect(relogin.status()).toBe(200);
      expect((await ctx.get(`${API}/student/me`)).status()).toBe(200);
    } finally {
      await ctx.dispose();
      await other.dispose();
    }
  });
});
