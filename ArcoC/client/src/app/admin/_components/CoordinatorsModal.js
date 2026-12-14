'use client';

import { useCallback, useEffect, useState } from 'react';
import { apiRequest, formatDateTime } from '../../../lib/api';
import ModalDialog from '../../../components/ModalDialog';

const EMPTY_FORM = { name: '', email: '', cohortIds: [] };

/** Casillas de promociones: { id, name }[] y los ids marcados. */
function CohortChecklist({ cohorts, value, onChange, idPrefix }) {
  const toggle = (id) => onChange(value.includes(id) ? value.filter((v) => v !== id) : [...value, id]);
  if (!cohorts.length) return <div className="text-xs text-muted">Todavía no hay promociones: créalas en «Promociones».</div>;
  return (
    <div className="flex gap-12 flex-wrap" role="group" aria-label="Promociones del coordinador">
      {cohorts.map((c) => (
        <label key={c.id} className="text-xs flex items-center gap-6" htmlFor={`${idPrefix}-${c.id}`}>
          <input type="checkbox" id={`${idPrefix}-${c.id}`} checked={value.includes(c.id)} onChange={() => toggle(c.id)} />
          {c.isClosed ? '🔒 ' : ''}{c.name}
        </label>
      ))}
    </div>
  );
}

/**
 * Coordinadores: personal de la institución que acompaña solo a sus promociones. El administrador
 * crea la cuenta (le llega un enlace para crear su contraseña), le asigna promociones y puede
 * desactivarla. Lo que el coordinador puede hacer está en server/services/staffScope.js.
 */
