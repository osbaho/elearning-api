import { get } from '../config/db.js';
import { LEGAL_VERSION } from '../config/legalDocuments.js';

/**
 * Autorización del tratamiento de datos (Fase 7). Cada aceptación de los términos de uso, la
 * política de datos y la autorización del dato biométrico queda en data_consents con la versión
 * aceptada: es la prueba de la autorización que exige la Ley 1581 de 2012. Una versión nueva de
 * los documentos (LEGAL_VERSION) obliga a aceptarlos otra vez.
 */

export const CONSENT_SOURCES = {
  ONBOARDING: 'onboarding', // primer registro
  RENEWAL: 'renewal',       // aceptó una versión nueva (o no había registro)
};

export const CONSENT_ERRORS = {
  CONSENT_REQUIRED: 'Para continuar debes aceptar los términos de uso, la política de tratamiento de datos y la autorización del dato biométrico.',
  LEGAL_VERSION_OUTDATED: 'Los términos se actualizaron mientras los leías. Recarga la página para ver la versión vigente.',
  CONSENT_NOT_CURRENT: 'Debes aceptar la versión vigente de los términos y de la autorización del dato biométrico para usar la verificación facial.',
};

/**
 * Revisa la aceptación que envía el estudiante: { accept_terms: true, accept_biometric: true,
 * legal_version }. Devuelve null si es válida, o { status, code, error }.
 */
export function consentProblem(body) {
  if (body?.accept_terms !== true || body?.accept_biometric !== true) {
    return { status: 400, code: 'CONSENT_REQUIRED', error: CONSENT_ERRORS.CONSENT_REQUIRED };
  }
  if (body.legal_version !== LEGAL_VERSION) {
    return { status: 409, code: 'LEGAL_VERSION_OUTDATED', error: CONSENT_ERRORS.LEGAL_VERSION_OUTDATED };
  }
  return null;
}

/** Última autorización registrada del estudiante (vigente o revocada), o undefined. */
export async function latestConsent(studentId, db = { get }) {
  return db.get(
    'SELECT version, source, accepted_at, revoked_at FROM data_consents WHERE student_id = ? ORDER BY id DESC LIMIT 1',
    [studentId]
  );
}

/** Estado de la autorización para el perfil y la ficha. */
export function consentStatus(row) {
  const active = row && !row.revoked_at ? row : null;
  return {
    requiredVersion: LEGAL_VERSION,
    acceptedVersion: active?.version ?? null,
    acceptedAt: active?.accepted_at ?? null,
    revokedAt: row?.revoked_at ?? null,
    upToDate: active?.version === LEGAL_VERSION,
  };
}

/** true si el estudiante aceptó la versión vigente y no la revocó. */
export async function hasCurrentConsent(studentId, db = { get }) {
  return consentStatus(await latestConsent(studentId, db)).upToDate;
}

/** Registra la aceptación de la versión vigente. `tx` = withTransaction o { run }. */
export async function recordConsent(tx, studentId, source, now = new Date()) {
  await tx.run(
    'INSERT INTO data_consents (student_id, version, source, accepted_at) VALUES (?, ?, ?, ?)',
    [studentId, LEGAL_VERSION, source, now.toISOString()]
  );
}

/** Marca como revocadas las autorizaciones vigentes del estudiante. */
export async function revokeConsents(tx, studentId, now = new Date()) {
  await tx.run(
    'UPDATE data_consents SET revoked_at = ? WHERE student_id = ? AND revoked_at IS NULL',
    [now.toISOString(), studentId]
  );
}
