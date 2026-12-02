import crypto from 'crypto';
import { test, expect, request as playwrightRequest } from '@playwright/test';
import { API, adminSession, newApiContext, uniqueSuffix } from '../helpers/adminHelper.js';
import { startProctoringSession } from '../helpers/proctoringHelper.js';
import { EXAM_TIME_LIMIT_MINUTES, PROCTORING_MAX_GAP_SECONDS } from '../../server/config/examRules.js';
import { unsafeRuntimeConfig, testEndpointsEnabled } from '../../server/config/testEndpoints.js';
import { csvCell, idNumberError } from '../../server/utils/csv.js';
import { proctoringProblem } from '../../server/services/proctoring.js';
import { MIGRATIONS } from '../../server/config/migrations.js';
import initSqlJs from 'sql.js';
import { API_ORIGIN, WEB_ORIGIN } from '../helpers/urls.js';

/**
 * Correcciones de la auditoría del 2026-11-30 previas al lanzamiento (AUDITORIA.md):
 *   S-01 el examen solo se califica con supervisión continua registrada en el servidor
 *   S-02 endpoints de prueba con opt-in explícito y secreto obligatorio
 *   S-03 CSV de auditoría sin fórmulas y campos validados
 *   S-04 tiempo máximo por intento
 */

/** Valor aleatorio de 24 caracteres para datos de prueba (nunca una credencial real). */
const randomValue = () => crypto.randomBytes(12).toString('hex');

/** Clave aleatoria que cumple la política (letras y números), generada en cada corrida. */
function generatedLoginKey() {
  for (;;) {
    const candidate = crypto.randomBytes(12).toString('base64url');
    if (/[A-Za-z]/.test(candidate) && /\d/.test(candidate)) return candidate;
  }
}

// Cuentas desechables de esta suite: su clave se genera en cada corrida
const STUDENT_KEY = generatedLoginKey();

/** Estudiante con la malla completa, en su propio contexto de API. */
async function examStudent(prefix, reset = {}) {
  const email = `${prefix}_${uniqueSuffix()}@test.com`;
  const ctx = await newApiContext();
  const res = await ctx.post(`${API}/test-reset`, { data: { email, password: STUDENT_KEY, complete_course: true, reserve_points: 0, ...reset } });
  expect(res.status()).toBe(200);
  const login = await ctx.post(`${API}/login`, { data: { email, password: STUDENT_KEY } });
  expect(login.status()).toBe(200);
  return { ctx, email };
}

async function startAndGetQuestions(ctx) {
  const start = await ctx.post(`${API}/start-exam`);
  expect(start.status()).toBe(200);
  const started = await start.json();
  const questions = await (await ctx.get(`${API}/questions`)).json();
  return { started, answers: questions.map((q) => ({ question_id: q.id, answer: 'a' })) };
}

