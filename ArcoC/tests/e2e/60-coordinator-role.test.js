// ROL COORDINADOR — personal de la institución limitado a sus promociones.
// El administrador crea la cuenta y le asigna promociones; el coordinador activa su cuenta con el
// enlace y solo ve y gestiona a los estudiantes de esas promociones. Las funciones de
// administración (bitácoras, plantillas, crear o cerrar promociones, coordinadores) le responden
// 403, y un estudiante de otra promoción le responde 404, como si no existiera.
import { test, expect } from '@playwright/test';
import { API, newApiContext, adminSession, uniqueSuffix, tokenFromUrl, ensureCohort, enrollStudent } from '../helpers/adminHelper.js';

const COORDINATOR_KEY = 'Coordina2026Segura';

async function coordinatorSession(activationUrl, email) {
  const ctx = await newApiContext();
  const activated = await ctx.post(`${API}/auth/activate`, { data: { token: tokenFromUrl(activationUrl), password: COORDINATOR_KEY } });
  expect(activated.status()).toBe(200);
  const login = await ctx.post(`${API}/login`, { data: { email, password: COORDINATOR_KEY } });
  expect(login.status()).toBe(200);
  return {
    ctx,
    get: (path) => ctx.get(`${API}${path}`),
    post: (path, data = {}) => ctx.post(`${API}${path}`, { data }),
    patch: (path, data = {}) => ctx.patch(`${API}${path}`, { data }),
    dispose: () => ctx.dispose(),
  };
}

