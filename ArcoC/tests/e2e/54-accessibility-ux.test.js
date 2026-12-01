import { test, expect } from '@playwright/test';
import { uniqueSuffix } from '../helpers/adminHelper.js';
import { performLogin } from '../helpers/loginHelper.js';
import { completeStep } from '../helpers/simulatorHelper.js';

// Accesibilidad y experiencia del estudiante (DOCUMENTATION.md, sección 2.1):
// zoom permitido, «Saltar al contenido», un solo <main>, contraseña visible a pedido,
// avance por módulo en la barra lateral y sin «Reportar un problema» en pasos bloqueados.

test.describe('Accesibilidad y experiencia de la plataforma', () => {
  test('La página permite ampliar y el primer Tab ofrece «Saltar al contenido»', async ({ page }) => {
    await page.goto('/login');

    const viewport = await page.locator('meta[name="viewport"]').getAttribute('content');
    expect(viewport).not.toMatch(/maximum-scale|user-scalable=no/i);

    await page.keyboard.press('Tab');
    const skip = page.locator('.skip-link');
    await expect(skip).toBeFocused();
    await expect(skip).toBeInViewport();

    await page.keyboard.press('Enter');
    await expect(page.locator('main#contenido')).toBeFocused();
  });

  test('Login: «Mostrar» deja ver la contraseña sin perder lo escrito', async ({ page }) => {
    await page.goto('/login');
    await page.fill('#password', 'Secreta2026');
    await expect(page.locator('#password')).toHaveAttribute('type', 'password');

    const toggle = page.getByRole('button', { name: 'Mostrar contraseña' });
    await toggle.click();
    await expect(page.locator('#password')).toHaveAttribute('type', 'text');
    await expect(page.locator('#password')).toHaveValue('Secreta2026');
    await expect(page.getByRole('button', { name: 'Ocultar contraseña' })).toHaveAttribute('aria-pressed', 'true');
  });

  test('Curso: avance por módulo en la barra lateral, un solo <main> y sin reportes en pasos bloqueados', async ({ page }) => {
    const email = `a11y_${uniqueSuffix()}@test.com`;
    await performLogin(page, email, 'A11yCurso2026!');
    await completeStep(page.request, 'm1_v1');
    await page.goto('/course');

    const module1 = page.locator('.sidebar-nav-btn', { hasText: 'Módulo 1' });
    await expect(module1).toHaveAttribute('aria-label', 'Módulo 1: 1 de 6 pasos completados');
    await expect(module1.locator('.sidebar-nav-meta')).toHaveText('1/6');
    await expect(module1).toHaveAttribute('aria-current', 'true');

    await expect(page.locator('main')).toHaveCount(1);

    // m1_s1 es el paso que sigue (disponible); m1_v2 sigue bloqueado
    await expect(page.locator('#step-m1_s1 [data-report-step]')).toHaveCount(1);
    await expect(page.locator('#step-m1_v2 [data-report-step]')).toHaveCount(0);
  });
});
