/* global window, document, localStorage, requestAnimationFrame */
// Perfil de rendimiento del simulador WebGL dentro de la plataforma (build real, casos entregados por la API).
//
// Abre una fase de cada módulo como práctica libre, espera el mensaje «ready» del build y mide en el
// navegador: tiempo de carga, duración de los cuadros (promedio, p95, % sobre 33 ms), tareas largas,
// memoria de JavaScript y memoria de WebAssembly de Unity. Repite con perfiles de PC y de celular / tableta
// emulados (viewport táctil y CPU frenada con DevTools: Emulation.setCPUThrottlingRate).
//
// La emulación NO reemplaza un equipo real: la GPU, el navegador y la memoria siguen siendo los del PC.
// Para un teléfono o tableta real, abrir la plataforma en el equipo y usar la depuración remota de Chrome
// (chrome://inspect) o Safari; este script sirve de línea base y para comparar antes/después.
//
// Requisitos: backend con ENABLE_TEST_ENDPOINTS=1 (crea un estudiante de perfil con el curso completo) y
// frontend en marcha, o --start-servers para que el script los levante. Corre con navegador visible: en modo
// headless Chromium dibuja WebGL por software.
//
//   node scripts/profile-webgl.mjs [--steps m1_s1,m2_s1] [--profiles pc,celular] [--seconds 15] [--out perfil.json]
//                                  [--start-servers [--api-port 5100] [--web-port 3100]] [--webgl carpeta]
//                                  [--shots carpeta]
//
// Para comparar dos builds: --webgl con la carpeta de cada uno (el script lo pone en la plataforma y al terminar
// deja el que había) y --out para guardar el resultado. El JSON trae los archivos del build y sus tamaños.
// --shots guarda dos capturas del simulador (el iframe) en cada fase, al llegar «ready» y un segundo después: lo
// que ve el estudiante al cargar (p. ej., si el splash de Unity tapa el juego). Se toman durante la espera previa
// a la medición.
// Variables: E2E_API_ORIGIN / E2E_WEB_ORIGIN (por defecto localhost:5000 / localhost:3000; con --start-servers
// se usan los puertos propios), TEST_RESET_SECRET.
import { chromium } from '@playwright/test';
import crypto from 'crypto';
import fs from 'fs';
import path from 'path';
import { describePublicBuild, prepareEnvironment, readEnvironmentOptions, runCleanups } from './lib/entorno-local.mjs';

// --webgl, --start-servers, --api-port y --web-port: scripts/lib/entorno-local.mjs
const environment = readEnvironmentOptions(process.argv.slice(2));
const API_ORIGIN = environment.apiOrigin;
const WEB_ORIGIN = environment.webOrigin;
const TEST_SECRET = environment.testSecret;

const PROFILES = {
  pc: { label: 'PC 1366×768', viewport: { width: 1366, height: 768 }, cpu: 1 },
  'pc-fhd': { label: 'PC 1920×1080', viewport: { width: 1920, height: 1080 }, cpu: 1 },
  tableta: {
    label: 'Tableta 1024×768 táctil, CPU ×4, 4G',
    viewport: { width: 1024, height: 768 }, deviceScaleFactor: 2, isMobile: true, hasTouch: true, cpu: 4, network: '4g',
  },
  celular: {
    label: 'Celular 844×390 horizontal táctil, CPU ×6, 4G',
    viewport: { width: 844, height: 390 }, deviceScaleFactor: 3, isMobile: true, hasTouch: true, cpu: 6, network: '4g',
  },
};

// Red emulada (perfil «Fast 4G» de DevTools: 9 Mbit/s de bajada, 1,5 de subida, 60 ms de latencia).
// Sin ella, la carga mide la descarga desde localhost.
const NETWORKS = {
  '4g': { offline: false, latency: 60, downloadThroughput: (9 * 1024 * 1024) / 8, uploadThroughput: (1.5 * 1024 * 1024) / 8 },
};

function arg(name, fallback) {
  const i = process.argv.indexOf(`--${name}`);
  return i > 0 && process.argv[i + 1] ? process.argv[i + 1] : fallback;
}

const steps = arg('steps', 'm1_s1,m2_s1,m3_s1,m4_s1,m5_s1').split(',');
const profileNames = arg('profiles', 'pc,pc-fhd,tableta,celular').split(',');
const shotsDir = arg('shots', '');
const seconds = Number(arg('seconds', '15'));
const outFile = arg('out', null);

