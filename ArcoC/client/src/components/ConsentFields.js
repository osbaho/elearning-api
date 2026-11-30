'use client';

import Link from 'next/link';

/**
 * Casillas de la autorización (Fase 7), en el onboarding y en la renovación: los textos vienen
 * de GET /api/legal para que lo que el estudiante acepta coincida con la versión que se registra.
 *   consent  { terms, biometric, biometricNote }
 *   value    { acceptTerms, acceptBiometric }
 */
export default function ConsentFields({ consent, value, onChange }) {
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
      <label className="consent-option">
        <input
          type="checkbox"
          id="consent-biometric"
          className="habeas-checkbox"
          checked={value.acceptBiometric}
          onChange={(e) => onChange({ ...value, acceptBiometric: e.target.checked })}
        />
        <span>{consent.biometric}</span>
      </label>
      <p className="consent-note">{consent.biometricNote}</p>
      <p className="consent-links">
        Lee los <Link href="/terminos" target="_blank" rel="noopener noreferrer" id="consent-link-terms">Términos de uso</Link> y
        la <Link href="/privacidad" target="_blank" rel="noopener noreferrer" id="consent-link-privacy">Política de tratamiento de
        datos personales</Link> (se abren en otra pestaña).
      </p>
    </div>
  );
}
