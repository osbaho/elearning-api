import { test, expect } from '@playwright/test';
import fs from 'fs';
import path from 'path';
import { performLogin, resetStudentState } from '../helpers/loginHelper.js';
import { playSimulatorPhase, PERFECT_RESULT } from '../helpers/simulatorHelper.js';
import { COURSE_STEPS, TOTAL_COURSE_STEPS, VIDEO_DURATION_SECONDS, isVideoStep, isPracticeStep } from '../../server/config/curriculum.js';
import { getSimulatorEntry } from '../../server/config/simulatorCatalog.js';

const API = 'http://localhost:5000/api';
const MODULE1_VIDEOS = ['M01_V01_SER.mp4', 'M01_V02_Fisica.mp4', 'M01_V03_Geometria.mp4'];
const PLACEHOLDER_VIDEO = "process.env.NEXT_PUBLIC_DEFAULT_VIDEO_URL || '/videos/placeholder.mp4'";

/** videoSrc de cada video de la malla, tal como está escrito en courseConfig.js. */
function clientVideoSources() {
  const source = fs.readFileSync(path.resolve('client/src/lib/courseConfig.js'), 'utf8');
  return Object.fromEntries(
    [...source.matchAll(/key: '(m\d+_v\d+)'.*?videoSrc: ([^}]+?) \}/g)].map((m) => [m[1], m[2].trim()])
  );
}

/** Videos publicados (con duración registrada) y su ruta en client/public. */
function publishedVideos() {
  const sources = clientVideoSources();
  return COURSE_STEPS.filter((s) => isVideoStep(s) && VIDEO_DURATION_SECONDS[s] > 0)
    .map((step) => ({ step, url: sources[step].replace(/^'|'$/g, '') }));
}

/**
 * Página que sustituye al build de Unity en /webgl/index.html: implementa el mismo
 * protocolo que la plantilla CArmEmbed + ScormBridge (ready, phase-result, phase-ack).
 */
const FAKE_UNITY_PAGE = `<!doctype html><html><body><script>
  window.__acks = [];
  var params = new URLSearchParams(location.search);
  window.addEventListener('message', function (e) {
    if (e.source !== window.parent || e.origin !== location.origin) return;
    if (e.data && e.data.source === 'carm-host') window.__acks.push(e.data);
  });
  window.sendPhaseResult = function (overrides) {
    var msg = Object.assign({
      source: 'carm-sim', v: 1, type: 'phase-result',
      attemptId: params.get('attempt'), stepId: params.get('step'), phase: Number(params.get('phase')),
      score: 100, maxScore: 100, passed: true, errorCount: 0, doseMsv: 0.12, timeSeconds: 1
    }, overrides || {});
    window.parent.postMessage(msg, location.origin);
  };
  window.parent.postMessage({ source: 'carm-sim', v: 1, type: 'ready' }, location.origin);
</script></body></html>`;

