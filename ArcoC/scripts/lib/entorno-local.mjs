// Lo que comparten los scripts que abren la plataforma en un navegador (jugar-minijuegos.mjs y
// profile-webgl.mjs):
//   --webgl <carpeta>   pone ese build WebGL en client/public/webgl y, al terminar, deja el que había.
//   --start-servers     levanta un backend (base SQLite vacía y temporal) y un frontend de Next propios en
//                       otros puertos (--api-port 5100, --web-port 3100) y los cierra al terminar.
// Sin --start-servers se usan los servidores de E2E_API_ORIGIN / E2E_WEB_ORIGIN (5000 y 3000 por defecto).
// El script llama a runCleanups() en su finally: así se deshace todo también con un error o con Ctrl+C.
import { spawn, spawnSync } from 'child_process';
import fs from 'fs';
import net from 'net';
import os from 'os';
import path from 'path';
import { fileURLToPath } from 'url';

export const arcoRoot = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..', '..');
export const publicWebgl = path.join(arcoRoot, 'client', 'public', 'webgl');

/** Las opciones comunes de la línea de comandos y los orígenes que salen de ellas. */
export function readEnvironmentOptions(args) {
  const arg = (name, fallback) => {
    const i = args.indexOf(`--${name}`);
    return i >= 0 && args[i + 1] ? args[i + 1] : fallback;
  };
  const startServers = args.includes('--start-servers');
  const port = (name, fallback) => {
    const value = Number(arg(name, fallback));
    if (!Number.isInteger(value) || value < 1 || value > 65535) throw new Error(`--${name} debe ser un puerto (1–65535).`);
    return value;
  };
  const apiPort = port('api-port', 5100);
  const webPort = port('web-port', 3100);
  return {
    startServers,
    apiPort,
    webPort,
    webglDir: arg('webgl', ''),
    apiOrigin: startServers ? `http://localhost:${apiPort}` : process.env.E2E_API_ORIGIN || 'http://localhost:5000',
    webOrigin: startServers ? `http://localhost:${webPort}` : process.env.E2E_WEB_ORIGIN || 'http://localhost:3000',
    testSecret: process.env.TEST_RESET_SECRET || 'test-reset-secret-local',
  };
}

// Lo que hay que deshacer al terminar, en orden inverso
const cleanups = [];
export function runCleanups() {
  while (cleanups.length) {
    try { cleanups.pop()(); } catch (err) { console.error(`⚠ Al limpiar: ${err.message || err}`); }
  }
}
process.on('SIGINT', () => { runCleanups(); process.exit(130); });

/** Pone el build pedido (--webgl) y levanta los servidores propios (--start-servers). */
export async function prepareEnvironment(options) {
  if (options.webglDir) useWebglBuild(options.webglDir);
  if (options.startServers) await startOwnServers(options);
}

// ── Build WebGL (--webgl) ─────────────────────────────────────────────────────

function useWebglBuild(dir) {
  const source = path.resolve(dir);
  const buildDir = path.join(source, 'Build');
  if (!fs.existsSync(buildDir) || !fs.readdirSync(buildDir).some((f) => f.endsWith('.loader.js'))) {
    throw new Error(`${source} no tiene un build WebGL completo (Build/*.loader.js)`);
  }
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

/** Los archivos del build que sirve la plataforma, con su tamaño (para comparar builds). */
export function describePublicBuild() {
  const dir = path.join(publicWebgl, 'Build');
  if (!fs.existsSync(dir)) return [];
  return fs.readdirSync(dir).map((file) => ({ file, bytes: fs.statSync(path.join(dir, file)).size }));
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
  const options = { cwd: arcoRoot, env, shell, stdio: ['ignore', 'pipe', 'pipe'], detached: process.platform !== 'win32' };
  // Con shell (npm es npm.cmd en Windows), Node quiere la orden en una sola cadena: con una lista de argumentos
  // avisa DEP0190, porque no los escapa. Aquí son fijos y sin espacios (el puerto ya es un número).
  const child = shell ? spawn([command, ...commandArgs].join(' '), options) : spawn(command, commandArgs, options);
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

async function startOwnServers({ apiPort, webPort, apiOrigin, webOrigin, testSecret }) {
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
    TEST_RESET_SECRET: testSecret,
    ADMIN_DIGEST_ENABLED: '0',
    ALLOWED_ORIGINS: webOrigin,
    CLIENT_URL: webOrigin,
  }, false);
  const web = startProcess('El frontend', 'npm', ['--workspace=client', 'run', 'dev', '--', '-p', String(webPort)], {
    ...process.env,
    NEXT_PUBLIC_API_URL: `${apiOrigin}/api`,
    NEXT_PUBLIC_SOCKET_URL: apiOrigin,
  }, process.platform === 'win32');
  await waitForUrl(api, `${apiOrigin}/api/health`, 60000);
  await waitForUrl(web, webOrigin, 180000);
  console.log(`🚀 Backend en ${apiOrigin} (base temporal) y frontend en ${webOrigin}`);
}
