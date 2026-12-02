import express from 'express';
import { get, run, withTransaction } from '../config/db.js';
import { authenticateToken, requireAdmin } from '../middleware/auth.js';
import { legalInfo } from '../config/legalDocuments.js';
import { logAdminAction } from '../services/adminActions.js';
import { isVideoCall } from '../services/videoCallExam.js';
import { archivedLegalVersion, listLegalVersions } from '../services/legalArchive.js';
import {
  CONSENT_SOURCES, consentProblem, consentStatus, latestConsent, recordConsent, revokeConsents,
} from '../services/consent.js';
import { idParam } from '../utils/ids.js';

/**
 * Documentos legales y autorización del tratamiento de datos (Fase 7):
 *   GET  /api/legal                                     público: versión, documentos y textos de la autorización
 *   POST /api/student/consent                           el estudiante acepta la versión vigente (renovación)
 *   POST /api/admin/students/:id/biometric-revocation   { reason } el admin elimina el dato biométrico
 * El onboarding (routes/auth.js) registra la primera aceptación.
 */
const router = express.Router();

const text = (value, max = 500) => (typeof value === 'string' ? value.trim().slice(0, max) : '');

router.get('/legal', (req, res) => {
  // Cambia solo con un despliegue: el navegador revalida para no mostrar una versión vieja
  res.set('Cache-Control', 'no-cache');
  res.json({ success: true, ...legalInfo() });
});

// Archivo de los documentos legales (revisión legal L-13): solo admin, para probar qué aceptó un estudiante
router.get('/admin/legal/versions', authenticateToken, requireAdmin, async (req, res) => {
  try {
    res.json({ success: true, versions: await listLegalVersions() });
  } catch (err) {
    console.error('Error listing legal versions:', err);
    res.status(500).json({ error: 'Error al consultar el archivo de documentos legales.' });
  }
});

router.get('/admin/legal/versions/:version', authenticateToken, requireAdmin, async (req, res) => {
  try {
    const archived = await archivedLegalVersion(String(req.params.version));
    if (!archived) return res.status(404).json({ error: 'Esa versión no está archivada.' });
    res.json({ success: true, ...archived });
  } catch (err) {
    console.error('Error loading legal version:', err);
    res.status(500).json({ error: 'Error al consultar el archivo de documentos legales.' });
  }
});

router.post('/student/consent', authenticateToken, async (req, res) => {
  try {
    if (req.user.role !== 'student') {
      return res.status(403).json({ error: 'La autorización la dan los estudiantes.' });
    }
    const student = await get('SELECT is_onboarded, exam_modality FROM students WHERE id = ?', [req.user.id]);
    if (!student) return res.status(404).json({ error: 'Estudiante no encontrado.' });
    // En la modalidad por videollamada no se autoriza el dato biométrico
    const videoCall = isVideoCall(student);
    const problem = consentProblem(req.body, { videoCall });
    if (problem) return res.status(problem.status).json({ error: problem.error, code: problem.code });
    if (!Number(student.is_onboarded)) {
      return res.status(409).json({ error: 'Completa tu registro: allí aceptas los términos y la autorización.', code: 'NOT_ONBOARDED' });
    }

    // Aceptar dos veces la misma versión no deja otro registro
    let status = consentStatus(await latestConsent(req.user.id));
    if (!status.upToDate) {
      await recordConsent({ run }, req.user.id, CONSENT_SOURCES.RENEWAL, new Date(), { biometric: !videoCall });
      status = consentStatus(await latestConsent(req.user.id));
    }
    res.json({ success: true, consent: status });
  } catch (err) {
    console.error('Error recording consent:', err);
    res.status(500).json({ error: 'Error al registrar tu autorización.' });
  }
});

router.post('/admin/students/:id/biometric-revocation', authenticateToken, requireAdmin, async (req, res) => {
  try {
    const id = idParam(req.params.id);
    const student = Number.isInteger(id) && id > 0
      ? await get('SELECT id, name, role, face_descriptor, exam_in_progress FROM students WHERE id = ?', [id])
      : null;
    if (!student || student.role !== 'student') return res.status(404).json({ error: 'Estudiante no encontrado.' });

    const reason = text(req.body?.reason);
    if (reason.length < 3) {
      return res.status(400).json({ error: 'Indica el motivo (por ejemplo, la solicitud del estudiante y su fecha): queda en la bitácora.' });
    }
    if (Number(student.exam_in_progress)) {
      return res.status(409).json({ error: 'El estudiante tiene un intento del examen en curso. Espera a que termine.' });
    }
    const hadDescriptor = Boolean(student.face_descriptor);
    const consent = consentStatus(await latestConsent(student.id));
    if (!hadDescriptor && !consent.acceptedVersion) {
      return res.status(409).json({ error: 'Este estudiante no tiene dato biométrico ni autorización vigente.' });
    }

    await withTransaction(async (tx) => {
      // Sin vector facial vuelve al registro: si regresa, autoriza y registra su rostro de nuevo
      await tx.run('UPDATE students SET face_descriptor = NULL, is_onboarded = 0 WHERE id = ?', [student.id]);
      await revokeConsents(tx, student.id);
      await logAdminAction({
        adminId: req.user.id,
        action: 'student.biometric_revoked',
        targetType: 'student',
        targetId: student.id,
        reason,
        details: { hadDescriptor, consentVersion: consent.acceptedVersion },
      }, tx);
    });
    res.json({
      success: true,
      message: `Se eliminó el dato biométrico de ${student.name}. Si vuelve a entrar, deberá autorizar y registrar su rostro de nuevo.`,
    });
  } catch (err) {
    console.error('Error revoking biometric data:', err);
    res.status(500).json({ error: 'Error del servidor al eliminar el dato biométrico.' });
  }
});

export default router;
