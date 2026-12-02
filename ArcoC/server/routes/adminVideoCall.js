import express from 'express';
import { get, withTransaction } from '../config/db.js';
import { authenticateToken, requireAdmin } from '../middleware/auth.js';
import { isVideoCall, openVideoCall, parseSchedule, scheduleVideoCall, videoCallStatus } from '../services/videoCallExam.js';
import { notifyStudent } from '../services/studentNotifications.js';
import { idParam } from '../utils/ids.js';

/**
 * Examen por videollamada, la modalidad sin dato biométrico (services/videoCallExam.js).
 *   GET  /api/admin/students/:id/video-call            estado, plazo e historial
 *   POST /api/admin/students/:id/video-call/schedule   { scheduledFor (ISO), auditor }
 *   POST /api/admin/students/:id/video-call/open       abre el examen durante la llamada
 */
const router = express.Router();
router.use(authenticateToken, requireAdmin);

async function findVideoCallStudent(rawId) {
  const id = idParam(rawId);
  if (!Number.isInteger(id) || id <= 0) return { status: 404 };
  const student = await get(
    'SELECT id, name, role, exam_modality, video_call_requested_at FROM students WHERE id = ?', [id]
  );
  if (!student || student.role !== 'student') return { status: 404 };
  if (!isVideoCall(student)) return { status: 409, student };
  return { student };
}

function notFound(res, status) {
  return status === 404
    ? res.status(404).json({ error: 'Estudiante no encontrado.' })
    : res.status(409).json({ error: 'Este estudiante presenta el examen con verificación facial, no por videollamada.' });
}

router.get('/students/:id/video-call', async (req, res) => {
  try {
    const { student, status } = await findVideoCallStudent(req.params.id);
    if (status) return notFound(res, status);
    res.json({ success: true, ...(await videoCallStatus(student)) });
  } catch (err) {
    console.error('Error loading video call exam:', err);
    res.status(500).json({ error: 'Error del servidor al consultar la videollamada.' });
  }
});

router.post('/students/:id/video-call/schedule', async (req, res) => {
  try {
    const { student, status } = await findVideoCallStudent(req.params.id);
    if (status) return notFound(res, status);
    const parsed = parseSchedule(req.body);
    if (parsed.error) return res.status(400).json({ error: parsed.error });
    await withTransaction(async (tx) => {
      await scheduleVideoCall(tx, { studentId: student.id, adminId: req.user.id, value: parsed.value });
      await notifyStudent(student.id, 'video_call_scheduled', parsed.value, tx);
    });
    res.status(201).json({
      success: true,
      ...(await videoCallStatus(student)),
      message: `Se programó la videollamada de ${student.name}.`,
    });
  } catch (err) {
    console.error('Error scheduling video call exam:', err);
    res.status(500).json({ error: 'Error del servidor al programar la videollamada.' });
  }
});

router.post('/students/:id/video-call/open', async (req, res) => {
  try {
    const { student, status } = await findVideoCallStudent(req.params.id);
    if (status) return notFound(res, status);
    const opened = await withTransaction((tx) => openVideoCall(tx, { studentId: student.id, adminId: req.user.id }));
    if (!opened) return res.status(409).json({ error: 'Primero programa la videollamada.' });
    res.json({
      success: true,
      ...(await videoCallStatus(student)),
      message: `El examen de ${student.name} quedó abierto: puede empezarlo durante las próximas 2 horas.`,
    });
  } catch (err) {
    console.error('Error opening video call exam:', err);
    res.status(500).json({ error: 'Error del servidor al abrir el examen.' });
  }
});

export default router;
