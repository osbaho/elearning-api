import Link from 'next/link';
import SiteFooter from './SiteFooter';

/** Marco de las páginas públicas de acceso (activar cuenta, recuperar contraseña). */
export default function PublicShell({ children }) {
  return (
    <>
      <header className="modern-header">
        <div className="header-inner">
          <Link href="/" className="header-logo">🏥 C-Arm Master</Link>
          <nav className="header-nav" aria-label="Navegación principal">
            <Link href="/">Inicio</Link>
            <Link href="/login">Iniciar sesión</Link>
          </nav>
        </div>
      </header>

      <main id="contenido" tabIndex={-1} className="login-main">
        <div className="login-card">{children}</div>
      </main>

      <SiteFooter />
    </>
  );
}
