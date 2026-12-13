#!/usr/bin/env node
/* global window */
// Juega los 15 minijuegos en el navegador, con la plataforma real, como un estudiante nuevo que recorre el
// curso en orden: marca cada video, abre la práctica, juega la partida con puntos dentro del iframe de Unity y
// finaliza el paso. Comprueba que el resultado llegue a la API (nivel, puntos, errores, dosis y casos).
//
// Requisitos:
//   * Backend con ENABLE_TEST_ENDPOINTS=1 (crea el estudiante con /api/test-reset) y frontend corriendo, o
//     --start-servers para que el script los levante.
//   * En client/public/webgl, un build de DESARROLLO (menú CArm → Build WebGL de desarrollo): solo ese build
//     trae el PuenteDePruebas de Unity y expone window.__carmUnity. El de producción no se puede automatizar.
//     Con --webgl <carpeta> el script pone ese build en la plataforma y al terminar deja el que había.
//
// El puente pulsa los modales de la Dra. Nova y cada juego resuelve su caso a través de sus propios controles
// (Assets/Simulador/Nucleo/PuenteDePruebas.cs, método JugarCaso de cada juego).
//
// También junta los avisos y errores que imprime Unity (console.warn y console.error desde /webgl/). Un carácter
// que falta en la fuente, una excepción o un shader que no carga no cortan la partida, pero salen por ahí. La
// corrida falla si aparece alguno que no esté en AVISOS_CONOCIDOS.
//
// Uso:
//   node scripts/jugar-minijuegos.mjs [--steps m1_s1,m2_s3] [--out carpeta] [--headed] [--celular]
//                                     [--start-servers [--api-port 5100] [--web-port 3100]] [--webgl carpeta]
// --celular juega en un teléfono horizontal de 844×390 con pantalla táctil (el perfil «celular» de profile-webgl.mjs):
// pasa el aviso de pantalla chica, comprueba que Unity reciba layout=compact, su diseño compacto (F7), y juega en
// «Pantalla completa», como la plataforma le pide a quien usa un celular. Anota el tamaño del iframe en la página y en
// pantalla completa: es el del lienzo de Unity, y de él depende cuántos px mide cada control.
// Todo en un comando, con el build de desarrollo del proyecto Unity:
//   npm run play:webgl -- --start-servers --webgl ../Simulador_ArcoEnC_M01/Builds/WebGL-Dev
// --start-servers levanta el backend con una base SQLite vacía y temporal (no toca la de desarrollo) y el
// frontend de Next en otros puertos, y los cierra al terminar.
// Variables: E2E_API_ORIGIN / E2E_WEB_ORIGIN (por defecto localhost:5000 / localhost:3000; con --start-servers
// se usan los puertos propios), TEST_RESET_SECRET.
import { chromium } from '@playwright/test';
import crypto from 'crypto';
import fs from 'fs';
import path from 'path';
import { COURSE_STEPS, isPracticeStep } from '../server/config/curriculum.js';
import { prepareEnvironment, readEnvironmentOptions, runCleanups } from './lib/entorno-local.mjs';

const args = process.argv.slice(2);
const arg = (name, fallback) => {
  const i = args.indexOf(`--${name}`);
  return i >= 0 ? args[i + 1] : fallback;
};
const onlySteps = arg('steps', '') ? arg('steps', '').split(',') : null;
const headed = args.includes('--headed');
const celular = args.includes('--celular');
const outDir = path.resolve(arg('out', celular ? 'test-results/jugar-minijuegos-celular' : 'test-results/jugar-minijuegos'));
// --webgl, --start-servers, --api-port y --web-port: scripts/lib/entorno-local.mjs
const environment = readEnvironmentOptions(args);
const API_ORIGIN = environment.apiOrigin;
const WEB_ORIGIN = environment.webOrigin;
const TEST_SECRET = environment.testSecret;
fs.mkdirSync(outDir, { recursive: true });

// Avisos de Unity que ya se conocen, con su motivo. Cualquier otro aviso o error hace fallar la corrida.
const AVISOS_CONOCIDOS = [
  // Lo escribe el navegador sin pantalla (headless), no el juego: sale igual con el build de producción, que no
  // llama a readPixels (comprobado envolviendo las funciones de WebGL de la página).
  /GPU stall due to ReadPixels/,
];
const esConocido = (texto) => AVISOS_CONOCIDOS.some((re) => re.test(texto));

// ── Partidas ─────────────────────────────────────────────────────────────────

async function createStudent(request) {
  const email = `jugar-15-${Date.now()}@test.local`;
  const password = `Jg${crypto.randomBytes(12).toString('base64url')}9!`;
  const res = await request.post(`${API_ORIGIN}/api/test-reset`, {
    data: { email, password, name: 'Jugador Automático', is_onboarded: true },
    headers: { 'x-test-secret': TEST_SECRET },
  });
  if (!res.ok()) throw new Error(`test-reset respondió ${res.status()}: ¿backend con ENABLE_TEST_ENDPOINTS=1?`);
  return { email, password };
}

