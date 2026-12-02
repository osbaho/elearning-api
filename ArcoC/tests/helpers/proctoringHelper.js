import { io } from 'socket.io-client';
import { API_ORIGIN } from './urls.js';

const SOCKET_URL = `${API_ORIGIN}`;

/**
 * Sesión de supervisión real por Socket.IO para las pruebas que presentan el examen por la API.
 * El servidor solo califica un intento con latidos de la cámara desde su inicio hasta el envío
 * (server/services/proctoring.js), igual que hace el navegador con useProctoring.
 *
 * `source` es un APIRequestContext (page.request, newApiContext()) o un BrowserContext: de ahí se
 * toma la cookie de sesión. Llamar después de /start-exam y usar una sesión por intento.
 */
export async function startProctoringSession(source) {
  const cookies = typeof source.cookies === 'function'
    ? await source.cookies()
    : (await source.storageState()).cookies;
  const token = cookies.find((c) => c.name === 'token')?.value;
  if (!token) throw new Error('startProctoringSession: no hay cookie de sesión');

  const socket = io(SOCKET_URL, { transports: ['websocket'], forceNew: true, extraHeaders: { Cookie: `token=${token}` } });
  await new Promise((resolve, reject) => {
    socket.once('connect', resolve);
    socket.once('connect_error', reject);
  });
  socket.emit('start_exam');

  const payload = { faceDetected: true, isMatch: true };
  /** Envía un latido y espera a que el servidor lo registre en el intento. */
  const beat = () => socket.timeout(5000).emitWithAck('proctoring_heartbeat', payload);
  const first = await beat();
  // Latidos periódicos, como el navegador (cada 3 s)
  const timer = setInterval(() => socket.emit('proctoring_heartbeat', payload), 3000);

  return {
    socket,
    firstBeatRecorded: !!first?.recorded,
    beat,
    stop() {
      clearInterval(timer);
      socket.emit('end_exam');
      socket.disconnect();
    },
  };
}
