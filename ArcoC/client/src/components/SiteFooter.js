import Link from 'next/link';

/**
 * Pie de página común: aviso de uso educativo y enlaces a los documentos legales (Fase 7) y al
 * soporte. En el curso, «Soporte» lleva a la ayuda; fuera de él, al contacto de la página de inicio.
 */
export default function SiteFooter({ supportHref = '/#contact' }) {
  return (
    <footer className="modern-footer">
      <div className="footer-inner">
        <p>&copy; 2026 C-Arm Master Training Platform. Para uso educativo únicamente.</p>
        <nav className="footer-links" aria-label="Pie de página">
          <Link href="/privacidad" id="footer-privacy">Política de privacidad</Link>
          <Link href="/terminos" id="footer-terms">Términos de uso</Link>
          <Link href={supportHref} id="footer-support">Soporte</Link>
        </nav>
      </div>
    </footer>
  );
}
