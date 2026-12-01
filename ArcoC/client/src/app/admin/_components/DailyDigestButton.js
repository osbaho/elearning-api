'use client';

import { useEffect, useState } from 'react';
import { createPortal } from 'react-dom';
import { apiRequest, formatDateTime, formatDay } from '../../../lib/api';

const STATUS_LABELS = {
  sent: 'Enviado',
  nothing: 'Sin pendientes: no se envió',
  no_recipients: 'Sin destinatarios',
};

/**
 * Resumen diario para el admin (GET /api/admin/digest/preview). Muestra lo que diría el correo de
 * hoy si saliera ahora, a quién llega, desde qué hora y los últimos envíos. No envía nada: el
 * correo sale solo, una vez al día.
 */
function DailyDigestModal({ onClose }) {
  const [preview, setPreview] = useState(null);
  const [error, setError] = useState(null);

  useEffect(() => {
    let cancelled = false;
    apiRequest('/admin/digest/preview').then((res) => {
      if (cancelled) return;
      if (res.ok) setPreview(res.data);
      else setError(res.error);
    });
    return () => { cancelled = true; };
  }, []);

  return createPortal(
    <div className="modal-backdrop" onClick={onClose}>
      <div
        className="modal-dialog modal-dialog-large"
        id="daily-digest"
        role="dialog"
        aria-modal="true"
        aria-labelledby="daily-digest-title"
        onClick={(e) => e.stopPropagation()}
      >
        <div className="modal-header">
          <div>
            <h3 className="title-sm m-0 text-cyan" id="daily-digest-title">📬 Resumen diario</h3>
            <div className="text-xs text-secondary mt-4">Así se ve el resumen de hoy en este momento. Sale solo, una vez al día.</div>
          </div>
          <button className="btn btn-secondary text-xs px-8 py-4" onClick={onClose} aria-label="Cerrar">✕</button>
        </div>
        <div className="modal-body">
          {error && <div className="text-red text-xs mb-8" id="daily-digest-error">{error}</div>}
          {!preview && !error && <div className="text-secondary text-sm">Preparando el resumen...</div>}
          {preview && (
            <>
              <div className="text-xs mb-4" id="daily-digest-config" data-enabled={String(preview.config.enabled)}>
                {preview.config.enabled
                  ? `Se envía cada día desde las ${String(preview.config.hour).padStart(2, '0')}:00, solo si hay algo pendiente.`
                  : 'Desactivado (ADMIN_DIGEST_ENABLED=0): no se envía.'}
              </div>
              <div className="text-xs mb-8">
                <strong>Para:</strong>{' '}
                <span id="daily-digest-recipients">
                  {preview.recipients.length ? preview.recipients.join(', ') : 'nadie: define ADMIN_DIGEST_EMAILS o el correo de una cuenta de admin'}
                </span>
                {!preview.config.fromEnv && preview.recipients.length > 0 && <span className="text-muted"> (cuentas de admin activas)</span>}
              </div>
              <div className="text-xs mb-8"><strong>Asunto:</strong> <span id="daily-digest-subject">{preview.subject}</span></div>
              <ul className="text-sm mb-12" id="daily-digest-lines" data-attention={preview.attention}>
                {preview.lines.length === 0 && <li>No hay nada pendiente hoy.</li>}
                {preview.lines.map((line, i) => <li key={`${line.key}-${i}`} data-line={line.key}>{line.text}</li>)}
              </ul>
              <iframe title="Vista previa del resumen" sandbox="" srcDoc={preview.html} className="email-preview-frame" />
              <h4 className="text-sm mt-16 mb-8">Últimos resúmenes</h4>
              {preview.recent.length === 0 ? (
                <div className="text-xs text-secondary" id="daily-digest-recent">Todavía no se ha preparado ninguno.</div>
              ) : (
                <ul className="text-xs" id="daily-digest-recent">
                  {preview.recent.map((d) => (
                    <li key={d.day} data-status={d.status}>
                      {formatDay(d.day)} · {STATUS_LABELS[d.status] || d.status}
                      {d.status === 'sent' && ` a ${d.recipients} destinatario(s), ${d.attention} pendiente(s)`}
                      {d.createdAt && <span className="text-muted"> · {formatDateTime(d.createdAt)}</span>}
                    </li>
                  ))}
                </ul>
              )}
            </>
          )}
        </div>
      </div>
    </div>,
    document.body
  );
}

export default function DailyDigestButton() {
  const [open, setOpen] = useState(false);
  return (
    <>
      <button
        className="btn btn-secondary text-sm flex items-center gap-6"
        onClick={() => setOpen(true)}
        id="btn-open-daily-digest"
        title="Lo que dice hoy el correo diario de pendientes"
      >
        📬 Resumen diario
      </button>
      {open && <DailyDigestModal onClose={() => setOpen(false)} />}
    </>
  );
}
