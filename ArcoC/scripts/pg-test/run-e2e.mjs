#!/usr/bin/env node
/**
 * Corre la suite E2E (Playwright) con una base desechable: PostgreSQL o, con --sqlite, un archivo SQLite.
 *
 *   npm run test:pg                                   toda la suite en PostgreSQL
 *   npm run test:pg -- tests/e2e/22-*.test.js         argumentos para Playwright
 *   npm run test:sqlite                               toda la suite en un SQLite temporal (también acepta argumentos)
 *
 * SQLite: la base va en un archivo temporal (SQLITE_PATH), con las mismas siembras que la de PostgreSQL, y se
 * borra al terminar. `npx playwright test` usa database.sqlite, la de desarrollo, aunque cambien los puertos:
 * dos corridas a la vez (o una corrida y el servidor de desarrollo) cargan el mismo archivo y el último que
 * guarda pisa lo del otro. Para correr en paralelo: E2E_API_PORT=5300 E2E_WEB_PORT=3300 npm run test:sqlite.
 *
 * PostgreSQL: sin configuración levanta un PostgreSQL 16 desechable (paquete embedded-postgres, sin Docker
 * ni instalación en el sistema), crea una base vacía, aplica migraciones y seeds, corre las
 * pruebas y lo borra todo al terminar. Con TEST_DATABASE_URL usa esa base (p. ej. un servicio
 * de PostgreSQL en CI) y no levanta ninguna.
 *
 * Playwright arranca su backend y su frontend con DATABASE_URL apuntando a la base de prueba, en los
 * puertos 5000 y 3000 o en E2E_API_PORT y E2E_WEB_PORT (playwright.config.js): esos puertos deben
 * estar libres.
 */
import { spawn } from 'node:child_process';
import crypto from 'node:crypto';
import fs from 'node:fs';
import net from 'node:net';
import os from 'node:os';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const here = path.dirname(fileURLToPath(import.meta.url));
const arcoRoot = path.resolve(here, '../..');
const PG_PORT = Number(process.env.TEST_PG_PORT || 54329);
const DB_NAME = 'carm_e2e';

function portInUse(port) {
  return new Promise((resolve) => {
    const socket = net.connect({ port, host: '127.0.0.1' });
    socket.once('connect', () => { socket.destroy(); resolve(true); });
    socket.once('error', () => resolve(false));
  });
}

function run(command, args, { cwd = arcoRoot, env = process.env, shell = false } = {}) {
  return new Promise((resolve, reject) => {
    const child = spawn(command, args, { cwd, env, stdio: 'inherit', shell });
    child.once('error', reject);
    child.once('exit', (code, signal) => resolve(signal ? 1 : code ?? 1));
  });
}

async function ensureEmbeddedPostgres() {
  if (fs.existsSync(path.join(here, 'node_modules', 'embedded-postgres'))) return;
  console.log('📦 Instalando PostgreSQL de pruebas (solo la primera vez)...');
  const code = await run('npm', ['ci', '--no-audit', '--no-fund'], { cwd: here, shell: process.platform === 'win32' });
  if (code !== 0) throw new Error('No se pudo instalar embedded-postgres (npm ci en scripts/pg-test).');
}

async function startEmbeddedPostgres() {
  await ensureEmbeddedPostgres();
  const { default: EmbeddedPostgres } = await import('embedded-postgres');
  const databaseDir = fs.mkdtempSync(path.join(os.tmpdir(), 'carm-pg-'));
  // Base desechable: la contraseña se genera en cada ejecución (ninguna credencial fija en el repo)
  const password = crypto.randomBytes(18).toString('base64url');
  const pg = new EmbeddedPostgres({
    databaseDir,
    user: 'postgres',
    password,
    port: PG_PORT,
    persistent: false,
    // npm 11 no ejecuta el postinstall que recrea los enlaces de las librerías (Linux/macOS)
    // sin aprobación explícita: la librería los recrea al arrancar
    autoRehydrateSymlinks: true,
    // En Windows initdb toma la codificación del sistema (WIN1252), que no admite los emojis de
    // los correos. Producción (imagen oficial de PostgreSQL) usa UTF8: la prueba también.
    initdbFlags: ['--encoding=UTF8', '--locale=C'],
    onLog: () => {},
    onError: (message) => console.error('[postgres]', message),
  });
  await pg.initialise();
  await pg.start();
  await pg.createDatabase(DB_NAME);
  console.log(`🐘 PostgreSQL de prueba en el puerto ${PG_PORT} (base ${DB_NAME}, datos en ${databaseDir})`);
  return { pg, url: `postgresql://postgres:${encodeURIComponent(password)}@localhost:${PG_PORT}/${DB_NAME}` };
}

