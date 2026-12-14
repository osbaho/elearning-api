'use client';

import Link from 'next/link';
import { usePathname } from 'next/navigation';
import { useAuth } from '../../context/AuthContext';
import ProtectedRoute from '../../components/ProtectedRoute';
import NotificationsBell from '../../components/NotificationsBell';
import ConsentRenewalModal from '../../components/ConsentRenewalModal';
import SiteFooter from '../../components/SiteFooter';
import { isStaffUser } from '../../lib/roles';

export default function CourseLayout({ children }) {
  const { logout, user, checkSession } = useAuth();
  const pathname = usePathname();

  // El admin entra al curso en modo revisión (ve todo, nada se registra)
  const isAdmin = isStaffUser(user);
  // Fase 7: sin la autorización vigente de los datos, el curso queda detrás del aviso de renovación
  const needsConsent = !isAdmin && Boolean(user?.isOnboarded) && user?.consent?.upToDate === false;

  return (
    <ProtectedRoute allowAdminPreview>
      <header className={`modern-header ${isAdmin ? 'bg-admin-header' : ''}`}>
        <div className="header-inner">
          <Link href="/" className="header-logo">🏥 C-Arm Master</Link>
          <nav className="header-nav" aria-label="Navegación principal">
            <Link href="/">Inicio</Link>
            <Link href="/course" className={pathname === '/course' ? 'active' : ''}>Curso</Link>
            <Link href="/course/progreso" id="nav-my-progress" className={pathname === '/course/progreso' ? 'active' : ''}>Mi progreso</Link>
            <Link href="/course/ayuda" id="nav-faq" className={pathname === '/course/ayuda' ? 'active' : ''}>Ayuda</Link>
            {!isAdmin && user && <NotificationsBell />}
            <button onClick={logout} className="btn-logout" aria-label="Cerrar sesión">Cerrar sesión</button>
            {isAdmin ? (
              <Link href="/admin" id="nav-back-admin" className="nav-points">
                <span aria-hidden="true">⚙️</span> Volver al panel
              </Link>
            ) : (
              <Link href="/course/progreso#progress-points" id="nav-points-display" className="nav-points" title="Puntos de Reserva: ver el historial">
                {user?.reservePoints || 0} Pts<span className="sr-only"> de reserva: ver el historial</span>
              </Link>
            )}
          </nav>
        </div>
      </header>

      <main id="contenido" tabIndex={-1}>
        {children}
      </main>

      <SiteFooter supportHref="/course/ayuda" />

      {needsConsent && <ConsentRenewalModal status={user.consent} onAccepted={checkSession} onLogout={logout} videoCall={user.examModality === 'video_call'} />}
    </ProtectedRoute>
  );
}
