import jwt from 'jsonwebtoken';
import * as cookie from 'cookie';
import { run } from '../config/db.js';
import { validateSession } from '../middleware/auth.js';
import { testEndpointsEnabled } from '../config/testEndpoints.js';
import {
  PROCTORING_PERSIST_EVERY_MS, recordProctoringBeat, loadReferenceDescriptor, evaluateHeartbeat,
} from './proctoring.js';

/**
 * Supervisión del examen en vivo por Socket.io (antes vivía en server.js; PLAN_DE_MEJORAS.md A2).
 *
 * - El navegador abre la supervisión con 'start_exam', envía 'proctoring_heartbeat' con lo que ve la
 *   cámara y la cierra con 'end_exam' (o al desconectarse).
 * - Cada MONITOR_INTERVAL_MS el monitor revisa las sesiones abiertas: avisa a los 15 s sin latido,
 *   suspende a los 30 s, y suspende tras 3 ciclos seguidos sin rostro o con otra identidad.
 * - La supervisión registrada en el intento (proctoring.js) es la que decide si el examen se califica;
 *   este monitor solo reacciona en vivo.
 */

export const MONITOR_INTERVAL_MS = 10_000;
export const WARNING_AFTER_MS = 15_000;
export const SUSPEND_AFTER_MS = 30_000;
/** Ciclos seguidos con infracción biométrica antes de suspender (3 × 10 s = 30 s). */
export const MAX_VIOLATION_CYCLES = 3;

const isDev = () => process.env.NODE_ENV !== 'production';

/** Middleware de Socket.io: misma regla que la API (token válido, cuenta activa y sesión vigente). */
export function socketAuth(jwtSecret, { checkSession = validateSession } = {}) {
  return (socket, next) => {
    const cookieHeader = socket.handshake.headers.cookie || '';
    const parseFn = cookie.parseCookie || cookie.parse;
    const cookies = parseFn ? parseFn(cookieHeader) : {};
    const token = cookies.token || socket.handshake.auth?.token;
    if (!token) return next(new Error('Authentication error: No token provided'));
    jwt.verify(token, jwtSecret, (err, decoded) => {
      if (err) return next(new Error('Authentication error: Invalid or expired token'));
      checkSession(decoded)
        .then((session) => {
          if (session.error) return next(new Error(`Authentication error: ${session.code}`));
          socket.user = decoded;
          next();
        })
        .catch(() => next(new Error('Authentication error: session check failed')));
    });
  };
}

/**
 * Crea el monitor. Las dependencias (base, reloj, vector registrado, registro del latido) se pueden
 * reemplazar en las pruebas unitarias; por defecto son las reales.
 */
