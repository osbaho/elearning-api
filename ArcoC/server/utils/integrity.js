import crypto from 'crypto';
import { all } from '../config/db.js';
import { cohortSql } from '../config/cohorts.js';
import { realStudentsOnly } from '../services/testStudents.js';

/**
 * Firmas de integridad (auditoría 2026-11-30, hallazgos S-07 y S-08).
 *
 * El código de los certificados y el sello de las promociones son HMAC-SHA256 con una clave del
 * servidor: quien solo tiene acceso a los datos (una copia de la base, un respaldo) no los puede
 * recalcular ni falsificar. Clave: INTEGRITY_SIGNING_KEY o, si no está definida, una derivada de
 * JWT_SECRET. Cambiarla invalida la verificación de los sellos ya emitidos (los códigos de
 * certificado se validan contra la base, así que siguen valiendo).
 */
export function integrityKey(env = process.env) {
  const secret = env.INTEGRITY_SIGNING_KEY || env.JWT_SECRET;
  if (!secret) throw new Error('Falta INTEGRITY_SIGNING_KEY (o JWT_SECRET) para firmar certificados y sellos.');
  return crypto.createHash('sha256').update(`carm-integridad:${secret}`).digest();
}

export function hmacHex(data, env = process.env) {
  return crypto.createHmac('sha256', integrityKey(env)).update(data).digest('hex');
}

/** Fecha en ISO 8601 venga como texto (SQLite) o como Date (PostgreSQL). */
function isoDate(value) {
  const date = value instanceof Date ? value : new Date(value);
  return Number.isNaN(date.getTime()) ? String(value) : date.toISOString();
}

/**
 * Contenido canónico de una promoción para sellarla: sus estudiantes (sin admins ni cuentas de
 * prueba), en orden de id, con los datos que certifica el acta. Es determinístico: con los mismos
 * datos y la misma fecha de cierre produce siempre el mismo texto.
 */
export async function cohortSealPayload(cohortName, closedAt, db = { all }) {
  const students = await db.all(`
    SELECT s.id, s.name, s.id_type, s.id_number, s.exam_score, s.is_onboarded, cp.certificate_code
      FROM students s
      LEFT JOIN course_progress cp ON cp.student_id = s.id AND cp.module_id = 'exam' AND cp.status = 'completed'
     WHERE ${cohortSql('s')} = ? AND s.role != 'admin' AND ${realStudentsOnly('s')}
     ORDER BY s.id ASC
  `, [cohortName]);
  const rows = students.map((s) => [
    Number(s.id), s.name ?? null, s.id_type ?? null, s.id_number ?? null,
    s.exam_score === null || s.exam_score === undefined ? null : Number(s.exam_score),
    Number(s.is_onboarded) ? 1 : 0, s.certificate_code ?? null,
  ]);
  return { students, text: JSON.stringify({ v: 1, cohort: cohortName, closedAt: isoDate(closedAt), students: rows }) };
}

/** Sello (HMAC-SHA256 en hexadecimal, 64 caracteres) del contenido canónico. */
export function sealOf(payloadText, env = process.env) {
  return hmacHex(payloadText, env);
}
