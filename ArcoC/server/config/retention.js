/**
 * Plazos de conservación de los datos personales (2026-12-01). Los cita la política de tratamiento
 * de datos (legalDocuments.js) y los aplican las tareas de retención del servidor.
 *
 * Criterio (Ley 1581 de 2012, principio de finalidad; Decreto 1377 de 2013, art. 11): cada dato se
 * conserva mientras sirve para la finalidad que se informó y, después, solo lo que exige responder por
 * la constancia emitida o una obligación legal.
 *   - Vector facial: solo sirve para el examen. Se borra 30 días después de aprobarlo o del cierre de
 *     la promoción (margen para reclamos e intentos adicionales), o antes si se revoca.
 *   - Datos del curso (avance, partidas, intentos): 2 años después del cierre de la promoción, para
 *     atender reclamos y auditorías de la institución que contrató; después se anonimizan.
 *   - Registro de la constancia (nombre, documento, curso, fecha y código): 10 años, el plazo de
 *     conservación de los papeles del comerciante (Código de Comercio, art. 60; Ley 962 de 2005,
 *     art. 28), para verificarla y responder por ella.
 *   - Registros técnicos con la dirección IP (accesos del proxy): 30 días.
 *   - Copias de seguridad: BACKUP_KEEP_DAYS (14 por defecto).
 *   - Cuentas del personal (administradores y coordinadores): mientras estén activas y 2 años después de
 *     desactivadas; después se anonimizan el nombre y el correo y la bitácora queda con el identificador
 *     (auditoría legal 2026-12-15, L-21).
 *   - Registros de supervisión del examen: EXAM_LOG_RETENTION_DAYS (se recomienda 365).
 */
export const RETENTION = Object.freeze({
  biometricDaysAfterExam: 30,
  courseDataYearsAfterCohort: 2,
  certificateRecordYears: 10,
  technicalLogDays: 30,
  defaultBackupDays: 14,
  recommendedExamLogDays: 365,
  staffYearsAfterDeactivation: 2,
});