async function main() {
  const args = process.argv.slice(2);
  const sqlite = args.includes('--sqlite');
  const playwrightArgs = args.filter((a) => a !== '--sqlite');
  // Los mismos puertos que usará playwright.config.js (antes se revisaban siempre 5000 y 3000)
  const ports = [Number(process.env.E2E_API_PORT || 5000), Number(process.env.E2E_WEB_PORT || 3000)];
  for (const port of ports) {
    if (await portInUse(port)) {
      console.error(`❌ El puerto ${port} está ocupado. Detén lo que lo usa (o elige otros con E2E_API_PORT y E2E_WEB_PORT) antes de correr la suite.`);
      return 1;
    }
  }

  let embedded = null;
  let sqliteDir = null;
  const stop = async () => {
    if (sqliteDir) {
      fs.rmSync(sqliteDir, { recursive: true, force: true });
      sqliteDir = null;
    }
    if (!embedded) return;
    const { pg } = embedded;
    embedded = null;
    await pg.stop().catch((err) => console.error('No se pudo detener PostgreSQL:', err.message));
  };
  process.once('SIGINT', () => { stop().finally(() => process.exit(130)); });

  try {
    const env = {
      ...process.env,
      // Cuenta de administrador que esperan las pruebas
      ADMIN_EMAIL: 'admin@admin.com',
      ADMIN_PASSWORD: process.env.ADMIN_PASSWORD || 'test-admin-password',
    };
    if (sqlite) {
      sqliteDir = fs.mkdtempSync(path.join(os.tmpdir(), 'carm-sqlite-'));
      env.SQLITE_PATH = path.join(sqliteDir, 'e2e.sqlite');
      // Vacía y no ausente: dotenv no la toma de .env, y el backend usa SQLite (server/config/db.js)
      env.DATABASE_URL = '';
      console.log(`🗄️  SQLite de prueba en ${env.SQLITE_PATH}`);
    } else {
      let databaseUrl = process.env.TEST_DATABASE_URL;
      if (!databaseUrl) {
        embedded = await startEmbeddedPostgres();
        databaseUrl = embedded.url;
      }
      env.DATABASE_URL = databaseUrl;
      env.DATABASE_SSL = process.env.DATABASE_SSL || 'disable';
    }

    // initDb aplica las migraciones; luego el administrador y el banco de 50 preguntas
    for (const script of ['server/scripts/seed.js', 'server/scripts/seed_50_questions.js']) {
      const code = await run(process.execPath, [script], { env });
      if (code !== 0) throw new Error(`Falló ${script}`);
    }

    const playwrightCli = path.join(arcoRoot, 'node_modules', '@playwright', 'test', 'cli.js');
    return await run(process.execPath, [playwrightCli, 'test', ...playwrightArgs], { env });
  } finally {
    await stop();
  }
}

// Sin process.exit(): embedded-postgres registra un cierre asíncrono (exit-hook) y una salida explícita
// imprime «SYNCHRONOUS TERMINATION NOTICE», aunque PostgreSQL ya se detuvo en el finally de main().
// Con exitCode el proceso termina solo y exit-hook respeta el código. Si algo quedara abierto, el
// temporizador (unref: no retiene el proceso) sale igual a los 10 s.
function finish(code) {
  process.exitCode = code;
  setTimeout(() => process.exit(code), 10_000).unref();
}

main()
  .then(finish)
  .catch((err) => {
    console.error('❌', err.message);
    finish(1);
  });
