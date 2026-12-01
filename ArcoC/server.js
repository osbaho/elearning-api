import 'dotenv/config';

import express from 'express';
import http from 'http';
import { Server } from 'socket.io';
import cors from 'cors';
import helmet from 'helmet';
import cookieParser from 'cookie-parser';
import * as cookie from 'cookie';

import jwt from 'jsonwebtoken';
import bcrypt from 'bcryptjs';
import { initDb, run, get, closeDb, getPgPool, getSchemaVersion } from './server/config/db.js';
import { globalLimiter } from './server/middleware/rateLimiter.js';

import authRoutes from './server/routes/auth.js';
import examRoutes from './server/routes/exam.js';
import adminRoutes from './server/routes/admin.js';
import adminManagementRoutes from './server/routes/adminManagement.js';
import adminProgressRoutes from './server/routes/adminProgress.js';
import adminTestStudentsRoutes from './server/routes/adminTestStudents.js';
import supportCasesRoutes from './server/routes/supportCases.js';
import studentProgressRoutes from './server/routes/studentProgress.js';
import studentNotificationsRoutes from './server/routes/studentNotifications.js';
import legalRoutes from './server/routes/legal.js';
import mediaAccessRoutes from './server/routes/mediaAccess.js';
import adminSupportCasesRoutes from './server/routes/adminSupportCases.js';
import adminReopenRoutes from './server/routes/adminReopen.js';
import adminPracticalRoutes from './server/routes/adminPractical.js';
import adminVideoCallRoutes from './server/routes/adminVideoCall.js';
import adminAlertsRoutes from './server/routes/adminAlerts.js';
import progressRoutes from './server/routes/progress.js';
import simulatorRoutes from './server/routes/simulator.js';
import { COURSE_STEPS } from './server/config/curriculum.js';
import { validateSession } from './server/middleware/auth.js';
import { startEmailWorker, stopEmailWorker, mailTransportMode } from './server/services/mailer.js';
import { getLaunchReadiness } from './server/services/launchReadiness.js';
import { archiveCurrentLegalVersion } from './server/services/legalArchive.js';
import { applyRetention, startRetentionJob, stopRetentionJob } from './server/services/retention.js';
import { runDailyDigest, startDigestJob, stopDigestJob } from './server/services/adminDigest.js';
import adminDigestRoutes from './server/routes/adminDigest.js';
import { CONSENT_SOURCES, recordConsent } from './server/services/consent.js';
import { installConsoleFormat, installProcessHandlers, requestContext } from './server/services/logger.js';
import {
  PROCTORING_PERSIST_EVERY_MS, recordProctoringBeat, loadReferenceDescriptor, evaluateHeartbeat,
} from './server/services/proctoring.js';
import { hasValidTestSecret, testEndpointsEnabled, unsafeRuntimeConfig } from './server/config/testEndpoints.js';
import { productionConfigProblems } from './server/config/productionConfig.js';

// Registro de operación (DOCUMENTATION.md §12.9): JSON en producción, texto en desarrollo
installConsoleFormat();

// Configuración insegura (auditoría 2026-11-30, S-02): no se arranca
const configProblems = [...unsafeRuntimeConfig(), ...productionConfigProblems()];
if (configProblems.length) {
  console.error(`❌ Configuración insegura, el servidor no arranca:\n  - ${configProblems.join('\n  - ')}`);
  process.exit(1);
}

const PORT = process.env.PORT || 5000;
const JWT_SECRET = process.env.JWT_SECRET;
const ALLOWED_ORIGINS = (process.env.ALLOWED_ORIGINS || 'http://localhost:3000')
  .split(',').map(o => o.trim());

const app = express();
// Detrás de un proxy inverso (nginx, balanceador, Docker con gateway) define TRUST_PROXY
// (p. ej. "1" = un salto) para que req.ip sea la IP real del cliente.
if (process.env.TRUST_PROXY) {
  const trustProxy = process.env.TRUST_PROXY;
  app.set('trust proxy', /^\d+$/.test(trustProxy) ? Number(trustProxy) : trustProxy === 'true' ? true : trustProxy);
}
const server = http.createServer(app);
const io = new Server(server, {
  cors: {
    origin: ALLOWED_ORIGINS,
    methods: ['GET', 'POST'],
    credentials: true
  }
});

