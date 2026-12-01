import { all, get, run } from '../config/db.js';
import { legalArchiveEntry } from '../config/legalDocuments.js';

/**
 * Archivo de los documentos legales (revisión legal 2026-12-01, L-13). data_consents guarda qué
 * versión aceptó cada estudiante; legal_document_versions guarda qué decía esa versión (los textos
 * con los datos del responsable, tal como los vio) y su SHA-256. Es la prueba de la autorización que
 * exige la Ley 1581 de 2012 (art. 9) aunque el código cambie después.
 */

/** Archiva la versión vigente si su texto exacto aún no está guardado. Devuelve true si la guardó. */
export async function archiveCurrentLegalVersion(env = process.env, db = { get, run }) {
  const entry = legalArchiveEntry(env);
  const existing = await db.get(
    'SELECT id FROM legal_document_versions WHERE version = ? AND sha256 = ?',
    [entry.version, entry.sha256]
  );
  if (existing) return false;
  await db.run(
    `INSERT INTO legal_document_versions (version, sha256, content, archived_at) VALUES (?, ?, ?, ?)
     ON CONFLICT (version, sha256) DO NOTHING`,
    [entry.version, entry.sha256, entry.content, new Date().toISOString()]
  );
  return true;
}

/** Versiones archivadas (sin el texto), la más reciente primero. */
export async function listLegalVersions(db = { all }) {
  const rows = await db.all(
    'SELECT version, sha256, archived_at FROM legal_document_versions ORDER BY id DESC'
  );
  return rows.map((r) => ({
    version: r.version,
    sha256: r.sha256,
    archivedAt: r.archived_at instanceof Date ? r.archived_at.toISOString() : r.archived_at,
  }));
}

/** Texto archivado de una versión (el último archivado si hay varios), o null. */
export async function archivedLegalVersion(version, db = { get }) {
  const row = await db.get(
    'SELECT version, sha256, content, archived_at FROM legal_document_versions WHERE version = ? ORDER BY id DESC LIMIT 1',
    [version]
  );
  if (!row) return null;
  return {
    version: row.version,
    sha256: row.sha256,
    archivedAt: row.archived_at instanceof Date ? row.archived_at.toISOString() : row.archived_at,
    content: JSON.parse(row.content),
  };
}
