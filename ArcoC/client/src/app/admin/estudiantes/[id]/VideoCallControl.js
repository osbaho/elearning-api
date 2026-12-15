'use client';

import { useState } from 'react';
import { apiRequest } from '../../../../lib/api';
import { useToast } from '../../../../context/ToastContext';

const when = (iso) => (iso ? new Date(iso).toLocaleString('es-CO', { dateStyle: 'medium', timeStyle: 'short' }) : '—');
const STATUS = { scheduled: 'Programada', open: 'Examen abierto', used: 'Examen presentado', cancelled: 'Reemplazada' };

/**
 * Examen por videollamada (modalidad sin dato biométrico): el coordinador la programa dentro de los
 * 20 días hábiles siguientes a la solicitud y, durante la llamada con el auditor, abre el examen (2 horas
 * para empezarlo). Cada paso queda en la bitácora.
 */
export default function VideoCallControl({ studentId, videoCall, onDone }) {
  const { addToast } = useToast();
  const [editing, setEditing] = useState(false);
  const [form, setForm] = useState({ scheduledFor: '', auditor: '' });
  const [saving, setSaving] = useState(false);
  const current = videoCall.current;
  const overdue = videoCall.overdue;

  const call = async (path, body) => {
    setSaving(true);
    const res = await apiRequest(`/admin/students/${studentId}/video-call/${path}`, { method: 'POST', body });
    setSaving(false);
    if (!res.ok) return addToast(res.error, 'error');
    addToast(res.data.message, 'success');
    setEditing(false);
    setForm({ scheduledFor: '', auditor: '' });
    onDone();
  };

  return (
    <div id="video-call-control">
      <div className="text-sm mb-8" id="video-call-summary">
        {current?.isOpen && `🟢 Examen abierto hasta ${when(current.openUntil)} (auditor: ${current.auditor})`}
        {current && !current.isOpen && `📅 Programada para ${when(current.scheduledFor)} (auditor: ${current.auditor})`}
        {!current && `⏳ Por programar: solicitó la videollamada el ${when(videoCall.requestedAt)}; plazo hasta ${when(videoCall.deadline)}`}
      </div>
      {overdue && <div className="text-xs text-red mb-8" id="video-call-overdue">⚠️ Venció el plazo de 20 días hábiles para programarla.</div>}
      <div className="flex gap-6 flex-wrap">
        {current && !current.isOpen && (
          <button className="btn btn-primary text-xs px-8 py-4" disabled={saving} onClick={() => call('open')} id="btn-video-call-open"
            title="Durante la llamada: el estudiante tendrá 2 horas para empezar el examen">
            ▶ Abrir el examen ahora
          </button>
        )}
        {!editing && (
          <button className="btn btn-secondary text-xs px-8 py-4" onClick={() => setEditing(true)} id="btn-video-call-schedule">
            {current ? '↻ Reprogramar' : '📅 Programar videollamada'}
          </button>
        )}
      </div>
      {editing && (
        <div className="mt-8" id="video-call-form">
          <div className="flex gap-6 items-center flex-wrap">
            <input type="datetime-local" className="input text-xs" value={form.scheduledFor}
              onChange={(e) => setForm((f) => ({ ...f, scheduledFor: e.target.value }))} id="video-call-date" aria-label="Fecha y hora" />
            <input className="input text-xs flex-1" style={{ minWidth: 180 }} placeholder="Nombre del auditor (obligatorio)"
              value={form.auditor} onChange={(e) => setForm((f) => ({ ...f, auditor: e.target.value }))} id="video-call-auditor" />
            <button className="btn btn-primary text-xs px-8 py-4" id="btn-video-call-save"
              disabled={saving || !form.scheduledFor || form.auditor.trim().length < 3}
              onClick={() => call('schedule', { scheduledFor: new Date(form.scheduledFor).toISOString(), auditor: form.auditor })}>
              {saving ? 'Guardando...' : 'Guardar'}
            </button>
            <button className="btn btn-secondary text-xs px-8 py-4" disabled={saving} onClick={() => setEditing(false)}>Cancelar</button>
          </div>
        </div>
      )}
      {videoCall.sessions.length > 0 && (
        <table className="admin-table text-xs mt-8" id="video-call-history">
          <thead><tr><th scope="col">Programada para</th><th scope="col">Auditor</th><th scope="col">Estado</th><th scope="col">Abierto</th><th scope="col">Presentado</th></tr></thead>
          <tbody>
            {videoCall.sessions.map((s) => (
              <tr key={s.id} data-status={s.status}>
                <td>{when(s.scheduledFor)}</td><td>{s.auditor}</td><td>{STATUS[s.status] || s.status}</td>
                <td>{when(s.openedAt)}</td><td>{when(s.usedAt)}</td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
    </div>
  );
}
