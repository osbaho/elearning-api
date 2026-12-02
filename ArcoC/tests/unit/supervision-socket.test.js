// PLAN_DE_MEJORAS.md A2: la supervisión en vivo del examen salió de server.js a
// server/services/proctoringSocket.js. Estas pruebas recorren el monitor con un reloj y un socket
// simulados: aviso a los 15 s, suspensión a los 30 s sin latido, 3 ciclos sin rostro y cierre limpio.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { EventEmitter } from 'node:events';
import jwt from 'jsonwebtoken';

// middleware/auth.js exige JWT_SECRET al cargarse; la prueba no usa el real
process.env.JWT_SECRET ||= 'secreto-solo-para-la-prueba-unitaria-de-supervision';
const {
  createProctoringMonitor, socketAuth, MONITOR_INTERVAL_MS, MAX_VIOLATION_CYCLES,
} = await import('../../server/services/proctoringSocket.js');

function setup({ reference = null } = {}) {
  let now = 1_000_000;
  const emitted = [];
  const sql = [];
  const beats = [];
  const io = { to: (id) => ({ emit: (event, data) => emitted.push({ id, event, data }) }) };
  const monitor = createProctoringMonitor({
    io,
    db: { run: async (query, params) => { sql.push({ query, params }); } },
    clock: () => now,
    loadReference: async () => reference,
    recordBeat: async (studentId, ms) => { beats.push({ studentId, ms }); return true; },
    allowDeclaredMatch: () => false,
  });
  const socket = Object.assign(new EventEmitter(), { id: 'sock-1', user: { id: 42 } });
  monitor.handleConnection(socket);
  const heartbeat = (payload) => new Promise((resolve) => socket.emit('proctoring_heartbeat', payload, resolve));
  return {
    monitor, socket, emitted, sql, beats, heartbeat,
    advance: (ms) => { now += ms; },
    events: (name) => emitted.filter((e) => e.event === name),
  };
}

test('sin latidos: avisa una vez pasados 15 s y suspende pasados 30 s', async () => {
  const t = setup();
  t.socket.emit('start_exam');
  t.advance(16_000);
  t.monitor.tick();
  t.advance(MONITOR_INTERVAL_MS);
  t.monitor.tick();
  assert.equal(t.events('proctoring_warning').length, 1, 'la advertencia sale una sola vez');

  t.advance(MONITOR_INTERVAL_MS);
  await Promise.all(t.monitor.tick());
  assert.equal(t.events('exam_suspended').length, 1);
  assert.equal(t.monitor.activeExams.size, 0, 'la sesión sale del monitor');
  assert.match(t.sql[1].query, /status = 'suspended'/);
  assert.deepEqual(t.sql[2].params, [42, 'PROCTORING_EXPIRED', 'Pérdida de señal o desconexión por más de 30s']);
});

test('la advertencia se rearma cuando la señal vuelve', async () => {
  const t = setup();
  t.socket.emit('start_exam');
  t.advance(16_000);
  t.monitor.tick();
  await t.heartbeat({ faceDetected: true });
  t.monitor.tick();
  t.advance(16_000);
  t.monitor.tick();
  assert.equal(t.events('proctoring_warning').length, 2);
});

test('la base se escribe antes de avisar al navegador de la suspensión', async () => {
  const t = setup();
  t.socket.emit('start_exam');
  t.advance(31_000);
  const [pending] = t.monitor.tick();
  assert.equal(t.events('exam_suspended').length, 0, 'todavía no avisa: falta cerrar el intento');
  await pending;
  assert.equal(t.sql.length, 3);
  assert.equal(t.events('exam_suspended').length, 1);
});

test('sin rostro durante 3 ciclos seguidos suspende; un latido válido reinicia la cuenta', async () => {
  const t = setup();
  t.socket.emit('start_exam');
  await t.heartbeat({ faceDetected: false });
  t.monitor.tick();
  t.monitor.tick();
  await t.heartbeat({ faceDetected: true, isMatch: true });
  t.monitor.tick();
  assert.equal(t.monitor.activeExams.get('sock-1').violationCount, 0);

  await t.heartbeat({ faceDetected: false });
  let suspensions = [];
  for (let i = 0; i < MAX_VIOLATION_CYCLES; i += 1) suspensions = suspensions.concat(t.monitor.tick());
  await Promise.all(suspensions);
  const [suspended] = t.events('exam_suspended');
  assert.equal(suspended?.data.reason, 'Rostro no detectado frente a la cámara');
  assert.equal(t.sql[2].params[1], 'PROCTORING_SUSPENDED');
});

test('la identidad la decide el servidor: un isMatch declarado no cuenta fuera de las pruebas E2E', async () => {
  const reference = Array.from({ length: 128 }, (_, i) => Math.sin(i) / 4);
  const other = Array.from({ length: 128 }, (_, i) => Math.cos(i) / 4);
  const t = setup({ reference });
  t.socket.emit('start_exam');
  const ack = await t.heartbeat({ faceDetected: true, isMatch: true, descriptor: other });
  assert.deepEqual(ack, { recorded: false, match: false });
  assert.equal(t.monitor.activeExams.get('sock-1').isMatch, false);
  assert.equal(t.beats.length, 0, 'un latido con otra identidad no se registra como supervisión');
});

test('los latidos válidos se registran como mucho cada 5 s', async () => {
  const t = setup();
  t.socket.emit('start_exam');
  assert.deepEqual(await t.heartbeat({ faceDetected: true }), { recorded: true, match: null });
  t.advance(2_000);
  assert.deepEqual(await t.heartbeat({ faceDetected: true }), { recorded: false, match: null });
  t.advance(4_000);
  assert.deepEqual(await t.heartbeat({ faceDetected: true }), { recorded: true, match: null });
  assert.equal(t.beats.length, 2);
});

test('end_exam y la desconexión cierran la supervisión sin suspender', () => {
  const t = setup();
  t.socket.emit('start_exam');
  t.socket.emit('end_exam');
  t.advance(60_000);
  assert.deepEqual(t.monitor.tick(), []);
  t.socket.emit('start_exam');
  t.socket.emit('disconnect');
  assert.equal(t.monitor.activeExams.size, 0);
  assert.equal(t.events('exam_suspended').length, 0);
});

test('un latido sin start_exam no abre supervisión', async () => {
  const t = setup();
  assert.deepEqual(await t.heartbeat({ faceDetected: true }), { recorded: false, match: null });
  assert.equal(t.monitor.activeExams.size, 0);
});

test('la autenticación del socket exige token válido y sesión vigente', async () => {
  const secret = 'secreto-de-prueba';
  const connect = (handshake, checkSession = async () => ({})) => new Promise((resolve) => {
    const socket = { handshake: { headers: {}, ...handshake } };
    socketAuth(secret, { checkSession })(socket, (err) => resolve({ err, user: socket.user }));
  });
  const token = jwt.sign({ id: 7, role: 'student' }, secret);

  assert.match((await connect({})).err.message, /No token provided/);
  assert.match((await connect({ auth: { token: 'basura' } })).err.message, /Invalid or expired token/);
  assert.match((await connect({ auth: { token } }, async () => ({ error: true, code: 'SESSION_REVOKED' }))).err.message, /SESSION_REVOKED/);
  const viaCookie = await connect({ headers: { cookie: `token=${token}` } });
  assert.equal(viaCookie.err, undefined);
  assert.equal(viaCookie.user.id, 7);
});
