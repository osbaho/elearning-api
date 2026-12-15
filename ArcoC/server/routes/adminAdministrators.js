import express from 'express';
import { get, all, withTransaction } from '../config/db.js';
import { authenticateToken, requireAdmin } from '../middleware/auth.js';
import { logAdminAction } from '../services/adminActions.js';
import { issueToken, TOKEN_PURPOSES } from '../services/authTokens.js';
import { sendAdminInviteEmail, sendPasswordResetEmail } from '../services/emailService.js';
import { getUnusablePasswordHash, uniqueUsername } from '../services/accounts.js';
import { comparePassword } from '../services/passwordHashing.js';
import { cleanTextValue as cleanText } from '../validation/schemas.js';
import { formulaTextError } from '../utils/csv.js';
import { idParam } from '../utils/ids.js';
import { isUniqueViolation } from '../utils/dbErrors.js';

/**
 * Administradores (solo el administrador; services/staffScope.js no abre estas rutas al coordinador):
 *   GET  /api/admin/administrators                    cuentas de administrador
 *   POST /api/admin/administrators                    { name, email, currentPassword }: crea la cuenta e invita
 *   PATCH /api/admin/administrators/:id               { name?, email?, reason? }
 *   POST /api/admin/administrators/:id/deactivate     { reason }
 *   POST /api/admin/administrators/:id/reactivate     { reason? }
 *   POST /api/admin/administrators/:id/access-link    { sendEmail? = true }
 *
 * Antes la única forma de tener otro administrador era el seed del servidor (npm run seed): si quien
 * administraba dejaba el proyecto, nadie podía entregar el panel sin acceso técnico.
 *
 * Salvaguardas:
 *   - Crear un administrador pide la contraseña de quien lo crea: es la acción con más privilegio
 *     del sistema, y una sesión abierta olvidada no debe bastar.
 *   - Nadie se desactiva a sí mismo (ni se pide un enlace para su propia cuenta): así siempre queda
 *     al menos un administrador activo, el que hace el cambio.
 *   - Nunca se envían contraseñas: la cuenta se activa con un enlace de un solo uso. Todo cambio queda
 *     en admin_actions (target_type 'administrator').
 */
const router = express.Router();
router.use('/administrators', authenticateToken, requireAdmin);

const EMAIL_RE = /^[^\s@]+@[^\s@]+\.[^\s@]{2,}$/;

const ADMIN_COLUMNS = `id, name, email, role, is_active, deactivated_at, deactivation_reason,
  password_set_at, last_login_at, created_at`;

function adminDto(row, selfId) {
  return {
    id: row.id,
    name: row.name,
    email: row.email,
    isActive: !!Number(row.is_active ?? 1),
    deactivatedAt: row.deactivated_at || null,
    deactivationReason: row.deactivation_reason || null,
    // La cuenta del seed no tiene password_set_at: si ya inició sesión, está activada
    activated: !!(row.password_set_at || row.last_login_at),
    lastLoginAt: row.last_login_at || null,
    createdAt: row.created_at || null,
    isSelf: Number(row.id) === Number(selfId),
  };
}

async function getAdminOr404(req, res) {
  const id = idParam(req.params.id);
  const row = Number.isInteger(id) && id > 0
    ? await get(`SELECT ${ADMIN_COLUMNS} FROM students WHERE id = ?`, [id])
    : null;
  if (!row || row.role !== 'admin') {
    res.status(404).json({ error: 'Administrador no encontrado.' });
    return null;
  }
  return row;
}

function validateIdentity({ name, email }) {
  if (name.length < 3) return 'El nombre es requerido (mínimo 3 caracteres).';
  if (!EMAIL_RE.test(email)) return 'Un correo electrónico válido es requerido.';
  return formulaTextError(name, 'El nombre');
}

/** Confirma la contraseña de quien hace el cambio. Devuelve true si coincide. */
async function confirmsOwnPassword(adminId, password) {
  if (typeof password !== 'string' || !password) return false;
  const me = await get('SELECT password FROM students WHERE id = ?', [adminId]);
  return !!me && (await comparePassword(password, me.password)) === true;
}

router.get('/administrators', async (req, res) => {
  try {
    const rows = await all(`SELECT ${ADMIN_COLUMNS} FROM students WHERE role = 'admin' ORDER BY name ASC`);
    res.json({ success: true, administrators: rows.map((r) => adminDto(r, req.user.id)) });
  } catch (err) {
    console.error('Error listing administrators:', err);
    res.status(500).json({ error: 'Error al consultar los administradores.' });
  }
});

