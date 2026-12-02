import { test, expect } from '@playwright/test';
import { recordApprovedPractical } from '../helpers/practicalHelper.js';
import { resetStudentState } from '../helpers/loginHelper.js';
import { completeStep } from '../helpers/simulatorHelper.js';
import { LEGAL_VERSION } from '../../server/config/legalDocuments.js';
import { initDb, all } from '../../server/config/db.js';
import fs from 'fs';
import path from 'path';
import { API_ORIGIN } from '../helpers/urls.js';

test.describe('Student Single-Sitting Complete Journey (UI/UX & Logic)', () => {
  test.use({ permissions: ['camera'] });

  const STUDENT_EMAIL = 'dra_camila_soto@hospital.org';
  const STUDENT_PASS = 'Student2026!';
  const STUDENT_NAME = 'Dra. Camila Soto';
  const SCREENSHOT_DIR = path.resolve('tests/screenshots/student-journey');
  const PUBLIC_SCREENSHOT_DIR = path.resolve('public/screenshots/student-journey');

  test.beforeAll(async () => {
    await initDb();
    fs.mkdirSync(SCREENSHOT_DIR, { recursive: true });
    fs.mkdirSync(PUBLIC_SCREENSHOT_DIR, { recursive: true });
  });

  const saveScreenshot = async (page, filename) => {
    const targetPath = path.join(SCREENSHOT_DIR, filename);
    const publicPath = path.join(PUBLIC_SCREENSHOT_DIR, filename);
    await page.screenshot({ path: targetPath, fullPage: true });
    // Las capturas publicadas solo se renuevan a pedido (UPDATE_PUBLIC_SCREENSHOTS=1): así una
    // corrida normal no modifica archivos versionados
    if (process.env.UPDATE_PUBLIC_SCREENSHOTS === '1') fs.copyFileSync(targetPath, publicPath);
  };

  test('Completes the entire student journey in a single continuous session', async ({ page, request }) => {
    test.setTimeout(90000); // Dar suficiente tiempo para el flujo integral completo

    // 1. Inicializar estudiante completamente nuevo (no onboarded, 0 puntos, 0 progreso)
    await resetStudentState(request, {
      email: STUDENT_EMAIL,
      password: STUDENT_PASS,
      name: STUDENT_NAME,
      is_onboarded: 0,
      reserve_points: 0,
      exam_attempts: 0,
      exam_score: null
    });

    // 2. Primer Login
    await page.goto('/login');
    await expect(page.locator('.login-card')).toBeVisible();
    await saveScreenshot(page, '01-first-login-screen.png');

    await page.fill('#email', STUDENT_EMAIL);
    await page.fill('#password', STUDENT_PASS);
    await page.click('button[type="submit"]');

    // 3. Redirección automática obligatoria a Onboarding
    await page.waitForURL('**/onboarding', { timeout: 15000 });
    // Con `next dev` en frío, esta es la primera visita a /onboarding: Next compila la página
    // (con face-api.js) y mientras tanto muestra su loading.js. Mismo margen que la redirección.
    await expect(page.locator('h1')).toContainText('Comencemos', { timeout: 15000 });
    await saveScreenshot(page, '02-onboarding-step1-profile.png');

    // 4. Completar Paso 1: Datos Institucionales y Habeas Data
    await page.selectOption('select[name="id_type"]', 'CC');
    await page.fill('input[name="id_number"]', '1098765432');
    await page.fill('input[name="institution"]', 'Hospital Universitario Mayor Méderi');
    // Fase 7: términos y política de datos, y la autorización del dato biométrico
    await expect(page.locator('#btn-onboarding-continue')).toBeDisabled();
    await page.check('#consent-terms');
    await expect(page.locator('#btn-onboarding-continue')).toBeDisabled();
    await page.check('#consent-biometric');
    await page.click('button[type="submit"]');

    // 5. Paso 2: Proctoring Biométrico
    await expect(page.locator('h1')).toContainText('Proctoring Biométrico');
    await saveScreenshot(page, '03-onboarding-step2-biometrics.png');

    // Registrar descriptor facial (128 flotantes cifrados AES-256-GCM)
    await page.evaluate(async ({ legalVersion, apiOrigin }) => {
      const dummyDescriptor = Array(128).fill(0.05);
      const res = await fetch(`${apiOrigin}/api/student/onboarding`, {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        credentials: 'include',
        body: JSON.stringify({
          id_type: 'CC',
          id_number: '1098765432',
          institution: 'Hospital Universitario Mayor Méderi',
          face_descriptor: dummyDescriptor,
          accept_terms: true,
          accept_biometric: true,
          legal_version: legalVersion
        })
      });
      if (!res.ok) {
        throw new Error(`Onboarding failed: ${res.status}`);
      }
    }, { legalVersion: LEGAL_VERSION, apiOrigin: API_ORIGIN });

    // 6. Ingreso al Quirófano Virtual (Dashboard al 0%)
    await page.goto('/course');
    await page.waitForSelector('.course-layout-container', { timeout: 15000 });

    // El recorrido guiado de bienvenida (driver.js) aparece la primera vez: se captura y se cierra.
    // Antes era opcional («si aparece») y ocultó que nunca se mostraba (DOCUMENTATION.md, sección 2.1).
    const driverPopover = page.locator('.driver-popover');
    await expect(driverPopover).toBeVisible({ timeout: 15000 });
    await saveScreenshot(page, '04-course-welcome-tour.png');
    await page.keyboard.press('Escape');
    await expect(driverPopover).toHaveCount(0);

    // Verificar estado inicial: 0% de progreso y Examen bloqueado
    const progressFill = page.locator('.progress-bar-fill');
    await expect(progressFill).toHaveAttribute('aria-valuenow', '0');
    await expect(page.locator('.course-progress-container')).toContainText('0 / 30 pasos');
    
    const examNavBtn = page.locator('.sidebar-nav-exam');
    await expect(examNavBtn).toBeDisabled();
    await saveScreenshot(page, '05-course-dashboard-0percent.png');

    // 7. Realizar Módulo 1 Paso 1 y Paso 2 (Práctica con Simulador en Vivo)
    // Paso 1: Video 1
    await page.request.post(`${API_ORIGIN}/api/progress/m1_v1`);

    // Paso 2: Minijuego en Simulador interactivo
    // Saldo inicial de práctica vía endpoint de desarrollo (140 pts) para poder probar luego el comodín 50/50
    await page.request.post(`${API_ORIGIN}/api/add-points`, { data: { points: 100, source: 'm1_s1' } });
    await page.request.post(`${API_ORIGIN}/api/add-points`, { data: { points: 40, source: 'm1_s1' } });

    // Aislar la prueba del build WebGL real (si existe): la vista usa el modo sin build
    await page.route('**/webgl/**', route => route.abort());
    await page.goto('/course/practice/m1_s1');
    await page.waitForSelector('.simulator-grid', { timeout: 10000 });

    // Una partida perfecta (resultado simulado como el que reporta Unity) suma 10 pts
    await Promise.all([
      page.waitForResponse(res => res.url().includes('/simulator/attempts/') && res.url().endsWith('/result') && res.status() === 200),
      page.click('button:has-text("Simular partida perfecta")'),
    ]);

    // Verificar actualización reactiva del widget de puntos
    const pointsWidget = page.locator('.points-display');
    await expect(pointsWidget).toHaveText('150');
    await expect(page.locator('#session-points')).toHaveText('+10');
    await saveScreenshot(page, '06-simulator-interactive-practice.png');

    // La fase se juega una sola vez con puntos: al terminarla queda completada sola, sin botón de finalizar
    await expect(page.locator('#practice-completed')).toContainText('Fase jugada');
    await expect(page.locator('#scored-attempt-summary')).toContainText('+10 Puntos de Reserva');
    await expect(page.locator('button:has-text("Finalizar Práctica")')).toHaveCount(0);

    // Regresar al curso
    await page.goto('/course');
    await page.waitForSelector('.course-layout-container');
    await expect(page.locator('.course-progress-container')).toContainText('2 / 30 pasos');

    // 8. Avanzar secuencialmente el resto del curso hasta el 100% (Pasos 3 a 30)
    //    Todo minijuego exige una partida terminada (completeStep la juega vía API)
    const ALL_REMAINING_STEPS = [
      'm1_v2', 'm1_s2', 'm1_v3', 'm1_s3',
      'm2_v1', 'm2_s1', 'm2_v2', 'm2_s2', 'm2_v3', 'm2_s3',
      'm3_v1', 'm3_s1', 'm3_v2', 'm3_s2', 'm3_v3', 'm3_s3',
      'm4_v1', 'm4_s1', 'm4_v2', 'm4_s2', 'm4_v3', 'm4_s3',
      'm5_v1', 'm5_s1', 'm5_v2', 'm5_s2', 'm5_v3', 'm5_s3'
    ];

    for (const stepId of ALL_REMAINING_STEPS) {
      await completeStep(page.request, stepId);

      // En el punto medio (Módulo 3, 15 de 30 pasos), capturar estado visual
      if (stepId === 'm3_v2') {
        await page.reload();
        await page.waitForSelector('.course-layout-container');
        await expect(page.locator('.course-progress-container')).toContainText('15 / 30 pasos');
        await saveScreenshot(page, '07-course-midway-progress-50percent.png');
      }
    }

    // 9. Verificar estado 100% completado y desbloqueo del Examen Final
    await page.reload();
    await page.waitForSelector('.course-layout-container');
    await expect(page.locator('.course-progress-container')).toContainText('30 / 30 pasos');
    await expect(page.locator('.course-progress-container')).toContainText('100% completado');
    await expect(examNavBtn).toBeEnabled();
    await saveScreenshot(page, '08-course-100percent-unlocked.png');

    // 10. Presentación del Examen Final
    await page.goto('/course/exam?skipCamera=true');
    await page.waitForSelector('#start-exam-btn', { timeout: 15000 });
    await expect(page.locator('#start-exam-btn')).toBeEnabled();
    await page.click('#start-exam-btn');

    // Esperar pantalla activa de examen
    await page.waitForSelector('#exam-main-screen', { timeout: 10000 });
    await page.waitForSelector('.question-card', { timeout: 10000 });
    await saveScreenshot(page, '09-exam-active-questions.png');

    // 11. Probar el Comodín 50/50 (cuesta 100 Puntos de Reserva; los minijuegos dieron más que eso)
    const firstWildcardBtn = page.locator('.btn-gold:has-text("50/50")').first();
    await expect(firstWildcardBtn).toBeVisible();
    await expect(firstWildcardBtn).toBeEnabled({ timeout: 5000 });
    await firstWildcardBtn.click();
    await page.waitForTimeout(500);

    // Verificar que se hayan eliminado 2 opciones en la tarjeta
    const eliminatedButtons = page.locator('.question-card').first().locator('.option-btn.eliminated');
    await expect(eliminatedButtons).toHaveCount(2);
    await saveScreenshot(page, '10-exam-wildcard-applied.png');

    // 12. Responder todas las preguntas con la respuesta correcta oficial
    const dbQuestions = await all('SELECT text, correct_answer FROM questions');
    const answerByText = new Map(dbQuestions.map(q => [q.text.trim(), q.correct_answer.toLowerCase()]));
    const letterIdx = { a: 0, b: 1, c: 2, d: 3 };

    const questionCards = await page.locator('.question-card').all();
    for (const card of questionCards) {
      const cardFullText = await card.locator('.question-text').textContent();
      let matchedAns = null;
      for (const [qText, ans] of answerByText.entries()) {
        if (cardFullText.includes(qText.slice(0, 25))) {
          matchedAns = ans;
          break;
        }
      }

      if (matchedAns && letterIdx[matchedAns] !== undefined) {
        const targetOption = card.locator('.option-btn').nth(letterIdx[matchedAns]);
        await targetOption.click();
      } else {
        await card.locator('.option-btn:not(.eliminated)').first().click();
      }
    }

    // 13. Enviar Examen
    const submitBtn = page.locator('#btn-submit');
    await expect(submitBtn).toBeEnabled({ timeout: 5000 });
    await submitBtn.click();

    // 14. Verificar Pantalla de Resultados y Aprobación
    const resultScreen = page.locator('#result-screen');
    await expect(resultScreen).toBeVisible({ timeout: 10000 });
    const scoreText = await page.locator('#result-score-display').textContent();
    expect(scoreText).toContain('%');
    await saveScreenshot(page, '11-exam-passed-results.png');

    // 15. Regresar al Dashboard y verificar Banner Dorado de Graduado
    await page.goto('/course');
    // Falta la práctica presencial en el simulador de VR: el coordinador la registra
    await expect(page.locator('#practical-pending')).toBeVisible({ timeout: 10000 });
    expect((await page.request.get(`${API_ORIGIN}/api/certificate`)).status()).toBe(409);
    await recordApprovedPractical(page);
    await page.reload();
    await page.waitForSelector('.card-course-passed', { timeout: 10000 });
    await expect(page.locator('.title-passed')).toContainText('¡Felicitaciones!');
    await saveScreenshot(page, '12-course-certified-student-dashboard.png');

    // 16. Descargar y validar Certificado Oficial (PDF)
    const certResponse = await page.request.get(`${API_ORIGIN}/api/certificate`);
    expect(certResponse.status()).toBe(200);
    expect(certResponse.headers()['content-type']).toBe('application/pdf');
    const pdfBuffer = await certResponse.body();
    expect(pdfBuffer.toString('utf8', 0, 4)).toBe('%PDF');
  });
});