// Identificador de cada solicitud (X-Request-Id) y registro de respuestas 5xx y lentas
app.use(requestContext());
app.use(cookieParser());

// Socket.io JWT Authentication Middleware
io.use((socket, next) => {
  const cookieHeader = socket.handshake.headers.cookie || '';
  const parseFn = cookie.parseCookie || cookie.parse;
  const cookies = parseFn ? parseFn(cookieHeader) : {};
  const token = cookies.token || socket.handshake.auth?.token;
  if (!token) {
    return next(new Error('Authentication error: No token provided'));
  }
  jwt.verify(token, JWT_SECRET, (err, decoded) => {
    if (err) return next(new Error('Authentication error: Invalid or expired token'));
    // Misma regla que la API: cuenta activa y sesión vigente (no cerrada por desactivación o
    // cambio de contraseña)
    validateSession(decoded)
      .then((session) => {
        if (session.error) return next(new Error(`Authentication error: ${session.code}`));
        socket.user = decoded;
        next();
      })
      .catch(() => next(new Error('Authentication error: session check failed')));
  });
});

// ─── Healthcheck Endpoints (DevOps / K8s / Cloud Probes) ─────────────────────
// /api/health es público (Caddy publica /api): solo dice si el servicio responde. El detalle (entorno,
// motor, migración, correo) queda en /health, fuera de /api, que Caddy no publica: se consulta desde
// el servidor (docker compose exec backend wget -qO- localhost:5000/health). Auditoría 2026-11-30, S-12.
app.get('/api/health', (req, res) => {
  res.json({ status: 'healthy', timestamp: new Date().toISOString() });
});
app.get('/health', (req, res) => {
  res.json({
    status: 'healthy',
    uptime: Math.round(process.uptime()),
    timestamp: new Date().toISOString(),
    environment: process.env.NODE_ENV || 'development',
    database: getPgPool() ? 'postgresql' : 'sqlite',
    // Última migración aplicada: permite comprobar tras un despliegue que el esquema está al día
    schemaVersion: getSchemaVersion(),
    // 'smtp' = los correos salen; 'log' = modo simulado (no sale ninguno)
    mail: mailTransportMode()
  });
});

// ─── Security Middleware ────────────────────────────────────────────────────
app.use(
  helmet({
    contentSecurityPolicy: {
      directives: {
        defaultSrc:  ["'self'"],
        scriptSrc:   ["'self'", "https://cdn.jsdelivr.net"],
        styleSrc:    ["'self'", "'unsafe-inline'", "https://fonts.googleapis.com"],
        fontSrc:     ["'self'", "https://fonts.gstatic.com"],
        imgSrc:      ["'self'", "data:", "blob:"],
        mediaSrc:    ["'self'", "blob:"],
        connectSrc:  ["'self'", ...ALLOWED_ORIGINS],
        frameSrc:    ["'self'"],
        workerSrc:   ["'self'", "blob:"],
      },
    },
    crossOriginEmbedderPolicy: false,
  })
);

app.use(
  cors({
    origin: (origin, callback) => {
      if (!origin || ALLOWED_ORIGINS.includes(origin)) {
        callback(null, true);
      } else {
        callback(new Error(`CORS blocked for origin: ${origin}`));
      }
    },
    methods:     ['GET', 'POST', 'PUT', 'PATCH', 'DELETE', 'OPTIONS'],
    allowedHeaders: ['Content-Type', 'Authorization'],
    credentials: true,
  })
);

