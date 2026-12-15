import PDFDocument from 'pdfkit';
import QRCode from 'qrcode';
import { get, run } from '../config/db.js';
import { EXAM_PASS_SCORE_PERCENT, isExamPassingScore } from '../config/examRules.js';
import { hmacHex } from './integrity.js';
import { latestPractical, practicalApprovedSql, PRACTICAL_ERRORS } from '../services/practicalAssessment.js';
import { COURSE_HOURS } from '../config/curriculum.js';
import { controllerFromEnv } from '../config/legalDocuments.js';
import { realStudentsOnly } from '../services/testStudents.js';
import { filenamePart } from './filenames.js';

/** Nota de alcance impresa en la constancia (revisión legal 2026-12-01, L-03). */
export const CERTIFICATE_SCOPE_NOTE =
  'Constancia de un curso de educación informal (Decreto 1075 de 2015) en el manejo y la operación del Arco en C. No conduce a título ni a certificado de aptitud ocupacional, no es un curso de protección radiológica y no reemplaza la formación, la habilitación ni las licencias que exigen la Resolución 1811 de 2025 del Ministerio de Salud y Protección Social y las demás normas aplicables.';

/**
 * Dirección que abre el QR: la página pública /verificar/CARM-… del frontend, legible para quien la
 * escanea (antes abría /api/verify, que devuelve JSON). Base: PUBLIC_VERIFY_BASE_URL, APP_PUBLIC_URL
 * o el primer origen permitido.
 */
export function verificationPageUrl(code, env = process.env) {
  const base = env.PUBLIC_VERIFY_BASE_URL || env.APP_PUBLIC_URL
    || (env.ALLOWED_ORIGINS ? env.ALLOWED_ORIGINS.split(',')[0] : 'http://localhost:3000');
  return `${base.trim().replace(/\/$/, '')}/verificar/${encodeURIComponent(code)}`;
}

function formatPracticalDay(isoDay) {
  const [y, m, d] = String(isoDay).split('-').map(Number);
  return new Date(Date.UTC(y, m - 1, d)).toLocaleDateString('es-CO', { year: 'numeric', month: 'long', day: 'numeric', timeZone: 'UTC' });
}

/**
 * Generates and streams a certificate PDF for a given student
 * @param {number|string} studentId
 * @param {import('express').Response} res
 */