export function createProctoringMonitor({
  io,
  db = { run },
  clock = Date.now,
  loadReference = loadReferenceDescriptor,
  recordBeat = recordProctoringBeat,
  allowDeclaredMatch = testEndpointsEnabled,
} = {}) {
  const activeExams = new Map();
  let timer = null;

  function handleConnection(socket) {
    if (isDev()) console.log(`🔌 Client connected: ${socket.id}`);
    const studentId = socket.user?.id;
    // Último latido escrito en el intento. Mientras no haya un intento abierto (la cámara arranca
    // antes de /start-exam) se reintenta en cada latido.
    let lastPersistedBeatMs = 0;

    socket.on('start_exam', () => {
      activeExams.set(socket.id, {
        studentId,
        lastHeartbeat: clock(),
        faceDetected: true,
        isMatch: true,
        violationCount: 0,
        warningSent: false,
        // Vector facial registrado: se compara en el servidor y nunca se envía al navegador
        reference: studentId ? loadReference(studentId) : Promise.resolve(null),
      });
      if (isDev()) console.log(`📝 Exam started for student ${studentId} on socket ${socket.id}`);
    });

    socket.on('proctoring_heartbeat', async (payload, ack) => {
      const now = clock();
      const session = activeExams.get(socket.id);
      // match: lo que decidió el servidor (true/false, o null si no hubo con qué comparar)
      const done = (recorded, match = null) => { if (typeof ack === 'function') ack({ recorded, match }); };
      if (!session) return done(false);
      const reference = await session.reference;
      // La identidad la decide el servidor (S-01): el navegador solo envía el vector del cuadro actual
      const { faceDetected, isMatch } = evaluateHeartbeat(payload, reference, { allowDeclaredMatch: allowDeclaredMatch() });
      if (activeExams.get(socket.id) === session) {
        session.lastHeartbeat = now;
        session.faceDetected = faceDetected;
        // null: sin vector registrado no hay con qué comparar → no penaliza la identidad
        session.isMatch = isMatch !== false;
      }
      // Solo cuenta como supervisión un latido con rostro y sin discrepancia de identidad
      const supervised = faceDetected && isMatch !== false;
      if (!supervised || !studentId || now - lastPersistedBeatMs < PROCTORING_PERSIST_EVERY_MS) {
        return done(false, isMatch);
      }
      try {
        const recorded = await recordBeat(studentId, now);
        if (recorded) lastPersistedBeatMs = now;
        done(recorded, isMatch);
      } catch (err) {
        console.error('Error registrando el latido de supervisión:', err.message);
        done(false, isMatch);
      }
    });

    // El cliente cierra la supervisión al enviar el examen o salir de él; sin esto el monitor
    // interpretaría el fin de los latidos como pérdida de señal y suspendería al estudiante.
    socket.on('end_exam', () => activeExams.delete(socket.id));

    socket.on('disconnect', () => {
      activeExams.delete(socket.id);
      if (isDev()) console.log(`🔌 Client disconnected: ${socket.id}`);
    });
  }

  /**
   * Suspende el examen: cierra el intento y registra la incidencia en la base, y solo después avisa
   * al cliente. Con PostgreSQL las escrituras son asíncronas: si el aviso saliera antes, el cliente
   * alcanzaría a enviar el examen con el intento todavía abierto.
   */
  async function suspendExam(socketId, session, { eventType, detail, reason }) {
    activeExams.delete(socketId); // fuera del monitor desde ya: el siguiente ciclo no la reprocesa
    try {
      await db.run(
        'UPDATE students SET proctoring_incidents = proctoring_incidents + 1, exam_in_progress = 0 WHERE id = ?',
        [session.studentId]
      );
      await db.run(
        `UPDATE exam_attempts SET status = 'suspended', finished_at = ? WHERE student_id = ? AND status = 'in_progress'`,
        [new Date(clock()).toISOString(), session.studentId]
      );
      await db.run('INSERT INTO exam_logs (student_id, event_type, detail) VALUES (?, ?, ?)', [session.studentId, eventType, detail]);
    } catch (err) {
      console.error('Error registrando la suspensión del examen:', err);
    }
    io.to(socketId).emit('exam_suspended', { reason });
  }

  /** Un ciclo del monitor. Devuelve las suspensiones lanzadas (las pruebas las esperan). */
  function tick() {
    const now = clock();
    const suspensions = [];
    for (const [socketId, session] of activeExams.entries()) {
      const elapsed = now - session.lastHeartbeat;

      // Advertencia temprana (antes de la suspensión)
      if (elapsed > WARNING_AFTER_MS && elapsed <= SUSPEND_AFTER_MS && !session.warningSent) {
        session.warningSent = true;
        io.to(socketId).emit('proctoring_warning', {
          reason: 'Señal de cámara débil o intermitente. Verifica tu conexión y que el rostro sea visible.',
        });
      }

      // 1. Pérdida de latidos: la suspensión cierra el intento en el servidor
      if (elapsed > SUSPEND_AFTER_MS) {
        console.warn(`🚨 Proctoring fallido para estudiante ${session.studentId}. Pérdida de latido de red.`);
        suspensions.push(suspendExam(socketId, session, {
          eventType: 'PROCTORING_EXPIRED',
          detail: 'Pérdida de señal o desconexión por más de 30s',
          reason: 'Pérdida prolongada de conexión con la cámara de supervisión (Heartbeat lost)',
        }));
        continue;
      }

      // 2. Verificación biométrica: ausencia de rostro o identidad distinta
      if (session.faceDetected === false || session.isMatch === false) {
        session.violationCount += 1;
        const reason = !session.faceDetected
          ? 'Rostro no detectado frente a la cámara'
          : 'Identidad facial no coincide con el perfil registrado';
        console.warn(`⚠️ Infracción de proctoring estudiante ${session.studentId}: ${reason} (Ciclo ${session.violationCount}/${MAX_VIOLATION_CYCLES})`);
        if (session.violationCount >= MAX_VIOLATION_CYCLES) {
          console.error(`🚨 Examen suspendido definitivamente para estudiante ${session.studentId}: ${reason}`);
          suspensions.push(suspendExam(socketId, session, { eventType: 'PROCTORING_SUSPENDED', detail: reason, reason }));
        }
      } else {
        // Si el estado vuelve a ser válido, se reinicia la tolerancia. La advertencia solo se rearma
        // cuando la señal vuelve (latido reciente): sin latidos el último estado sigue «válido» y,
        // antes de 2026-12-01, el aviso se repetía en cada ciclo entre los 15 y los 30 s.
        session.violationCount = 0;
        if (elapsed <= WARNING_AFTER_MS) session.warningSent = false;
      }
    }
    return suspensions;
  }

  return {
    activeExams,
    handleConnection,
    tick,
    start() {
      if (!timer) timer = setInterval(tick, MONITOR_INTERVAL_MS);
    },
    stop() {
      if (timer) clearInterval(timer);
      timer = null;
      activeExams.clear();
    },
  };
}

/** Conecta la autenticación y el monitor a un servidor Socket.io y arranca el ciclo. */
export function attachProctoringSocket(io, { jwtSecret }) {
  io.use(socketAuth(jwtSecret));
  const monitor = createProctoringMonitor({ io });
  io.on('connection', monitor.handleConnection);
  monitor.start();
  return monitor;
}