const medida = (caja) => (caja ? `${Math.round(caja.width)}×${Math.round(caja.height)}` : '?');

async function playStep(page, step, logs) {
  const t0 = Date.now();
  await page.goto(`${WEB_ORIGIN}/course/practice/${step}`);
  await page.waitForSelector('#btn-start-minigame', { timeout: 30000 });
  const attemptResponse = page.waitForResponse((r) => r.url().endsWith('/api/simulator/attempts') && r.request().method() === 'POST');
  await page.click('#btn-start-minigame');
  // En un teléfono la plataforma avisa primero que la pantalla es chica (F7, decisión D1)
  if (celular && await page.locator('#btn-small-screen-continue').isVisible({ timeout: 3000 }).catch(() => false)) {
    await page.click('#btn-small-screen-continue');
  }
  if (await page.locator('#btn-confirm-start').isVisible({ timeout: 3000 }).catch(() => false)) await page.click('#btn-confirm-start');
  const attempt = await (await attemptResponse).json();

  const iframe = await page.waitForSelector('iframe', { timeout: 30000 });
  const frame = await iframe.contentFrame();
  await frame.waitForFunction(() => window.__carmUnity, null, { timeout: 180000, polling: 500 })
    .catch(() => { throw new Error('el iframe no expone window.__carmUnity: ¿build de producción en client/public/webgl?'); });
  await waitForLog(logs, '[Puente] listo', 60000);
  if (celular && !logs.some((l) => l.includes('[WebLaunch]') && l.includes('layout=compact'))) {
    throw new Error('Unity no recibió layout=compact: la plataforma no abrió el simulador en su diseño compacto');
  }
  // En el teléfono, cuántos px mide cada control depende del iframe: su tamaño es el del lienzo de Unity. Se mide en la
  // página y en «Pantalla completa», donde se juega, como pide la plataforma en un celular
  let enPagina = null;
  let enCompleta = null;
  if (celular) {
    enPagina = await iframe.boundingBox();
    await page.click('#btn-simulator-fullscreen');
    await page.waitForTimeout(1500);
    enCompleta = await iframe.boundingBox();
  }
  // Los casos llegan por postMessage después de "ready": esperar a que el juego muestre su primer modal
  await page.waitForTimeout(2500);

  const resultResponse = page.waitForResponse((r) => /\/api\/simulator\/attempts\/[0-9a-f-]+\/result$/.test(r.url()), { timeout: 480000 });
  await frame.evaluate(() => window.__carmUnity.SendMessage('PuenteDePruebas', 'Jugar', ''));
  const fin = await waitForLog(logs, (l) => l.includes('[Puente] fin') || l.includes('no se resolvió') || l.includes('tiempo agotado'), 420000);
  await page.waitForTimeout(1500);
  await page.screenshot({ path: path.join(outDir, `${step}.png`) });
  if (!fin.includes('[Puente] fin')) throw new Error(fin);

  const result = await (await resultResponse).json();
  const finalize = await page.request.post(`${API_ORIGIN}/api/progress/${step}`);
  return {
    step,
    cases: (attempt.cases || []).map((c) => c.id).join(' '),
    unity: fin.replace(/^.*\[Puente\] fin /, '').trim(),
    level: result.tier ?? '',
    points: result.pointsAwarded ?? '',
    finalized: finalize.ok(),
    seconds: Math.round((Date.now() - t0) / 1000),
    iframe: celular ? { pagina: medida(enPagina), pantallaCompleta: medida(enCompleta) } : undefined,
  };
}

function waitForLog(logs, match, timeout) {
  const test = typeof match === 'string' ? (l) => l.includes(match) : match;
  return new Promise((resolve, reject) => {
    const started = Date.now();
    const timer = setInterval(() => {
      const hit = logs.find(test);
      if (hit) { clearInterval(timer); resolve(hit); }
      else if (Date.now() - started > timeout) { clearInterval(timer); reject(new Error(`sin respuesta de Unity (${typeof match === 'string' ? match : 'fin de partida'})`)); }
    }, 250);
  });
}

async function playAll() {
  const browser = await chromium.launch({ headless: !headed });
  try {
    return await playInBrowser(browser);
  } finally {
    await browser.close().catch(() => {});
  }
}

