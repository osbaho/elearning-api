import { adminSession } from './adminHelper.js';
import { API_ORIGIN } from './urls.js';

/**
 * Registra como coordinador una práctica presencial aprobada en el simulador de VR para el
 * estudiante con sesión en `page` (sin ella no hay certificado).
 */
export async function recordApprovedPractical(page) {
  const me = await (await page.request.get(`${API_ORIGIN}/api/student/me`)).json();
  const admin = await adminSession();
  try {
    const res = await admin.post(`/admin/students/${me.id}/practical`, {
      result: 'approved', assessedOn: new Date().toISOString().slice(0, 10), auditor: 'Auditor E2E',
    });
    if (res.status() !== 201) throw new Error(`No se pudo registrar la práctica: ${res.status()} ${await res.text()}`);
  } finally {
    await admin.dispose();
  }
}