// Cuerpos JSON de hasta 10 kB, salvo la importación masiva de estudiantes (CSV de hasta 500 filas)
const jsonSmall = express.json({ limit: '10kb' });
const jsonImport = express.json({ limit: '2mb' });
app.use((req, res, next) => (req.path === '/api/admin/students/import' ? jsonImport : jsonSmall)(req, res, next));
// Sin express.static: el backend es solo API. ArcoC/public contiene las fuentes Markdown de las
// lecturas y herramientas de compilación, que no deben publicarse; el contenido del curso lo
// sirve Next.js (client/public) detrás de la sesión (client/src/proxy.js).
// En producción, Caddy sirve los videos y el build WebGL y consulta la sesión aquí (fuera de /api:
// no es pública ni consume el límite de solicitudes; ver server/routes/mediaAccess.js).
app.use(mediaAccessRoutes);
app.use('/api', globalLimiter);

// ─── API Routes ────────────────────────────────────────────────────────────
app.use('/api', authRoutes);
app.use('/api', examRoutes);
app.use('/api', supportCasesRoutes);
app.use('/api', studentProgressRoutes);
app.use('/api', studentNotificationsRoutes);
app.use('/api', legalRoutes);
app.use('/api/admin', adminRoutes);
app.use('/api/admin', adminManagementRoutes);
app.use('/api/admin', adminProgressRoutes);
app.use('/api/admin', adminTestStudentsRoutes);
app.use('/api/admin', adminSupportCasesRoutes);
app.use('/api/admin', adminReopenRoutes);
app.use('/api/admin', adminPracticalRoutes);
app.use('/api/admin', adminVideoCallRoutes);
app.use('/api/admin', adminAlertsRoutes);
app.use('/api/admin', adminDigestRoutes);
app.use('/api/progress', progressRoutes);
app.use('/api/simulator', simulatorRoutes);

