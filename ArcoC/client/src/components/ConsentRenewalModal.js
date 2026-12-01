'use client';

import { useState } from 'react';
import { createPortal } from 'react-dom';
import { apiRequest } from '../lib/api';
import { useLegalInfo } from '../lib/legal';
import ConsentFields from './ConsentFields';

/**
 * Renovación de la autorización (Fase 7): si el estudiante no aceptó la versión vigente de los
 * documentos (cambió la versión, o se registró antes de que se guardara la autorización), el curso
 * queda detrás de este aviso hasta que la acepte. También puede cerrar sesión.
 *   status  user.consent ({ requiredVersion, acceptedVersion, ... })
 */
export default function ConsentRenewalModal({ status, onAccepted, onLogout, videoCall = false }) {
  const { info, error, reload } = useLegalInfo();
  const [value, setValue] = useState({ acceptTerms: false, acceptBiometric: false });
  const [saving, setSaving] = useState(false);
  const [message, setMessage] = useState(null);

  const accept = async () => {
    setSaving(true);
    setMessage(null);
    const res = await apiRequest('/student/consent', {
      method: 'POST',
      // Por videollamada no se autoriza el dato biométrico
      body: { accept_terms: value.acceptTerms, accept_biometric: videoCall ? false : value.acceptBiometric, legal_version: info.version },
    });
    if (res.ok) {
      await onAccepted();
      return;
    }
    setSaving(false);
    setMessage(res.error);
    if (res.data?.code === 'LEGAL_VERSION_OUTDATED') {
      setValue({ acceptTerms: false, acceptBiometric: false });
      reload();
    }
  };

  const ready = Boolean(info) && value.acceptTerms && (videoCall || value.acceptBiometric) && !saving;

  return createPortal(
    <div className="modal-backdrop">
      <div
        className="modal-dialog modal-dialog-large"
        id="consent-renewal"
        role="dialog"
        aria-modal="true"
        aria-labelledby="consent-renewal-title"
      >
        <div className="modal-header">
          <div>
            <h3 className="title-sm m-0 text-cyan" id="consent-renewal-title">
              {status.acceptedVersion ? '📄 Actualizamos los términos y la política de datos' : '📄 Autoriza el tratamiento de tus datos'}
            </h3>
            <div className="text-xs text-secondary mt-4">
              {status.acceptedVersion
                ? `Aceptaste la versión ${status.acceptedVersion}. Para seguir usando la plataforma, lee la versión vigente y acéptala.`
                : videoCall
                  ? 'Para seguir usando la plataforma necesitamos que aceptes los términos de uso y la política de tratamiento de datos.'
                  : 'Para seguir usando la plataforma necesitamos que aceptes los términos de uso, la política de tratamiento de datos y la autorización del dato biométrico.'}
            </div>
          </div>
        </div>
        <div className="modal-body">
          {error && <div className="text-red text-sm">No pudimos cargar los términos: {error}</div>}
          {!info && !error && <div className="text-secondary text-sm">Cargando los términos…</div>}
          {info && <ConsentFields consent={info.consent} value={value} onChange={setValue} mode={videoCall ? 'video_call' : 'biometric'} />}
          {message && <div className="text-red text-xs mt-8" id="consent-renewal-error">{message}</div>}
        </div>
        <div className="modal-footer flex gap-8 justify-end">
          <button className="btn btn-secondary text-sm" onClick={onLogout} id="btn-consent-logout">Cerrar sesión</button>
          <button className="btn btn-primary text-sm" disabled={!ready} onClick={accept} id="btn-consent-accept">
            {saving ? 'Guardando...' : 'Aceptar y continuar'}
          </button>
        </div>
      </div>
    </div>,
    document.body
  );
}
