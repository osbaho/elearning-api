'use client';

import Link from 'next/link';
import { Fragment, useEffect, useState } from 'react';
import { apiRequest, formatDateTime, formatDay } from '../../../../lib/api';
import { courseModules } from '../../../../lib/courseConfig';
import { CASE_CATEGORIES, CASE_STATUS_INFO } from '../../../../lib/supportCases';
import ReopenControl from './ReopenControl';
import BiometricRevocationControl from './BiometricRevocationControl';
import PracticalControl from './PracticalControl';
import VideoCallControl from './VideoCallControl';
import {
  ACCESS_STATE, ACTION_LABELS, ALERT_INFO, EMAIL_STATUS, EXAM_ATTEMPT_STATUS, INCIDENT_LABELS, TIER_INFO,
  accountStatus, alertText, currentStepLabel, describeDetails, stepLabel,
} from '../../_components/adminLabels';

const fmt = (value, digits = 0) => (value === null || value === undefined ? '—' : Number(value).toFixed(digits));
const when = (iso) => (iso ? formatDateTime(iso) : '—');

// Cómo quedó registrada cada aceptación de los documentos legales (Fase 7)
const CONSENT_SOURCE = { onboarding: 'en su registro', renewal: 'al renovar' };

/** Estado de la autorización del tratamiento de datos en una línea. */
function consentSummary(consent) {
  if (consent.upToDate) return `✅ Vigente: aceptó la versión ${consent.acceptedVersion} el ${when(consent.acceptedAt)}`;
  if (consent.acceptedVersion) {
    return `⏳ Aceptó la versión ${consent.acceptedVersion}; debe aceptar la vigente (${consent.requiredVersion}) en su próximo ingreso`;
  }
  if (consent.revokedAt) return `🚫 Revocada el ${when(consent.revokedAt)}`;
  return '⏳ Sin registro: se le pedirá aceptar los documentos en su próximo ingreso';
}

/** Texto de un evento de la línea de tiempo (el servidor manda el tipo y sus datos). */
function timelineText(e) {
  switch (e.kind) {
    case 'account_created': return '🆕 Cuenta creada (matrícula)';
    case 'account_activated': return '🔑 Activó su cuenta';
    case 'last_login': return '🚪 Último ingreso a la plataforma';
    case 'account_deactivated': return `⛔ Cuenta desactivada${e.reason ? `: ${e.reason}` : ''}`;
    case 'video_started': return `▶️ Empezó ${stepLabel(e.stepId)}`;
    case 'step_completed': return e.type === 'minigame' ? `🏁 Finalizó ${stepLabel(e.stepId)}` : `✅ Vio ${stepLabel(e.stepId)}`;
    case 'minigame_played': {
      const tier = TIER_INFO[e.tier];
      return `🎮 Partida en ${stepLabel(e.stepId)}: ${tier ? tier.label.toLowerCase() : e.tier} ` +
        `(${fmt(e.score)}/${fmt(e.maxScore)}, ${fmt(e.errors)} errores, +${e.points} pts)${e.voided ? ' · anulada al reabrir' : ''}`;
    }
    case 'exam_started': return `📝 Inició el intento ${e.number} del examen`;
    case 'exam_submitted': return `📝 Entregó el intento ${e.number}: ${fmt(e.score, 1)}%`;
    case 'exam_suspended': return `🚫 Intento ${e.number} del examen suspendido por el proctoring`;
    case 'exam_abandoned': return `↩️ Reinició el examen (el intento ${e.number} quedó abandonado)`;
    case 'certified': return `🎓 Aprobó el examen y obtuvo el certificado${e.certificateCode ? ` (${e.certificateCode})` : ''}`;
    case 'incident': return `⚠️ ${INCIDENT_LABELS[e.type] || e.type}${e.detail ? ` — ${e.detail}` : ''}`;
    case 'wildcard': return '🃏 Usó el comodín 50/50';
    case 'email': return `✉️ Correo «${e.subject}» (${EMAIL_STATUS[e.status]?.label || e.status})`;
    case 'admin_action': return `🛡️ ${e.adminName}: ${ACTION_LABELS[e.action] || e.action}${e.reason ? ` — ${e.reason}` : ''}`;
    case 'case_opened': return `🛟 Reportó un problema (#${e.caseId}, ${CASE_CATEGORIES[e.category] || e.category}${e.stepId ? `, ${e.stepId}` : ''})`;
    case 'case_closed': return `📨 El reporte #${e.caseId} quedó ${(CASE_STATUS_INFO[e.status]?.label || e.status).toLowerCase()}`;
    case 'consent_accepted': return `📄 Aceptó los términos y la autorización de datos (versión ${e.version}, ${CONSENT_SOURCE[e.source] || e.source})`;
    case 'consent_revoked': return `🗑️ Se revocó la autorización (versión ${e.version}) y se eliminó el dato biométrico`;
    case 'practical_recorded': return `🥽 Práctica presencial en VR ${e.result === 'approved' ? 'aprobada' : 'no aprobada'} (${e.assessedOn}, auditor: ${e.auditor})`;
    default: return e.kind;
  }
}