// Aislamiento de las pruebas E2E. Solo existe con ENABLE_TEST_ENDPOINTS=1, fuera de producción y
// con TEST_RESET_SECRET, que cada solicitud debe enviar en `x-test-secret` (server/config/testEndpoints.js)
if (testEndpointsEnabled()) {
  console.warn('⚠️  Endpoints de prueba habilitados (ENABLE_TEST_ENDPOINTS=1): no usar en un despliegue real.');
  // Retención de datos con un «ahora» simulado (services/retention.js), para probar los plazos
  app.post('/api/test-retention', async (req, res) => {
    if (!hasValidTestSecret(req)) return res.status(403).json({ error: 'Secreto de pruebas inválido.' });
    const now = req.body?.now ? new Date(req.body.now) : new Date();
    if (Number.isNaN(now.getTime())) return res.status(400).json({ error: 'now no es una fecha válida.' });
    res.json({ success: true, ...(await applyRetention({ now, studentIds: req.body?.studentIds ?? [] })) });
  });
  // Resumen diario del admin para un día dado (la suite usa días lejanos para no chocar con el real)
  app.post('/api/test-digest', async (req, res) => {
    if (!hasValidTestSecret(req)) return res.status(403).json({ error: 'Secreto de pruebas inválido.' });
    const day = String(req.body?.day || '');
    if (!/^\d{4}-\d{2}-\d{2}$/.test(day)) return res.status(400).json({ error: 'day debe ser AAAA-MM-DD.' });
    const env = { ...process.env, ADMIN_DIGEST_EMAILS: req.body?.emails ?? process.env.ADMIN_DIGEST_EMAILS ?? '' };
    // staleClaim: deja antes una reserva vieja, como la de un proceso que se cortó a mitad
    if (req.body?.staleClaim) {
      await run(
        `INSERT INTO admin_digests (digest_date, status, claim_token, created_at) VALUES (?, 'running', 'cortado', ?)
         ON CONFLICT (digest_date) DO NOTHING`,
        [day, new Date(Date.now() - 2 * 3600000).toISOString()]
      );
    }
    const failAfterQueued = Number.isInteger(req.body?.failAfterQueued) ? req.body.failAfterQueued : null;
    let outcome;
    try {
      outcome = await runDailyDigest({ day, env, failAfterQueued });
    } catch (err) {
      return res.status(500).json({ error: err.message });
    }
    const { data, ...result } = outcome;
    res.json({ success: true, ...result, ...(data ? { data } : {}) });
  });
  // La suite E2E comprueba al empezar que este backend los tenga (tests/global-setup.js)
  app.get('/api/test-endpoints', (req, res) => {
    if (!hasValidTestSecret(req)) return res.status(403).json({ error: 'Forbidden: x-test-secret header required.' });
    res.json({ enabled: true });
  });
  app.post('/api/test-reset', async (req, res) => {
    if (!hasValidTestSecret(req)) {
      return res.status(403).json({ error: 'Forbidden: x-test-secret header required.' });
    }

    // Solo para pruebas del tiempo límite y la supervisión: envejece el intento abierto del
    // estudiante sin reiniciar nada más. { email, attempt_patch: { deadline_minutes_ago, last_beat_seconds_ago } }
    if (req.body?.attempt_patch) {
      try {
        const target = await get('SELECT id FROM students WHERE email = ?', [req.body.email || 'student@test.com']);
        if (!target) return res.status(404).json({ error: 'Estudiante no encontrado' });
        const { deadline_minutes_ago: deadlineAgo, last_beat_seconds_ago: beatAgo } = req.body.attempt_patch;
        if (Number.isFinite(deadlineAgo)) {
          await run(`UPDATE exam_attempts SET deadline_at = ? WHERE student_id = ? AND status = 'in_progress'`,
            [new Date(Date.now() - deadlineAgo * 60000).toISOString(), target.id]);
        }
        // Simula un intento abierto antes de desplegar la supervisión registrada (migración 15)
        if (req.body.attempt_patch.proctoring_required === 0) {
          await run(`UPDATE exam_attempts SET proctoring_required = 0 WHERE student_id = ? AND status = 'in_progress'`, [target.id]);
        }
        if (Number.isFinite(beatAgo)) {
          await run(`UPDATE exam_attempts SET proctoring_last_ms = ? WHERE student_id = ? AND status = 'in_progress'`,
            [Date.now() - beatAgo * 1000, target.id]);
        }
        return res.json({ success: true, studentId: target.id });
      } catch (err) {
        return res.status(500).json({ error: err.message });
      }
    }

    try {
      const email = req.body?.email || 'student@test.com';
      if (email === 'admin@admin.com') {
        const passwordToSet = req.body?.password || 'test-admin-password';
        const salt = await bcrypt.genSalt(10);
        const hash = await bcrypt.hash(passwordToSet, salt);
        await run(
          'UPDATE students SET password = ?, is_active = 1, password_set_at = COALESCE(password_set_at, ?) WHERE email = ?',
          [hash, new Date().toISOString(), 'admin@admin.com']
        );
        return res.json({ success: true, email: 'admin@admin.com' });
      }
      let student = await get('SELECT id, face_descriptor, email FROM students WHERE email = ?', [email]);

      // Si el estudiante no existe, se crea y recibe el mismo reinicio que uno existente: el estado final
      // no depende de si ya estaba en la BD, así que una BD nueva pasa la suite a la primera. Las pruebas
      // de onboarding y de estudiante nuevo lo piden explícitamente (is_onboarded: 0, reserve_points: 0).
      const created = !student;
      if (created) {
        const passwordToSet = req.body?.password || 'student123';
        const salt = await bcrypt.genSalt(10);
        const hash = await bcrypt.hash(passwordToSet, salt);
        const nameToSet = req.body?.name || 'Dr. Nuevo Estudiante';
        const usernameToSet = req.body?.username || email.split('@')[0];
        await run(
          `INSERT INTO students (name, username, password, email, role) VALUES (?, ?, ?, ?, 'student')`,
          [nameToSet, usernameToSet, hash, email]
        );
        student = await get('SELECT id, face_descriptor, email FROM students WHERE email = ?', [email]);
      }

      const isOnboarded = req.body?.is_onboarded !== undefined ? (req.body.is_onboarded ? 1 : 0) : 1;
      const defaultDescriptor = JSON.stringify(Array(128).fill(0.05));
      const faceDesc = isOnboarded === 1 ? (student.face_descriptor || defaultDescriptor) : null;
      const reservePoints = req.body?.reserve_points !== undefined ? req.body.reserve_points : 150;
      const examAttempts = req.body?.exam_attempts !== undefined ? req.body.exam_attempts : 0;
      const examScore = req.body?.exam_score !== undefined ? req.body.exam_score : null;

      await run(
        'UPDATE students SET exam_score = ?, exam_attempts = ?, reserve_points = ?, is_onboarded = ?, face_descriptor = ?, proctoring_incidents = 0, focus_violations = 0, exam_in_progress = 0, exam_question_ids = NULL WHERE id = ?',
        [examScore, examAttempts, reservePoints, isOnboarded, faceDesc, student.id]
      );
      // Autorización de datos (Fase 7): el estudiante registrado queda con la versión vigente, salvo
      // consent: false (pruebas de la renovación). Sin registro no hay autorización.
      await run('DELETE FROM data_consents WHERE student_id = ?', [student.id]);
      if (isOnboarded === 1 && req.body?.consent !== false) {
        await recordConsent({ run }, student.id, CONSENT_SOURCES.ONBOARDING, new Date(), {
          biometric: req.body?.exam_modality !== 'video_call',
        });
      }
      // Cuenta activa, con contraseña y en su promoción (o la indicada), sin fecha individual:
      // las pruebas de desactivación, activación y fechas de acceso no afectan a las siguientes
      await run(
        `UPDATE students SET is_active = 1, deactivated_at = NULL, deactivation_reason = NULL,
                password_set_at = COALESCE(password_set_at, ?), cohort = ?, start_date = ? WHERE id = ?`,
        [new Date().toISOString(), req.body?.cohort || 'Promoción 1', req.body?.start_date || null, student.id]
      );
      if (typeof req.body?.name === 'string' && req.body.name.trim()) {
        await run('UPDATE students SET name = ? WHERE id = ?', [req.body.name.trim(), student.id]);
      }
      if (req.body?.id_number) {
        await run('UPDATE students SET id_number = ?, institution = ?, cohort = ? WHERE id = ?', [
          req.body.id_number,
          req.body.institution || 'Hospital Universitario',
          req.body.cohort || 'Promoción 1',
          student.id
        ]);
      }
      await run('DELETE FROM course_progress WHERE student_id = ?', [student.id]);
      await run('DELETE FROM exam_logs WHERE student_id = ?', [student.id]);
      await run('DELETE FROM simulator_attempts WHERE student_id = ?', [student.id]);
      await run('DELETE FROM video_views WHERE student_id = ?', [student.id]);
      await run('DELETE FROM exam_attempts WHERE student_id = ?', [student.id]);
      await run('DELETE FROM practical_assessments WHERE student_id = ?', [student.id]);
      await run('DELETE FROM video_call_exams WHERE student_id = ?', [student.id]);
      // Modalidad del examen: con verificación facial salvo que la prueba pida videollamada
      const videoCallMode = req.body?.exam_modality === 'video_call';
      await run('UPDATE students SET exam_modality = ?, video_call_requested_at = ? WHERE id = ?', [
        videoCallMode ? 'video_call' : 'biometric',
        // video_call_requested_at permite simular una solicitud antigua (alerta del plazo de 30 días)
        videoCallMode ? (req.body?.video_call_requested_at || new Date().toISOString()) : null, student.id,
      ]);
      if (videoCallMode) await run('UPDATE students SET face_descriptor = NULL WHERE id = ?', [student.id]);

      // Opcional para pruebas: marcar curso completo
      if (req.body?.complete_course) {
        for (const step of COURSE_STEPS) {
          await run(
            'INSERT INTO course_progress (student_id, module_id, status) VALUES (?, ?, ?) ON CONFLICT (student_id, module_id) DO NOTHING',
            [student.id, step, 'completed']
          );
        }
      }

      // Opcional para pruebas: marcar examen aprobado
      if (req.body?.pass_exam) {
        const finalScore = req.body?.exam_score !== undefined ? req.body.exam_score : 95;
        const nowIso = new Date().toISOString();
        const { calculateVerificationCode } = await import('./server/utils/certificate.js');
        const certCode = calculateVerificationCode(student.id, student.email, finalScore, nowIso);
        await run(`
          INSERT INTO course_progress (student_id, module_id, status, completed_at, certificate_code)
          VALUES (?, 'exam', 'completed', ?, ?)
        `, [student.id, nowIso, certCode]);
        await run('UPDATE students SET exam_score = ? WHERE id = ?', [finalScore, student.id]);
        // Práctica presencial aprobada, salvo que la prueba pida lo contrario (practical: false)
        if (req.body?.practical !== false) {
          await run(
            `INSERT INTO practical_assessments (student_id, result, assessed_on, auditor, notes, recorded_by)
             VALUES (?, 'approved', ?, 'Auditor de pruebas', NULL, NULL)`,
            [student.id, nowIso.slice(0, 10)]
          );
        }
      }

      return res.json({ success: true, studentId: student.id, ...(created ? { created: true } : {}) });
    } catch (err) {
      console.error('Error in test-reset:', err);
      res.status(500).json({ error: err.message });
    }
  });
}

