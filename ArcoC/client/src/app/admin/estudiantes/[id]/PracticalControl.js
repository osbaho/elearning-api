'use client';

import { useState } from 'react';
import { apiRequest } from '../../../../lib/api';
import { useToast } from '../../../../context/ToastContext';

const today = () => new Date().toLocaleDateString('en-CA'); // AAAA-MM-DD en la zona del navegador

/**
 * Práctica presencial en el simulador de realidad virtual: el coordinador registra el resultado que
 * le reporta el auditor. Sin una práctica aprobada el estudiante no recibe la constancia. Cada
 * registro queda en el historial y en la bitácora; el último manda.
 */
export default function PracticalControl({ studentId, onDone }) {
  const { addToast } = useToast();
  const [editing, setEditing] = useState(false);
  const [form, setForm] = useState({ result: 'approved', assessedOn: today(), auditor: '', notes: '' });
  const [saving, setSaving] = useState(false);
  const set = (key) => (e) => setForm((f) => ({ ...f, [key]: e.target.value }));

  const save = async () => {
    setSaving(true);
    const res = await apiRequest(`/admin/students/${studentId}/practical`, { method: 'POST', body: form });
    setSaving(false);
    if (!res.ok) return addToast(res.error, 'error');
    addToast(res.data.message, 'success');
    setEditing(false);
    setForm({ result: 'approved', assessedOn: today(), auditor: '', notes: '' });
    onDone();
  };

  if (!editing) {
    return (
      <button className="btn btn-secondary text-xs px-8 py-4" id="btn-practical-record" onClick={() => setEditing(true)}>
        ＋ Registrar resultado de la práctica
      </button>
    );
  }
  return (
    <div className="mt-4" id="practical-form">
      <div className="flex gap-6 items-center flex-wrap">
        <select className="input text-xs" value={form.result} onChange={set('result')} id="practical-result" aria-label="Resultado">
          <option value="approved">Aprobada</option>
          <option value="not_approved">No aprobada</option>
        </select>
        <input type="date" className="input text-xs" value={form.assessedOn} max={today()} onChange={set('assessedOn')}
          id="practical-date" aria-label="Fecha de la práctica" />
        <input className="input text-xs flex-1" style={{ minWidth: 180 }} placeholder="Nombre del auditor (obligatorio)"
          value={form.auditor} onChange={set('auditor')} id="practical-auditor" />
      </div>
      <input className="input text-xs mt-8 w-full" placeholder="Observaciones (opcional): se le muestran al estudiante si no aprobó"
        value={form.notes} onChange={set('notes')} id="practical-notes" />
      <div className="flex gap-6 mt-8">
        <button className="btn btn-primary text-xs px-8 py-4" disabled={saving || form.auditor.trim().length < 3} onClick={save}
          id="btn-practical-save">
          {saving ? 'Guardando...' : 'Guardar'}
        </button>
        <button className="btn btn-secondary text-xs px-8 py-4" disabled={saving} onClick={() => setEditing(false)}>Cancelar</button>
      </div>
    </div>
  );
}
