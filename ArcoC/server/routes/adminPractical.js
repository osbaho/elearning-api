import express from 'express';
import { get, withTransaction } from '../config/db.js';
import { authenticateToken, requireAdmin } from '../middleware/auth.js';
import { isExamPassingScore } from '../config/examRules.js';
import {
  latestPractical, parsePracticalInput, practicalHistory, practicalStatus, recordPractical,
} from '../services/practicalAssessment.js';
import { notifyStudent } from '../services/studentNotifications.js';
import { idParam } from '../utils/ids.js';

/**
 * Práctica presencial en el simulador de realidad virtual (services/practicalAssessment.js).
 *   GET  /api/admin/students/:id/practical   estado e historial
 *   POST /api/admin/students/:id/practical   { result: 'approved'|'not_approved', assessedOn, auditor, notes? }
 */
const router = express.Router();
router.use(authenticateToken, requireAdmin);

async function findStudent(rawId) {
  const id = idParam(rawId);
  if (!Number.isInteger(id) || id <= 0) return null;
  const student = await get('SELECT id, name, role, exam_score FROM students WHERE id = ?', [id]);
  return student && student.role === 'student' ? student : null;
}

router.get('/students/:id/practical', async (req, res) => {
  try {
    const student = await findStudent(req.params.id);
    if (!student) return res.status(404).json({ error: 'Estudiante no encontrado.' });
    const history = await practicalHistory(student.id);
    res.json({ success: true, ...practicalStatus(history[0] || null), history });
  } catch (err) {
    console.error('Error loading practical assessments:', err);
    res.status(500).json({ error: 'Error del servidor al consultar la práctica.' });
  }
});

router.post('/students/:id/practical', async (req, res) => {
  try {
    const student = await findStudent(req.params.id);
    if (!student) return res.status(404).json({ error: 'Estudiante no encontrado.' });
    const parsed = parsePracticalInput(req.body);
    if (parsed.error) return res.status(400).json({ error: parsed.error });

    const approved = parsed.value.result === 'approved';
    await withTransaction(async (tx) => {
      await recordPractical(tx, { studentId: student.id, adminId: req.user.id, value: parsed.value });
      await notifyStudent(student.id, 'practical_recorded', {
        approved, notes: parsed.value.notes, examPassed: isExamPassingScore(student.exam_score),
      }, tx);
    });
    const latest = await latestPractical(student.id);
    res.status(201).json({
      success: true,
      ...practicalStatus(latest),
      message: approved
        ? `Se registró la práctica aprobada de ${student.name}.`
        : `Se registró que ${student.name} no aprobó la práctica.`,
    });
  } catch (err) {
    console.error('Error recording practical assessment:', err);
    res.status(500).json({ error: 'Error del servidor al registrar la práctica.' });
  }
});

export default router;