// 404 handler for unknown API routes
app.use('/api', (req, res) => {
  res.status(404).json({ error: 'Endpoint not found' });
});

// SPA fallback replaced with 404 since UI is now in Next.js
app.get('*', (req, res) => {
  res.status(404).json({ error: 'Not found (API only)' });
});

// Global error handler
// Express reconoce el manejador de errores por sus 4 parámetros: _next debe quedarse
app.use((err, req, res, _next) => {
  if (err.message && err.message.startsWith('CORS')) {
    return res.status(403).json({ error: err.message });
  }
  // Errores del cliente que lanza express.json (JSON mal formado, cuerpo demasiado grande): 4xx, no 500
  const clientStatus = Number(err.status || err.statusCode);
  if (clientStatus >= 400 && clientStatus < 500) {
    return res.status(clientStatus).json({
      error: err.type === 'entity.parse.failed' ? 'El cuerpo de la solicitud no es JSON válido.'
        : err.type === 'entity.too.large' ? 'El cuerpo de la solicitud es demasiado grande.'
        : 'Solicitud no válida.',
    });
  }
  console.error(`Error no controlado en ${req.method} ${req.originalUrl.split('?')[0]}:`, err);
  // requestId: el estudiante o el admin lo pueden reportar y soporte lo busca en el registro
  res.status(500).json({ error: 'Internal server error', requestId: req.requestId });
});