test.describe('Rol coordinador', () => {
  let admin;
  let coordinator;
  let cohortA;
  let cohortB;
  let studentA;
  let studentB;
  let coordinatorId;
  const suffix = uniqueSuffix();
  const coordinatorEmail = `coordinador_${suffix}@test.com`;

  test.beforeAll(async () => {
    admin = await adminSession();
    cohortA = await ensureCohort(admin, { name: `Coord A ${suffix}` });
    cohortB = await ensureCohort(admin, { name: `Coord B ${suffix}` });
    studentA = (await enrollStudent(admin, { name: 'Estudiante Coord A', email: `coord_a_${suffix}@test.com`, cohort: cohortA.name })).student;
    studentB = (await enrollStudent(admin, { name: 'Estudiante Coord B', email: `coord_b_${suffix}@test.com`, cohort: cohortB.name })).student;

    const created = await admin.post('/admin/coordinators', { name: 'Coordinadora de Prueba', email: coordinatorEmail, cohortIds: [cohortA.id] });
    expect(created.status()).toBe(201);
    const body = await created.json();
    coordinatorId = body.coordinator.id;
    expect(body.coordinator.cohorts.map((c) => c.name)).toEqual([cohortA.name]);
    expect(body.activationUrl).toContain('token=');
    coordinator = await coordinatorSession(body.activationUrl, coordinatorEmail);
  });

  test.afterAll(async () => {
    await coordinator?.dispose();
    await admin?.dispose();
  });

  test('Su sesión dice que es coordinador y de qué promociones', async () => {
    const me = await (await coordinator.get('/student/me')).json();
    const user = me.student ?? me;
    expect(user.role).toBe('coordinator');
    expect(user.cohorts).toEqual([cohortA.name]);
  });

  test('Solo ve a los estudiantes de sus promociones', async () => {
    const list = await (await coordinator.get('/admin/students?limit=100')).json();
    const emails = list.students.map((s) => s.email);
    expect(emails).toContain(studentA.email);
    expect(emails).not.toContain(studentB.email);
    expect(list.students.every((s) => s.cohort === cohortA.name)).toBeTruthy();

    // Pedir la otra promoción por filtro no la abre
    const other = await (await coordinator.get(`/admin/students?cohort=${encodeURIComponent(cohortB.name)}`)).json();
    expect(other.students).toHaveLength(0);

    const cohorts = await (await coordinator.get('/admin/cohorts')).json();
    expect(cohorts.cohorts.map((c) => c.name)).toEqual([cohortA.name]);

    const progress = await (await coordinator.get('/admin/progress?limit=200')).json();
    const ids = progress.students.map((s) => s.id);
    expect(ids).toContain(studentA.id);
    expect(ids).not.toContain(studentB.id);

    const csv = await (await coordinator.get('/admin/export-audit')).text();
    expect(csv).not.toContain(studentB.email);
  });

  test('Un estudiante de otra promoción no existe para él (404)', async () => {
    expect((await coordinator.get(`/admin/students/${studentA.id}`)).status()).toBe(200);
    expect((await coordinator.get(`/admin/students/${studentA.id}/detail`)).status()).toBe(200);
    for (const path of [
      `/admin/students/${studentB.id}`,
      `/admin/students/${studentB.id}/detail`,
      `/admin/students/${studentB.id}/practical`,
      `/admin/compliance/${studentB.id}`,
      `/admin/cohort-acta/${encodeURIComponent(cohortB.name)}`,
    ]) {
      expect((await coordinator.get(path)).status(), path).toBe(404);
    }
    expect((await coordinator.post(`/admin/students/${studentB.id}/deactivate`, { reason: 'No es suyo' })).status()).toBe(404);
    expect((await coordinator.patch(`/admin/students/${studentB.id}`, { name: 'Cambio ajeno' })).status()).toBe(404);
    // Las cuentas del personal tampoco son estudiantes
    expect((await coordinator.get(`/admin/students/${coordinatorId}`)).status()).toBe(404);
  });

  test('Las funciones de administración le responden 403', async () => {
    const adminOnly = [
      ['get', '/admin/email-logs'],
      ['get', '/admin/actions'],
      ['get', '/admin/launch-readiness'],
      ['get', '/admin/digest/preview'],
      ['get', '/admin/coordinators'],
      ['get', '/admin/legal/versions'],
      ['post', '/admin/cohorts', { name: `Intento ${suffix}` }],
      ['patch', `/admin/cohorts/${cohortA.id}`, { name: `Renombrada ${suffix}` }],
      ['post', `/admin/cohorts/${encodeURIComponent(cohortA.name)}/close`],
      ['post', '/admin/coordinators', { name: 'Otro', email: `otro_${suffix}@test.com`, cohortIds: [] }],
      ['post', `/admin/students/${studentA.id}/test-tools/reset`],
    ];
    for (const [method, path, data] of adminOnly) {
      const res = await coordinator[method](path, data);
      expect(res.status(), `${method.toUpperCase()} ${path}`).toBe(403);
    }
    const body = await (await coordinator.get('/admin/email-logs')).json();
    expect(body.code).toBe('ADMIN_ONLY');
  });

  test('Matricula solo en sus promociones y sin estudiantes de prueba', async () => {
    const own = await coordinator.post('/admin/students', { name: 'Matriculado por Coord', email: `coord_new_${suffix}@test.com`, cohort: cohortA.name });
    expect(own.status()).toBe(201);
    const other = await coordinator.post('/admin/students', { name: 'Fuera de alcance', email: `coord_out_${suffix}@test.com`, cohort: cohortB.name });
    expect(other.status()).toBe(403);
    const brandNew = await coordinator.post('/admin/students', { name: 'Promo nueva', email: `coord_nueva_${suffix}@test.com`, cohort: `Inventada ${suffix}` });
    expect(brandNew.status()).toBe(403);
    const testStudent = await coordinator.post('/admin/students', { name: 'Prueba', email: `coord_test_${suffix}@test.com`, cohort: cohortA.name, isTest: true });
    expect(testStudent.status()).toBe(403);

    // No puede mover a un estudiante suyo a una promoción ajena
    expect((await coordinator.patch(`/admin/students/${studentA.id}`, { cohort: cohortB.name })).status()).toBe(403);

    // La importación marca como error las filas de otras promociones
    const csv = `nombre;correo;promocion\nFila Suya;coord_csv_a_${suffix}@test.com;${cohortA.name}\nFila Ajena;coord_csv_b_${suffix}@test.com;${cohortB.name}\n`;
    const preview = await (await coordinator.post('/admin/students/import', { csv, dryRun: true })).json();
    expect(preview.summary).toMatchObject({ total: 2, valid: 1, invalid: 1 });
  });

  test('El curso lo recorre en modo revisión y no abre reportes', async () => {
    const step = await (await coordinator.post('/progress/m1_v1')).json();
    expect(step.preview).toBe(true);
    const report = await coordinator.post('/support-cases', { category: 'video', stepId: 'm1_v1', description: 'Un coordinador no reporta problemas del curso.' });
    expect(report.status()).toBe(403);
  });

  test('El administrador no lo ve como estudiante y puede reasignarlo y desactivarlo', async () => {
    const adminList = await (await admin.get('/admin/students?limit=100&search=coordinador_')).json();
    expect(adminList.students.map((s) => s.email)).not.toContain(coordinatorEmail);

    const reassigned = await admin.patch(`/admin/coordinators/${coordinatorId}`, { cohortIds: [cohortA.id, cohortB.id] });
    expect(reassigned.status()).toBe(200);
    // El alcance se lee en cada petición: ya ve la segunda promoción sin volver a entrar
    expect((await coordinator.get(`/admin/students/${studentB.id}`)).status()).toBe(200);

    const deactivated = await admin.post(`/admin/coordinators/${coordinatorId}/deactivate`, { reason: 'Terminó su vinculación' });
    expect(deactivated.status()).toBe(200);
    expect([401, 403]).toContain((await coordinator.get('/admin/students')).status());

    const list = await (await admin.get('/admin/coordinators')).json();
    const row = list.coordinators.find((c) => c.id === coordinatorId);
    expect(row.isActive).toBe(false);
    expect(row.cohorts.map((c) => c.name).sort()).toEqual([cohortA.name, cohortB.name].sort());
  });
});