test.describe('Auditoría 2026-11-30: correcciones previas al lanzamiento', () => {

  test('S-01: sin supervisión registrada el intento no se califica y queda cerrado', async () => {
    const { ctx } = await examStudent('sin_supervision');
    try {
      const { answers } = await startAndGetQuestions(ctx);
      // Envío directo por la API, sin abrir el socket de supervisión
      const submit = await ctx.post(`${API}/submit-exam`, { data: { answers } });
      expect(submit.status()).toBe(409);
      expect(await submit.json()).toMatchObject({ code: 'PROCTORING_MISSING' });

      const me = await (await ctx.get(`${API}/student/me`)).json();
      expect(me.exam.history.map((a) => a.status)).toEqual(['unsupervised']);
      expect(me.exam.inProgress).toBe(false);
      expect(me.examScore).toBeNull();
      // El intento no se puede reenviar
      expect((await ctx.post(`${API}/submit-exam`, { data: { answers } })).status()).toBe(409);
    } finally {
      await ctx.dispose();
    }
  });

  test('S-01: con supervisión continua se califica; un hueco largo lo invalida', async () => {
    const supervised = await examStudent('con_supervision');
    try {
      const { answers } = await startAndGetQuestions(supervised.ctx);
      const proctoring = await startProctoringSession(supervised.ctx);
      expect(proctoring.firstBeatRecorded).toBe(true);
      const submit = await supervised.ctx.post(`${API}/submit-exam`, { data: { answers } });
      proctoring.stop();
      expect(submit.status()).toBe(200);
      expect(await submit.json()).toHaveProperty('score');
    } finally {
      await supervised.ctx.dispose();
    }

    const gap = await examStudent('hueco_supervision');
    try {
      const { answers } = await startAndGetQuestions(gap.ctx);
      const proctoring = await startProctoringSession(gap.ctx);
      proctoring.stop(); // la supervisión termina antes de enviar
      // El último latido quedó muy atrás (equivale a dejar la cámara apagada ese tiempo)
      const patch = await gap.ctx.post(`${API}/test-reset`, {
        data: { email: gap.email, attempt_patch: { last_beat_seconds_ago: PROCTORING_MAX_GAP_SECONDS + 30 } },
      });
      expect(patch.status()).toBe(200);
      const submit = await gap.ctx.post(`${API}/submit-exam`, { data: { answers } });
      expect(submit.status()).toBe(409);
      expect(await submit.json()).toMatchObject({ code: 'PROCTORING_GAP' });
    } finally {
      await gap.ctx.dispose();
    }
  });

  test('S-01: un latido sin rostro no cuenta como supervisión', async () => {
    const { ctx } = await examStudent('sin_rostro');
    try {
      const { answers } = await startAndGetQuestions(ctx);
      const cookies = (await ctx.storageState()).cookies;
      const { io } = await import('socket.io-client');
      const socket = io(`${API_ORIGIN}`, {
        transports: ['websocket'], forceNew: true,
        extraHeaders: { Cookie: `token=${cookies.find((c) => c.name === 'token').value}` },
      });
      await new Promise((resolve) => socket.once('connect', resolve));
      socket.emit('start_exam');
      const ack = await socket.timeout(5000).emitWithAck('proctoring_heartbeat', { faceDetected: false, isMatch: null });
      expect(ack.recorded).toBe(false);
      socket.emit('end_exam');
      socket.disconnect();
      const submit = await ctx.post(`${API}/submit-exam`, { data: { answers } });
      expect((await submit.json()).code).toBe('PROCTORING_MISSING');
    } finally {
      await ctx.dispose();
    }
  });

  test('S-01: regla de la supervisión continua (función pura)', () => {
    const now = 1_000_000_000;
    expect(proctoringProblem(null, now)?.code).toBe('PROCTORING_MISSING');
    expect(proctoringProblem({ proctoring_last_ms: null }, now)?.code).toBe('PROCTORING_MISSING');
    expect(proctoringProblem({ proctoring_last_ms: now - 5000, proctoring_max_gap_ms: 4000 }, now)).toBeNull();
    // Hueco guardado demasiado largo
    expect(proctoringProblem({ proctoring_last_ms: now - 1000, proctoring_max_gap_ms: (PROCTORING_MAX_GAP_SECONDS + 1) * 1000 }, now)?.code)
      .toBe('PROCTORING_GAP');
    // Supervisión que terminó hace mucho antes del envío
    expect(proctoringProblem({ proctoring_last_ms: now - (PROCTORING_MAX_GAP_SECONDS + 1) * 1000, proctoring_max_gap_ms: 0 }, now)?.code)
      .toBe('PROCTORING_GAP');
  });

  test('S-04: el intento tiene hora límite; vencido no se califica ni muestra preguntas', async () => {
    const { ctx, email } = await examStudent('tiempo_limite');
    try {
      const { started, answers } = await startAndGetQuestions(ctx);
      expect(started.timeLimitMinutes).toBe(EXAM_TIME_LIMIT_MINUTES);
      const deadlineMs = Date.parse(started.deadlineAt);
      expect(deadlineMs - Date.now()).toBeGreaterThan((EXAM_TIME_LIMIT_MINUTES - 1) * 60000);
      // 1 s de margen: la hora límite sale del reloj del servidor o de la base, y el de esta
      // prueba puede ir unos milisegundos atrás (en PostgreSQL llegó a quedar 7 ms por encima)
      expect(deadlineMs - Date.now()).toBeLessThanOrEqual(EXAM_TIME_LIMIT_MINUTES * 60000 + 1000);
      const me = await (await ctx.get(`${API}/student/me`)).json();
      expect(me.exam).toMatchObject({ timeLimitMinutes: EXAM_TIME_LIMIT_MINUTES, deadlineAt: started.deadlineAt, inProgress: true });

      // Reiniciar el intento no da más tiempo
      const restart = await (await ctx.post(`${API}/start-exam`)).json();
      expect(restart.deadlineAt).toBe(started.deadlineAt);

      // Con supervisión, pero fuera de tiempo (más allá del margen de red)
      const proctoring = await startProctoringSession(ctx);
      await ctx.post(`${API}/test-reset`, { data: { email, attempt_patch: { deadline_minutes_ago: 5 } } });
      const submit = await ctx.post(`${API}/submit-exam`, { data: { answers } });
      proctoring.stop();
      expect(submit.status()).toBe(409);
      expect(await submit.json()).toMatchObject({ code: 'EXAM_EXPIRED' });
      const after = await (await ctx.get(`${API}/student/me`)).json();
      expect(after.exam.history.map((a) => a.status)).toEqual(['abandoned', 'expired']);
      expect(after.exam.inProgress).toBe(false);
    } finally {
      await ctx.dispose();
    }

    const viewer = await examStudent('tiempo_preguntas');
    try {
      await startAndGetQuestions(viewer.ctx);
      await viewer.ctx.post(`${API}/test-reset`, { data: { email: viewer.email, attempt_patch: { deadline_minutes_ago: 5 } } });
      const questions = await viewer.ctx.get(`${API}/questions`);
      expect(questions.status()).toBe(409);
      expect((await questions.json()).code).toBe('EXAM_EXPIRED');
      // El siguiente intento recibe una hora límite nueva
      const next = await (await viewer.ctx.post(`${API}/start-exam`)).json();
      expect(Date.parse(next.deadlineAt)).toBeGreaterThan(Date.now());
    } finally {
      await viewer.ctx.dispose();
    }
  });

  test('S-02: test-reset exige el secreto y la configuración insegura no arranca', async () => {
    // Sin el header x-test-secret, ni siquiera con el secreto en el cuerpo
    const anon = await playwrightRequest.newContext();
    try {
      const res = await anon.post(`${API}/test-reset`, {
        data: { email: 'admin@admin.com', password: randomValue(), secret: process.env.TEST_RESET_SECRET || 'test-reset-secret-local' },
      });
      expect(res.status()).toBe(403);
      const wrong = await anon.post(`${API}/test-reset`, {
        data: { email: 'admin@admin.com', password: randomValue() }, headers: { 'x-test-secret': randomValue() },
      });
      expect(wrong.status()).toBe(403);
    } finally {
      await anon.dispose();
    }
    // El admin sigue entrando con su contraseña (no se cambió)
    const admin = await adminSession();
    await admin.dispose();

    // Reglas de configuración (funciones puras)
    const secret = randomValue(); // 24 caracteres: supera el mínimo de 16
    expect(testEndpointsEnabled({ NODE_ENV: 'development', TEST_RESET_SECRET: secret })).toBe(false);
    expect(testEndpointsEnabled({ ENABLE_TEST_ENDPOINTS: '1', TEST_RESET_SECRET: secret })).toBe(true);
    expect(testEndpointsEnabled({ NODE_ENV: 'production', ENABLE_TEST_ENDPOINTS: '1', TEST_RESET_SECRET: secret })).toBe(false);
    expect(testEndpointsEnabled({ ENABLE_TEST_ENDPOINTS: '1', TEST_RESET_SECRET: 'corto' })).toBe(false);
    expect(unsafeRuntimeConfig({ NODE_ENV: 'production', ENABLE_TEST_ENDPOINTS: '1', TEST_RESET_SECRET: secret })).toHaveLength(1);
    expect(unsafeRuntimeConfig({ ENABLE_TEST_ENDPOINTS: '1', TEST_RESET_SECRET: 'corto' })).toHaveLength(1);
    expect(unsafeRuntimeConfig({ APP_PUBLIC_URL: 'https://cursos.ejemplo.com' })).toHaveLength(1);
    expect(unsafeRuntimeConfig({ NODE_ENV: 'production', APP_PUBLIC_URL: 'https://cursos.ejemplo.com' })).toEqual([]);
    expect(unsafeRuntimeConfig({ APP_PUBLIC_URL: `${WEB_ORIGIN}`, ENABLE_TEST_ENDPOINTS: '1', TEST_RESET_SECRET: secret })).toEqual([]);
  });

  test('S-03: el CSV de auditoría neutraliza fórmulas y los formularios las rechazan', async () => {
    // Celdas (función pura)
    expect(csvCell('=HYPERLINK("http://x.test","clic")')).toBe(`"'=HYPERLINK(""http://x.test"",""clic"")"`);
    for (const start of ['+', '-', '@', '\t']) expect(csvCell(`${start}1+1`)).toBe(`"'${start}1+1"`);
    expect(csvCell('Hospital San José')).toBe('"Hospital San José"');
    expect(csvCell(95)).toBe('95');
    expect(idNumberError('1020304050')).toBeNull();
    expect(idNumberError('E123456')).toBeNull();
    expect(idNumberError('=1+1')).not.toBeNull();

    // Onboarding: el estudiante no puede guardar una fórmula
    const email = `csv_formula_${uniqueSuffix()}@test.com`;
    const student = await newApiContext();
    const admin = await adminSession();
    try {
      await student.post(`${API}/test-reset`, { data: { email, password: STUDENT_KEY, is_onboarded: false } });
      await student.post(`${API}/login`, { data: { email, password: STUDENT_KEY } });
      const legal = await (await student.get(`${API}/legal`)).json();
      const onboarding = (fields) => student.post(`${API}/student/onboarding`, {
        data: {
          id_type: 'CC', face_descriptor: Array(128).fill(0.1),
          accept_terms: true, accept_biometric: true, legal_version: legal.version, ...fields,
        },
      });
      const badInstitution = await onboarding({ id_number: '1020304050', institution: '=HYPERLINK("http://x.test","clic")' });
      expect(badInstitution.status()).toBe(400);
      expect((await badInstitution.json()).error).toContain('La institución');
      expect((await onboarding({ id_number: '=1+1', institution: 'Hospital E2E' })).status()).toBe(400);
      expect((await onboarding({ id_number: '1020304050', institution: 'Hospital E2E' })).status()).toBe(200);

      // Matrícula y edición del admin
      const created = await admin.post('/admin/students', { name: '@SUMA(1)', email: `csv_admin_${uniqueSuffix()}@test.com` });
      expect(created.status()).toBe(400);
      expect((await admin.post('/admin/students', {
        name: 'Dra. Formula', email: `csv_admin_${uniqueSuffix()}@test.com`, idNumber: '+57 300',
      })).status()).toBe(400);

      // Un dato antiguo con fórmula (cargado antes de la validación) sale neutralizado en el CSV
      const legacyEmail = `csv_legacy_${uniqueSuffix()}@test.com`;
      await student.post(`${API}/test-reset`, {
        data: { email: legacyEmail, password: STUDENT_KEY, id_number: '=1+1', institution: '=HYPERLINK("http://x.test","clic")' },
      });
      const csv = await (await admin.get('/admin/export-audit')).text();
      const line = csv.split('\r\n').find((l) => l.includes(legacyEmail));
      expect(line).toBeTruthy();
      expect(line).toContain(`"'=1+1"`);
      expect(line).toContain(`"'=HYPERLINK(""http://x.test"",""clic"")"`);
      expect(line).not.toMatch(/;"=|;=/);
    } finally {
      await student.dispose();
      await admin.dispose();
    }
  });

  test('Despliegue: un intento abierto por la versión anterior se califica sin supervisión registrada', async () => {
    // Migración 15 sobre una base en memoria: solo exime los intentos abiertos sin hora límite
    const SQL = await initSqlJs();
    const mem = new SQL.Database();
    const ctx = {
      isPg: false,
      run: async (sql, params = []) => mem.run(sql, params),
      all: async (sql) => { const r = mem.exec(sql); return r[0] ? r[0].values.map((v) => Object.fromEntries(r[0].columns.map((c, i) => [c, v[i]]))) : []; },
      async addColumnIfMissing(table, column, def) {
        const cols = (await this.all(`PRAGMA table_info(${table})`)).map((c) => c.name);
        if (!cols.includes(column)) mem.run(`ALTER TABLE ${table} ADD COLUMN ${column} ${def}`);
      },
    };
    mem.run(`CREATE TABLE exam_attempts (id INTEGER PRIMARY KEY, status TEXT, deadline_at TEXT)`);
    mem.run(`INSERT INTO exam_attempts (id, status, deadline_at) VALUES
      (1, 'in_progress', NULL), (2, 'in_progress', '2026-12-01T00:00:00.000Z'), (3, 'submitted', NULL)`);
    await MIGRATIONS.find((m) => m.version === 15).up(ctx);
    const rows = await ctx.all('SELECT id, proctoring_required, deadline_at FROM exam_attempts ORDER BY id');
    expect(rows.map((r) => [r.id, r.proctoring_required])).toEqual([[1, 0], [2, 1], [3, 1]]);
    expect(Date.parse(rows[0].deadline_at)).toBeGreaterThan(Date.now() + (EXAM_TIME_LIMIT_MINUTES - 1) * 60000);
    expect(rows[1].deadline_at).toBe('2026-12-01T00:00:00.000Z');
    mem.close();
    expect(proctoringProblem({ proctoring_required: 0, proctoring_last_ms: null })).toBeNull();

    // En la API: el intento exento se califica aunque no tenga latidos registrados, y conserva
    // la exención al reiniciarlo
    const { ctx: api, email } = await examStudent('intento_previo');
    try {
      await startAndGetQuestions(api);
      const patch = await api.post(`${API}/test-reset`, { data: { email, attempt_patch: { proctoring_required: 0 } } });
      expect(patch.status()).toBe(200);
      expect((await api.post(`${API}/start-exam`)).status()).toBe(200);
      const answers = (await (await api.get(`${API}/questions`)).json()).map((q) => ({ question_id: q.id, answer: 'a' }));
      const submit = await api.post(`${API}/submit-exam`, { data: { answers } });
      expect(submit.status()).toBe(200);
      // Un intento nuevo vuelve a exigir la supervisión
      await api.post(`${API}/start-exam`);
      const next = (await (await api.get(`${API}/questions`)).json()).map((q) => ({ question_id: q.id, answer: 'a' }));
      expect((await (await api.post(`${API}/submit-exam`, { data: { answers: next } })).json()).code).toBe('PROCTORING_MISSING');
    } finally {
      await api.dispose();
    }
  });

  test('La suite comprueba que el backend tenga los endpoints de prueba (solo con el secreto)', async () => {
    const ctx = await newApiContext();
    const anon = await playwrightRequest.newContext();
    try {
      expect((await ctx.get(`${API}/test-endpoints`)).status()).toBe(200);
      expect((await anon.get(`${API}/test-endpoints`)).status()).toBe(403);
    } finally {
      await ctx.dispose();
      await anon.dispose();
    }
  });
});
