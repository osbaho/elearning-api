'use client';

import { useState } from 'react';
import { apiRequest } from '../../../../lib/api';
import { useToast } from '../../../../context/ToastContext';

/**
 * Revocación del dato biométrico (Fase 7): cuando el estudiante revoca la autorización o pide
 * suprimir su vector facial (por el correo de contacto), el admin lo elimina aquí. El motivo queda
 * en la bitácora. Si el estudiante vuelve, debe autorizar y registrar su rostro otra vez.
 */
export default function BiometricRevocationControl({ studentId, onDone }) {
  const { addToast } = useToast();
  const [editing, setEditing] = useState(false);
  const [reason, setReason] = useState('');
  const [saving, setSaving] = useState(false);

  const confirm = async () => {
    setSaving(true);
    const res = await apiRequest(`/admin/students/${studentId}/biometric-revocation`, { method: 'POST', body: { reason } });
    setSaving(false);
    if (!res.ok) return addToast(res.error, 'error');
    addToast(res.data.message, 'success');
    setEditing(false);
    setReason('');
    onDone();
  };

  if (!editing) {
    return (
      <button className="btn btn-secondary text-xs px-8 py-4" id="btn-biometric-revoke" onClick={() => setEditing(true)}
        title="Para atender la revocación de la autorización o una solicitud de supresión del vector facial">
        🗑️ Eliminar dato biométrico
      </button>
    );
  }
  return (
    <div className="mt-4" id="biometric-revoke-form">
      <div className="text-xs text-amber mb-8">
        Se elimina el vector facial y la autorización queda revocada; no se puede deshacer. El estudiante no podrá
        presentar el examen hasta que vuelva a autorizar y registrar su rostro.
      </div>
      <div className="flex gap-6 items-center flex-wrap">
        <input
          className="input text-xs flex-1"
          style={{ minWidth: 220 }}
          placeholder="Motivo (obligatorio): por ejemplo, la solicitud del estudiante y su fecha"
          value={reason}
          onChange={(e) => setReason(e.target.value)}
          id="biometric-revoke-reason"
        />
        <button className="btn btn-primary text-xs px-8 py-4" disabled={saving || reason.trim().length < 3} onClick={confirm}
          id="btn-biometric-revoke-confirm">
          {saving ? 'Eliminando...' : 'Eliminar'}
        </button>
        <button className="btn btn-secondary text-xs px-8 py-4" disabled={saving} onClick={() => setEditing(false)}>Cancelar</button>
      </div>
    </div>
  );
}
