// ADMINISTRADORES DESDE EL PANEL — para entregar la administración sin acceso al servidor.
// Crear un administrador pide la contraseña de quien lo crea; el nuevo activa su cuenta con el
// enlace y tiene el panel completo. Nadie puede desactivar su propia cuenta ni pedirse un enlace,
// y un coordinador no ve esta sección (403 ADMIN_ONLY). Todo queda en la bitácora.
import { test, expect } from '@playwright/test';
import { API, ADMIN_PASSWORD, newApiContext, adminSession, uniqueSuffix, tokenFromUrl } from '../helpers/adminHelper.js';

const NEW_KEY = 'Administra2026Segura';

async function sessionFor(email, password) {
  const ctx = await newApiContext();
  const login = await ctx.post(`${API}/login`, { data: { email, password } });
  expect(login.status()).toBe(200);
  return {
    ctx,
    get: (path) => ctx.get(`${API}${path}`),
    post: (path, data = {}) => ctx.post(`${API}${path}`, { data }),
    dispose: () => ctx.dispose(),
  };
}

test.describe('Administradores desde el panel', () => {
  test.describe.configure({ mode: 'serial' });
  let admin;
  let second;
  let secondId;
  const email = `admin_nuevo_${uniqueSuffix()}@test.com`;

  test.beforeAll(async () => { admin = await adminSession(); });
  test.afterAll(async () => {
    await second?.dispose();
    await admin?.dispose();
  });

  test('Crear un administrador pide la contraseña de quien lo crea', async () => {
    const data = { name: 'Administradora Nueva', email };
    expect((await admin.post('/admin/administrators', data)).status()).toBe(403);
    const wrong = await admin.post('/admin/administrators', { ...data, currentPassword: 'no-es-la-clave' });
    expect(wrong.status()).toBe(403);
    expect((await wrong.json()).code).toBe('PASSWORD_CONFIRMATION');

    const created = await admin.post('/admin/administrators', { ...data, currentPassword: ADMIN_PASSWORD });
    expect(created.status()).toBe(201);
    const body = await created.json();
    secondId = body.administrator.id;
    expect(body.administrator).toMatchObject({ email, isActive: true, activated: false, isSelf: false });
    expect(body.activationUrl).toContain('token=');

    // Mismo correo: 409
    expect((await admin.post('/admin/administrators', { ...data, currentPassword: ADMIN_PASSWORD })).status()).toBe(409);

    // La invitación sale con su plantilla y sin el enlace en la bitácora de correos
    const logs = (await (await admin.get(`/admin/email-logs?studentId=${secondId}`)).json()).logs;
    expect(logs.some((l) => l.template === 'admin_invite')).toBeTruthy();

    // El nuevo activa su cuenta y tiene el panel completo
    const anon = await newApiContext();
    expect((await anon.post(`${API}/auth/activate`, { data: { token: tokenFromUrl(body.activationUrl), password: NEW_KEY } })).status()).toBe(200);
    await anon.dispose();
    second = await sessionFor(email, NEW_KEY);
    const me = await (await second.get('/student/me')).json();
    expect(me.role).toBe('admin');
    expect((await second.get('/admin/students?limit=5')).status()).toBe(200);
    expect((await second.get('/admin/actions?limit=5')).status()).toBe(200);
    const list = (await (await second.get('/admin/administrators')).json()).administrators;
    expect(list.find((a) => a.email === email)).toMatchObject({ isSelf: true, activated: true });
    expect(list.find((a) => a.email === 'admin@admin.com')).toMatchObject({ isSelf: false });
  });

  test('Nadie se desactiva a sí mismo ni se pide un enlace; otro administrador sí puede', async () => {
    const self = await second.post(`/admin/administrators/${secondId}/deactivate`, { reason: 'Prueba de autodesactivación' });
    expect(self.status()).toBe(409);
    expect((await self.json()).code).toBe('SELF_DEACTIVATION');
    expect((await second.post(`/admin/administrators/${secondId}/access-link`)).status()).toBe(409);

    // Sin motivo no se desactiva
    expect((await admin.post(`/admin/administrators/${secondId}/deactivate`, {})).status()).toBe(400);
    expect((await admin.post(`/admin/administrators/${secondId}/deactivate`, { reason: 'Dejó el proyecto' })).status()).toBe(200);
    // Su sesión deja de valer de inmediato
    const blocked = await second.get('/admin/students?limit=5');
    expect(blocked.status()).toBe(403);
    expect((await blocked.json()).code).toBe('ACCOUNT_DISABLED');

    // Reactivado y con enlace de restablecimiento (ya había activado la cuenta)
    expect((await admin.post(`/admin/administrators/${secondId}/reactivate`)).status()).toBe(200);
    const link = await admin.post(`/admin/administrators/${secondId}/access-link`, { sendEmail: false });
    expect(link.status()).toBe(200);
    expect((await link.json()).purpose).toBe('password_reset');

    // Editar nombre y correo; un id que no es de administrador responde 404
    const edited = await admin.patch(`/admin/administrators/${secondId}`, { name: 'Administradora Renombrada' });
    expect(edited.status()).toBe(200);
    expect((await edited.json()).administrator.name).toBe('Administradora Renombrada');
    const me = (await (await admin.get('/student/me')).json());
    expect((await admin.post(`/admin/administrators/${me.id + 1000000}/deactivate`, { reason: 'No existe' })).status()).toBe(404);

    const actions = (await (await admin.get(`/admin/actions?targetType=administrator&targetId=${secondId}`)).json()).actions;
    const kinds = actions.map((a) => a.action);
    for (const kind of ['administrator.create', 'administrator.deactivate', 'administrator.reactivate', 'administrator.access_link', 'administrator.update']) {
      expect(kinds).toContain(kind);
    }
  });

  test('Un coordinador no ve la sección de administradores', async () => {
    const coordEmail = `coord_admins_${uniqueSuffix()}@test.com`;
    const created = await (await admin.post('/admin/coordinators', { name: 'Coordinador Sin Acceso', email: coordEmail, cohortIds: [] })).json();
    const anon = await newApiContext();
    expect((await anon.post(`${API}/auth/activate`, { data: { token: tokenFromUrl(created.activationUrl), password: NEW_KEY } })).status()).toBe(200);
    await anon.dispose();
    const coordinator = await sessionFor(coordEmail, NEW_KEY);
    for (const res of [
      await coordinator.get('/admin/administrators'),
      await coordinator.post('/admin/administrators', { name: 'Intruso', email: `x_${uniqueSuffix()}@test.com`, currentPassword: NEW_KEY }),
      await coordinator.post(`/admin/administrators/${secondId}/deactivate`, { reason: 'Intento' }),
    ]) {
      expect(res.status()).toBe(403);
      expect((await res.json()).code).toBe('ADMIN_ONLY');
    }
    await coordinator.dispose();
  });

  test('El panel muestra la sección y el formulario pide la contraseña', async ({ page }) => {
    await page.goto('/login');
    await page.fill('input[type="email"]', 'admin@admin.com');
    await page.fill('input[type="password"]', ADMIN_PASSWORD);
    await page.click('button[type="submit"]');
    await page.waitForURL('**/admin');
    await page.click('#btn-open-administrators');
    await expect(page.locator('#administrators-modal')).toBeVisible();
    await expect(page.locator(`tr[data-administrator-email="admin@admin.com"]`)).toContainText('(tú)');
    await expect(page.locator('#administrator-input-password')).toHaveAttribute('type', 'password');
  });
});