async function playInBrowser(browser) {
  const context = await browser.newContext(celular
    ? { viewport: { width: 844, height: 390 }, screen: { width: 844, height: 390 }, deviceScaleFactor: 3, isMobile: true, hasTouch: true }
    : { viewport: { width: 1366, height: 860 } });
  const page = await context.newPage();
  const credentials = await createStudent(page.request);
  const login = await page.request.post(`${API_ORIGIN}/api/login`, { data: credentials });
  if (!login.ok()) throw new Error(`login respondió ${login.status()}`);

  let logs = [];
  let avisos = [];
  // Unity termina cada mensaje con un salto de línea. De los avisos y errores basta la primera línea: lo demás
  // es la pila de llamadas, que cambia con cada build.
  page.on('console', (msg) => {
    const t = msg.text().trim();
    // [WebLaunch]: con qué intento, paso y opciones abrió la plataforma al simulador (layout=compact en el teléfono)
    if (t.includes('[Puente]') || t.includes('[WebLaunch]')) { logs.push(t); console.log(`   ${t}`); return; }
    if ((msg.type() === 'warning' || msg.type() === 'error') && (msg.location().url || '').includes('/webgl/')) {
      const texto = t.split('\n')[0].trim();
      avisos.push({ tipo: msg.type() === 'error' ? 'error' : 'aviso', texto });
      console.log(`   ${esConocido(texto) ? '·' : '⚠'} Unity (${msg.type()}): ${texto}`);
    }
  });

  const rows = [];
  for (const step of COURSE_STEPS) {
    if (!isPracticeStep(step)) {
      const r = await page.request.post(`${API_ORIGIN}/api/progress/${step}`);
      if (!r.ok()) throw new Error(`no se pudo marcar ${step}: ${r.status()} ${await r.text()}`);
      continue;
    }
    if (onlySteps && !onlySteps.includes(step)) {
      // Para llegar al paso pedido, los anteriores se dan por jugados con una partida abandonada
      const a = await page.request.post(`${API_ORIGIN}/api/simulator/attempts`, { data: { stepId: step } });
      const { attemptId } = await a.json();
      await page.request.post(`${API_ORIGIN}/api/simulator/attempts/${attemptId}/abandon`);
      await page.request.post(`${API_ORIGIN}/api/progress/${step}`);
      continue;
    }
    console.log(`▶ ${step}`);
    logs = [];
    avisos = [];
    try {
      const row = await playStep(page, step, logs);
      row.avisos = avisos;
      rows.push(row);
      const iframe = row.iframe ? ` · iframe de ${row.iframe.pagina} px en la página y ${row.iframe.pantallaCompleta} en pantalla completa` : '';
      console.log(`  ✔ ${step}: ${row.unity} · nivel ${row.level} · +${row.points} pts · ${row.seconds} s${iframe}`);
    } catch (err) {
      rows.push({ step, error: String(err.message || err), avisos });
      console.log(`  ✘ ${step}: ${err.message || err}`);
      await page.screenshot({ path: path.join(outDir, `${step}-error.png`) }).catch(() => {});
      const r = await page.request.post(`${API_ORIGIN}/api/progress/${step}`);
      if (!r.ok()) break; // sin la partida registrada no se puede seguir la malla
    }
  }
  return rows;
}

let exitCode = 1;
try {
  await prepareEnvironment(environment);
  const rows = await playAll();

  fs.writeFileSync(path.join(outDir, 'resultado.json'), JSON.stringify(rows, null, 2));
  if (celular) console.log('\nTeléfono horizontal de 844×390, táctil, con el diseño compacto del simulador y en «Pantalla completa».');
  console.log('\n| Paso | Casos | Unity | Nivel | Puntos | Finalizado | Segundos | Avisos de Unity |\n|---|---|---|---|---|---|---|---|');
  for (const r of rows) {
    const nuevos = r.avisos.filter((a) => !esConocido(a.texto)).length;
    const columna = `${nuevos}${r.avisos.length > nuevos ? ` (+${r.avisos.length - nuevos} conocidos)` : ''}`;
    console.log(r.error ? `| ${r.step} | — | **${r.error}** | | | | | ${columna} |`
      : `| ${r.step} | ${r.cases} | ${r.unity} | ${r.level} | ${r.points} | ${r.finalized ? 'sí' : 'NO'} | ${r.seconds} | ${columna} |`);
  }
  // Cada aviso distinto una vez, con los pasos donde salió
  const distintos = new Map();
  for (const r of rows) {
    for (const a of r.avisos) {
      const clave = `${a.tipo}: ${a.texto}`;
      if (!distintos.has(clave)) distintos.set(clave, new Set());
      distintos.get(clave).add(r.step);
    }
  }
  for (const [clave, pasos] of distintos) {
    console.log(`${esConocido(clave) ? '· conocido' : '⚠ NUEVO'} · ${clave} · ${[...pasos].join(' ')}`);
  }
  const nuevos = [...distintos.keys()].filter((clave) => !esConocido(clave));
  if (nuevos.length) console.log(`✘ Unity imprimió ${nuevos.length} aviso(s) o error(es) que no están en AVISOS_CONOCIDOS.`);
  exitCode = rows.some((r) => r.error) || nuevos.length ? 1 : 0;
} catch (err) {
  console.error(`✘ ${err.message || err}`);
} finally {
  runCleanups();
}
process.exit(exitCode);
