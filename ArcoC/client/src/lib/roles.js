/**
 * Roles de la cuenta. El personal del curso (administrador y coordinador) entra al panel y
 * recorre el curso en modo revisión; el coordinador solo ve sus promociones
 * (server/services/staffScope.js).
 */
export const isStaffUser = (user) => user?.role === 'admin' || user?.role === 'coordinator';
