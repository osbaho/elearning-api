import { test, expect } from '@playwright/test';
import { API, adminSession, newApiContext, uniqueSuffix } from '../helpers/adminHelper.js';

/**
 * Página pública de verificación de constancias (/verificar/CARM-…), la que abre el QR. No pide
 * sesión, muestra la constancia sin la nota y explica cuando el código no es válido.
 */
test.describe('Página pública de verificación', () => {
  test('Muestra una constancia válida sin sesión y sin la nota', async ({ page }) => {
    const ctx = await newApiContext();
    const admin = await adminSession();
    try {
      const email = `verifica_${uniqueSuffix()}@test.com`;
      const { studentId } = await (await ctx.post(`${API}/test-reset`, {
        data: { email, name: 'Dra. Verificable Pública', complete_course: true, pass_exam: true, exam_score: 97, id_number: '1098765432' },
      })).json();
      const code = (await (await admin.get(`/admin/students/${studentId}/detail`)).json()).exam.certificateCode;

      await page.goto(`/verificar/${code}`);
      const result = page.locator('#verify-result');
      await expect(result).toHaveAttribute('data-status', 'valid', { timeout: 15000 });
      await expect(page.locator('#verify-name')).toHaveText('Dra. Verificable Pública');
      await expect(page.locator('#verify-id')).toContainText('5432');
      await expect(page.locator('#verify-id')).not.toContainText('1098765432');
      await expect(page.locator('#verify-code')).toHaveText(code);
      // Sin la nota del examen (ningún porcentaje)
      await expect(result).not.toContainText('%');
      await expect(result).toContainText('Resolución 1811 de 2025');

      // El código se puede escribir en minúsculas
      await page.goto(`/verificar/${code.toLowerCase()}`);
      await expect(page.locator('#verify-result')).toHaveAttribute('data-status', 'valid', { timeout: 15000 });
    } finally {
      await ctx.dispose();
      await admin.dispose();
    }
  });

  test('Código mal formado, inexistente y búsqueda desde el formulario', async ({ page }) => {
    await page.goto('/verificar/hola');
    await expect(page.locator('#verify-result')).toHaveAttribute('data-status', 'invalid', { timeout: 15000 });
    // Un «%» mal formado en la dirección no produce un error del servidor
    const malformed = await page.goto('/verificar/%E0%A4%A');
    expect(malformed.status()).toBeLessThan(500);

    await page.goto('/verificar');
    await expect(page.locator('#verify-result')).toHaveCount(0);
    await page.fill('#verify-code-input', 'carm-000000000000');
    await page.click('#verify-submit');
    await page.waitForURL('**/verificar/CARM-000000000000');
    await expect(page.locator('#verify-result')).toHaveAttribute('data-status', 'not_found', { timeout: 15000 });
  });
});