export async function generateCertificatePDF(studentId, res) {
  const student = await get(
    'SELECT id, name, email, exam_score, id_number, id_type, institution, is_test FROM students WHERE id = ?',
    [studentId]
  );
  if (!student) {
    return res.status(404).json({ error: 'Estudiante no encontrado.' });
  }

  const examRecord = await get(
    `SELECT id, completed_at, certificate_code FROM course_progress
     WHERE student_id = ? AND module_id = 'exam' AND status = 'completed'`,
    [studentId]
  );

  if (!examRecord) {
    return res.status(400).json({ error: 'El estudiante no ha completado el examen final.' });
  }

  const score = student.exam_score ?? 0;
  if (!isExamPassingScore(student.exam_score)) {
    return res.status(400).json({ error: `El estudiante debe aprobar la evaluación final con un puntaje mínimo de ${EXAM_PASS_SCORE_PERCENT}% para obtener su constancia.` });
  }

  // Práctica presencial en el simulador de VR: sin una aprobada no hay constancia (2026-12-01)
  const practical = await latestPractical(studentId);
  if (!practical?.approved) {
    return res.status(409).json({ error: PRACTICAL_ERRORS.PRACTICAL_PENDING, code: 'PRACTICAL_PENDING' });
  }

  // Quien expide la constancia: el responsable del tratamiento (LEGAL_ENTITY_*)
  const controller = controllerFromEnv();
  const issuer = { name: controller.name || 'C-Arm Master', id: controller.id };

  const completedDate = examRecord.completed_at ? new Date(examRecord.completed_at) : new Date();
  const dateStr = completedDate.toLocaleDateString('es-CO', {
    year: 'numeric',
    month: 'long',
    day: 'numeric'
  });

  // El código impreso (y en el QR) es el que quedó guardado al aprobar: es el que valida
  // /api/verify. No se recalcula, porque la fecha guardada no vuelve en el mismo formato en
  // todos los motores (en PostgreSQL llega como Date) y el resultado no coincidiría.
  // Los registros antiguos sin código lo calculan una vez y lo guardan.
  let verificationCode = examRecord.certificate_code;
  if (!verificationCode) {
    verificationCode = calculateVerificationCode(student.id, student.email, student.exam_score, examRecord.completed_at);
    await run('UPDATE course_progress SET certificate_code = ? WHERE id = ?', [verificationCode, examRecord.id]);
  }

  try {
    const doc = new PDFDocument({ size: 'LETTER', layout: 'landscape', margin: 40 });

    res.setHeader('Content-Type', 'application/pdf');
    // Permite comprobar (admin, pruebas) que el código del PDF es el que valida /api/verify
    res.setHeader('X-Verification-Code', verificationCode);
    res.setHeader('Content-Disposition', `attachment; filename="Constancia_CArmMaster_${filenamePart(student.name, 'Estudiante')}.pdf"`);

    doc.pipe(res);

    // Page Dimensions
    const width = doc.page.width;
    const height = doc.page.height;

    // Outer cyan border
    doc.rect(20, 20, width - 40, height - 40)
       .lineWidth(3)
       .stroke('#00d4ff');

    // Inner dark border
    doc.rect(26, 26, width - 52, height - 52)
       .lineWidth(1)
       .stroke('#141c35');

    // Decorative corner accents
    const cornerSize = 14;
    doc.rect(20, 20, cornerSize, cornerSize).fill('#00d4ff');
    doc.rect(width - 20 - cornerSize, 20, cornerSize, cornerSize).fill('#00d4ff');
    doc.rect(20, height - 20 - cornerSize, cornerSize, cornerSize).fill('#00d4ff');
    doc.rect(width - 20 - cornerSize, height - 20 - cornerSize, cornerSize, cornerSize).fill('#00d4ff');

    // Header Title
    doc.moveDown(1.2);
    doc.font('Helvetica-Bold').fontSize(14).fillColor('#00a3cc').text('C-ARM MASTER TRAINING PLATFORM', { align: 'center', characterSpacing: 2 });
    doc.moveDown(0.2);
    doc.font('Helvetica-Bold').fontSize(30).fillColor('#0f1629').text('CONSTANCIA DE APROBACIÓN', { align: 'center' });
    doc.moveDown(0.4);

    // Revisión legal (2026-12-01, L-03): constancia de un curso de formación, sin afirmar
    // «suficiencia práctica» que el curso en línea no evalúa por sí solo
    doc.font('Helvetica').fontSize(13).fillColor('#555555').text(`${issuer.name} hace constar que`, { align: 'center' });
    doc.moveDown(0.6);

    // Student Name
    doc.font('Helvetica-Bold').fontSize(26).fillColor('#0070ba').text((student.name || '').toUpperCase(), { align: 'center' });
    doc.moveDown(0.3);

    // Document and Institution Info
    const idText = student.id_number 
      ? `${student.id_type || 'C.C.'} No. ${student.id_number}`
      : `Correo: ${student.email}`;
    const instText = student.institution ? ` — ${student.institution}` : '';
    doc.font('Helvetica').fontSize(12).fillColor('#333333').text(`${idText}${instText}`, { align: 'center' });
    doc.moveDown(0.8);

    // Description
    doc.font('Helvetica').fontSize(13).fillColor('#444444').text('cursó y aprobó el curso de formación:', { align: 'center' });
    doc.moveDown(0.3);
    doc.font('Helvetica-Bold').fontSize(18).fillColor('#0f1629').text('Manejo y Operación del Arco en C', { align: 'center' });
    doc.font('Helvetica').fontSize(11).fillColor('#666666').text(
      `Intensidad: ${COURSE_HOURS.total} horas (${COURSE_HOURS.virtual} en línea y ${COURSE_HOURS.practical} de práctica presencial en simulador de realidad virtual, aprobada el ${formatPracticalDay(practical.assessedOn)}).`,
      { align: 'center' }
    );
    doc.moveDown(1.2);

    // Generar Código QR Dinámico de Verificación
    const verifyUrl = verificationPageUrl(verificationCode);

    let qrBuffer = null;
    try {
      qrBuffer = await QRCode.toBuffer(verifyUrl, {
        width: 160,
        margin: 1,
        color: {
          dark: '#0f1629',
          light: '#ffffff'
        }
      });
    } catch (qrErr) {
      console.warn('Could not generate QR buffer:', qrErr.message);
    }

    // Score & Date Box
    const startY = doc.y;
    doc.font('Helvetica').fontSize(11).fillColor('#333333');
    doc.text(`Fecha de Emisión: ${dateStr}`, 60, startY);
    doc.font('Helvetica-Bold').text(`Puntaje de Evaluación: ${score}% (Aprobado)`, width - 360, startY, { align: 'right', width: 300 });
    
    if (qrBuffer) {
      const qrSize = 64;
      const qrX = width - 130;
      const qrY = startY + 12;

      // Dibujar imagen QR y enlace interactivo en PDF
      doc.image(qrBuffer, qrX, qrY, { width: qrSize, height: qrSize });
      doc.link(qrX, qrY, qrSize, qrSize, verifyUrl);

      // Marco decorativo alrededor del QR
      doc.rect(qrX - 2, qrY - 2, qrSize + 4, qrSize + 4)
         .lineWidth(1)
         .stroke('#00d4ff');

      doc.font('Helvetica').fontSize(7.5).fillColor('#666666')
         .text('Escanear para validar', qrX - 10, qrY + qrSize + 4, { width: qrSize + 20, align: 'center' });

      // Textos centrales de validación
      const textCenterY = startY + 20;
      doc.font('Helvetica-Bold').fontSize(10).fillColor('#0070ba')
         .text(`Código de Verificación Digital: ${verificationCode}`, 60, textCenterY, { width: width - 200, align: 'center' });
      doc.font('Helvetica').fontSize(8.5).fillColor('#666666')
         .text('Escanea el código QR o visita el portal oficial para certificar autenticidad.', 60, textCenterY + 15, { width: width - 200, align: 'center' });
      doc.fontSize(7.5).fillColor('#999999')
         .text(`Expedida digitalmente por ${issuer.name}${issuer.id ? ` (${issuer.id})` : ''} en la plataforma C-Arm Master.`, 60, textCenterY + 28, { width: width - 200, align: 'center' });
    } else {
      doc.moveDown(2);
      doc.font('Helvetica').fontSize(9).fillColor('#888888').text(`Código de Verificación Digital: ${verificationCode}`, { align: 'center' });
      doc.moveDown(0.2);
      doc.fontSize(8).fillColor('#999999').text(`Expedida digitalmente por ${issuer.name}${issuer.id ? ` (${issuer.id})` : ''} en la plataforma C-Arm Master.`, { align: 'center' });
    }

    // Alcance (L-03): no es un título ni la formación que exige la norma de protección radiológica
    doc.font('Helvetica').fontSize(7).fillColor('#888888').text(CERTIFICATE_SCOPE_NOTE, 60, height - 62, { width: width - 120, align: 'center' });

    // Cuenta de prueba (Fase 3): el certificado se marca y su código no se puede verificar
    if (Number(student.is_test)) {
      doc.save();
      doc.rotate(-20, { origin: [width / 2, height / 2] });
      doc.font('Helvetica-Bold').fontSize(46).fillColor('#d32f2f').fillOpacity(0.25)
         .text('CONSTANCIA DE PRUEBA — SIN VALIDEZ', 0, height / 2 - 30, { width, align: 'center' });
      doc.restore();
    }

    doc.end();
  } catch (pdfErr) {
    console.error('Error generating certificate PDF:', pdfErr);
    if (!res.headersSent) {
      res.status(500).json({ error: 'Error al generar la constancia en PDF.' });
    }
  }
}