// ─── Socket.io (Proctoring Heartbeats) ──────────────────────────────────────
const activeExams = new Map();

io.on('connection', (socket) => {
  if (process.env.NODE_ENV !== 'production') {
    console.log(`🔌 Client connected: ${socket.id}`);
  }

  const authenticatedStudentId = socket.user?.id;

  socket.on('start_exam', () => {
    activeExams.set(socket.id, {
      studentId: authenticatedStudentId,
      lastHeartbeat: Date.now(),
      faceDetected: true,
      isMatch: true,
      violationCount: 0,
      // Vector facial registrado: se compara en el servidor y nunca se envía al navegador
      reference: authenticatedStudentId ? loadReferenceDescriptor(authenticatedStudentId) : Promise.resolve(null),
    });
    if (process.env.NODE_ENV !== 'production') {
      console.log(`📝 Exam started for student ${authenticatedStudentId} on socket ${socket.id}`);
    }
  });

  // Último latido escrito en el intento (ver server/services/proctoring.js). Mientras no haya un
  // intento abierto (la cámara arranca antes de /start-exam) se reintenta en cada latido.
  let lastPersistedBeatMs = 0;

  socket.on('proctoring_heartbeat', async (payload, ack) => {
    const now = Date.now();
    const session = activeExams.get(socket.id);
    // match: lo que decidió el servidor (true/false, o null si no hubo con qué comparar)
    const done = (recorded, match = null) => { if (typeof ack === 'function') ack({ recorded, match }); };
    if (!session) return done(false);
    const reference = await session.reference;
    // La identidad la decide el servidor (S-01): el navegador solo envía el vector del cuadro actual
    const { faceDetected, isMatch } = evaluateHeartbeat(payload, reference, { allowDeclaredMatch: testEndpointsEnabled() });
    if (activeExams.get(socket.id) === session) {
      session.lastHeartbeat = now;
      session.faceDetected = faceDetected;
      // null: sin vector registrado no hay con qué comparar → no penaliza la identidad
      session.isMatch = isMatch !== false;
    }
    // Solo cuenta como supervisión un latido con rostro y sin discrepancia de identidad, dentro de
    // la sesión de supervisión abierta con 'start_exam'
    const supervised = faceDetected && isMatch !== false;
    if (!supervised || !authenticatedStudentId || now - lastPersistedBeatMs < PROCTORING_PERSIST_EVERY_MS) {
      return done(false, isMatch);
    }
    recordProctoringBeat(authenticatedStudentId, now)
      .then((recorded) => {
        if (recorded) lastPersistedBeatMs = now;
        done(recorded, isMatch);
      })
      .catch((err) => {
        console.error('Error registrando el latido de supervisión:', err.message);
        done(false, isMatch);
      });
  });

  // El cliente cierra la supervisión al enviar el examen o salir de él; sin esto el monitor
  // interpretaría el fin de los latidos como pérdida de señal y suspendería al estudiante.
  socket.on('end_exam', () => {
    activeExams.delete(socket.id);
  });

  socket.on('disconnect', () => {
    activeExams.delete(socket.id);
    if (process.env.NODE_ENV !== 'production') {
      console.log(`🔌 Client disconnected: ${socket.id}`);
    }
  });
});