// Se inyecta en la página y en el iframe antes de cargar: guarda la memoria de WebAssembly que crea Unity
// y la hora del mensaje «ready» del build.
function initScript() {
  if (typeof WebAssembly !== 'undefined' && !WebAssembly.__perfPatched) {
    const Original = WebAssembly.Memory;
    const Patched = function (descriptor) {
      const memory = new Original(descriptor);
      (window.__wasmMemories = window.__wasmMemories || []).push(memory);
      return memory;
    };
    Patched.prototype = Original.prototype;
    WebAssembly.Memory = Patched;
    // Si el módulo exporta su memoria en vez de importarla, se toma de la instancia
    const keepExports = (result) => {
      const instance = result && (result.instance || result);
      const exports = instance && instance.exports;
      if (exports) {
        for (const value of Object.values(exports)) {
          if (value instanceof Original) (window.__wasmMemories = window.__wasmMemories || []).push(value);
        }
      }
      return result;
    };
    for (const fn of ['instantiate', 'instantiateStreaming']) {
      const original = WebAssembly[fn];
      if (typeof original === 'function') {
        WebAssembly[fn] = function (...args) { return original.apply(this, args).then(keepExports); };
      }
    }
    WebAssembly.__perfPatched = true;
  }
  if (window.top === window) {
    localStorage.setItem('tour_completed_arco', 'true');
    window.addEventListener('message', (event) => {
      const data = event.data;
      if (data && data.source === 'carm-sim' && data.type === 'ready' && !window.__simReadyAt) {
        window.__simReadyAt = performance.now();
      }
    });
  }
}

// Mide los cuadros dentro del iframe: Unity dibuja en requestAnimationFrame, así que un cuadro de Unity
// que tarda más de 16,7 ms estira el intervalo entre dos callbacks.
async function measureFrames(frame, ms) {
  return frame.evaluate(async (duration) => {
    const deltas = [];
    const longTasks = [];
    let observer = null;
    try {
      observer = new PerformanceObserver((list) => {
        for (const entry of list.getEntries()) longTasks.push(entry.duration);
      });
      observer.observe({ type: 'longtask', buffered: false });
    } catch { /* sin soporte de longtask */ }
    await new Promise((resolve) => {
      let last = performance.now();
      const start = last;
      function tick(now) {
        deltas.push(now - last);
        last = now;
        if (now - start < duration) requestAnimationFrame(tick);
        else resolve();
      }
      requestAnimationFrame(tick);
    });
    if (observer) observer.disconnect();
    deltas.shift();
    const sorted = [...deltas].sort((a, b) => a - b);
    const avg = deltas.reduce((s, d) => s + d, 0) / deltas.length;
    const pct = (p) => sorted[Math.min(sorted.length - 1, Math.floor(p * sorted.length))];
    const memories = [...new Set(window.__wasmMemories || [])];
    const wasmBytes = memories.reduce((s, m) => s + m.buffer.byteLength, 0);
    return {
      frames: deltas.length,
      fps: 1000 / avg,
      avgMs: avg,
      p50Ms: pct(0.5),
      p95Ms: pct(0.95),
      maxMs: sorted[sorted.length - 1],
      over33: deltas.filter((d) => d > 33.4).length / deltas.length,
      longTasks: longTasks.length,
      longTaskMaxMs: longTasks.length ? Math.max(...longTasks) : 0,
      jsHeapMB: performance.memory ? performance.memory.usedJSHeapSize / 1048576 : null,
      wasmMB: wasmBytes ? wasmBytes / 1048576 : null,
      canvas: (() => {
        const c = document.querySelector('#unity-canvas');
        return c ? `${c.width}×${c.height}` : null;
      })(),
    };
  }, ms);
}

async function createProfileStudent(request) {
  const email = `perfil-webgl-${Date.now()}@test.local`;
  const password = `Pf${crypto.randomBytes(12).toString('base64url')}9!`;
  const res = await request.post(`${API_ORIGIN}/api/test-reset`, {
    data: { email, password, name: 'Perfil WebGL', is_onboarded: true, complete_course: true },
    headers: { 'x-test-secret': TEST_SECRET },
  });
  if (!res.ok()) throw new Error(`test-reset respondió ${res.status()}: ¿backend con ENABLE_TEST_ENDPOINTS=1?`);
  return { email, password };
}

