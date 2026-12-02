import fs from 'node:fs';
import path from 'node:path';
import { test, expect } from '@playwright/test';
import AxeBuilder from '@axe-core/playwright';
import { ADMIN_PASSWORD, adminSession, enrollStudent, uniqueSuffix } from '../helpers/adminHelper.js';
import { performLogin } from '../helpers/loginHelper.js';
import { completeStep } from '../helpers/simulatorHelper.js';
import { API_ORIGIN } from '../helpers/urls.js';

// Recorrido automático de la plataforma con axe-core (WCAG 2.2 A/AA), como visitante, estudiante y admin,
// en escritorio y en móvil (DOCUMENTATION.md, sección 2.1). Cada pantalla y cada modal se analiza abierto.
// Deja el detalle en test-results/axe/ y capturas en tests/screenshots/ux-audit/ (ambos ignorados por git).

const WCAG_TAGS = ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa'];
const REPORT_DIR = path.join('test-results', 'axe');
const SHOTS_DIR = path.join('tests', 'screenshots', 'ux-audit');
const VIEWPORTS = { escritorio: { width: 1366, height: 860 }, movil: { width: 390, height: 844 } };

function slug(text) {
  return text.normalize('NFD').replace(/[̀-ͯ]/g, '').replace(/[^a-zA-Z0-9]+/g, '-').replace(/^-|-$/g, '').toLowerCase();
}

/** Analiza la página tal como está y guarda la captura; devuelve las violaciones resumidas. */
async function audit(page, name, viewport) {
  await page.waitForLoadState('networkidle').catch(() => {});
  const results = await new AxeBuilder({ page })
    .withTags(WCAG_TAGS)
    // El indicador de Next.js solo existe en desarrollo
    .exclude('nextjs-portal')
    .analyze();
  const file = `${slug(name)}-${viewport}`;
  fs.mkdirSync(SHOTS_DIR, { recursive: true });
  await page.screenshot({ path: path.join(SHOTS_DIR, `${file}.png`), fullPage: true });
  // Lo que se ve sin desplazarse: es lo primero que juzga quien usa la pantalla
  await page.screenshot({ path: path.join(SHOTS_DIR, `${file}-vista.png`) });
  return results.violations.map((v) => ({
    page: name,
    viewport,
    rule: v.id,
    impact: v.impact,
    help: v.help,
    targets: v.nodes.slice(0, 8).map((n) => n.target.join(' ')),
    detail: v.nodes[0]?.failureSummary?.split('\n').slice(0, 3).join(' | '),
  }));
}

