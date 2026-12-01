'use client';

import Link from 'next/link';

/**
 * Casillas de la autorización (Fase 7), en el onboarding y en la renovación: los textos vienen
 * de GET /api/legal para que lo que el estudiante acepta coincida con la versión que se registra.
 *   consent  { terms, biometric, biometricNote, videoCall, videoCallNote }
 *   value    { acceptTerms, acceptBiometric, chooseVideoCall }
 *   mode     'choose'     (onboarding): elegir verificación facial o videollamada (sin dato biométrico)
 *            'biometric'  (renovación con verificación facial): autorizar el dato biométrico
 *            'video_call' (renovación por videollamada): sin dato biométrico
 */
export default function ConsentFields({ consent, value, onChange, mode = 'choose' }) {
  const choose = mode === 'choose';
  return (
    <div className="consent-fields" id="consent-fields">
      <label className="consent-option">
        <input
          type="checkbox"
          id="consent-terms"
          className="habeas-checkbox"
          checked={value.acceptTerms}
          onChange={(e) => onChange({ ...value, acceptTerms: e.target.checked })}
        />
        <span>{consent.terms}</span>
      </label>
      {mode !== 'video_call' && (
        <label className="consent-option">
          <input
            type={choose ? 'radio' : 'checkbox'}
            name="exam-modality"
            id="consent-biometric"
            className="habeas-checkbox"
            checked={value.acceptBiometric}
            onChange={(e) => onChange({ ...value, acceptBiometric: e.target.checked, chooseVideoCall: false })}
          />
          <span>{consent.biometric}</span>
        </label>
      )}
      {choose && consent.videoCall && (
        <label className="consent-option">
          <input
            type="radio"
            name="exam-modality"
            id="consent-video-call"
            className="habeas-checkbox"
            checked={Boolean(value.chooseVideoCall)}
            onChange={(e) => onChange({ ...value, chooseVideoCall: e.target.checked, acceptBiometric: false })}
          />
          <span>{consent.videoCall}</span>
        </label>
      )}
      <p className="consent-note">{consent.biometricNote}</p>
      {(choose || mode === 'video_call') && consent.videoCallNote && (
        <p className="consent-note" id="consent-video-call-note">{consent.videoCallNote}</p>
      )}
      <p className="consent-links">
        Lee los <Link href="/terminos" target="_blank" rel="noopener noreferrer" id="consent-link-terms">Términos de uso</Link> y
        la <Link href="/privacidad" target="_blank" rel="noopener noreferrer" id="consent-link-privacy">Política de tratamiento de
        datos personales</Link> (se abren en otra pestaña).
      </p>
    </div>
  );
}