test.describe('Módulo 1: malla, videos y simulador', () => {
  test('La malla del cliente coincide con la del servidor (30 pasos: 5 módulos de 3 videos + 3 minijuegos)', async () => {
    const configSource = fs.readFileSync(path.resolve('client/src/lib/courseConfig.js'), 'utf8');
    const clientSteps = [...configSource.matchAll(/key:\s*'(m\d+_[a-z0-9]+)'/g)].map(m => m[1]);

    expect(clientSteps).toEqual([...COURSE_STEPS]);
    expect(TOTAL_COURSE_STEPS).toBe(30);
    for (let m = 1; m <= 5; m++) {
      expect(COURSE_STEPS.slice((m - 1) * 6, m * 6), `módulo ${m}`)
        .toEqual([`m${m}_v1`, `m${m}_s1`, `m${m}_v2`, `m${m}_s2`, `m${m}_v3`, `m${m}_s3`]);
    }
    expect(COURSE_STEPS.some(step => step.endsWith('_vr'))).toBe(false);
    for (const video of MODULE1_VIDEOS) {
      expect(configSource).toContain(`/videos/modulo1/${video}`);
    }
    // Los videos publicados tienen su duración (define el tiempo mínimo de visualización); los
    // pendientes, null. Los del módulo 1 son definitivos.
    const videoSteps = COURSE_STEPS.filter(isVideoStep);
    expect(videoSteps.length).toBe(15);
    // Un video publicado apunta a su archivo en /videos/moduloN/ y uno pendiente, al placeholder:
    // registrar la duración sin el archivo (o al revés) deja la malla incoherente.
    const sources = clientVideoSources();
    for (const step of videoSteps) {
      const duration = VIDEO_DURATION_SECONDS[step];
      expect(duration === null || duration > 0, step).toBeTruthy();
      if (step.startsWith('m1_')) expect(duration, step).toBeGreaterThan(0);
      const [, moduleNumber, videoNumber] = /^m(\d+)_v(\d+)$/.exec(step);
      if (duration > 0) {
        const pattern = new RegExp(`^'/videos/modulo${moduleNumber}/M0${moduleNumber}_V0${videoNumber}_[A-Za-z0-9_]+\\.mp4'$`);
        expect(sources[step], step).toMatch(pattern);
      } else {
        expect(sources[step], step).toBe(PLACEHOLDER_VIDEO);
      }
    }
    // Cada minijuego tiene escena y fase en el catálogo del simulador; los del módulo 1 están en el build
    const practiceSteps = COURSE_STEPS.filter(isPracticeStep);
    expect(practiceSteps.length).toBe(15);
    for (const step of practiceSteps) {
      const entry = getSimulatorEntry(step);
      expect(entry, step).toBeTruthy();
      expect(entry.phase, step).toBe(Number(step.split('_s')[1]));
      expect(typeof entry.ready, step).toBe('boolean');
      if (step.startsWith('m1_')) expect(entry.ready, step).toBe(true);
    }
  });

  test('Los videos publicados se sirven con soporte de rangos (seek) y faststart', async ({ page }) => {
    const videos = publishedVideos();
    const missing = videos.filter(({ url }) => !fs.existsSync(path.resolve('client/public', `.${url}`)));
    // En el CI no hay videos (no van en git); en local deben estar todos los publicados
    test.skip(missing.length === videos.length,
      'Videos no generados: ejecuta scripts/prepare-module-videos.ps1 -Module N');
    expect(missing.map((v) => v.url), 'videos publicados sin archivo').toEqual([]);

    // El contenido del curso exige sesión
    await performLogin(page, 'student@test.com', 'student123', true);
    for (const { step, url } of videos) {
      const res = await page.request.get(url, { headers: { Range: 'bytes=0-1023' } });
      expect(res.status(), `${step} ${url}`).toBe(206);
      expect(res.headers()['content-type']).toContain('video/mp4');
      // faststart: el índice (moov) va justo después de ftyp, al inicio del archivo
      expect((await res.body()).includes(Buffer.from('moov')), `${url} con faststart`).toBeTruthy();
    }
  });

  test('API del simulador: secuencia, niveles de puntos, idempotencia y finalización', async ({ page }) => {
    await performLogin(page, 'student@test.com', 'student123', true);
    await resetStudentState(page.request, { reserve_points: 0 });
    const req = page.request;

    // Los 15 minijuegos están en el build (diciembre de 2026): m2_s1 se juega en Unity, pero la
    // secuencia todavía lo bloquea (falta el video previo). El caso «en desarrollo» lo cubre la
    // suite 26 con attemptBlockReason. Paso inexistente: 404
    const later = await req.get(`${API}/simulator/steps/m2_s1`);
    expect(later.status()).toBe(200);
    expect(await later.json()).toMatchObject({
      stepId: 'm2_s1', available: true, inDevelopment: false, canSimulate: true, stepCompleted: false,
    });
    expect((await req.get(`${API}/simulator/steps/m9_s9`)).status()).toBe(404);
    expect((await req.post(`${API}/simulator/attempts`, { data: { stepId: 'm9_s9' } })).status()).toBe(404);
    expect((await req.post(`${API}/simulator/attempts`, { data: { stepId: 'm2_s1' } })).status()).toBe(403);

    // Secuencia: el video previo debe estar completo
    const early = await req.post(`${API}/simulator/attempts`, { data: { stepId: 'm1_s1' } });
    expect(early.status()).toBe(403);
    await req.post(`${API}/progress/m1_v1`);

    // Finalizar sin haber jugado está bloqueado
    const finishTooSoon = await req.post(`${API}/progress/m1_s1`);
    expect(finishTooSoon.status()).toBe(403);
    expect((await finishTooSoon.json()).error).toContain('al menos una partida');

    // Crear intento: la API decide escena y fase
    const created = await req.post(`${API}/simulator/attempts`, { data: { stepId: 'm1_s1' } });
    expect(created.status()).toBe(201);
    const attempt = await created.json();
    expect(attempt).toMatchObject({ stepId: 'm1_s1', scene: 'Modulo01', phase: 1 });

    // Validaciones del resultado
    const resultUrl = `${API}/simulator/attempts/${attempt.attemptId}/result`;
    expect((await req.post(resultUrl, { data: { ...PERFECT_RESULT, phase: 2 } })).status()).toBe(422);
    expect((await req.post(resultUrl, { data: { ...PERFECT_RESULT, phase: 1, timeSeconds: 3600 } })).status()).toBe(422);
    expect((await req.post(resultUrl, { data: { ...PERFECT_RESULT, phase: 1, score: 120 } })).status()).toBe(400);

    // Partida perfecta → 10 pts; reenviarla no suma otra vez
    const perfect = await req.post(resultUrl, { data: { ...PERFECT_RESULT, phase: 1 } });
    expect(perfect.status()).toBe(200);
    expect(await perfect.json()).toMatchObject({ tier: 'perfect', pointsAwarded: 10, reservePoints: 10, duplicate: false });
    const again = await req.post(resultUrl, { data: { ...PERFECT_RESULT, phase: 1 } });
    expect(await again.json()).toMatchObject({ tier: 'perfect', pointsAwarded: 10, reservePoints: 10, duplicate: true });

    // Aprobada con errores → 5 pts; < 70 % o no aprobada → 0 pts
    const intermediate = await playSimulatorPhase(req, 'm1_s1', { score: 85, errorCount: 2 });
    expect(intermediate.result).toMatchObject({ tier: 'intermediate', pointsAwarded: 5, reservePoints: 15 });
    const lowScore = await playSimulatorPhase(req, 'm1_s1', { score: 60, errorCount: 0 });
    expect(lowScore.result).toMatchObject({ tier: 'failed', pointsAwarded: 0, reservePoints: 15 });
    const notPassed = await playSimulatorPhase(req, 'm1_s1', { score: 90, passed: false, errorCount: 0 });
    expect(notPassed.result).toMatchObject({ tier: 'failed', pointsAwarded: 0 });

    // Estado del paso
    const info = await (await req.get(`${API}/simulator/steps/m1_s1`)).json();
    expect(info).toMatchObject({ available: true, completedAttempts: 4, pointsEarned: 15, stepCompleted: false });

    // Ya se puede finalizar; después no se admiten más partidas
    expect((await req.post(`${API}/progress/m1_s1`)).status()).toBe(200);
    expect((await req.post(`${API}/simulator/attempts`, { data: { stepId: 'm1_s1' } })).status()).toBe(409);
  });

  test('Un estudiante no puede registrar resultados en la partida de otro', async ({ page, browser }) => {
    await performLogin(page, 'student@test.com', 'student123', true);
    await page.request.post(`${API}/progress/m1_v1`);
    const attempt = await (await page.request.post(`${API}/simulator/attempts`, { data: { stepId: 'm1_s1' } })).json();

    const otherContext = await browser.newContext();
    const other = await otherContext.newPage();
    await performLogin(other, 'otro.estudiante@test.com', 'otro12345', true);
    const foreign = await other.request.post(`${API}/simulator/attempts/${attempt.attemptId}/result`, { data: { ...PERFECT_RESULT, phase: 1 } });
    expect(foreign.status()).toBe(404);
    await otherContext.close();

    // La partida sigue intacta para su dueño
    const own = await page.request.post(`${API}/simulator/attempts/${attempt.attemptId}/result`, { data: { ...PERFECT_RESULT, phase: 1 } });
    expect(own.status()).toBe(200);
  });

  test('Un minijuego aporta como máximo 50 Puntos de Reserva', async ({ page }) => {
    await performLogin(page, 'student@test.com', 'student123', true);
    await resetStudentState(page.request, { reserve_points: 0 });
    await page.request.post(`${API}/progress/m1_v1`);

    for (let i = 1; i <= 5; i++) {
      const { result } = await playSimulatorPhase(page.request, 'm1_s1');
      expect(result).toMatchObject({ pointsAwarded: 10, stepPointsEarned: 10 * i, stepPointsMax: 50, stepCapReached: false });
    }
    // La sexta partida perfecta se registra, pero ya no suma
    const { result: sixth } = await playSimulatorPhase(page.request, 'm1_s1');
    expect(sixth).toMatchObject({ tier: 'perfect', pointsAwarded: 0, reservePoints: 50, stepPointsEarned: 50, stepCapReached: true });

    const info = await (await page.request.get(`${API}/simulator/steps/m1_s1`)).json();
    expect(info).toMatchObject({ completedAttempts: 6, pointsEarned: 50, maxPoints: 50 });
  });

  test('El techo de 500 Puntos de Reserva se respeta en el simulador', async ({ page }) => {
    await performLogin(page, 'student@test.com', 'student123', true);
    await resetStudentState(page.request, { reserve_points: 495 });
    await page.request.post(`${API}/progress/m1_v1`);

    const { result } = await playSimulatorPhase(page.request, 'm1_s1');
    expect(result).toMatchObject({ tier: 'perfect', pointsAwarded: 5, reservePoints: 500 });
  });

  test('Contrato del iframe: la página lanza el simulador con el intento y registra su resultado', async ({ page }) => {
    await performLogin(page, 'student@test.com', 'student123', true);
    await page.request.post(`${API}/progress/m1_v1`);
    await page.route('**/webgl/index.html*', route =>
      route.fulfill({ status: 200, contentType: 'text/html; charset=utf-8', body: FAKE_UNITY_PAGE })
    );

    await page.goto('/course/practice/m1_s1');
    await page.click('button:has-text("Comenzar minijuego")');

    const iframe = page.locator('iframe[title^="Simulador C-Arm"]');
    await expect(iframe).toBeVisible();
    const src = await iframe.getAttribute('src');
    expect(src).toMatch(/^\/webgl\/index\.html\?attempt=[0-9a-f-]{36}&step=m1_s1&scene=Modulo01&phase=1$/);
    await expect(page.locator('aside')).toContainText('Simulador listo');

    const frame = page.frames().find(f => f.url().includes('/webgl/index.html'));
    expect(frame).toBeTruthy();

    // Un mensaje de otro intento se ignora
    await frame.evaluate(() => window.sendPhaseResult({ attemptId: '00000000-0000-4000-8000-000000000000' }));
    await page.waitForTimeout(300);
    await expect(page.locator('#session-points')).toHaveText('+0');

    // El resultado real se registra y la plataforma devuelve el acuse al simulador
    const [response] = await Promise.all([
      page.waitForResponse(res => res.url().endsWith('/result') && res.status() === 200),
      frame.evaluate(() => window.sendPhaseResult()),
    ]);
    expect(await response.json()).toMatchObject({ tier: 'perfect', pointsAwarded: 10 });
    await expect(page.locator('#session-points')).toHaveText('+10');
    await expect.poll(() => frame.evaluate(() => window.__acks)).toEqual([
      expect.objectContaining({ source: 'carm-host', v: 1, type: 'phase-ack', tier: 'perfect', pointsAwarded: 10 })
    ]);

    // Con una partida terminada ya se puede finalizar el minijuego
    await expect(page.locator('button:has-text("Finalizar Práctica")')).toBeEnabled();
  });

  test('Build WebGL real: Unity carga en el iframe, lee el lanzamiento y recibe el acuse de la plataforma', async ({ page }) => {
    test.skip(!fs.existsSync(path.resolve('client/public/webgl/index.html')),
      'Build WebGL no generado: menú de Unity CArm → Build WebGL para ArcoC');
    test.setTimeout(240000);

    await performLogin(page, 'student@test.com', 'student123', true);
    await page.request.post(`${API}/progress/m1_v1`);
    const logs = [];
    page.on('console', msg => logs.push(msg.text()));
    const sawLog = (...parts) => logs.some(line => parts.every(p => line.includes(p)));

    await page.goto('/course/practice/m1_s1');
    await page.click('button:has-text("Comenzar minijuego")');
    const iframe = page.locator('iframe[title^="Simulador C-Arm"]');
    const attemptId = new URL(await iframe.getAttribute('src'), 'http://localhost').searchParams.get('attempt');

    // La plantilla CArmEmbed avisa "ready" cuando Unity terminó de cargar
    await expect(page.locator('aside')).toContainText('Simulador listo', { timeout: 200000 });

    // Unity leyó attempt/step/scene/phase de la URL (WebLaunchContext) y el jslib corre en el navegador
    await expect.poll(() => sawLog('[WebLaunch]', attemptId, 'step=m1_s1', 'scene=Modulo01', 'phase=1'), { timeout: 15000 }).toBeTruthy();
    await expect.poll(() => sawLog('[SCORM] Sin LMS SCORM'), { timeout: 15000 }).toBeTruthy();

    // Acuse plataforma → Unity: plantilla → SendMessage → ScormBridge.OnHostMessage (C#)
    await page.evaluate((id) => {
      document.querySelector('iframe[title^="Simulador C-Arm"]').contentWindow.postMessage(
        { source: 'carm-host', v: 1, type: 'phase-ack', attemptId: id, tier: 'perfect', pointsAwarded: 10, reservePoints: 160 },
        window.location.origin
      );
    }, attemptId);
    await expect.poll(() => sawLog('[WebBridge] phase-ack', attemptId), { timeout: 15000 }).toBeTruthy();

    // Pantalla completa del simulador: cubre la ventana (Fullscreen API o, sin ella, modo CSS) y
    // sale con su botón o con Escape. En un celular el marco de la página dejaba el texto ilegible.
    const wrapper = page.locator('#simulator-frame-wrapper');
    await page.click('#btn-simulator-fullscreen');
    await expect(wrapper).toHaveClass(/simulator-immersive/);
    const box = await wrapper.boundingBox();
    const viewport = page.viewportSize();
    expect(Math.round(box.width)).toBeGreaterThanOrEqual(viewport.width - 1);
    expect(Math.round(box.height)).toBeGreaterThanOrEqual(viewport.height - 1);
    await page.click('#btn-exit-fullscreen');
    await expect(wrapper).not.toHaveClass(/simulator-immersive/);
    await page.click('#btn-simulator-fullscreen');
    await expect(wrapper).toHaveClass(/simulator-immersive/);
    await page.keyboard.press('Escape');
    await expect(wrapper).not.toHaveClass(/simulator-immersive/);
  });
});
