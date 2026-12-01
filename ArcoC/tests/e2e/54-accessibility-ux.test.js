import { test, expect } from '@playwright/test';
import { ADMIN_PASSWORD, adminSession, uniqueSuffix } from '../helpers/adminHelper.js';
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
    // El nombre accesible contiene el texto visible (WCAG 2.5.3) y aclara el número para lectores de pantalla
    await expect(module1).toHaveAccessibleName('Módulo 1 1/6 pasos completados');
    await expect(module1.locator('.sidebar-nav-meta')).toContainText('1/6');
    await expect(module1).toHaveAttribute('aria-current', 'true');

    await expect(page.locator('main')).toHaveCount(1);

    // m1_s1 es el paso que sigue (disponible); m1_v2 sigue bloqueado
    await expect(page.locator('#step-m1_s1 [data-report-step]')).toHaveCount(1);
    await expect(page.locator('#step-m1_v2 [data-report-step]')).toHaveCount(0);
  });

  test('Modales: diálogo con nombre, foco atrapado, Escape cierra y el foco vuelve al botón', async ({ page }) => {
    const admin = await adminSession(); // fija la contraseña del admin para la prueba
    await admin.dispose();
    await page.addInitScript(() => localStorage.setItem('tour_completed_arco', 'true'));
    await performLogin(page, 'admin@admin.com', ADMIN_PASSWORD, false);
    await page.goto('/admin');

    const opener = page.locator('#btn-register-student-modal');
    await opener.click();
    const dialog = page.getByRole('dialog', { name: /Matricular Estudiante/ });
    await expect(dialog).toBeVisible();
    await expect(dialog).toHaveAttribute('aria-modal', 'true');
    // El foco entra al primer campo del formulario
    await expect(page.locator('#reg-input-name')).toBeFocused();

    // 40 Tab y 40 Shift+Tab: el foco nunca sale del modal
    for (const key of ['Tab', 'Shift+Tab']) {
      for (let i = 0; i < 40; i++) {
        await page.keyboard.press(key);
        expect(await dialog.evaluate((node) => node.contains(document.activeElement))).toBe(true);
      }
    }

    await page.keyboard.press('Escape');
    await expect(dialog).toHaveCount(0);
    await expect(opener).toBeFocused();

    // Un modal sin campos (bitácora): el foco va a la caja y Escape también lo cierra
    await page.click('#btn-open-admin-actions');
    const actions = page.getByRole('dialog', { name: /Bitácora de acciones/ });
    await expect(actions).toBeVisible();
    expect(await actions.evaluate((node) => node.contains(document.activeElement))).toBe(true);
    await page.keyboard.press('Escape');
    await expect(actions).toHaveCount(0);
    await expect(page.locator('#btn-open-admin-actions')).toBeFocused();
  });

  test('Panel del admin: buscador de promociones y botones con estado (aria-pressed)', async ({ page }) => {
    const admin = await adminSession();
    // Suficientes promociones para que aparezca el buscador (umbral: más de 10)
    const tag = uniqueSuffix();
    for (let i = 0; i < 11; i++) await admin.post('/admin/cohorts', { name: `Buscador ${tag} ${i}` });
    await admin.dispose();
    await performLogin(page, 'admin@admin.com', ADMIN_PASSWORD, false);
    await page.goto('/admin');

    const search = page.locator('#input-cohort-search');
    await expect(search).toBeVisible();
    await search.fill(`Buscador ${tag} 7`);
    await expect(page.locator('.cohort-pill', { hasText: `Buscador ${tag} 7` })).toBeVisible();
    await expect(page.locator('.cohort-pill', { hasText: `Buscador ${tag} 3` })).toHaveCount(0);

    // Elegir una promoción la deja marcada y visible aunque cambie la búsqueda
    await page.locator('.cohort-pill', { hasText: `Buscador ${tag} 7` }).click();
    await expect(page.locator('.cohort-pill', { hasText: `Buscador ${tag} 7` })).toHaveAttribute('aria-pressed', 'true');
    await search.fill('sin-coincidencias-xyz');
    await expect(page.locator('.cohort-pill', { hasText: `Buscador ${tag} 7` })).toBeVisible();
    await expect(page.locator('#pill-cohort-all')).toHaveAttribute('aria-pressed', 'false');
  });
});