router.post('/administrators', async (req, res) => {
  try {
    const body = req.body || {};
    const name = cleanText(body.name, 120);
    const email = cleanText(body.email, 254).toLowerCase();
    const identityError = validateIdentity({ name, email });
    if (identityError) return res.status(400).json({ error: identityError });
    if (!(await confirmsOwnPassword(req.user.id, body.currentPassword))) {
      return res.status(403).json({ error: 'Confirma tu contraseña para crear un administrador.', code: 'PASSWORD_CONFIRMATION' });
    }
    if (await get('SELECT id FROM students WHERE LOWER(email) = ?', [email])) {
      return res.status(409).json({ error: 'Ya existe una cuenta con este correo electrónico.' });
    }

    const { created, activation } = await withTransaction(async (tx) => {
      const username = await uniqueUsername(tx, email);
      await tx.run(
        `INSERT INTO students (name, username, password, email, role, password_set_at, is_active, is_test)
         VALUES (?, ?, ?, ?, 'admin', NULL, 1, 0)`,
        [name, username, getUnusablePasswordHash(), email]
      );
      const row = await tx.get(`SELECT ${ADMIN_COLUMNS} FROM students WHERE LOWER(email) = ?`, [email]);
      const activation = await issueToken({ studentId: row.id, purpose: TOKEN_PURPOSES.ACTIVATION, adminId: req.user.id }, tx);
      await logAdminAction({
        adminId: req.user.id, action: 'administrator.create', targetType: 'administrator', targetId: row.id,
        details: { name, email },
      }, tx);
      return { created: row, activation };
    });

    const sent = await sendAdminInviteEmail({
      accountId: created.id, name, email, activationUrl: activation.url, adminId: req.user.id,
    });
    res.status(201).json({
      success: true,
      administrator: adminDto(created, req.user.id),
      // Solo para quien lo crea, por si el correo no llega: el enlace también va en el correo
      activationUrl: activation.url,
      activationExpiresAt: activation.expiresAt,
      emailStatus: sent.status,
    });
  } catch (err) {
    if (isUniqueViolation(err)) return res.status(409).json({ error: 'Ya existe una cuenta con este correo electrónico.' });
    console.error('Error creating administrator:', err);
    res.status(500).json({ error: 'Error del servidor al crear el administrador.' });
  }
});

router.patch('/administrators/:id', async (req, res) => {
  try {
    const row = await getAdminOr404(req, res);
    if (!row) return;
    const body = req.body || {};
    const name = body.name !== undefined ? cleanText(body.name, 120) : row.name;
    const email = body.email !== undefined ? cleanText(body.email, 254).toLowerCase() : row.email;
    const identityError = validateIdentity({ name, email });
    if (identityError) return res.status(400).json({ error: identityError });
    if (email !== row.email && await get('SELECT id FROM students WHERE LOWER(email) = ? AND id != ?', [email, row.id])) {
      return res.status(409).json({ error: 'Ya existe otra cuenta con este correo electrónico.' });
    }
    const changed = {};
    if (name !== row.name) changed.name = [row.name, name];
    if (email !== row.email) changed.email = [row.email, email];
    if (!Object.keys(changed).length) return res.json({ success: true, administrator: adminDto(row, req.user.id), unchanged: true });

    await withTransaction(async (tx) => {
      await tx.run('UPDATE students SET name = ?, email = ? WHERE id = ?', [name, email, row.id]);
      await logAdminAction({
        adminId: req.user.id, action: 'administrator.update', targetType: 'administrator', targetId: row.id,
        reason: cleanText(body.reason, 500) || null,
        details: {
          before: Object.fromEntries(Object.entries(changed).map(([k, v]) => [k, v[0]])),
          after: Object.fromEntries(Object.entries(changed).map(([k, v]) => [k, v[1]])),
        },
      }, tx);
    });
    const updated = await get(`SELECT ${ADMIN_COLUMNS} FROM students WHERE id = ?`, [row.id]);
    res.json({ success: true, administrator: adminDto(updated, req.user.id) });
  } catch (err) {
    if (isUniqueViolation(err)) return res.status(409).json({ error: 'Ya existe otra cuenta con este correo electrónico.' });
    console.error('Error updating administrator:', err);
    res.status(500).json({ error: 'Error del servidor al actualizar el administrador.' });
  }
});