export default function CoordinatorsModal({ cohorts, onClose, addToast }) {
  const [coordinators, setCoordinators] = useState(null);
  const [form, setForm] = useState(EMPTY_FORM);
  const [saving, setSaving] = useState(false);
  const [editing, setEditing] = useState(null); // { id, name, email, cohortIds }
  const [lastLink, setLastLink] = useState(null); // { name, url }

  const load = useCallback(() => apiRequest('/admin/coordinators').then((res) => {
    if (res.ok) setCoordinators(res.data.coordinators);
    else addToast(res.error, 'error');
  }), [addToast]);

  useEffect(() => { load(); }, [load]);

  const create = async (e) => {
    e.preventDefault();
    setSaving(true);
    const res = await apiRequest('/admin/coordinators', { method: 'POST', body: form });
    setSaving(false);
    if (!res.ok) return addToast(res.error, 'error');
    addToast(`Coordinador ${res.data.coordinator.name} creado: le enviamos el enlace para activar su cuenta.`, 'success');
    setLastLink({ name: res.data.coordinator.name, url: res.data.activationUrl });
    setForm(EMPTY_FORM);
    load();
  };

  const saveEdit = async () => {
    setSaving(true);
    const res = await apiRequest(`/admin/coordinators/${editing.id}`, {
      method: 'PATCH',
      body: { name: editing.name, email: editing.email, cohortIds: editing.cohortIds },
    });
    setSaving(false);
    if (!res.ok) return addToast(res.error, 'error');
    addToast(res.data.unchanged ? 'Sin cambios.' : `Coordinador ${res.data.coordinator.name} actualizado.`, 'success');
    setEditing(null);
    load();
  };

  const toggleActive = async (c) => {
    let body = {};
    if (c.isActive) {
      const reason = window.prompt(`Motivo para desactivar la cuenta de ${c.name}:`);
      if (!reason) return;
      body = { reason };
    }
    const res = await apiRequest(`/admin/coordinators/${c.id}/${c.isActive ? 'deactivate' : 'reactivate'}`, { method: 'POST', body });
    if (!res.ok) return addToast(res.error, 'error');
    addToast(res.data.message, 'success');
    load();
  };

  const sendLink = async (c) => {
    const res = await apiRequest(`/admin/coordinators/${c.id}/access-link`, { method: 'POST', body: {} });
    if (!res.ok) return addToast(res.error, 'error');
    addToast(res.data.purpose === 'activation' ? 'Enviamos un nuevo enlace de activación.' : 'Enviamos un enlace para restablecer la contraseña.', 'success');
    setLastLink({ name: c.name, url: res.data.url });
  };

  return (
    <div className="modal-backdrop" onClick={onClose}>
      <ModalDialog className="modal-dialog modal-dialog-large" id="coordinators-modal" onClose={onClose}>
        <div className="modal-header">
          <div>
            <h3 className="title-sm m-0 text-cyan">👥 Coordinadores</h3>
            <div className="text-xs text-secondary mt-4">
              Personal de la institución que acompaña a sus promociones: matricula estudiantes, ve el avance, decide las alertas,
              responde los reportes, registra la práctica presencial y abre el examen por videollamada. No crea ni cierra
              promociones, no edita las plantillas de correo ni ve la bitácora general.
            </div>
          </div>
          <button className="btn btn-secondary text-xs px-8 py-4" onClick={onClose}>✕</button>
        </div>

        <div className="modal-body overflow-auto" tabIndex={0}>
          {lastLink && (
            <div className="card p-12 mb-16" id="coordinator-link-banner">
              <div className="text-xs text-secondary mb-8">
                Enlace de acceso de {lastLink.name} (personal y de un solo uso; también va en su correo):
              </div>
              <input id="coordinator-access-url" className="input text-xs w-full" readOnly value={lastLink.url}
                onFocus={(e) => e.target.select()} />
            </div>
          )}

          {coordinators === null ? (
            <div className="text-sm text-secondary">Cargando…</div>
          ) : coordinators.length === 0 ? (
            <div className="text-sm text-secondary mb-16" id="coordinators-empty">Todavía no hay coordinadores.</div>
          ) : (
            <table className="admin-table text-xs mb-20" id="coordinators-table">
              <thead>
                <tr>
                  <th scope="col">Coordinador</th>
                  <th scope="col">Promociones</th>
                  <th scope="col">Cuenta</th>
                  <th scope="col" className="text-center">Acciones</th>
                </tr>
              </thead>
              <tbody>
                {coordinators.map((c) => {
                  const isEditing = editing?.id === c.id;
                  return (
                    <tr key={c.id} data-coordinator-email={c.email}>
                      <td>
                        {isEditing ? (
                          <>
                            <input className="input text-xs w-full mb-4" aria-label="Nombre" value={editing.name}
                              onChange={(e) => setEditing({ ...editing, name: e.target.value })} />
                            <input className="input text-xs w-full" aria-label="Correo" value={editing.email}
                              onChange={(e) => setEditing({ ...editing, email: e.target.value })} />
                          </>
                        ) : (
                          <>
                            <strong>{c.name}</strong>
                            <div className="text-muted">{c.email}</div>
                          </>
                        )}
                      </td>
                      <td>
                        {isEditing ? (
                          <CohortChecklist cohorts={cohorts} value={editing.cohortIds}
                            onChange={(cohortIds) => setEditing({ ...editing, cohortIds })} idPrefix={`edit-${c.id}`} />
                        ) : (c.cohorts.map((x) => x.name).join(', ') || <span className="text-amber">Sin promociones</span>)}
                      </td>
                      <td>
                        {!c.isActive ? <span className="text-red">Desactivada</span>
                          : c.activated ? <span className="text-green">Activa</span>
                            : <span className="text-amber">Pendiente de activación</span>}
                        {c.lastLoginAt && <div className="text-muted">Último ingreso: {formatDateTime(c.lastLoginAt)}</div>}
                      </td>
                      <td className="text-center">
                        <div className="flex gap-6 justify-center flex-wrap">
                          {isEditing ? (
                            <>
                              <button className="btn btn-primary text-xs px-8 py-4" disabled={saving} onClick={saveEdit}>Guardar</button>
                              <button className="btn btn-secondary text-xs px-8 py-4" onClick={() => setEditing(null)}>Cancelar</button>
                            </>
                          ) : (
                            <>
                              <button className="btn btn-secondary text-xs px-8 py-4"
                                onClick={() => setEditing({ id: c.id, name: c.name, email: c.email, cohortIds: c.cohorts.map((x) => x.id) })}>
                                Editar
                              </button>
                              {c.isActive && (
                                <button className="btn btn-secondary text-xs px-8 py-4" onClick={() => sendLink(c)}>
                                  {c.activated ? 'Restablecer contraseña' : 'Reenviar activación'}
                                </button>
                              )}
                              <button className="btn btn-secondary text-xs px-8 py-4" onClick={() => toggleActive(c)}>
                                {c.isActive ? 'Desactivar' : 'Reactivar'}
                              </button>
                            </>
                          )}
                        </div>
                      </td>
                    </tr>
                  );
                })}
              </tbody>
            </table>
          )}

          <form onSubmit={create} className="card p-16" id="coordinator-create-form">
            <h4 className="text-sm font-bold mb-12">Nuevo coordinador</h4>
            <div className="grid-cols-2 gap-12 mb-12">
              <div>
                <label className="text-xs text-secondary font-bold block mb-4" htmlFor="coordinator-input-name">Nombre completo *</label>
                <input id="coordinator-input-name" className="input text-sm w-full" required value={form.name}
                  onChange={(e) => setForm({ ...form, name: e.target.value })} />
              </div>
              <div>
                <label className="text-xs text-secondary font-bold block mb-4" htmlFor="coordinator-input-email">Correo *</label>
                <input id="coordinator-input-email" type="email" className="input text-sm w-full" required value={form.email}
                  onChange={(e) => setForm({ ...form, email: e.target.value })} />
              </div>
            </div>
            <div className="text-xs text-secondary font-bold mb-8">Promociones que acompaña</div>
            <div className="mb-12">
              <CohortChecklist cohorts={cohorts} value={form.cohortIds}
                onChange={(cohortIds) => setForm({ ...form, cohortIds })} idPrefix="new-coordinator-cohort" />
            </div>
            <button type="submit" id="btn-create-coordinator" className="btn btn-primary text-sm" disabled={saving}>
              Crear y enviar invitación
            </button>
          </form>
        </div>
      </ModalDialog>
    </div>
  );
}
