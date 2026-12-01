import express from 'express';
import { authenticateToken, requireAdmin } from '../middleware/auth.js';
import {
  ALERT_NAMES, buildDigestEmail, collectDigest, digestAttentionCount, digestConfig, digestLines, digestRecipients,
  recentDigests,
} from '../services/adminDigest.js';

/**
 * Resumen diario para el admin (services/adminDigest.js):
 *   GET /api/admin/digest/preview   el resumen de hoy tal como saldría ahora, a quién va y los últimos envíos
 * No envía nada: el correo sale solo, una vez al día, desde ADMIN_DIGEST_HOUR.
 */
const router = express.Router();
router.use(authenticateToken, requireAdmin);

router.get('/digest/preview', async (req, res) => {
  try {
    const data = await collectDigest();
    const email = buildDigestEmail(data);
    const config = digestConfig();
    res.json({
      success: true,
      config: { enabled: config.enabled, hour: config.hour, fromEnv: config.emails.length > 0 },
      recipients: await digestRecipients(),
      attention: digestAttentionCount(data),
      lines: digestLines(data, ALERT_NAMES),
      data,
      subject: email.subject,
      html: email.html,
      recent: await recentDigests(),
    });
  } catch (err) {
    console.error('Error preparing admin digest preview:', err);
    res.status(500).json({ error: 'Error al preparar el resumen diario.' });
  }
});

export default router;
