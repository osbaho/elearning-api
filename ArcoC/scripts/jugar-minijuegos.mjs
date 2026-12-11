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
// Uso:
//   node scripts/jugar-minijuegos.mjs [--steps m1_s1,m2_s3] [--out carpeta] [--headed]
//                                     [--start-servers [--api-port 5100] [--web-port 3100]] [--webgl carpeta]
// Todo en un comando, con el build de desarrollo del proyecto Unity:
//   npm run play:webgl -- --start-servers --webgl ../Simulador_ArcoEnC_M01/Builds/WebGL-Dev
// --start-servers levanta el backend con una base SQLite vacía y temporal (no toca la de desarrollo) y el
// frontend de Next en otros puertos, y los cierra al terminar.
// Variables: E2E_API_ORIGIN / E2E_WEB_ORIGIN (por defecto localhost:5000 / localhost:3000; con --start-servers
// se usan los puertos propios), TEST_RESET_SECRET.
import { chromium } from '@playwright/test';
import { spawn, spawnSync } from 'child_process';
import crypto from 'crypto';
import fs from 'fs';
import net from 'net';
import os from 'os';
import path from 'path';
import { fileURLToPath } from 'url';
import { COURSE_STEPS, isPracticeStep } from '../server/config/curriculum.js';

const arcoRoot = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');

const args = process.argv.slice(2);
const arg = (name, fallback) => {
  const i = args.indexOf(`--${name}`);
  return i >= 0 ? args[i + 1] : fallback;
};
const onlySteps = arg('steps', '') ? arg('steps', '').split(',') : null;
const outDir = path.resolve(arg('out', 'test-results/jugar-minijuegos'));
const headed = args.includes('--headed');
const startServers = args.includes('--start-servers');
const webglDir = arg('webgl', '');
const apiPort = Number(arg('api-port', 5100));
const webPort = Number(arg('web-port', 3100));

const API_ORIGIN = startServers ? `http://localhost:${apiPort}` : process.env.E2E_API_ORIGIN || 'http://localhost:5000';
const WEB_ORIGIN = startServers ? `http://localhost:${webPort}` : process.env.E2E_WEB_ORIGIN || 'http://localhost:3000';
const TEST_SECRET = process.env.TEST_RESET_SECRET || 'test-reset-secret-local';
fs.mkdirSync(outDir, { recursive: true });

// Lo que hay que deshacer al terminar, en orden inverso (también con Ctrl+C o un error)
const cleanups = [];
function runCleanups() {
  while (cleanups.length) {
    try { cleanups.pop()(); } catch (err) { console.error(`⚠ Al limpiar: ${err.message || err}`); }
  }
}
process.on('SIGINT', () => { runCleanups(); process.exit(130); });

// ── Build WebGL que se juega (--webgl) ────────────────────────────────────────

function useWebglBuild(dir) {
  const source = path.resolve(dir);
  const buildDir = path.join(source, 'Build');
  if (!fs.existsSync(buildDir) || !fs.readdirSync(buildDir).some((f) => f.endsWith('.loader.js'))) {
    throw new Error(`${source} no tiene un build WebGL completo (Build/*.loader.js)`);
  }
  const publicWebgl = path.join(arcoRoot, 'client', 'public', 'webgl');
  let backup = null;
  if (fs.existsSync(publicWebgl)) {
    // Copia fuera del repo (y fuera de public/, que Next sirve): si el proceso se corta, queda ahí
    backup = fs.mkdtempSync(path.join(os.tmpdir(), 'carm-webgl-antes-'));
    fs.cpSync(publicWebgl, backup, { recursive: true });
    console.log(`📦 El build de client/public/webgl quedó copiado en ${backup}; se repone al terminar.`);
  }
  cleanups.push(() => {
    fs.rmSync(publicWebgl, { recursive: true, force: true });
    if (backup) {
      fs.cpSync(backup, publicWebgl, { recursive: true });
      fs.rmSync(backup, { recursive: true, force: true });
    }
  });
  fs.rmSync(publicWebgl, { recursive: true, force: true });
  fs.cpSync(source, publicWebgl, { recursive: true });
  console.log(`🎮 Build en la plataforma: ${source}`);
}

// ── Servidores propios (--start-servers) ──────────────────────────────────────

function portInUse(port) {
  return new Promise((resolve) => {
    const socket = net.connect({ port, host: '127.0.0.1' });
    socket.once('connect', () => { socket.destroy(); resolve(true); });
    socket.once('error', () => resolve(false));
  });
}

function startProcess(name, command, commandArgs, env, shell) {
  const child = spawn(command, commandArgs, {
    cwd: arcoRoot, env, shell, stdio: ['ignore', 'pipe', 'pipe'], detached: process.platform !== 'win32',
  });
  // Las últimas líneas de salida, para explicar un arranque fallido
  const tail = [];
  const keep = (chunk) => {
    tail.push(...String(chunk).split(/\r?\n/).filter(Boolean));
    tail.splice(0, Math.max(0, tail.length - 25));
  };
  child.stdout.on('data', keep);
  child.stderr.on('data', keep);
  cleanups.push(() => {
    if (child.exitCode !== null) return;
    // npm y Next dejan procesos hijos: se cierra el árbol entero
    if (process.platform === 'win32') spawnSync('taskkill', ['/PID', String(child.pid), '/T', '/F'], { stdio: 'ignore' });
    else { try { process.kill(-child.pid, 'SIGTERM'); } catch { /* ya terminó */ } }
  });
  return { name, child, tail };
}