function StepStatus({ step }) {
  if (step.type === 'video') {
    if (step.completedAt) return <span className="text-green">✅ Visto · {when(step.completedAt)}</span>;
    if (step.startedAt) return <span className="text-amber">▶️ Empezado · {when(step.startedAt)}</span>;
    return <span className="text-muted">Pendiente</span>;
  }
  if (step.completedAt) return <span className="text-green">🏁 Finalizado · {when(step.completedAt)}</span>;
  if (step.attempts.some((a) => !a.voided)) return <span className="text-amber">🎮 En práctica</span>;
  // Reabierto por el admin: solo tiene partidas anuladas
  if (step.attempts.length > 0) return <span className="text-amber">↺ Reabierto</span>;
  return <span className="text-muted">Pendiente</span>;
}

function MinigameAttempts({ step }) {
  return (
    <table className="admin-table text-xs mt-8" id={`attempts-${step.stepId}`}>
      <thead>
        <tr>
          <th scope="col">Inicio</th><th scope="col">Estado</th><th scope="col">Puntaje</th><th scope="col">Errores</th>
          <th scope="col">Dosis (mSv)</th><th scope="col">Tiempo (s)</th><th scope="col">Nivel</th><th scope="col">Puntos</th>
        </tr>
      </thead>
      <tbody>
        {step.attempts.map((a) => (
          <Fragment key={a.id}>
            <tr data-tier={a.tier || 'none'} data-voided={a.voided ? 'true' : undefined}
              style={a.voided ? { opacity: 0.55 } : undefined}>
              <td>{when(a.startedAt)}</td>
              <td title={a.voided ? `Anulada el ${when(a.voidedAt)}: ${a.voidReason || ''}` : undefined}>
                {a.voided ? '⊘ Anulada'
                  : a.status === 'completed' ? 'Terminada'
                  : a.status === 'abandoned' ? 'Abandonada (0 puntos)'
                  : 'En juego'}
              {a.practice
                ? <span className="test-badge ml-8" title="Con la fase ya jugada; no suma puntos">Práctica libre</span>
                : !a.voided && <span className="test-badge ml-8" title="La única partida de la fase que suma Puntos de Reserva">Con puntos</span>}
              </td>
              <td>{a.score === null ? '—' : `${a.score}/${a.maxScore}`}</td>
              <td>{fmt(a.errorCount)}</td>
              <td>{fmt(a.doseMsv, 2)}</td>
              <td>{fmt(a.timeSeconds, 1)}</td>
              <td>{a.tier ? <span className={`mg-badge ${TIER_INFO[a.tier]?.className || ''}`}>{TIER_INFO[a.tier]?.label || a.tier}</span> : '—'}</td>
              <td>{a.status !== 'completed' ? '—' : a.voided ? <s>+{a.pointsAwarded}</s> : `+${a.pointsAwarded}`}</td>
            </tr>
            {/* Qué hizo mal y en qué segundo (lo envía Unity; las partidas de builds anteriores no lo traen) */}
            {a.errors?.length > 0 && (
              <tr data-attempt-errors={a.id}>
                <td colSpan={8} style={{ paddingTop: 0 }}>
                  <ul className="attempt-errors">
                    {a.errors.map((err, index) => (
                      <li key={`${a.id}-${index}`} data-error-code={err.code}>
                        <span className="text-muted">{err.atSeconds !== null ? `⏱ ${fmt(err.atSeconds, 1)} s` : '⏱ —'}</span>{' '}
                        <code>{err.code}</code>{err.message ? ` — ${err.message}` : ''}
                      </li>
                    ))}
                  </ul>
                </td>
              </tr>
            )}
          </Fragment>
        ))}
      </tbody>
    </table>
  );
}

