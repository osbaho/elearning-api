import { test, expect } from '@playwright/test';
import { performLogin } from '../helpers/loginHelper.js';

test('Course loads correctly after login', async ({ page }) => {
  await performLogin(page);
  
  // Verify we are on the course page
  await expect(page).toHaveURL(/.*course/);
  await expect(page).toHaveTitle(/C-Arm Master/);

  // Check navbar points display
  const pointsLocator = page.locator('#nav-points-display');
  await expect(pointsLocator).toBeVisible();
  await expect(pointsLocator).toContainText(/pts/i);
});

test('Landing page is public', async ({ page }) => {
  await page.goto('/');
  await expect(page).toHaveTitle(/C-Arm Master/);
  await expect(page.locator('h1')).toContainText('arco en C');

  // Arco en C en 3D: los deslizadores mueven el dibujo y lo dicen en su descripción
  const scene = page.locator('.carm-canvas');
  await expect(scene).toBeVisible();
  await page.getByLabel('Órbita', { exact: true }).fill('45');
  await page.getByLabel('Angulación', { exact: true }).fill('-30');
  await expect(scene).toHaveAttribute('aria-label', /órbita \+45° y angulación −30°/);

  // Explica el curso: los pasos en orden y los 5 módulos con sus videos y minijuegos
  await expect(page.locator('.landing-step')).toHaveCount(6);
  await expect(page.locator('.landing-module')).toHaveCount(5);
  const firstModule = page.locator('.landing-module').first();
  await firstModule.locator('summary').click();
  await expect(firstModule).toContainText('Sala Segura');

  // Pie de página en columnas, con los enlaces legales
  await expect(page.locator('#footer-privacy')).toHaveAttribute('href', '/privacidad');
  await expect(page.locator('#footer-support')).toHaveAttribute('href', '/#instituciones');
});
