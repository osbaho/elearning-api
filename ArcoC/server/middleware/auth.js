import jwt from 'jsonwebtoken';
import { get } from '../config/db.js';
import { FULL_SCOPE, loadScope, coordinatorRouteCheck } from '../services/staffScope.js';

const JWT_SECRET = process.env.JWT_SECRET;

if (!JWT_SECRET || JWT_SECRET.length < 32) {
  console.error('❌ JWT_SECRET is missing or too short in your .env file.');
  process.exit(1);
}

/**
 * Comprueba en la base que la sesión siga vigente: la cuenta existe, está activa y la versión
 * de sesión del token coincide (desactivar la cuenta o cambiar la contraseña la incrementa y
 * cierra todas las sesiones abiertas). Devuelve { student } o { status, error, code }.
 */
export async function validateSession(payload) {
  const student = await get('SELECT id, role, is_active, token_version FROM students WHERE id = ?', [payload?.id]);
  if (!student) {
    return { status: 401, error: 'Tu sesión ya no es válida. Inicia sesión de nuevo.', code: 'SESSION_INVALID' };
  }
  if (!Number(student.is_active)) {
    return { status: 403, error: 'Tu cuenta está desactivada. Contacta al administrador del curso.', code: 'ACCOUNT_DISABLED' };
  }
  if ((Number(payload.tv) || 0) !== (Number(student.token_version) || 0)) {
    return { status: 401, error: 'Tu sesión se cerró (cambio de contraseña o de estado de la cuenta). Inicia sesión de nuevo.', code: 'SESSION_REVOKED' };
  }
  return { student };
}

export async function authenticateToken(req, res, next) {
  const authHeader = req.headers['authorization'];
  const token = req.cookies?.token || (authHeader && authHeader.split(' ')[1]);

  if (!token) return res.status(401).json({ error: 'Inicia sesión para continuar.', code: 'NO_SESSION' });

  let payload;
  try {
    payload = jwt.verify(token, JWT_SECRET);
  } catch {
    // 401 y no 403: el cliente debe volver a iniciar sesión; 403 es «autenticado pero sin permiso»
    return res.status(401).json({ error: 'Tu sesión no es válida o venció. Inicia sesión de nuevo.', code: 'INVALID_TOKEN' });
  }

  try {
    const session = await validateSession(payload);
    if (session.error) {
      return res.status(session.status).json({ error: session.error, code: session.code });
    }
    // El rol sale de la base, no del token: un cambio de rol rige de inmediato
    req.user = { ...payload, role: session.student.role };
    next();
  } catch (err) {
    console.error('Error validando la sesión:', err.message);
    res.status(500).json({ error: 'Error del servidor' });
  }
}

/**
 * Personal del panel. Va después de authenticateToken (que lee el rol de la base).
 * El administrador pasa siempre. El coordinador solo pasa por las rutas que tiene abiertas y con
 * un objetivo dentro de sus promociones (services/staffScope.js). Deja el alcance en
 * req.staffScope para que los listados se filtren. Varios routers del panel lo aplican a la misma
 * petición: la decisión se guarda en la petición y se reutiliza.
 */
export async function requireAdmin(req, res, next) {
  try {
    if (!req.staffDecision) {
      const role = req.user?.role;
      if (role === 'admin') {
        req.staffScope = FULL_SCOPE;
        req.staffDecision = { ok: true };
      } else if (role === 'coordinator') {
        req.staffScope = await loadScope(req.user);
        const denied = await coordinatorRouteCheck(req, req.staffScope);
        req.staffDecision = denied ? { ok: false, ...denied } : { ok: true };
      } else {
        req.staffDecision = { ok: false, status: 403, error: 'Esta sección es solo para el administrador del curso.' };
      }
    }
    const decision = req.staffDecision;
    if (!decision.ok) {
      return res.status(decision.status).json({ error: decision.error, ...(decision.code ? { code: decision.code } : {}) });
    }
    next();
  } catch (err) {
    console.error('Error verificando el permiso del panel:', err.message);
    res.status(500).json({ error: 'Error del servidor' });
  }
}