router.post('/administrators/:id/deactivate', async (req, res) => {
  try {
    const row = await getAdminOr404(req, res);
    if (!row) return;
    if (Number(row.id) === Number(req.user.id)) {
      return res.status(409).json({ error: 'No puedes desactivar tu propia cuenta: pídeselo a otro administrador.', code: 'SELF_DEACTIVATION' });
    }
    const reason = cleanText(req.body?.reason, 500);
    if (reason.length < 3) return res.status(400).json({ error: 'Indica el motivo de la desactivación.' });
    if (!Number(row.is_active ?? 1)) return res.status(409).json({ error: 'La cuenta ya está desactivada.' });
    await withTransaction(async (tx) => {
      // token_version + 1 cierra sus sesiones abiertas
      await tx.run(
        'UPDATE students SET is_active = 0, deactivated_at = ?, deactivation_reason = ?, token_version = token_version + 1 WHERE id = ?',
        [new Date().toISOString(), reason, row.id]
      );
      await logAdminAction({ adminId: req.user.id, action: 'administrator.deactivate', targetType: 'administrator', targetId: row.id, reason }, tx);
    });
    res.json({ success: true, message: `La cuenta de ${row.name} quedó desactivada.` });
  } catch (err) {
    console.error('Error deactivating administrator:', err);
    res.status(500).json({ error: 'Error del servidor al desactivar la cuenta.' });
  }
});

router.post('/administrators/:id/reactivate', async (req, res) => {
  try {
    const row = await getAdminOr404(req, res);
    if (!row) return;
    if (Number(row.is_active ?? 1)) return res.status(409).json({ error: 'La cuenta ya está activa.' });
    await withTransaction(async (tx) => {
      await tx.run('UPDATE students SET is_active = 1, deactivated_at = NULL, deactivation_reason = NULL WHERE id = ?', [row.id]);
      await logAdminAction({
        adminId: req.user.id, action: 'administrator.reactivate', targetType: 'administrator', targetId: row.id,
        reason: cleanText(req.body?.reason, 500) || null,
      }, tx);
    });
    res.json({ success: true, message: `La cuenta de ${row.name} quedó activa de nuevo.` });
  } catch (err) {
    console.error('Error reactivating administrator:', err);
    res.status(500).json({ error: 'Error del servidor al reactivar la cuenta.' });
  }
});

router.post('/administrators/:id/access-link', async (req, res) => {
  try {
    const row = await getAdminOr404(req, res);
    if (!row) return;
    if (Number(row.id) === Number(req.user.id)) {
      return res.status(409).json({ error: 'Para tu propia cuenta usa «¿Olvidaste tu contraseña?» en el inicio de sesión.', code: 'SELF_ACCESS_LINK' });
    }
    if (!Number(row.is_active ?? 1)) {
      return res.status(409).json({ error: 'La cuenta está desactivada: reactívala antes de enviar un enlace de acceso.' });
    }
    const activated = !!(row.password_set_at || row.last_login_at);
    const purpose = activated ? TOKEN_PURPOSES.PASSWORD_RESET : TOKEN_PURPOSES.ACTIVATION;
    const sendEmail = req.body?.sendEmail !== false;
    const link = await withTransaction(async (tx) => {
      const issued = await issueToken({ studentId: row.id, purpose, adminId: req.user.id }, tx);
      await logAdminAction({
        adminId: req.user.id, action: 'administrator.access_link', targetType: 'administrator', targetId: row.id,
        details: { purpose, emailed: sendEmail },
      }, tx);
      return issued;
    });
    let emailStatus = null;
    if (sendEmail) {
      const sent = purpose === TOKEN_PURPOSES.ACTIVATION
        ? await sendAdminInviteEmail({ accountId: row.id, name: row.name, email: row.email, activationUrl: link.url, adminId: req.user.id })
        : await sendPasswordResetEmail({ studentId: row.id, name: row.name, email: row.email, resetUrl: link.url, adminId: req.user.id });
      emailStatus = sent.status;
    }
    res.json({ success: true, purpose, url: link.url, expiresAt: link.expiresAt, emailStatus });
  } catch (err) {
    console.error('Error issuing administrator access link:', err);
    res.status(500).json({ error: 'Error del servidor al generar el enlace.' });
  }
});

export default router;