/**
 * Código de verificación de un certificado aprobado: HMAC-SHA256 con la clave del servidor
 * (server/utils/integrity.js) sobre los datos de la aprobación, en 12 caracteres hexadecimales.
 * Se calcula una vez al aprobar y se guarda; /api/verify lo busca en la base (auditoría 2026-11-30,
 * S-08: antes era un SHA-256 sin clave, que cualquiera con los datos podía recalcular).
 */
export function calculateVerificationCode(studentId, email, score, completedAt) {
  const hashInput = `${studentId}-${email}-${score}-${completedAt}`;
  return 'CARM-' + hmacHex(hashInput).substring(0, 12).toUpperCase();
}

/**
 * Verifica públicamente la validez de un código de certificado digital.
 * @param {string} code
 * @returns {Promise<Object|null>}
 */
export async function verifyCertificateCode(code) {
  if (!code || typeof code !== 'string') return null;
  const cleanCode = code.trim().toUpperCase();
  if (!cleanCode.startsWith('CARM-')) return null;

  // 1. Búsqueda instantánea O(1) a través de la columna indexada certificate_code
  const fastMatch = await get(`
    SELECT s.id, s.name, s.email, s.exam_score, s.id_number, s.id_type, s.institution, cp.completed_at
    FROM course_progress cp
    JOIN students s ON s.id = cp.student_id
    WHERE cp.module_id = 'exam' AND cp.status = 'completed' AND cp.certificate_code = ? AND s.exam_score >= ?
      AND ${realStudentsOnly('s')} AND ${practicalApprovedSql('s')}
  `, [cleanCode, EXAM_PASS_SCORE_PERCENT]);

  if (fastMatch) {
    const maskedId = fastMatch.id_number 
      ? `${fastMatch.id_type || 'ID'}: •••• ${String(fastMatch.id_number).slice(-4)}`
      : null;

    return {
      valid: true,
      verificationCode: cleanCode,
      studentName: fastMatch.name,
      institution: fastMatch.institution || 'No especificada',
      identification: maskedId,
      // Sin la nota: no hace falta para comprobar la autenticidad (minimización, revisión legal L-12)
      issuedAt: fastMatch.completed_at,
      program: 'Manejo y Operación del Arco en C'
    };
  }

  // Sin respaldo que recalcule códigos: un certificado recibe su código al aprobar (o, los muy
  // antiguos, en su primera descarga), así que todo código impreso está guardado. El recorrido de
  // todos los registros en cada consulta pública se retiró (auditoría 2026-11-30, S-08).
  return null;
}
