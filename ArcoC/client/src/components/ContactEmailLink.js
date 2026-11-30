'use client';

import { useLegalInfo } from '../lib/legal';

/**
 * Correo de contacto del responsable (LEGAL_CONTACT_EMAIL en el servidor, vía GET /api/legal).
 * Sin configurar no se muestra: la preparación del lanzamiento lo advierte.
 */
export default function ContactEmailLink({ className = 'btn btn-secondary' }) {
  const { info } = useLegalInfo();
  const email = info?.contact?.email;
  if (!email) return null;
  return <a href={`mailto:${email}`} className={className} id="contact-email">📧 {email}</a>;
}
