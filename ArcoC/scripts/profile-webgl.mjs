/* global window, document, localStorage, requestAnimationFrame */
// Perfil de rendimiento del simulador WebGL dentro de la plataforma (build real, casos entregados por la API).
//
// Abre una fase de cada módulo como práctica libre, espera el mensaje «ready» del build y mide en el
// navegador: tiempo de carga, duración de los cuadros (promedio, p95, % sobre 33 ms), CPU de Unity por cuadro,
// tareas largas, memoria de JavaScript y memoria de WebAssembly de Unity. Repite con perfiles de PC y de celular / tableta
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
//                                  [--shots carpeta] [--jugar] [--cpuprofile carpeta]
//
// Para comparar dos builds: --webgl con la carpeta de cada uno (el script lo pone en la plataforma y al terminar
// deja el que había) y --out para guardar el resultado. El JSON trae los archivos del build y sus tamaños.
// --shots guarda dos capturas del simulador (el iframe) en cada fase, al llegar «ready» y un segundo después: lo
// que ve el estudiante al cargar (p. ej., si el splash de Unity tapa el juego). Se toman durante la espera previa
// a la medición.
// La CPU de Unity es lo que tarda cada cuadro de Unity en el hilo principal: el callback de requestAnimationFrame
// del iframe, que corre el PlayerLoop y manda el dibujado a WebGL. A diferencia de los FPS, no la tapa la espera
// del monitor (60 Hz): muestra cuánto margen queda en cada cuadro, y por eso compara mejor dos builds.
// Los dibujos por cuadro son las llamadas de dibujo de WebGL (drawElements, drawArrays y sus variantes) dentro de
// ese callback. En WebGL cada una pasa por JavaScript y cuesta CPU: un cambio que ahorra trabajo de Unity pero suma
// dibujos (por ejemplo, partir un lienzo de uGUI) puede salir más caro.
// --jugar mide mientras el PuenteDePruebas juega la fase (como scripts/jugar-minijuegos.mjs), desde que empieza
// el primer caso: necesita el build de desarrollo (--webgl ../Simulador_ArcoEnC_M01/Builds/WebGL-Dev), que es más
// lento que el de producción, así que sirve para comparar dos builds de desarrollo entre sí. Sin --jugar se mide
// la pantalla de inicio del juego, sin partida.
// --cpuprofile graba un perfil de CPU del navegador (DevTools, dominio Profiler) mientras mide cada fase y lo guarda
// como <perfil>-<fase>.cpuprofile, que se abre en DevTools → Performance. Con el build de desarrollo, que trae los
// nombres de las funciones del motor, imprime el tiempo de cada sistema del PlayerLoop de Unity y las funciones con
// más tiempo propio (scripts/lib/perfil-cpu.mjs). El muestreo también cuesta CPU: las cifras de esa corrida no se
// comparan con las de una corrida sin la opción.
// Variables: E2E_API_ORIGIN / E2E_WEB_ORIGIN (por defecto localhost:5000 / localhost:3000; con --start-servers
// se usan los puertos propios), TEST_RESET_SECRET.
import { chromium } from '@playwright/test';
import crypto from 'crypto';
import fs from 'fs';
import path from 'path';
import { describePublicBuild, prepareEnvironment, readEnvironmentOptions, runCleanups } from './lib/entorno-local.mjs';
import { resumirPerfilCpu } from './lib/perfil-cpu.mjs';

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
const jugar = process.argv.includes('--jugar');
const cpuProfileDir = arg('cpuprofile', '');

