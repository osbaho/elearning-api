import Link from 'next/link';
import FooterController from './FooterController';

/**
 * Pie de página común: qué es el curso, enlaces del curso, documentos legales (Fase 7) y soporte, y
 * el responsable (LEGAL_ENTITY_NAME, si está configurado). En el curso, «Soporte» lleva a la ayuda;
 * fuera de él, al contacto de la portada.
 */
export default function SiteFooter({ supportHref = '/#instituciones' }) {
  const year = new Date().getFullYear();
  return (
    <footer className="modern-footer">
      <div className="footer-inner footer-grid">
        <div className="footer-brand">
          <p className="footer-logo">🏥 C-Arm Master</p>
          <p className="footer-about">
            Curso virtual de manejo del arco en C para el equipo quirúrgico, con videos, minijuegos y examen
            supervisado.
          </p>
          <FooterController />
        </div>
        <nav className="footer-col" aria-label="Curso">
          <p className="footer-heading">Curso</p>
          <Link href="/#como-funciona">Cómo funciona</Link>
          <Link href="/#modulos">Módulos</Link>
          <Link href="/login">Iniciar sesión</Link>
        </nav>
        <nav className="footer-col footer-links" aria-label="Pie de página">
          <p className="footer-heading">Ayuda y legal</p>
          <Link href={supportHref} id="footer-support">Soporte</Link>
          <Link href="/privacidad" id="footer-privacy">Política de privacidad</Link>
          <Link href="/terminos" id="footer-terms">Términos de uso</Link>
        </nav>
      </div>
      <div className="footer-inner footer-bottom">
        <p>&copy; {year} C-Arm Master. Contenido educativo: no reemplaza la práctica supervisada en sala.</p>
      </div>
    </footer>
  );
}
