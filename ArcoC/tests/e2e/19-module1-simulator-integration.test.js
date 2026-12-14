import { test, expect } from '@playwright/test';
import fs from 'fs';
import path from 'path';
import { performLogin, resetStudentState } from '../helpers/loginHelper.js';
import { adminSession } from '../helpers/adminHelper.js';
import { playSimulatorPhase, playPracticePhase, startScoredGameFromPage, completeStep, PERFECT_RESULT } from '../helpers/simulatorHelper.js';
import { COURSE_STEPS, TOTAL_COURSE_STEPS, VIDEO_DURATION_SECONDS, isVideoStep, isPracticeStep } from '../../server/config/curriculum.js';
import { getSimulatorEntry } from '../../server/config/simulatorCatalog.js';
import { API_ORIGIN, WEB_ORIGIN } from '../helpers/urls.js';

const API = `${API_ORIGIN}/api`;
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
 * protocolo que la plantilla CArmEmbed + PuentePlataforma (ready, phase-result, phase-ack).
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
    expect((await finishTooSoon.json()).error).toContain('Debes jugar la partida');
    // La práctica libre no existe antes de jugar la partida con puntos
    expect((await req.post(`${API}/simulator/attempts`, { data: { stepId: 'm1_s1', practice: true } })).status()).toBe(409);

    // Crear intento: la API decide escena y fase
    const created = await req.post(`${API}/simulator/attempts`, { data: { stepId: 'm1_s1' } });
    expect(created.status()).toBe(201);
    const attempt = await created.json();
    expect(attempt).toMatchObject({ stepId: 'm1_s1', scene: 'Simulador', phase: 1 });

    // Validaciones del resultado
    const resultUrl = `${API}/simulator/attempts/${attempt.attemptId}/result`;
    expect((await req.post(resultUrl, { data: { ...PERFECT_RESULT, phase: 2 } })).status()).toBe(422);
    expect((await req.post(resultUrl, { data: { ...PERFECT_RESULT, phase: 1, timeSeconds: 3600 } })).status()).toBe(422);
    expect((await req.post(resultUrl, { data: { ...PERFECT_RESULT, phase: 1, score: 120 } })).status()).toBe(400);

    // Partida perfecta → 10 pts y el paso queda completado: la fase se juega una sola vez con puntos
    const perfect = await req.post(resultUrl, { data: { ...PERFECT_RESULT, phase: 1 } });
    expect(perfect.status()).toBe(200);
    expect(await perfect.json()).toMatchObject({ tier: 'perfect', pointsAwarded: 10, reservePoints: 10, duplicate: false, stepCompleted: true });
    // Reenviar el mismo resultado no suma otra vez
    const again = await req.post(resultUrl, { data: { ...PERFECT_RESULT, phase: 1 } });
    expect(await again.json()).toMatchObject({ tier: 'perfect', pointsAwarded: 10, reservePoints: 10, duplicate: true });

    // Una segunda partida con puntos no existe: solo práctica libre
    const second = await req.post(`${API}/simulator/attempts`, { data: { stepId: 'm1_s1' } });
    expect(second.status()).toBe(409);
    expect((await second.json()).code).toBe('SCORED_ATTEMPT_USED');
    const info = await (await req.get(`${API}/simulator/steps/m1_s1`)).json();
    expect(info).toMatchObject({
      available: true, completedAttempts: 1, pointsEarned: 10, stepCompleted: true,
      scoredAttempt: { attemptId: attempt.attemptId, status: 'completed', tier: 'perfect', pointsAwarded: 10 },
    });
    expect(await (await req.post(`${API}/progress/m1_s1`)).json()).toMatchObject({ alreadyCompleted: true });

    // Niveles en las fases siguientes (cada una con su única partida): con errores → 5; < 70 % → 0
    await completeStep(req, 'm1_v2');
    const intermediate = await playSimulatorPhase(req, 'm1_s2', { score: 85, errorCount: 2 });
    expect(intermediate.result).toMatchObject({ tier: 'intermediate', pointsAwarded: 5, reservePoints: 15 });
    await completeStep(req, 'm1_v3');
    const lowScore = await playSimulatorPhase(req, 'm1_s3', { score: 60, errorCount: 0 });
    expect(lowScore.result).toMatchObject({ tier: 'failed', pointsAwarded: 0, reservePoints: 15, stepCompleted: true });
    // Reprobar también completa la fase: la secuencia sigue con el módulo 2
    expect((await req.post(`${API}/progress/m2_v1`)).status()).toBe(200);
  });

  test('Una sola partida con puntos: abandonarla cuenta con 0 y la práctica libre nunca suma', async ({ page }) => {
    await performLogin(page, 'student@test.com', 'student123', true);
    await resetStudentState(page.request, { reserve_points: 0 });
    const req = page.request;
    await req.post(`${API}/progress/m1_v1`);

    // La partida con puntos empieza y el estudiante recarga: la que intenta abrir después se rechaza
    // y la abierta queda abandonada con 0, con el paso completado
    const first = await (await req.post(`${API}/simulator/attempts`, { data: { stepId: 'm1_s1' } })).json();
    const retry = await req.post(`${API}/simulator/attempts`, { data: { stepId: 'm1_s1' } });
    expect(retry.status()).toBe(409);
    expect((await retry.json()).code).toBe('SCORED_ATTEMPT_ABANDONED');
    const info = await (await req.get(`${API}/simulator/steps/m1_s1`)).json();
    expect(info).toMatchObject({ stepCompleted: true, pointsEarned: 0, scoredAttempt: { attemptId: first.attemptId, status: 'abandoned', pointsAwarded: 0 } });
    // El resultado que llegue tarde de la partida abandonada no cuenta
    const late = await req.post(`${API}/simulator/attempts/${first.attemptId}/result`, { data: { ...PERFECT_RESULT, phase: 1 } });
    expect(late.status()).toBe(409);
    expect((await (await req.get(`${API}/student/me`)).json()).reservePoints).toBe(0);

    // Desde aquí, práctica libre sin límite: se registra con su nivel y nunca suma
    for (let i = 0; i < 3; i++) {
      const { result } = await playPracticePhase(req, 'm1_s1');
      expect(result).toMatchObject({ tier: 'perfect', pointsAwarded: 0, practice: true });
    }
    expect((await (await req.get(`${API}/student/me`)).json()).reservePoints).toBe(0);

    // Cerrar explícitamente una partida abierta (la página lo hace al volver): práctica sin efectos en el paso
    await req.post(`${API}/progress/m1_v2`);
    const scored = await (await req.post(`${API}/simulator/attempts`, { data: { stepId: 'm1_s2' } })).json();
    const closed = await req.post(`${API}/simulator/attempts/${scored.attemptId}/abandon`);
    expect(await closed.json()).toMatchObject({ abandoned: true, status: 'abandoned', stepCompleted: true });
    const closedAgain = await req.post(`${API}/simulator/attempts/${scored.attemptId}/abandon`);
    expect(await closedAgain.json()).toMatchObject({ abandoned: false, status: 'abandoned' });
    expect((await req.post(`${API}/simulator/attempts/not-a-uuid/abandon`)).status()).toBe(400);
    expect((await req.post(`${API}/simulator/attempts/00000000-0000-4000-8000-000000000000/abandon`)).status()).toBe(404);
  });

  test('Casos clínicos: la API sortea del banco, los guarda en la partida y la página se los entrega a Unity', async ({ page }) => {
    await performLogin(page, 'student@test.com', 'student123', true);
    await resetStudentState(page.request, { reserve_points: 0 });
    const req = page.request;
    await req.post(`${API}/progress/m1_v1`);

    // Sala Segura: 3 casos distintos del banco
    const pz = await (await req.post(`${API}/simulator/attempts`, { data: { stepId: 'm1_s1' } })).json();
    expect(pz.cases).toHaveLength(3);
    expect(new Set(pz.cases.map((c) => c.id)).size).toBe(3);
    for (const c of pz.cases) expect(c.id).toMatch(/^m1s1_c[1-6]$/);
    await req.post(`${API}/simulator/attempts/${pz.attemptId}/result`, { data: { ...PERFECT_RESULT, phase: 1 } });

    // Control del Haz: 3 casos distintos del banco, con los datos del minijuego
    await completeStep(req, 'm1_v2');
    const bm = await (await req.post(`${API}/simulator/attempts`, { data: { stepId: 'm1_s2' } })).json();
    expect(bm.cases).toHaveLength(3);
    expect(new Set(bm.cases.map((c) => c.id)).size).toBe(3);
    for (const c of bm.cases) expect(c).toMatchObject({ id: expect.stringMatching(/^m1s2_c[1-6]$/), anatomy: expect.any(String), minKvpForPenetration: expect.any(Number), plantilla: expect.stringMatching(/^(hombro|femur|pelvis|muneca)$/), grosorCm: expect.any(Number) });

    // La práctica libre también recibe casos (otra vez sorteados)
    await req.post(`${API}/simulator/attempts/${bm.attemptId}/result`, { data: { ...PERFECT_RESULT, phase: 2 } });
    const practice = await (await req.post(`${API}/simulator/attempts`, { data: { stepId: 'm1_s2', practice: true } })).json();
    expect(practice.cases).toHaveLength(3);

    // Comando Isocentro: uno por tipo de maniobra, en orden
    await completeStep(req, 'm1_v3');
    const ic = await (await req.post(`${API}/simulator/attempts`, { data: { stepId: 'm1_s3' } })).json();
    expect(ic.cases.map((c) => c.group)).toEqual(['isocentro', 'angulacion', 'oblicua']);

    // Los ids quedan en la partida (la ficha del admin los muestra; el análisis por caso los usa)
    const me = await (await req.get(`${API}/student/me`)).json();
    const admin = await adminSession();
    try {
      const detail = await (await admin.get(`/admin/students/${me.id}/detail`)).json();
      const s2 = detail.steps.find((s) => s.stepId === 'm1_s2');
      expect(s2.attempts[0].caseIds).toEqual(bm.cases.map((c) => c.id));
    } finally {
      await admin.dispose();
    }
  });

  test('Cinco clics a la vez en «Comenzar» abren una sola partida con puntos', async ({ page }) => {
    await performLogin(page, 'student@test.com', 'student123', true);
    await resetStudentState(page.request, { reserve_points: 0 });
    await page.request.post(`${API}/progress/m1_v1`);
    const responses = await Promise.all(Array.from({ length: 5 }, () =>
      page.request.post(`${API}/simulator/attempts`, { data: { stepId: 'm1_s1' } })));
    const statuses = responses.map((r) => r.status());
    expect(statuses.filter((st) => st === 201), statuses.join(',')).toHaveLength(1);
    expect(statuses.filter((st) => st >= 500), statuses.join(',')).toEqual([]);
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
    // Antes de la partida única, el aviso: cerrar o recargar la deja con 0 puntos
    await page.click('#btn-start-minigame');
    const notice = page.locator('#start-notice-dialog');
    await expect(notice).toBeVisible();
    // En un computador no sale el aviso de pantalla chica
    await expect(page.locator('#small-screen-dialog')).toHaveCount(0);
    await expect(notice).toContainText('una sola vez');
    await expect(notice).toContainText('0 puntos');
    // «Ahora no» no abre ninguna partida
    await page.click('button:has-text("Ahora no")');
    await expect(notice).toHaveCount(0);
    expect((await (await page.request.get(`${API}/simulator/steps/m1_s1`)).json()).scoredAttempt).toBeNull();
    await startScoredGameFromPage(page);

    const iframe = page.locator('iframe[title^="Simulador C-Arm"]');
    await expect(iframe).toBeVisible();
    const src = await iframe.getAttribute('src');
    expect(src).toMatch(/^\/webgl\/index\.html\?attempt=[0-9a-f-]{36}&step=m1_s1&scene=Simulador&phase=1$/);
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
    // La página le entregó al simulador los casos clínicos de la partida (Sala Segura juega 3)
    const delivered = await frame.evaluate(() => window.__acks.filter((m) => m.type === 'attempt-cases'));
    expect(delivered.length).toBeGreaterThanOrEqual(1);
    expect(JSON.parse(delivered[0].casesJson).cases).toHaveLength(3);
    await expect.poll(() => frame.evaluate(() => window.__acks.filter((m) => m.type !== 'attempt-cases'))).toEqual([
      expect.objectContaining({ source: 'carm-host', v: 1, type: 'phase-ack', tier: 'perfect', pointsAwarded: 10 })
    ]);

    // La fase queda jugada sola: el simulador sigue a la vista y se ofrece la práctica libre
    await expect(page.locator('#practice-completed')).toContainText('Fase jugada');
    await expect(page.locator('#scored-attempt-summary')).toContainText('+10 Puntos de Reserva');
    await expect(iframe).toBeVisible();
    await expect(page.locator('#btn-free-practice')).toBeVisible();
    await expect(page.locator('button:has-text("Finalizar Práctica")')).toHaveCount(0);
  });

  test('Pantalla chica: antes de abrir un minijuego, la plataforma recomienda una tableta o un computador', async ({ browser }) => {
    // Teléfono horizontal: el lado corto de la pantalla mide 390 px (F7, decisión D1)
    const context = await browser.newContext({ viewport: { width: 844, height: 390 }, screen: { width: 844, height: 390 }, baseURL: WEB_ORIGIN });
    const page = await context.newPage();
    try {
      await performLogin(page, 'student@test.com', 'student123', true);
      await resetStudentState(page.request, { reserve_points: 0 });
      await page.request.post(`${API}/progress/m1_v1`);
      await page.route('**/webgl/index.html*', route =>
        route.fulfill({ status: 200, contentType: 'text/html; charset=utf-8', body: FAKE_UNITY_PAGE })
      );
      await page.goto('/course/practice/m1_s1');

      await page.click('#btn-start-minigame');
      const aviso = page.locator('#small-screen-dialog');
      await expect(aviso).toBeVisible();
      await expect(aviso).toContainText('tableta o un computador');
      await expect(aviso).toContainText('Los videos y el examen');
      // Desde la etapa 2 del diseño compacto, los controles miden 44 px o más en los 15: el aviso habla de la letra y las imágenes
      await expect(aviso).toContainText('la letra y las imágenes quedan chicas');
      await expect(aviso).not.toContainText('botones');
      // «Ahora no» no abre nada
      await aviso.locator('button:has-text("Ahora no")').click();
      await expect(aviso).toHaveCount(0);
      await expect(page.locator('#start-notice-dialog')).toHaveCount(0);

      // «Seguir en este equipo» pasa al aviso de la partida con puntos
      await page.click('#btn-start-minigame');
      await page.click('#btn-small-screen-continue');
      const notice = page.locator('#start-notice-dialog');
      await expect(notice).toBeVisible();
      await notice.locator('button:has-text("Ahora no")').click();
      // y no vuelve a preguntar en la misma página
      await page.click('#btn-start-minigame');
      await expect(notice).toBeVisible();
      await expect(aviso).toHaveCount(0);
      expect((await (await page.request.get(`${API}/simulator/steps/m1_s1`)).json()).scoredAttempt).toBeNull();

      // La partida se abre en el diseño compacto del simulador (controles de 44 px o más)
      await notice.locator('button:has-text("Ahora no")').click();
      await startScoredGameFromPage(page);
      await expect(page.locator('iframe[title^="Simulador C-Arm"]')).toHaveAttribute('src', /[?&]layout=compact(&|$)/);
    } finally {
      await context.close();
    }
  });

  test('Volver a la página con la partida con puntos abierta la cierra con 0 y lo explica', async ({ page }) => {
    await performLogin(page, 'student@test.com', 'student123', true);
    await resetStudentState(page.request, { reserve_points: 0 });
    await page.request.post(`${API}/progress/m1_v1`);
    await page.route('**/webgl/index.html*', route =>
      route.fulfill({ status: 200, contentType: 'text/html; charset=utf-8', body: FAKE_UNITY_PAGE })
    );
    await page.goto('/course/practice/m1_s1');
    await startScoredGameFromPage(page);
    await expect(page.locator('iframe[title^="Simulador C-Arm"]')).toBeVisible();

    // Recarga a mitad de partida
    await page.reload();
    await expect(page.locator('#scored-attempt-abandoned')).toContainText('0 puntos', { timeout: 15000 });
    await expect(page.locator('#btn-free-practice')).toBeVisible();
    const info = await (await page.request.get(`${API}/simulator/steps/m1_s1`)).json();
    expect(info).toMatchObject({ stepCompleted: true, scoredAttempt: { status: 'abandoned', pointsAwarded: 0 } });
  });

  test('Build WebGL real: Unity carga en el iframe, lee el lanzamiento y recibe el acuse de la plataforma', async ({ page }) => {
    // Hace falta el build entero: un index.html suelto (de un build anterior) no carga nada
    const buildDir = path.resolve('client/public/webgl/Build');
    const buildPresent = fs.existsSync(path.resolve('client/public/webgl/index.html'))
      && fs.existsSync(buildDir) && fs.readdirSync(buildDir).some(f => f.endsWith('.loader.js'));
    test.skip(!buildPresent, 'Build WebGL no generado: menú de Unity CArm → Build WebGL para ArcoC');
    test.setTimeout(240000);

    await performLogin(page, 'student@test.com', 'student123', true);
    await page.request.post(`${API}/progress/m1_v1`);
    const logs = [];
    page.on('console', msg => logs.push(msg.text()));
    const sawLog = (...parts) => logs.some(line => parts.every(p => line.includes(p)));

    await page.goto('/course/practice/m1_s1');
    await startScoredGameFromPage(page);
    const iframe = page.locator('iframe[title^="Simulador C-Arm"]');
    const attemptId = new URL(await iframe.getAttribute('src'), 'http://localhost').searchParams.get('attempt');

    // La plantilla CArmEmbed avisa "ready" cuando Unity terminó de cargar
    await expect(page.locator('aside')).toContainText('Simulador listo', { timeout: 200000 });

    // Unity leyó attempt/step/scene/phase de la URL (WebLaunchContext) y recibió los casos de la partida:
    // página → plantilla → SendMessage("PuentePlataforma", "OnHostMessage") → CaseSession (C#)
    await expect.poll(() => sawLog('[WebLaunch]', attemptId, 'step=m1_s1', 'scene=Simulador', 'phase=1'), { timeout: 15000 }).toBeTruthy();
    await expect.poll(() => sawLog('[CaseSession] Casos recibidos para el intento', attemptId), { timeout: 15000 }).toBeTruthy();

    // Acuse plataforma → Unity: plantilla → SendMessage → PuentePlataforma.OnHostMessage (C#)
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