/**
 * Suspende el examen: cierra el intento y registra la incidencia en la base, y solo después
 * avisa al cliente. Con PostgreSQL las escrituras son asíncronas: si el aviso saliera antes, el
 * cliente alcanzaría a enviar el examen con el intento todavía abierto.
 */
async function suspendExam(socketId, session, { eventType, detail, reason }) {
  activeExams.delete(socketId); // fuera del monitor desde ya: el siguiente ciclo no la reprocesa
  try {
    await run(
      'UPDATE students SET proctoring_incidents = proctoring_incidents + 1, exam_in_progress = 0 WHERE id = ?',
      [session.studentId]
    );
    await run(
      `UPDATE exam_attempts SET status = 'suspended', finished_at = ? WHERE student_id = ? AND status = 'in_progress'`,
      [new Date().toISOString(), session.studentId]
    );
    await run('INSERT INTO exam_logs (student_id, event_type, detail) VALUES (?, ?, ?)', [session.studentId, eventType, detail]);
  } catch (err) {
    console.error('Error registrando la suspensión del examen:', err);
  }
  io.to(socketId).emit('exam_suspended', { reason });
}

// Heartbeat & Biometric Integrity Monitor (Runs every 10 seconds)
const proctoringMonitorInterval = setInterval(() => {
  const now = Date.now();
  for (const [socketId, session] of activeExams.entries()) {
    const elapsed = now - session.lastHeartbeat;

    // F-3: Advertencia temprana a los 15s (antes de la suspensión a los 30s)
    if (elapsed > 15000 && elapsed <= 30000 && !session.warningSent) {
      session.warningSent = true;
      io.to(socketId).emit('proctoring_warning', {
        reason: 'Señal de cámara débil o intermitente. Verifica tu conexión y que el rostro sea visible.'
      });
    }

    // 1. Detección de pérdida de latidos de red (> 30 segundos sin señal)
    if (elapsed > 30000) {
      console.warn(`🚨 Proctoring fallido para estudiante ${session.studentId}. Pérdida de latido de red.`);
      // La suspensión cierra el intento en el servidor: ya no se puede enviar por la API
      suspendExam(socketId, session, {
        eventType: 'PROCTORING_EXPIRED',
        detail: 'Pérdida de señal o desconexión por más de 30s',
        reason: 'Pérdida prolongada de conexión con la cámara de supervisión (Heartbeat lost)',
      });
      continue;
    }

    // 2. Verificación biométrica activa: ausencia de rostro o no coincidencia facial
    if (session.faceDetected === false || session.isMatch === false) {
      session.violationCount = (session.violationCount || 0) + 1;
      const reason = !session.faceDetected 
        ? 'Rostro no detectado frente a la cámara' 
        : 'Identidad facial no coincide con el perfil registrado';
      
      console.warn(`⚠️ Infracción de proctoring estudiante ${session.studentId}: ${reason} (Ciclo ${session.violationCount}/3)`);

      // 3 ciclos de 10s = 30 segundos continuos de infracción confirmada
      if (session.violationCount >= 3) {
        console.error(`🚨 Examen suspendido definitivamente para estudiante ${session.studentId}: ${reason}`);
        suspendExam(socketId, session, { eventType: 'PROCTORING_SUSPENDED', detail: reason, reason });
      }
    } else {
      // Si el estado biométrico vuelve a ser válido, se resetea la tolerancia de gracia
      session.violationCount = 0;
      session.warningSent = false; // resetear advertencia si la señal vuelve
    }
  }
}, 10000);

