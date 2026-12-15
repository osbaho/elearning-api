'use client';

import { useCallback, useEffect, useState } from 'react';
import { apiRequest, formatDateTime } from '../../../lib/api';
import ModalDialog from '../../../components/ModalDialog';

const EMPTY_FORM = { name: '', email: '', currentPassword: '' };

/**
 * Administradores: otras cuentas con el panel completo (por ejemplo, quien va a reemplazar al
 * administrador actual). Crear una pide la contraseña de quien la crea, y nadie puede desactivar
 * su propia cuenta, así que siempre queda un administrador activo (server/routes/adminAdministrators.js).
 */
export default function AdministratorsModal({ onClose, addToast }) {
  const [administrators, setAdministrators] = useState(null);
  const [form, setForm] = useState(EMPTY_FORM);
  const [saving, setSaving] = useState(false);
  const [editing, setEditing] = useState(null); // { id, name, email }
  const [lastLink, setLastLink] = useState(null); // { name, url }

  const load = useCallback(() => apiRequest('/admin/administrators').then((res) => {
    if (res.ok) setAdministrators(res.data.administrators);
    else addToast(res.error, 'error');
  }), [addToast]);

  useEffect(() => { load(); }, [load]);

  const create = async (e) => {
    e.preventDefault();
    setSaving(true);
    const res = await apiRequest('/admin/administrators', { method: 'POST', body: form });
    setSaving(false);
    // La contraseña de confirmación no se guarda en el formulario después de enviarla
    if (!res.ok) {
      setForm((f) => ({ ...f, currentPassword: '' }));
      return addToast(res.error, 'error');
    }
    addToast(`Administrador ${res.data.administrator.name} creado: le enviamos el enlace para activar su cuenta.`, 'success');
    setLastLink({ name: res.data.administrator.name, url: res.data.activationUrl });
    setForm(EMPTY_FORM);
    load();
  };

  const saveEdit = async () => {
    setSaving(true);
    const res = await apiRequest(`/admin/administrators/${editing.id}`, {
      method: 'PATCH',
      body: { name: editing.name, email: editing.email },
    });
    setSaving(false);
    if (!res.ok) return addToast(res.error, 'error');
    addToast(res.data.unchanged ? 'Sin cambios.' : `Administrador ${res.data.administrator.name} actualizado.`, 'success');
    setEditing(null);
    load();
  };

  const toggleActive = async (a) => {
    let body = {};
    if (a.isActive) {
      const reason = window.prompt(`Motivo para desactivar la cuenta de ${a.name}:`);
      if (!reason) return;
      body = { reason };
    }
    const res = await apiRequest(`/admin/administrators/${a.id}/${a.isActive ? 'deactivate' : 'reactivate'}`, { method: 'POST', body });
    if (!res.ok) return addToast(res.error, 'error');
    addToast(res.data.message, 'success');
    load();
  };

  const sendLink = async (a) => {
    const res = await apiRequest(`/admin/administrators/${a.id}/access-link`, { method: 'POST', body: {} });
    if (!res.ok) return addToast(res.error, 'error');
    addToast(res.data.purpose === 'activation' ? 'Enviamos un nuevo enlace de activación.' : 'Enviamos un enlace para restablecer la contraseña.', 'success');
    setLastLink({ name: a.name, url: res.data.url });
  };

  return (
    <div className="modal-backdrop" onClick={onClose}>
      <ModalDialog className="modal-dialog modal-dialog-large" id="administrators-modal" onClose={onClose}>
        <div className="modal-header">
          <div>
            <h3 className="title-sm m-0 text-cyan">🛡️ Administradores</h3>
            <div className="text-xs text-secondary mt-4">
              Cuentas con el panel completo: todas las promociones, coordinadores, plantillas, bitácoras y cierre de promociones.
              Crea una solo para quien vaya a administrar el curso. Para el personal de una institución usa «Coordinadores».
            </div>
          </div>
          <button className="btn btn-secondary text-xs px-8 py-4" onClick={onClose}>✕</button>
        </div>

        <div className="modal-body overflow-auto" tabIndex={0}>
          {lastLink && (
            <div className="card p-12 mb-16" id="administrator-link-banner">
              <div className="text-xs text-secondary mb-8">
                Enlace de acceso de {lastLink.name} (personal y de un solo uso; también va en su correo). Quien lo abra controla la cuenta:
                no lo compartas con nadie más.
              </div>
              <input id="administrator-access-url" className="input text-xs w-full" readOnly value={lastLink.url}
                onFocus={(e) => e.target.select()} />
            </div>
          )}

          {administrators === null ? (
            <div className="text-sm text-secondary">Cargando…</div>
          ) : (
            <table className="admin-table text-xs mb-20" id="administrators-table">
              <thead>
                <tr>
                  <th scope="col">Administrador</th>
                  <th scope="col">Cuenta</th>
                  <th scope="col" className="text-center">Acciones</th>
                </tr>
              </thead>
              <tbody>
                {administrators.map((a) => {
                  const isEditing = editing?.id === a.id;
                  return (
                    <tr key={a.id} data-administrator-email={a.email}>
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
                            <strong>{a.name}</strong>{a.isSelf && <span className="text-muted"> (tú)</span>}
                            <div className="text-muted">{a.email}</div>
                          </>
                        )}
                      </td>
                      <td>
                        {!a.isActive ? <span className="text-red">Desactivada</span>
                          : a.activated ? <span className="text-green">Activa</span>
                            : <span className="text-amber">Pendiente de activación</span>}
                        {a.lastLoginAt && <div className="text-muted">Último ingreso: {formatDateTime(a.lastLoginAt)}</div>}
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
                                onClick={() => setEditing({ id: a.id, name: a.name, email: a.email })}>
                                Editar
                              </button>
                              {!a.isSelf && a.isActive && (
                                <button className="btn btn-secondary text-xs px-8 py-4" onClick={() => sendLink(a)}>
                                  {a.activated ? 'Restablecer contraseña' : 'Reenviar activación'}
                                </button>
                              )}
                              {!a.isSelf && (
                                <button className="btn btn-secondary text-xs px-8 py-4" onClick={() => toggleActive(a)}>
                                  {a.isActive ? 'Desactivar' : 'Reactivar'}
                                </button>
                              )}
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

          <form onSubmit={create} className="card p-16" id="administrator-create-form">
            <h4 className="text-sm font-bold mb-12">Nuevo administrador</h4>
            <div className="grid-cols-2 gap-12 mb-12">
              <div>
                <label className="text-xs text-secondary font-bold block mb-4" htmlFor="administrator-input-name">Nombre completo *</label>
                <input id="administrator-input-name" className="input text-sm w-full" required value={form.name}
                  onChange={(e) => setForm({ ...form, name: e.target.value })} />
              </div>
              <div>
                <label className="text-xs text-secondary font-bold block mb-4" htmlFor="administrator-input-email">Correo *</label>
                <input id="administrator-input-email" type="email" className="input text-sm w-full" required value={form.email}
                  onChange={(e) => setForm({ ...form, email: e.target.value })} />
              </div>
            </div>
            <div className="mb-12">
              <label className="text-xs text-secondary font-bold block mb-4" htmlFor="administrator-input-password">
                Tu contraseña (para confirmar) *
              </label>
              <input id="administrator-input-password" type="password" autoComplete="current-password" className="input text-sm w-full"
                required value={form.currentPassword} onChange={(e) => setForm({ ...form, currentPassword: e.target.value })} />
            </div>
            <button type="submit" id="btn-create-administrator" className="btn btn-primary text-sm" disabled={saving}>
              Crear y enviar invitación
            </button>
          </form>
        </div>
      </ModalDialog>
    </div>
  );
}