async function runProfile(browser, name, credentials) {
  const profile = PROFILES[name];
  if (!profile) throw new Error(`Perfil desconocido: ${name}`);
  const context = await browser.newContext({
    viewport: profile.viewport,
    deviceScaleFactor: profile.deviceScaleFactor || 1,
    isMobile: !!profile.isMobile,
    hasTouch: !!profile.hasTouch,
  });
  await context.addInitScript(initScript);
  const page = await context.newPage();
  const login = await page.request.post(`${API_ORIGIN}/api/login`, { data: credentials });
  if (!login.ok()) throw new Error(`login respondió ${login.status()}`);

  const cdp = await context.newCDPSession(page);
  if (profile.network) {
    await cdp.send('Network.enable');
    // Caché desactivada: cada fase vuelve a descargar el build, como la primera visita
    await cdp.send('Network.setCacheDisabled', { cacheDisabled: true });
    await cdp.send('Network.emulateNetworkConditions', NETWORKS[profile.network]);
  }
  const results = [];
  for (const step of steps) {
    await cdp.send('Emulation.setCPUThrottlingRate', { rate: 1 });
    await page.goto(`${WEB_ORIGIN}/course/practice/${step}`);
    await page.waitForSelector('#btn-start-minigame, #btn-free-practice', { timeout: 30000 });
    if (await page.locator('#btn-free-practice').isVisible()) await page.click('#btn-free-practice');
    await page.click('#btn-start-minigame');
    if (await page.locator('#btn-confirm-start').isVisible({ timeout: 3000 }).catch(() => false)) {
      await page.click('#btn-confirm-start');
    }
    // El freno de CPU corre desde el inicio de la carga: un equipo lento también descarga y compila lento
    await cdp.send('Emulation.setCPUThrottlingRate', { rate: profile.cpu });
    const t0 = await page.evaluate(() => performance.now());
    await page.waitForFunction(() => window.__simReadyAt, null, { timeout: 180000, polling: 250 });
    const readyAt = await page.evaluate(() => window.__simReadyAt);
    const frameHandle = await page.waitForSelector('iframe');
    const frame = await frameHandle.contentFrame();
    // Escena, casos y primer dibujado del HUD: 5 s, con las capturas de --shots al principio
    if (shotsDir) {
      fs.mkdirSync(shotsDir, { recursive: true });
      // Del iframe y no de la página: en el celular el juego puede quedar fuera de la vista. Centrado, para que
      // la cabecera fija de la plataforma no tape la barra superior del juego
      await frameHandle.evaluate((el) => el.scrollIntoView({ block: 'center' }));
      await frameHandle.screenshot({ path: path.join(shotsDir, `${name}-${step}-ready.png`) });
      await page.waitForTimeout(1000);
      await frameHandle.screenshot({ path: path.join(shotsDir, `${name}-${step}-1s.png`) });
      await page.waitForTimeout(4000);
    } else {
      await page.waitForTimeout(5000);
    }
    const stats = await measureFrames(frame, seconds * 1000);
    const row = { profile: profile.label, step, loadSec: (readyAt - t0) / 1000, ...stats };
    results.push(row);
    console.log(`${profile.label} · ${step}: ${row.fps.toFixed(1)} fps, p95 ${row.p95Ms.toFixed(1)} ms, `
      + `>33 ms ${(row.over33 * 100).toFixed(1)} %, carga ${row.loadSec.toFixed(1)} s, `
      + `wasm ${row.wasmMB ? row.wasmMB.toFixed(0) + ' MB' : 'n/d'}, canvas ${row.canvas}`);
  }
  await cdp.send('Emulation.setCPUThrottlingRate', { rate: 1 });
  await context.close();
  return results;
}

let exitCode = 1;
try {
  await prepareEnvironment(environment);
  const build = describePublicBuild();
  const buildBytes = build.reduce((s, f) => s + f.bytes, 0);
  console.log(`📐 Build: ${(buildBytes / 1048576).toFixed(2)} MB (`
    + `${build.map((f) => `${f.file.replace(/^[0-9a-f]{32}\./, '')} ${(f.bytes / 1024).toFixed(0)} KB`).join(', ')})`);

  const browser = await chromium.launch({ headless: false, args: ['--ignore-gpu-blocklist'] });
  try {
    const ctx = await browser.newContext();
    const credentials = await createProfileStudent(ctx.request);
    await ctx.close();
    const all = [];
    for (const name of profileNames) all.push(...(await runProfile(browser, name, credentials)));

    console.log('\n| Perfil | Fase | Carga (s) | FPS | p95 (ms) | >33 ms | Tareas largas | Heap JS (MB) | WASM (MB) | Canvas |');
    console.log('|---|---|---|---|---|---|---|---|---|---|');
    for (const r of all) {
      console.log(`| ${r.profile} | ${r.step} | ${r.loadSec.toFixed(1)} | ${r.fps.toFixed(1)} | ${r.p95Ms.toFixed(1)} | `
        + `${(r.over33 * 100).toFixed(1)} % | ${r.longTasks} (máx ${r.longTaskMaxMs.toFixed(0)} ms) | `
        + `${r.jsHeapMB ? r.jsHeapMB.toFixed(0) : 'n/d'} | ${r.wasmMB ? r.wasmMB.toFixed(0) : 'n/d'} | ${r.canvas} |`);
    }
    if (outFile) fs.writeFileSync(outFile, JSON.stringify({ build, buildBytes, rows: all }, null, 2));
  } finally {
    await browser.close();
  }
  exitCode = 0;
} catch (err) {
  console.error(`✘ ${err.message || err}`);
} finally {
  runCleanups();
}
process.exit(exitCode);