// ─── Start ───────────────────────────────────────────────────────────────────
let runningServer;
initDb().then(() => {
  runningServer = server.listen(PORT, () => {
    console.log(`\n🏥 C-Arm Master MVP → http://localhost:${PORT}`);
    console.log(`   Allowed origins: ${ALLOWED_ORIGINS.join(', ')}\n`);
  });
  // Cola de correo: envía lo pendiente y reintenta los fallos transitorios
  startEmailWorker();
  // Texto de la versión vigente de los documentos legales: prueba de lo que aceptan los estudiantes
  archiveCurrentLegalVersion().catch((err) => console.error('Error archivando los documentos legales:', err));
  // Plazos de conservación de la política de datos: ahora y una vez al día
  startRetentionJob();
  // Resumen diario para el admin: alertas, casos, videollamadas y prácticas pendientes
  startDigestJob();
  // Producción: advierte si falta contenido o el banco oficial de preguntas
  if (process.env.NODE_ENV === 'production') {
    getLaunchReadiness()
      .then(({ ready, checks }) => {
        if (ready) return;
        const missing = checks.filter((c) => !c.ok).map((c) => `${c.label}: ${c.detail}`);
        console.warn(`⚠️  Preparación del lanzamiento incompleta → ${missing.join(' · ')}`);
      })
      .catch((err) => console.error('Error revisando la preparación del lanzamiento:', err));
  }
}).catch(err => {
  console.error('❌ Error initializing database:', err);
  process.exit(1);
});

// ─── Graceful Shutdown ───────────────────────────────────────────────────────
function gracefulShutdown(signal, exitCode = 0) {
  console.log(`\n🛑 Received ${signal}, starting graceful shutdown...`);
  if (proctoringMonitorInterval) clearInterval(proctoringMonitorInterval);
  stopEmailWorker();
  stopRetentionJob();
  stopDigestJob();
  activeExams.clear();
  if (runningServer) {
    runningServer.close(() => {
      console.log('✅ HTTP server closed.');
      const engine = getPgPool() ? 'PostgreSQL pool closed' : 'SQLite database saved to disk';
      // M-01: cierra el pool de PostgreSQL o escribe SQLite en disco antes de salir
      closeDb()
        .then(() => console.log(`✅ ${engine}.`))
        .catch((err) => console.error('❌ Error closing database:', err))
        .finally(() => process.exit(exitCode));
    });
  } else {
    process.exit(exitCode);
  }
  
  setTimeout(() => {
    console.error('❌ Could not close connections in time, forcefully shutting down');
    process.exit(1);
  }, 10000);
}

process.on('SIGTERM', () => gracefulShutdown('SIGTERM'));
process.on('SIGINT', () => gracefulShutdown('SIGINT'));
// Un error que nadie capturó deja el proceso en estado dudoso: se registra y se cierra con código 1
// (Docker lo reinicia con restart: unless-stopped)
installProcessHandlers(() => gracefulShutdown('uncaughtException', 1));