// Se inyecta en la página y en el iframe antes de cargar: guarda la memoria de WebAssembly que crea Unity,
// la hora del mensaje «ready» del build y, en el iframe, cuánto tarda cada cuadro de Unity.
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
  if (window.top !== window && !window.__rafOriginal) {
    // Unity corre cada cuadro en un callback de requestAnimationFrame: se toma el tiempo de cada uno mientras
    // measureFrames lo pide (window.__cpuMidiendo)
    const original = window.requestAnimationFrame.bind(window);
    window.__rafOriginal = original;
    window.__cpuUnity = [];
    window.__dibujos = 0;
    window.__dibujosPorCuadro = [];
    for (const Contexto of [window.WebGL2RenderingContext, window.WebGLRenderingContext]) {
      if (!Contexto) continue;
      for (const fn of ['drawElements', 'drawArrays', 'drawElementsInstanced', 'drawArraysInstanced', 'drawRangeElements']) {
        const dibujar = Contexto.prototype[fn];
        if (typeof dibujar !== 'function') continue;
        Contexto.prototype[fn] = function () {
          window.__dibujos++;
          return dibujar.apply(this, arguments);
        };
      }
    }
    window.requestAnimationFrame = (callback) => original((time) => {
      const start = performance.now();
      const dibujos = window.__dibujos;
      try {
        callback(time);
      } finally {
        if (window.__cpuMidiendo) {
          window.__cpuUnity.push(performance.now() - start);
          window.__dibujosPorCuadro.push(window.__dibujos - dibujos);
        }
      }
    });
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
    // El requestAnimationFrame sin cronómetro (initScript): el de la medición no cuenta como cuadro de Unity
    const raf = window.__rafOriginal || requestAnimationFrame;
    const deltas = [];
    const longTasks = [];
    let observer = null;
    try {
      observer = new PerformanceObserver((list) => {
        for (const entry of list.getEntries()) longTasks.push(entry.duration);
      });
      observer.observe({ type: 'longtask', buffered: false });
    } catch { /* sin soporte de longtask */ }
    window.__cpuUnity = [];
    window.__dibujosPorCuadro = [];
    window.__cpuMidiendo = true;
    await new Promise((resolve) => {
      let last = performance.now();
      const start = last;
      function tick(now) {
        deltas.push(now - last);
        last = now;
        if (now - start < duration) raf(tick);
        else resolve();
      }
      raf(tick);
    });
    window.__cpuMidiendo = false;
    if (observer) observer.disconnect();
    const cpu = [...(window.__cpuUnity || [])].sort((a, b) => a - b);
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
      cpuAvgMs: cpu.length ? cpu.reduce((s, d) => s + d, 0) / cpu.length : null,
      cpuP95Ms: cpu.length ? cpu[Math.min(cpu.length - 1, Math.floor(0.95 * cpu.length))] : null,
      cpuMaxMs: cpu.length ? cpu[cpu.length - 1] : null,
      drawsAvg: window.__dibujosPorCuadro && window.__dibujosPorCuadro.length
        ? window.__dibujosPorCuadro.reduce((s, d) => s + d, 0) / window.__dibujosPorCuadro.length : null,
      drawsMax: window.__dibujosPorCuadro && window.__dibujosPorCuadro.length ? Math.max(...window.__dibujosPorCuadro) : null,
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

function fmt(ms) {
  return ms == null ? 'n/d' : ms.toFixed(1);
}

// Espera una línea [Puente] de la consola de Unity (como scripts/jugar-minijuegos.mjs)
function waitForLog(logs, text, timeout) {
  return new Promise((resolve, reject) => {
    const started = Date.now();
    const timer = setInterval(() => {
      const hit = logs.find((l) => l.includes(text));
      if (hit) { clearInterval(timer); resolve(hit); }
      else if (Date.now() - started > timeout) { clearInterval(timer); reject(new Error(`sin «${text}» de Unity`)); }
    }, 250);
  });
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
  let logs = [];
  if (jugar) page.on('console', (msg) => { const t = msg.text().trim(); if (t.includes('[Puente]')) logs.push(t); });
  const results = [];
  for (const step of steps) {
    logs = [];
    await cdp.send('Emulation.setCPUThrottlingRate', { rate: 1 });
    await page.goto(`${WEB_ORIGIN}/course/practice/${step}`);
    await page.waitForSelector('#btn-start-minigame, #btn-free-practice', { timeout: 30000 });
    if (await page.locator('#btn-free-practice').isVisible()) await page.click('#btn-free-practice');
    await page.click('#btn-start-minigame');
    // En el perfil celular la plataforma avisa primero que la pantalla es chica (F7, D1)
    if (await page.locator('#btn-small-screen-continue').isVisible({ timeout: 3000 }).catch(() => false)) {
      await page.click('#btn-small-screen-continue');
    }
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
    if (jugar) {
      const hasBridge = await frame.evaluate(() => !!window.__carmUnity);
      if (!hasBridge) throw new Error('--jugar necesita el build de desarrollo, que trae el PuenteDePruebas: --webgl ../Simulador_ArcoEnC_M01/Builds/WebGL-Dev');
      await waitForLog(logs, '[Puente] listo', 60000);
      await frame.evaluate(() => window.__carmUnity.SendMessage('PuenteDePruebas', 'Jugar', ''));
      // El puente cierra los modales de la Dra. Nova y abre el primer caso
      await waitForLog(logs, '[Puente] caso 1/', 60000);
    }
    if (cpuProfileDir) {
      await cdp.send('Profiler.enable');
      // 0,25 ms: un cuadro de Unity en PC dura 1–2 ms
      await cdp.send('Profiler.setSamplingInterval', { interval: 250 });
      await cdp.send('Profiler.start');
    }
    const stats = await measureFrames(frame, seconds * 1000);
    if (cpuProfileDir) {
      const { profile: cpuProfile } = await cdp.send('Profiler.stop');
      fs.mkdirSync(cpuProfileDir, { recursive: true });
      const file = path.join(cpuProfileDir, `${name}-${step}.cpuprofile`);
      fs.writeFileSync(file, JSON.stringify(cpuProfile));
      console.log(`🔬 Perfil de CPU de ${profile.label} · ${step}: ${file}`);
      for (const line of resumirPerfilCpu(cpuProfile)) console.log(line);
    }
    const row = { profile: profile.label, step, jugando: jugar, loadSec: (readyAt - t0) / 1000, ...stats };
    results.push(row);
    console.log(`${profile.label} · ${step}${jugar ? ' jugando' : ''}: ${row.fps.toFixed(1)} fps, p95 ${row.p95Ms.toFixed(1)} ms, `
      + `>33 ms ${(row.over33 * 100).toFixed(1)} %, CPU de Unity ${fmt(row.cpuAvgMs)} ms (p95 ${fmt(row.cpuP95Ms)}), `
      + `${fmt(row.drawsAvg)} dibujos por cuadro, `
      + `carga ${row.loadSec.toFixed(1)} s, `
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

    console.log('\n| Perfil | Fase | Carga (s) | FPS | p95 (ms) | >33 ms | CPU Unity prom / p95 / máx (ms) | Dibujos por cuadro (prom / máx) | Tareas largas | Heap JS (MB) | WASM (MB) | Canvas |');
    console.log('|---|---|---|---|---|---|---|---|---|---|---|---|');
    for (const r of all) {
      console.log(`| ${r.profile} | ${r.step}${r.jugando ? ' jugando' : ''} | ${r.loadSec.toFixed(1)} | ${r.fps.toFixed(1)} | ${r.p95Ms.toFixed(1)} | `
        + `${(r.over33 * 100).toFixed(1)} % | ${fmt(r.cpuAvgMs)} / ${fmt(r.cpuP95Ms)} / ${fmt(r.cpuMaxMs)} | `
        + `${fmt(r.drawsAvg)} / ${r.drawsMax ?? 'n/d'} | `
        + `${r.longTasks} (máx ${r.longTaskMaxMs.toFixed(0)} ms) | `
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