async function waitForUrl(proc, url, timeoutMs) {
  const started = Date.now();
  while (Date.now() - started < timeoutMs) {
    if (proc.child.exitCode !== null) throw new Error(`${proc.name} terminó antes de responder:\n${proc.tail.join('\n')}`);
    try {
      const r = await fetch(url);
      if (r.ok) return;
    } catch { /* todavía no responde */ }
    await new Promise((r) => setTimeout(r, 1000));
  }
  throw new Error(`${proc.name} no respondió en ${timeoutMs / 1000} s (${url}):\n${proc.tail.join('\n')}`);
}

async function startOwnServers() {
  for (const port of [apiPort, webPort]) {
    if (await portInUse(port)) throw new Error(`El puerto ${port} está ocupado: elige otro con --api-port / --web-port.`);
  }
  // Base vacía y desechable: el backend la crea con migraciones y seeds, y nada toca la de desarrollo
  const dbDir = fs.mkdtempSync(path.join(os.tmpdir(), 'carm-play-db-'));
  cleanups.push(() => fs.rmSync(dbDir, { recursive: true, force: true }));
  const api = startProcess('El backend', process.execPath, ['server.js'], {
    ...process.env,
    PORT: String(apiPort),
    // Vacía (no ausente) para que dotenv no la tome del .env: así el backend usa la SQLite temporal
    DATABASE_URL: '',
    SQLITE_PATH: path.join(dbDir, 'database.sqlite'),
    ENABLE_TEST_ENDPOINTS: '1',
    TEST_RESET_SECRET: TEST_SECRET,
    ADMIN_DIGEST_ENABLED: '0',
    ALLOWED_ORIGINS: WEB_ORIGIN,
    CLIENT_URL: WEB_ORIGIN,
  }, false);
  const web = startProcess('El frontend', 'npm', ['--workspace=client', 'run', 'dev', '--', '-p', String(webPort)], {
    ...process.env,
    NEXT_PUBLIC_API_URL: `${API_ORIGIN}/api`,
    NEXT_PUBLIC_SOCKET_URL: API_ORIGIN,
  }, process.platform === 'win32');
  await waitForUrl(api, `${API_ORIGIN}/api/health`, 60000);
  await waitForUrl(web, WEB_ORIGIN, 180000);
  console.log(`🚀 Backend en ${API_ORIGIN} (base temporal) y frontend en ${WEB_ORIGIN}`);
}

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

async function playStep(page, step, logs) {
  const t0 = Date.now();
  await page.goto(`${WEB_ORIGIN}/course/practice/${step}`);
  await page.waitForSelector('#btn-start-minigame', { timeout: 30000 });
  const attemptResponse = page.waitForResponse((r) => r.url().endsWith('/api/simulator/attempts') && r.request().method() === 'POST');
  await page.click('#btn-start-minigame');
  if (await page.locator('#btn-confirm-start').isVisible({ timeout: 3000 }).catch(() => false)) await page.click('#btn-confirm-start');
  const attempt = await (await attemptResponse).json();

  const frame = await (await page.waitForSelector('iframe', { timeout: 30000 })).contentFrame();
  await frame.waitForFunction(() => window.__carmUnity, null, { timeout: 180000, polling: 500 })
    .catch(() => { throw new Error('el iframe no expone window.__carmUnity: ¿build de producción en client/public/webgl?'); });
  await waitForLog(logs, '[Puente] listo', 60000);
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
  const context = await browser.newContext({ viewport: { width: 1366, height: 860 } });
  const page = await context.newPage();
  const credentials = await createStudent(page.request);
  const login = await page.request.post(`${API_ORIGIN}/api/login`, { data: credentials });
  if (!login.ok()) throw new Error(`login respondió ${login.status()}`);

  let logs = [];
  // Unity termina cada mensaje con un salto de línea
  page.on('console', (msg) => { const t = msg.text().trim(); if (t.includes('[Puente]')) { logs.push(t); console.log(`   ${t}`); } });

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
    try {
      const row = await playStep(page, step, logs);
      rows.push(row);
      console.log(`  ✔ ${step}: ${row.unity} · nivel ${row.level} · +${row.points} pts · ${row.seconds} s`);
    } catch (err) {
      rows.push({ step, error: String(err.message || err) });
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
  if (webglDir) useWebglBuild(webglDir);
  if (startServers) await startOwnServers();
  const rows = await playAll();

  fs.writeFileSync(path.join(outDir, 'resultado.json'), JSON.stringify(rows, null, 2));
  console.log('\n| Paso | Casos | Unity | Nivel | Puntos | Finalizado | Segundos |\n|---|---|---|---|---|---|---|');
  for (const r of rows) {
    console.log(r.error ? `| ${r.step} | — | **${r.error}** | | | | |`
      : `| ${r.step} | ${r.cases} | ${r.unity} | ${r.level} | ${r.points} | ${r.finalized ? 'sí' : 'NO'} | ${r.seconds} |`);
  }
  exitCode = rows.some((r) => r.error) ? 1 : 0;
} catch (err) {
  console.error(`✘ ${err.message || err}`);
} finally {
  runCleanups();
}
process.exit(exitCode);
