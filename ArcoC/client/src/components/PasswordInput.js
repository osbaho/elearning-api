'use client';

import { useState } from 'react';

/**
 * Campo de contraseña con el botón «Mostrar / Ocultar».
 * Recibe las mismas props que un <input> (id, value, onChange, autoComplete, aria-describedby…).
 */
export default function PasswordInput({ className = 'form-input', ...inputProps }) {
  const [visible, setVisible] = useState(false);

  return (
    <div className="password-field">
      <input {...inputProps} className={className} type={visible ? 'text' : 'password'} />
      <button
        type="button"
        className="password-toggle"
        onClick={() => setVisible((v) => !v)}
        aria-pressed={visible}
        aria-controls={inputProps.id}
        aria-label={visible ? 'Ocultar contraseña' : 'Mostrar contraseña'}
      >
        {visible ? 'Ocultar' : 'Mostrar'}
      </button>
    </div>
  );
}