/** Recorre los pasos en los dos tamaños de pantalla y falla con el detalle de todo lo encontrado. */
async function walk(browser, label, setup, steps) {
  const violations = [];
  const consoleErrors = [];
  for (const [viewport, size] of Object.entries(VIEWPORTS)) {
    const context = await browser.newContext({ viewport: size });
    // Sin el recorrido guiado del curso (tiene su propia revisión en el paso «Curso: recorrido guiado»)
    // Solo en el documento principal: los iframes de vista previa de correos van aislados (sandbox) y no tienen localStorage
    await context.addInitScript(() => {
      if (window.top === window) localStorage.setItem('tour_completed_arco', 'true');
    });
    const page = await context.newPage();
    page.on('console', (msg) => {
      // Un 401 de /api/me en una página pública es la comprobación de sesión, no un error
      const text = msg.text();
      if (msg.type() !== 'error') return;
      // Esperados: la comprobación de sesión (401) en páginas públicas, el 404 de la página inexistente
      // y las descargas del build WebGL que la prueba corta a propósito (route.abort)
      if (/status of 401/.test(text)) return;
      // El iframe de vista previa de correos va aislado (sandbox sin scripts): Chromium avisa al bloquear el script
      // de inicialización que Playwright inyecta en cada marco. Es la protección funcionando, no un error de la página.
      if (/Blocked script execution in 'about:srcdoc'/.test(text)) return;
      if (/status of 404/.test(text) && /\/no-existe$/.test(page.url())) return;
      // Los videos no se versionan (DOCUMENTATION.md: «Sin Git LFS»): en CI no existen y el reproductor
      // recibe 404. Es la falta del archivo en el entorno, no un error de la página
      if (/status of 404/.test(text) && /\/videos\/.+\.mp4$/.test(msg.location()?.url || '')) return;
      if (/net::ERR_FAILED/.test(text) && /\/course\/practice\//.test(page.url())) return;
      // «Failed to load resource» no dice cuál: se agrega la URL del recurso
      const resource = msg.location()?.url;
      consoleErrors.push(`${viewport} ${page.url()}: ${text}${resource && resource !== page.url() ? ` [${resource}]` : ''}`);
    });
    page.on('pageerror', (err) => consoleErrors.push(`${viewport} ${page.url()}: ${err.message}`));
    await setup(page);
    for (const [name, action] of steps) {
      await test.step(`${name} (${viewport})`, async () => {
        await action(page);
        violations.push(...await audit(page, name, viewport));
      });
    }
    await context.close();
  }
  fs.mkdirSync(REPORT_DIR, { recursive: true });
  fs.writeFileSync(path.join(REPORT_DIR, `${slug(label)}.json`), JSON.stringify({ violations, consoleErrors }, null, 2));
  expect(violations, `Violaciones WCAG en «${label}»`).toEqual([]);
  expect(consoleErrors, `Errores de consola en «${label}»`).toEqual([]);
}

/** Abre un modal con su botón, lo analiza y lo cierra con Escape. */
function modal(name, openSelector, readySelector = '[role="dialog"]') {
  return [name, async (page) => {
    await page.click(openSelector);
    await expect(page.locator(readySelector).first()).toBeVisible({ timeout: 15000 });
  }];
}

async function closeModal(page) {
  await page.keyboard.press('Escape');
  await expect(page.locator('[role="dialog"]')).toHaveCount(0, { timeout: 5000 }).catch(() => {});
}

test.describe('Accesibilidad automática con axe-core (WCAG 2.2 AA)', () => {
  test.describe.configure({ timeout: 300000 });

  test('Páginas públicas', async ({ browser }) => {
    await walk(browser, 'publicas', async () => {}, [
      ['Portada', (p) => p.goto('/')],
      ['Login', (p) => p.goto('/login')],
      ['Login con error', async (p) => {
        await p.goto('/login');
        await p.fill('#email', `nadie_${uniqueSuffix()}@test.com`);
        await p.fill('#password', 'NoExiste2026');
        await p.click('button[type="submit"]');
        await expect(p.locator('#login-error')).toBeVisible();
      }],
      ['Recuperar acceso', (p) => p.goto('/recuperar')],
      ['Activar sin enlace', (p) => p.goto('/activar')],
      ['Restablecer sin enlace', (p) => p.goto('/restablecer')],
      ['Verificar constancia', (p) => p.goto('/verificar')],
      ['Verificar código inexistente', (p) => p.goto('/verificar/CARM-NOEXISTE0000')],
      ['Privacidad', (p) => p.goto('/privacidad')],
      ['Términos', (p) => p.goto('/terminos')],
      ['Página inexistente', (p) => p.goto('/no-existe')],
    ]);
  });

  test('Estudiante: onboarding', async ({ browser }) => {
    await walk(browser, 'onboarding', async () => {}, [
      ['Onboarding', async (p) => {
        const email = `axe_onb_${uniqueSuffix()}@test.com`;
        await p.context().clearCookies();
        await p.request.post(`${API_ORIGIN}/api/test-reset`, {
          data: { email, password: 'AxeOnboarding2026!', is_onboarded: 0 },
          headers: { 'x-test-secret': process.env.TEST_RESET_SECRET || 'test-reset-secret-local' },
        });
        await p.goto('/login');
        await p.fill('#email', email);
        await p.fill('#password', 'AxeOnboarding2026!');
        await p.click('button[type="submit"]');
        await p.waitForURL('**/onboarding');
      }],
    ]);
  });

  test('Estudiante: curso, progreso, ayuda, práctica, examen y modales', async ({ browser }) => {
    await walk(browser, 'estudiante', async (page) => {
      const email = `axe_est_${uniqueSuffix()}@test.com`;
      await performLogin(page, email, 'AxeEstudiante2026!');
      await completeStep(page.request, 'm1_v1');
    }, [
      ['Curso', (p) => p.goto('/course')],
      ['Curso módulo 2 bloqueado', async (p) => {
        await p.goto('/course');
        await p.click('.sidebar-nav-btn:has-text("Módulo 2")');
      }],
      ['Avisos abiertos', modal('Avisos', '#btn-notifications', '#btn-notifications-read-all, .notif-panel, [role="menu"], [role="dialog"]')[1]],
      ['Reportar un problema', async (p) => {
        await closeModal(p);
        await p.goto('/course');
        await p.click('#step-m1_s1 [data-report-step]');
        await expect(p.locator('[role="dialog"]')).toBeVisible();
      }],
      ['Mis reportes', async (p) => {
        await closeModal(p);
        await p.goto('/course');
        await p.click('#btn-my-reports');
        await expect(p.locator('[role="dialog"]')).toBeVisible();
      }],
      ['Mi progreso', async (p) => { await closeModal(p); await p.goto('/course/progreso'); }],
      ['Preguntas frecuentes', (p) => p.goto('/course/ayuda')],
      ['Práctica minijuego', async (p) => {
        // Sin el build WebGL (no se versiona): la página muestra su estado de carga o de ausencia
        await p.route('**/webgl/**', (route) => route.abort());
        await p.goto('/course/practice/m1_s1');
      }],
      ['Examen antes de empezar', async (p) => {
        await p.goto('/course/exam');
        // Antes de empezar: la cámara está apagada y lo dice (antes mostraba «Identidad Verificada»); sin recuadro de progreso vacío
        await expect(p.locator('#proctoring-idle')).toHaveText('Cámara apagada: se enciende al empezar');
        await expect(p.locator('.q-nav')).toHaveCount(0);
      }],
    ]);
  });

  test('Estudiante: recorrido guiado del curso (aparece, se recorre, se cierra y no vuelve)', async ({ browser }) => {
    const violations = [];
    for (const [viewport, size] of Object.entries(VIEWPORTS)) {
      const context = await browser.newContext({ viewport: size });
      const page = await context.newPage();
      // performLogin deja al estudiante en /course: el recorrido arranca solo la primera vez
      await performLogin(page, `axe_tour_${uniqueSuffix()}@test.com`, 'AxeTour2026!', true, { showTour: true });
      const popover = page.locator('.driver-popover');
      await expect(popover).toBeVisible({ timeout: 15000 });

      // Los 4 pasos, analizando cada uno con su elemento resaltado
      for (let step = 1; step <= 4; step++) {
        await expect(page.locator('.driver-popover-progress-text')).toHaveText(`Paso ${step} de 4`);
        // Que termine la transición entre pasos (400 ms) antes de analizar: a mitad del fundido los colores no son los finales
        await page.waitForTimeout(700);
        // Cada paso señala un elemento real de la página (no el marcador flotante de driver.js)
        await expect(page.locator('#driver-dummy-element')).toHaveCount(0);
        violations.push(...await audit(page, `Recorrido guiado paso ${step}`, viewport));
        await page.locator('.driver-popover-next-btn').click();
      }

      // Al terminar queda marcado como visto y no vuelve a aparecer
      await expect(popover).toHaveCount(0);
      expect(await page.evaluate(() => localStorage.getItem('tour_completed_arco'))).toBe('true');
      await page.reload();
      await page.waitForSelector('.course-layout-container');
      await page.waitForTimeout(1500);
      await expect(popover).toHaveCount(0);
      await context.close();
    }
    fs.mkdirSync(REPORT_DIR, { recursive: true });
    fs.writeFileSync(path.join(REPORT_DIR, 'recorrido-guiado.json'), JSON.stringify({ violations }, null, 2));
    expect(violations).toEqual([]);
  });

  test('Admin: análisis por caso clínico', async ({ browser }) => {
    await walk(browser, 'admin-analisis', async (page) => {
      await performLogin(page, 'admin@admin.com', ADMIN_PASSWORD, false);
    }, [
      ['Análisis por caso clínico', async (p) => { await p.goto('/admin/analisis-casos'); await expect(p.locator('#case-analytics')).toBeVisible({ timeout: 30000 }); }],
    ]);
  });

  test('Admin: panel, pestañas, modales, ficha y modo revisión', async ({ browser }) => {
    // Un estudiante con avance para que la tabla, el seguimiento y la ficha tengan datos
    const admin = await adminSession();
    const email = `axe_ficha_${uniqueSuffix()}@test.com`;
    const enrolled = await enrollStudent(admin, {
      name: 'Estudiante Axe', email, idType: 'CC', idNumber: `9${uniqueSuffix().slice(-8)}`, institution: 'Hospital Axe', cohort: 'Promoción Axe',
    });
    const studentId = enrolled.student?.id ?? enrolled.id;
    await admin.dispose();

    await walk(browser, 'admin', async (page) => {
      await performLogin(page, 'admin@admin.com', ADMIN_PASSWORD, false);
    }, [
      ['Panel admin', (p) => p.goto('/admin')],
      ['Panel admin buscar promoción', async (p) => {
        await p.goto('/admin');
        // Con más de 10 promociones aparece el buscador (la base de pruebas acumula las de cada corrida)
        const search = p.locator('#input-cohort-search');
        if (await search.count()) {
          await search.fill('Promoción Axe');
          await expect(p.locator('.cohort-pill', { hasText: 'Promoción Axe' })).toBeVisible();
          await search.fill('no-existe-ninguna');
          await expect(p.locator('#cohort-search-empty')).toBeVisible();
          await search.fill('');
        }
      }],
      ['Panel admin seguimiento', async (p) => { await p.goto('/admin'); await p.click('#tab-view-tracking'); }],
      ['Panel admin alertas', async (p) => { await p.goto('/admin'); await p.click('#tab-view-alerts'); }],
      modal('Plantillas de refuerzo', '#btn-reinforcement-templates'),
      ['Matricular estudiante', async (p) => { await closeModal(p); await p.goto('/admin'); await p.click('#btn-register-student-modal'); await expect(p.locator('[role="dialog"]')).toBeVisible(); }],
      ['Promociones', async (p) => { await closeModal(p); await p.goto('/admin'); await p.click('#btn-open-cohorts'); await expect(p.locator('[role="dialog"]')).toBeVisible(); }],
      ['Importar CSV', async (p) => { await closeModal(p); await p.goto('/admin'); await p.click('#btn-open-import'); await expect(p.locator('[role="dialog"]')).toBeVisible(); }],
      ['Bitácora de acciones', async (p) => { await closeModal(p); await p.goto('/admin'); await p.click('#btn-open-admin-actions'); await expect(p.locator('[role="dialog"]')).toBeVisible(); }],
      ['Bitácora de correos', async (p) => { await closeModal(p); await p.goto('/admin'); await p.click('#btn-open-email-logs'); await expect(p.locator('[role="dialog"]')).toBeVisible(); }],
      ['Reportes de estudiantes', async (p) => { await closeModal(p); await p.goto('/admin'); await p.click('#btn-open-support-cases'); await expect(p.locator('[role="dialog"]')).toBeVisible(); }],
      ['Resumen diario', async (p) => { await closeModal(p); await p.goto('/admin'); await p.click('#btn-open-daily-digest'); await expect(p.locator('[role="dialog"]')).toBeVisible(); }],
      ['Gestionar estudiante', async (p) => {
        await closeModal(p);
        await p.goto('/admin');
        await p.fill('#input-admin-search', email);
        await p.locator('button', { hasText: 'Gestionar' }).first().click();
        await expect(p.locator('[role="dialog"]')).toBeVisible();
      }],
      ['Ficha del estudiante', async (p) => { await closeModal(p); await p.goto(`/admin/estudiantes/${studentId}`); }],
      ['Curso en modo revisión', (p) => p.goto('/course')],
    ]);
  });
});