/**
 * Ficha completa de un estudiante para auditarlo: avance por paso, cada partida del simulador,
 * intentos del examen, incidencias de supervisión, correos, acciones del admin y línea de tiempo.
 */
export default function StudentDetailView({ studentId }) {
  const [detail, setDetail] = useState(null);
  const [error, setError] = useState(null);
  const [openSteps, setOpenSteps] = useState([]);
  const [reloadKey, setReloadKey] = useState(0);
  const reload = () => setReloadKey((k) => k + 1);

  useEffect(() => {
    let cancelled = false;
    apiRequest(`/admin/students/${encodeURIComponent(studentId)}/detail`).then((res) => {
      if (cancelled) return;
      if (res.ok) setDetail(res.data);
      else setError(res.error);
    });
    return () => { cancelled = true; };
  }, [studentId, reloadKey]);

  const backLink = <Link href="/admin" className="text-cyan text-sm" id="link-back-admin">← Volver al panel</Link>;

  if (error) {
    return (
      <div className="container container-wide py-course">
        {backLink}
        <div className="card p-16 mt-16 text-red" id="student-detail-error">{error}</div>
      </div>
    );
  }
  if (!detail) return <div className="container py-course text-center text-secondary">Cargando ficha...</div>;

  const { student, steps, exam, practical, examModality, videoCall, incidents, cases = [], emails, adminActions, timeline, timelineTruncated } = detail;
  const account = accountStatus({ isActive: student.account.isActive, activated: student.account.activated });
  const access = ACCESS_STATE[student.access.state];
  const toggleStep = (stepId) =>
    setOpenSteps((open) => (open.includes(stepId) ? open.filter((s) => s !== stepId) : [...open, stepId]));

  return (
    <div className="container container-wide py-course" id="student-detail" data-student-id={student.id}>
      {backLink}

      {/* Encabezado */}
      <div className="flex-between items-start flex-wrap gap-12 mt-16 mb-24">
        <div>
          <h1 className="title-lg mb-8" id="detail-name">{student.name}</h1>
          <div className="text-secondary text-sm">{student.email}</div>
          <div className="flex gap-8 flex-wrap mt-8 items-center">
            <span className="badge-admin py-2 px-8 text-xs">{student.cohort}</span>
            <span className={account.className}>{account.label}</span>
            {student.isTest && <span className="test-badge" id="detail-test-badge">🧪 Estudiante de prueba</span>}
            {access && <span className={access.className}>Promoción {access.label.toLowerCase()}</span>}
          </div>
        </div>
        <div className="text-xs text-secondary" style={{ textAlign: 'right' }}>
          <div>{student.idType || 'Documento'} {student.idNumber || 'sin registrar'}</div>
          <div>{student.institution || 'Institución sin asignar'}</div>
          <div>Matriculado: {when(student.createdAt)}</div>
          <div>Activó la cuenta: {when(student.activatedAt)}</div>
          <div>Último ingreso: {when(student.lastLoginAt)}</div>
          <div>
            Acceso: {student.access.startsOn ? formatDay(student.access.startsOn) : 'sin fecha de inicio'}
            {' → '}{student.access.endsOn ? formatDay(student.access.endsOn) : 'sin cierre'}
          </div>
        </div>
      </div>

      {/* Resumen */}
      <div className="detail-summary mb-24">
        <div className="card p-16 text-center" id="detail-summary-progress">
          <div className="text-secondary text-xs font-bold uppercase mb-8">Avance</div>
          <div className="title-lg text-cyan">{student.percent}%</div>
          <div className="text-xs text-muted">{student.completedSteps} de {student.totalSteps} pasos</div>
        </div>
        <div className="card p-16 text-center" id="detail-summary-current">
          <div className="text-secondary text-xs font-bold uppercase mb-8">Paso actual</div>
          <div className="text-sm font-bold">{currentStepLabel(student.currentStep)}</div>
        </div>
        <div className="card p-16 text-center">
          <div className="text-secondary text-xs font-bold uppercase mb-8">Puntos de Reserva</div>
          <div className="title-lg text-amber">{student.reservePoints}</div>
        </div>
        <div className="card p-16 text-center" id="detail-summary-exam">
          <div className="text-secondary text-xs font-bold uppercase mb-8">Examen</div>
          <div className={`title-lg ${exam.passed ? 'text-green' : exam.score !== null ? 'text-red' : 'text-muted'}`}>
            {exam.score !== null ? `${fmt(exam.score, 1)}%` : '—'}
          </div>
          <div className="text-xs text-muted">{exam.attemptsUsed} de {exam.maxAttempts} intentos</div>
        </div>
        <div className="card p-16 text-center">
          <div className="text-secondary text-xs font-bold uppercase mb-8">Última actividad</div>
          <div className="text-sm">{student.lastActivityAt ? formatDateTime(student.lastActivityAt) : 'Sin actividad'}</div>
        </div>
      </div>

      {/* Alertas */}
      {student.alerts.length > 0 && (
        <div className="card p-16 mb-24 access-banner" id="detail-alerts">
          <div className="font-bold text-sm mb-8">Alertas</div>
          {student.alerts.map((a) => (
            <div key={`${a.code}-${a.stepId || ''}`} className="text-sm mt-4" data-alert={a.code}>
              {ALERT_INFO[a.code]?.icon} <strong>{ALERT_INFO[a.code]?.name || a.code}:</strong> {alertText(a)}
            </div>
          ))}
        </div>
      )}

      {/* Avance por módulo */}
      <div className="detail-section">
        <h2 className="title-sm text-cyan mb-12">Avance por módulo</h2>
        {courseModules.map((mod) => {
          const moduleSteps = steps.filter((s) => s.module === mod.id);
          const done = moduleSteps.filter((s) => s.completedAt).length;
          return (
            <div key={mod.id} className="card p-16 mb-12 overflow-auto" id={`detail-module-${mod.id}`}>
              <div className="flex-between items-center mb-8">
                <div className="font-bold text-sm">{mod.title}</div>
                <div className="text-xs text-secondary">{done}/{moduleSteps.length} pasos</div>
              </div>
              <table className="admin-table text-xs">
                <tbody>
                  {moduleSteps.map((step) => (
                    <Fragment key={step.stepId}>
                      <tr data-step={step.stepId}>
                        <td style={{ width: '40%' }}>{step.type === 'video' ? '🎥' : '🎮'} {stepLabel(step.stepId).replace(/^Mód\. \d+ · /, '')}</td>
                        <td style={{ whiteSpace: 'nowrap' }}><StepStatus step={step} /></td>
                        <td>
                          {step.type === 'minigame' && step.attempts.length > 0 && (
                            <>
                              {step.summary.attempts > 0 ? (
                                <>
                                  Mejor: <span className={`mg-badge ${TIER_INFO[step.summary.bestTier]?.className || ''}`}>
                                    {TIER_INFO[step.summary.bestTier]?.label} ({step.summary.bestPercent}%)
                                  </span>{' '}
                                  · {step.summary.attempts} partida(s) · {step.summary.points} pts{' '}
                                </>
                              ) : (
                                <span className="text-muted">Sin partidas vigentes{' '}</span>
                              )}
                              <button
                                className="btn btn-secondary text-xs px-8 py-4 ml-8"
                                id={`btn-attempts-${step.stepId}`}
                                onClick={() => toggleStep(step.stepId)}
                              >
                                {openSteps.includes(step.stepId) ? 'Ocultar partidas' : `Ver partidas (${step.attempts.length})`}
                              </button>
                            </>
                          )}
                        </td>
                        <td style={{ textAlign: 'right' }}>
                          {(step.type === 'video' ? (step.completedAt || step.startedAt) : (step.completedAt || step.attempts.some((a) => !a.voided))) && (
                            <ReopenControl
                              studentId={student.id}
                              stepId={step.stepId}
                              hint={step.type === 'video'
                                ? 'Deberá volver a ver el video'
                                : 'Sus partidas se anulan (no se borran), se descuentan sus puntos y deberá jugar y finalizar de nuevo'}
                              onDone={reload}
                            />
                          )}
                        </td>
                      </tr>
                      {openSteps.includes(step.stepId) && (
                        <tr>
                          <td colSpan={4}><MinigameAttempts step={step} /></td>
                        </tr>
                      )}
                    </Fragment>
                  ))}
                </tbody>
              </table>
            </div>
          );
        })}
      </div>

      {/* Examen */}
      <div className="detail-section">
        <h2 className="title-sm text-cyan mb-12">Examen final</h2>
        <div className="card p-16 overflow-auto" id="detail-exam">
          {exam.certificateCode && (
            <div className="text-sm text-green mb-8">
              🎓 Certificado {exam.certificateCode} · {when(exam.certifiedAt)}
            </div>
          )}
          {!exam.passed && (
            <div className="flex-between items-center gap-8 flex-wrap mb-12">
              <span className="text-xs text-secondary" id="detail-exam-attempts">
                {exam.attemptsUsed} de {exam.maxAttempts} intentos usados{exam.bonusAttempts > 0 ? ` (incluye ${exam.bonusAttempts} adicional(es) concedido(s))` : ''}
              </span>
              <ReopenControl studentId={student.id} stepId="exam" label="＋ Conceder un intento extra"
                hint="Le suma un intento al examen; su historial se conserva" onDone={reload} />
            </div>
          )}
          {exam.history.length === 0 ? (
            <div className="text-xs text-muted">Sin intentos registrados.</div>
          ) : (
            <table className="admin-table text-xs" id="detail-exam-history">
              <thead>
                <tr><th scope="col">Intento</th><th scope="col">Estado</th><th scope="col">Nota</th><th scope="col">Correctas</th><th scope="col">Inicio</th><th scope="col">Fin</th></tr>
              </thead>
              <tbody>
                {exam.history.map((a) => (
                  <tr key={a.number} data-attempt={a.number} data-status={a.status}>
                    <td>{a.number}</td>
                    <td><span className={EXAM_ATTEMPT_STATUS[a.status]?.className}>{EXAM_ATTEMPT_STATUS[a.status]?.label || a.status}</span></td>
                    <td>{a.score === null ? '—' : `${fmt(a.score, 1)}%`}</td>
                    <td>{a.correctCount === null ? '—' : `${a.correctCount}/${a.questionCount}`}</td>
                    <td>{when(a.startedAt)}</td>
                    <td>{when(a.finishedAt)}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          )}
        </div>
      </div>

      {/* Examen por videollamada: modalidad sin dato biométrico (2026-12-01) */}
      {examModality === 'video_call' && videoCall && (
        <div className="detail-section">
          <h2 className="title-sm text-cyan mb-12">Examen por videollamada (sin dato biométrico)</h2>
          <div className="card p-16 overflow-auto" id="detail-video-call">
            <VideoCallControl studentId={student.id} videoCall={videoCall} onDone={reload} />
          </div>
        </div>
      )}

      {/* Práctica presencial en el simulador de realidad virtual (2026-12-01) */}
      <div className="detail-section">
        <h2 className="title-sm text-cyan mb-12">Práctica presencial (simulador VR)</h2>
        <div className="card p-16 overflow-auto" id="detail-practical" data-status={practical.status}>
          <div className="text-sm mb-8" id="detail-practical-status">
            {practical.status === 'approved' && `✅ Aprobada el ${practical.latest.assessedOn} (auditor: ${practical.latest.auditor})`}
            {practical.status === 'not_approved' && `❌ No aprobada el ${practical.latest.assessedOn} (auditor: ${practical.latest.auditor})`}
            {practical.status === 'pending' && '⏳ Pendiente: sin una práctica aprobada el estudiante no recibe la constancia'}
          </div>
          {practical.history.length > 0 && (
            <table className="admin-table text-xs mb-8" id="detail-practical-history">
              <thead><tr><th scope="col">Fecha</th><th scope="col">Resultado</th><th scope="col">Auditor</th><th scope="col">Observaciones</th><th scope="col">Registró</th></tr></thead>
              <tbody>
                {practical.history.map((p) => (
                  <tr key={p.id} data-result={p.result}>
                    <td>{p.assessedOn}</td>
                    <td>{p.approved ? 'Aprobada' : 'No aprobada'}</td>
                    <td>{p.auditor}</td>
                    <td>{p.notes || '—'}</td>
                    <td>{p.recordedBy || '—'} · {when(p.recordedAt)}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          )}
          <PracticalControl studentId={student.id} onDone={reload} />
        </div>
      </div>

      {/* Incidencias de supervisión */}
      <div className="detail-section">
        <h2 className="title-sm text-cyan mb-12">Incidencias de supervisión</h2>
        <div className="card p-16 overflow-auto" id="detail-incidents">
          <div className="text-xs text-secondary mb-8">
            🎥 {student.proctoringIncidents} faltas biométricas · 👁️ {student.focusViolations} salidas de la ventana
          </div>
          {incidents.length === 0 ? (
            <div className="text-xs text-muted">Sin incidencias registradas.</div>
          ) : (
            <table className="admin-table text-xs">
              <thead><tr><th scope="col">Fecha</th><th scope="col">Tipo</th><th scope="col">Detalle</th></tr></thead>
              <tbody>
                {incidents.map((i, index) => (
                  <tr key={`${i.at}-${index}`} data-incident={i.type}>
                    <td>{when(i.at)}</td><td>{INCIDENT_LABELS[i.type] || i.type}</td><td>{i.detail || '—'}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          )}
        </div>
      </div>

      {/* Autorización del tratamiento de datos y dato biométrico (Fase 7) */}
      <div className="detail-section">
        <h2 className="title-sm text-cyan mb-12">Autorización de datos</h2>
        <div className="card p-16" id="detail-consent" data-up-to-date={student.consent.upToDate ? 'true' : 'false'}>
          <div className="text-sm" id="detail-consent-status">{consentSummary(student.consent)}</div>
          <div className="text-xs text-secondary mt-4" id="detail-biometric">
            Dato biométrico: {student.hasFaceDescriptor ? 'registrado (vector facial cifrado)' : examModality === 'video_call' ? 'no autorizado (examen por videollamada)' : 'no registrado'}
          </div>
          {student.consent.history.length > 0 && (
            <ul className="text-xs mt-8 mb-0" id="detail-consent-history">
              {student.consent.history.map((h, index) => (
                <li key={`${h.acceptedAt}-${index}`}>
                  Versión {h.version} · {CONSENT_SOURCE[h.source] || h.source} · {when(h.acceptedAt)}
                  {h.revokedAt ? ` · revocada el ${when(h.revokedAt)}` : ''}
                </li>
              ))}
            </ul>
          )}
          {(student.hasFaceDescriptor || student.consent.acceptedVersion) && (
            <div className="mt-12">
              <BiometricRevocationControl studentId={student.id} onDone={reload} />
            </div>
          )}
        </div>
      </div>

      {/* Reportes del estudiante («Reportar un problema») */}
      <div className="detail-section">
        <h2 className="title-sm text-cyan mb-12">Reportes del estudiante</h2>
        <div className="card p-16 overflow-auto" id="detail-cases">
          {cases.length === 0 ? (
            <div className="text-xs text-muted">No ha reportado problemas.</div>
          ) : (
            <table className="admin-table text-xs">
              <thead><tr><th scope="col">#</th><th scope="col">Fecha</th><th scope="col">Sobre</th><th scope="col">Descripción</th><th scope="col">Estado y respuesta</th></tr></thead>
              <tbody>
                {cases.map((c) => (
                  <tr key={c.id} data-case-id={c.id} data-case-status={c.status}>
                    <td>{c.id}</td>
                    <td>{when(c.createdAt)}</td>
                    <td>{CASE_CATEGORIES[c.category] || c.category}{c.stepId ? ` · ${c.stepId}` : ''}</td>
                    <td style={{ whiteSpace: 'pre-wrap' }}>{c.description}</td>
                    <td>
                      <span className={CASE_STATUS_INFO[c.status]?.className}>{CASE_STATUS_INFO[c.status]?.label || c.status}</span>
                      {c.resolution && <div className="mt-4">{c.resolution}</div>}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          )}
        </div>
      </div>

      {/* Correos */}
      <div className="detail-section">
        <h2 className="title-sm text-cyan mb-12">Correos</h2>
        <div className="card p-16 overflow-auto" id="detail-emails">
          {emails.length === 0 ? (
            <div className="text-xs text-muted">No se le han enviado correos.</div>
          ) : (
            <table className="admin-table text-xs">
              <thead><tr><th scope="col">Fecha</th><th scope="col">Asunto</th><th scope="col">Estado</th></tr></thead>
              <tbody>
                {emails.map((e) => (
                  <tr key={e.id} data-email-status={e.status}>
                    <td>{when(e.at)}</td>
                    <td>{e.subject}</td>
                    <td>
                      <span className={EMAIL_STATUS[e.status]?.className}>{EMAIL_STATUS[e.status]?.label || e.status}</span>
                      {e.lastError && <div className="text-red mt-4">{e.lastError}</div>}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          )}
        </div>
      </div>

      {/* Acciones del admin */}
      <div className="detail-section">
        <h2 className="title-sm text-cyan mb-12">Acciones del administrador</h2>
        <div className="card p-16 overflow-auto" id="detail-admin-actions">
          {adminActions.length === 0 ? (
            <div className="text-xs text-muted">Sin acciones registradas sobre este estudiante.</div>
          ) : (
            <table className="admin-table text-xs">
              <thead><tr><th scope="col">Fecha</th><th scope="col">Admin</th><th scope="col">Acción</th><th scope="col">Motivo / detalle</th></tr></thead>
              <tbody>
                {adminActions.map((a) => (
                  <tr key={a.id}>
                    <td>{when(a.createdAt)}</td>
                    <td>{a.adminName}</td>
                    <td>{ACTION_LABELS[a.action] || a.action}</td>
                    <td>{[a.reason, describeDetails(a.details)].filter(Boolean).join(' · ') || '—'}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          )}
        </div>
      </div>

      {/* Línea de tiempo */}
      <div className="detail-section">
        <h2 className="title-sm text-cyan mb-12">Línea de tiempo</h2>
        <div className="card p-16" id="detail-timeline">
          {timeline.length === 0 ? (
            <div className="text-xs text-muted">Sin eventos.</div>
          ) : (
            <ol className="timeline-list">
              {timeline.map((e, index) => (
                <li key={`${e.at}-${e.kind}-${index}`} data-kind={e.kind}>
                  <time dateTime={e.at}>{formatDateTime(e.at)}</time>
                  <span>{timelineText(e)}</span>
                </li>
              ))}
            </ol>
          )}
          {timelineTruncated && <div className="text-xs text-muted mt-8">Se muestran los 300 eventos más recientes.</div>}
        </div>
      </div>
    </div>
  );
}
