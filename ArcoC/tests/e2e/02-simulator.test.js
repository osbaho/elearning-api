import { test, expect } from '@playwright/test';
import { performLogin } from '../helpers/loginHelper.js';
import { API_ORIGIN } from '../helpers/urls.js';

test('Simulator points update correctly', async ({ page }) => {
  await performLogin(page);
  // El minijuego m1_s1 exige haber completado el video previo
  await page.request.post(`${API_ORIGIN}/api/progress/m1_v1`);

  // Aislar la prueba del build WebGL real (si existe): la vista usa el modo sin build
  await page.route('**/webgl/**', route => route.abort());
  await page.goto('/course/practice/m1_s1');

  // Check points initialization
  const sessionPointsLocator = page.locator('#session-points');
  await expect(sessionPointsLocator).toBeVisible({ timeout: 5000 });
  await expect(sessionPointsLocator).toHaveText('+0');

  // Partida perfecta simulada (mismo resultado que reportaría Unity) → la API otorga 10 pts
  const [response] = await Promise.all([
    page.waitForResponse(res => res.url().includes('/simulator/attempts/') && res.url().endsWith('/result') && res.status() === 200, { timeout: 5000 }),
    page.click('button:has-text("Simular partida perfecta")')
  ]);
  const body = await response.json();
  expect(body.tier).toBe('perfect');
  expect(body.pointsAwarded).toBe(10);

  // Check updated points
  await expect(sessionPointsLocator).toHaveText('+10');
});

test('Las imágenes del atlas se cargan con la sesión y se amplían', async ({ page }) => {
  await performLogin(page);
  await page.request.post(`${API_ORIGIN}/api/progress/m1_v1`);
  await page.route('**/webgl/**', route => route.abort());
  await page.goto('/course/practice/m1_s1');

  // next/image sin optimizar: el navegador pide la imagen con la cookie de sesión (proxy.js)
  const first = page.locator('.atlas-card img').first();
  await expect(first).toBeVisible({ timeout: 10000 });
  await expect.poll(() => first.evaluate((img) => img.complete && img.naturalWidth), { timeout: 10000 }).toBeGreaterThan(0);
  expect(await first.getAttribute('src')).toMatch(/^\/images\//);

  // Al hacer clic se abre ampliada
  await page.locator('.atlas-card').first().click();
  const zoomed = page.locator('img[src^="/images/"]').last();
  await expect.poll(() => zoomed.evaluate((img) => img.complete && img.naturalWidth), { timeout: 10000 }).toBeGreaterThan(0);
});

test('El atlas presenta sus imágenes como ilustrativas, no como casos reales de la AO (L-11)', async ({ page }) => {
  await performLogin(page);
  await page.request.post(`${API_ORIGIN}/api/progress/m1_v1`);
  await page.route('**/webgl/**', route => route.abort());
  await page.goto('/course/practice/m1_s1');
  await expect(page.locator('#atlas-badge')).toHaveText('Imágenes ilustrativas', { timeout: 10000 });
  const body = page.locator('body');
  await expect(body).toContainText('creadas para el curso con inteligencia artificial');
  await expect(body).not.toContainText('Casos Reales AO Trauma');
  await expect(body).not.toContainText('oficiales de la AO Foundation');
});
