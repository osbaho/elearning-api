import Link from 'next/link';
import LegalDocumentView from './LegalDocumentView';
import SiteFooter from './SiteFooter';

/** Marco de las páginas públicas /privacidad y /terminos (Fase 7). */
export default function LegalPage({ kind }) {
  return (
    <>
      <header className="modern-header">
        <div className="header-inner">
          <Link href="/" className="header-logo">🏥 C-Arm Master</Link>
          <nav className="header-nav" aria-label="Navegación principal">
            <Link href="/">Inicio</Link>
            <Link href="/course">Curso</Link>
          </nav>
        </div>
      </header>

      <main id="contenido" tabIndex={-1} className="container section-narrow py-course legal-main">
        <LegalDocumentView kind={kind} />
      </main>

      <SiteFooter />
    </>
  );
}
