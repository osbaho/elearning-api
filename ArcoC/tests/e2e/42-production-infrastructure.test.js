import { test, expect } from '@playwright/test';
import { spawnSync } from 'child_process';
import fs from 'fs';
import os from 'os';
import path from 'path';
import jwt from 'jsonwebtoken';
import { API, newApiContext, uniqueSuffix } from '../helpers/adminHelper.js';
import { MEDIA_ACCESS_PATH, MEDIA_DENIED_MESSAGE, mediaAccessDecision } from '../../server/routes/mediaAccess.js';
import { pasosListos, revisarBuild, escribirSumas } from '../../scripts/revisar-build-simulador.mjs';
import crypto from 'crypto';
import zlib from 'zlib';

const BACKEND = API.replace(/\/api$/, '');
const read = (file) => fs.readFileSync(path.resolve(file), 'utf8').replace(/\r\n/g, '\n');

/** Bloque de cada servicio de un docker-compose (YAML con sangría de 2 espacios): { nombre: texto }. */
function composeServices(text) {
  const lines = text.split('\n');
  const services = {};
  let current = null;
  for (const line of lines.slice(lines.indexOf('services:') + 1)) {
    if (/^\S/.test(line)) break; // siguiente clave de primer nivel (volumes:)
    const name = line.match(/^ {2}([a-z][\w-]*):\s*$/);
    if (name) {
      current = name[1];
      services[current] = [];
    } else if (current) {
      services[current].push(line);
    }
  }
  return Object.fromEntries(Object.entries(services).map(([name, block]) => [name, block.join('\n')]));
}

/** true si el comando existe (para los scripts de respaldo hacen falta sh y openssl). */
function hasCommand(command, args = ['--version']) {
  return spawnSync(command, args, { stdio: 'ignore' }).status === 0;
}

test.describe('Infraestructura de producción en un solo servidor', () => {
  test('Medios en producción: Caddy consulta la sesión en /internal/media-access', async () => {
    // Reglas puras
    const secret = 'secreto-de-prueba-de-32-caracteres!!';
    const valid = jwt.sign({ id: 1 }, secret, { expiresIn: '1h' });
    const expired = jwt.sign({ id: 1 }, secret, { expiresIn: -10 });
    expect(mediaAccessDecision({ token: valid, secret })).toEqual({ status: 204 });
    expect(mediaAccessDecision({ token: expired, secret })).toEqual({ status: 401 });
    expect(mediaAccessDecision({ token: jwt.sign({ id: 1 }, 'otro-secreto'), secret })).toEqual({ status: 401 });
    expect(mediaAccessDecision({ token: null, secret, fetchDest: 'document' })).toEqual({ status: 302, location: '/login' });
    expect(mediaAccessDecision({ token: valid, secret: '' })).toEqual({ status: 401 });

    // Contra el backend
    const anon = await newApiContext();
    const denied = await anon.get(`${BACKEND}${MEDIA_ACCESS_PATH}`);
    expect(denied.status()).toBe(401);
    expect(await denied.text()).toBe(MEDIA_DENIED_MESSAGE);
    expect(denied.headers()['cache-control']).toBe('no-store');
    const tab = await anon.get(`${BACKEND}${MEDIA_ACCESS_PATH}`, { headers: { 'Sec-Fetch-Dest': 'document' }, maxRedirects: 0 });
    expect(tab.status()).toBe(302);
    expect(tab.headers().location).toBe('/login');
    // Fuera de /api: no la publica Caddy
    expect((await anon.get(`${API}${MEDIA_ACCESS_PATH}`)).status()).toBe(404);
    await anon.dispose();

    const email = `infra_media_${uniqueSuffix()}@test.com`;
    const student = await newApiContext();
    await student.post(`${API}/test-reset`, { data: { email, password: 'Infra2026!' } });
    expect((await student.post(`${API}/login`, { data: { email, password: 'Infra2026!' } })).ok()).toBe(true);
    expect((await student.get(`${BACKEND}${MEDIA_ACCESS_PATH}`)).status()).toBe(204);
    await student.dispose();
  });

  test('Configuración: solo Caddy publica puertos, secretos obligatorios y medios fuera de las imágenes', () => {
    const prod = composeServices(read('docker-compose.prod.yml'));
    expect(Object.keys(prod)).toEqual(['caddy', 'postgres', 'backend', 'frontend']);
    for (const [name, block] of Object.entries(prod)) {
      expect(/^ {4}ports:/m.test(block), `${name} publica puertos`).toBe(name === 'caddy');
    }
    expect(prod.caddy).toContain('./deploy/Caddyfile:/etc/caddy/Caddyfile:ro');
    expect(prod.caddy).toContain('${MEDIA_DIR:-./media}:/srv/media:ro');
    for (const secret of ['JWT_SECRET', 'BIOMETRIC_ENCRYPTION_KEY']) {
      expect(prod.backend, secret).toMatch(new RegExp(`${secret}: \\$\\{${secret}:\\?`));
    }
    expect(prod.postgres).toMatch(/POSTGRES_PASSWORD: \$\{POSTGRES_PASSWORD:\?/);
    expect(prod.backend).toContain('TRUST_PROXY: "1"');
    // La clave de los certificados y los sellos llega al backend (opcional: sin ella se usa JWT_SECRET)
    expect(prod.backend).toContain('INTEGRITY_SIGNING_KEY: ${INTEGRITY_SIGNING_KEY:-}');
    expect(prod.backend).toContain('ALLOWED_ORIGINS: https://${APP_DOMAIN}');
    expect(prod.frontend).toContain('NEXT_PUBLIC_API_URL: https://${APP_DOMAIN}/api');
    // Todas las variables del backend de producción están en la plantilla
    const example = read('.env.production.example');
    for (const name of ['APP_DOMAIN', 'ACME_EMAIL', 'JWT_SECRET', 'BIOMETRIC_ENCRYPTION_KEY', 'POSTGRES_PASSWORD', 'MEDIA_DIR', 'LEGAL_CONTACT_EMAIL', 'EXAM_LOG_RETENTION_DAYS', 'INTEGRITY_SIGNING_KEY',
      'LEGAL_HOSTING_PROVIDER', 'LEGAL_EMAIL_PROVIDER', 'LEGAL_VIDEOCALL_PROVIDER']) {
      expect(example, name).toMatch(new RegExp(`^${name}=`, 'm'));
    }
    // Ensayo del montaje (2026-12-17): variables documentadas que el compose no pasaba al backend
    for (const name of ['ADMIN_DIGEST_ENABLED', 'ADMIN_DIGEST_HOUR', 'ADMIN_DIGEST_EMAILS', 'BACKUP_KEEP_DAYS',
      'LEGAL_HOSTING_PROVIDER', 'LEGAL_EMAIL_PROVIDER', 'LEGAL_VIDEOCALL_PROVIDER']) {
      expect(prod.backend, name).toContain(`${name}: \${${name}:-}`);
    }
    // Secretos en hexadecimal: una «/» de base64 en POSTGRES_PASSWORD rompe DATABASE_URL
    expect(example).toContain('openssl rand -hex 32');
    expect(example).not.toContain('base64');
    // Lo que crea el montaje no entra en git ni en el contexto de las imágenes
    expect(read('.gitignore')).toMatch(/^media\/$/m);
    expect(read('.gitignore')).toMatch(/^backups\/$/m);

    // Caddy: medios con la sesión del backend, API y socket al backend, el resto al frontend
    const caddy = read('deploy/Caddyfile');
    expect(caddy).toContain('@media path /videos/modulo* /webgl/*');
    expect(caddy).toMatch(/forward_auth backend:5000 \{\s+uri \/internal\/media-access\s+\}/);
    expect(caddy).toContain(`uri ${MEDIA_ACCESS_PATH}`);
    expect(caddy).toContain('root * /srv/media');
    expect(caddy).toContain('@backend path /api/* /socket.io/*');
    expect(caddy).toContain('reverse_proxy frontend:3000');
    // Build WebGL con nombres con hash: Build/ es inmutable en el navegador, el resto se revalida
    // (PLAN_DE_MEJORAS.md U7). Sin hash en los nombres, immutable dejaría a los estudiantes con un build viejo.
    expect(caddy).toMatch(/@webglBuild path \/webgl\/Build\/\*\s+header @webglBuild Cache-Control "private, max-age=31536000, immutable"/);
    expect(caddy).toMatch(/@revalidate not path \/webgl\/Build\/\*\s+header @revalidate Cache-Control "private, max-age=0, must-revalidate"/);
    // Build precomprimido con Brotli: Content-Encoding br y el tipo real (application/wasm permite la
    // compilación en streaming); sin ellos el navegador descargaría el .unityweb como binario opaco
    expect(caddy).toMatch(/@webglBrotli path \/webgl\/Build\/\*\.unityweb\s+header @webglBrotli Content-Encoding br/);
    expect(caddy).toMatch(/@webglWasm path \/webgl\/Build\/\*\.wasm\.unityweb\s+header @webglWasm Content-Type application\/wasm/);
    expect(caddy).toMatch(/@webglJs path \/webgl\/Build\/\*\.js\.unityweb\s+header @webglJs Content-Type application\/javascript/);
    expect(read('../Simulador_ArcoEnC_M01/ProjectSettings/ProjectSettings.asset')).toMatch(/^\s+webGLNameFilesAsHashes: 1$/m);
    // Los videos publicados del curso están bajo /videos/moduloN (los sirve Caddy); el resto es el placeholder
    const videoSources = [...read('client/src/lib/courseConfig.js').matchAll(/videoSrc: [^,]*?'(\/videos\/[^']+)'/g)].map((m) => m[1]);
    expect(videoSources.length).toBeGreaterThan(0);
    for (const src of videoSources) {
      expect(src === '/videos/placeholder.mp4' || src.startsWith('/videos/modulo'), src).toBe(true);
    }

    // Imágenes: Node 26, backend sin root, medios fuera del contexto de build
    for (const file of ['Dockerfile.backend', 'Dockerfile.frontend']) {
      expect(read(file), file).toContain('FROM node:26-alpine AS base');
    }
    expect(read('Dockerfile.backend')).toMatch(/^USER node$/m);
    const dockerignore = read('.dockerignore');
    expect(dockerignore).toMatch(/^client\/public\/videos\/modulo\*$/m);
    expect(dockerignore).toMatch(/^client\/public\/webgl$/m);
    expect(dockerignore).toMatch(/^media$/m);
    expect(dockerignore).toMatch(/^backups$/m);
    // Los scripts del servidor y la configuración de producción van con LF también en Windows
    const attributes = read('.gitattributes');
    expect(attributes).toContain('*.sh text eol=lf');
    expect(attributes).toContain('docker-compose*.yml text eol=lf');
    expect(attributes).toContain('.env*.example text eol=lf');
    // Ejecutables en git: la guía los llama como ./deploy/backup.sh y el cron también (sin el bit, el
    // respaldo diario fallaba en silencio)
    const modes = spawnSync('git', ['ls-files', '-s', 'deploy', 'scripts/ensayo-montaje'], { encoding: 'utf8' });
    test.skip(modes.status !== 0, 'Hace falta git');
    const scripts = modes.stdout.trim().split('\n').filter((line) => line.endsWith('.sh'));
    expect(scripts.length).toBeGreaterThanOrEqual(4);
    for (const line of scripts) expect(line, line).toMatch(/^100755 /);
  });

  test('Respaldos: backup.sh y restore-test.sh con un docker simulado', () => {
    test.skip(!hasCommand('sh', ['-c', 'exit 0']) || !hasCommand('openssl', ['version']), 'Hace falta sh y openssl');

    const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'arcoc-respaldo-'));
    try {
      fs.mkdirSync(path.join(dir, 'deploy'));
      fs.mkdirSync(path.join(dir, 'bin'));
      for (const script of ['backup.sh', 'restore-test.sh']) {
        fs.copyFileSync(path.resolve('deploy', script), path.join(dir, 'deploy', script));
      }
      fs.writeFileSync(path.join(dir, '.env.production'), 'APP_DOMAIN=cursos.example.org\nBACKUP_DIR=./respaldos\nBACKUP_KEEP_DAYS=7\n');
      // docker simulado: registra cada llamada y responde según el comando que se ejecuta en el contenedor
      const fakeDocker = path.join(dir, 'bin', 'docker');
      fs.writeFileSync(fakeDocker, [
        '#!/bin/sh',
        'echo "$*" >> "$FAKE_DOCKER_LOG"',
        'cmd=""',
        'while [ $# -gt 0 ]; do if [ "$1" = "-c" ]; then shift; cmd="$1"; break; fi; shift; done',
        'case "$cmd" in',
        '  *pg_dump*) printf "CONTENIDO-DEL-RESPALDO" ;;',
        '  *pg_restore*) cat > "$FAKE_RESTORE_OUT" ;;',
        '  *psql*) printf "Migración aplicada: 13\\nEstudiantes: 2\\n" ;;',
        'esac',
        '',
      ].join('\n'));
      fs.chmodSync(fakeDocker, 0o755);
      const log = path.join(dir, 'docker.log');
      const restored = path.join(dir, 'restaurado.bin');
      const env = {
        ...process.env,
        PATH: `${path.join(dir, 'bin')}${path.delimiter}${process.env.PATH}`,
        FAKE_DOCKER_LOG: log,
        FAKE_RESTORE_OUT: restored,
      };
      const run = (script, args = [], extraEnv = {}) => spawnSync('sh', [`deploy/${script}`, ...args], { cwd: dir, env: { ...env, ...extraEnv }, encoding: 'utf8' });

      // Un respaldo viejo se borra; uno nuevo queda con el contenido de pg_dump
      fs.mkdirSync(path.join(dir, 'respaldos'));
      const old = path.join(dir, 'respaldos', 'carm-20200101-000000.dump');
      fs.writeFileSync(old, 'viejo');
      const longAgo = new Date(Date.now() - 30 * 24 * 3600 * 1000);
      fs.utimesSync(old, longAgo, longAgo);
      // Sin la clave de cifrado no corre: la política de datos promete copias cifradas (L-28)
      const refused = run('backup.sh');
      expect(refused.status).not.toBe(0);
      expect(refused.stderr).toContain('BACKUP_PASSPHRASE_FILE');
      // BACKUP_ALLOW_PLAIN=1 solo para pruebas locales
      const plain = run('backup.sh', [], { BACKUP_ALLOW_PLAIN: '1' });
      expect(plain.status, plain.stderr).toBe(0);
      expect(plain.stdout).toContain('Respaldo listo');
      const dumps = fs.readdirSync(path.join(dir, 'respaldos')).filter((f) => /^carm-\d{8}-\d{6}\.dump$/.test(f));
      expect(dumps).toHaveLength(1);
      expect(fs.readFileSync(path.join(dir, 'respaldos', dumps[0]), 'utf8')).toBe('CONTENIDO-DEL-RESPALDO');
      expect(fs.existsSync(old)).toBe(false);
      expect(fs.readFileSync(log, 'utf8')).toContain('compose -f docker-compose.prod.yml --env-file .env.production exec -T postgres');

      // Cifrado: el archivo no deja ver el contenido y la prueba de restauración lo descifra
      const passFile = path.join(dir, 'clave.txt');
      fs.writeFileSync(passFile, 'clave-de-respaldo-de-prueba');
      const encrypted = run('backup.sh', [], { BACKUP_PASSPHRASE_FILE: passFile });
      expect(encrypted.status, encrypted.stderr).toBe(0);
      const encFile = fs.readdirSync(path.join(dir, 'respaldos')).find((f) => f.endsWith('.dump.enc'));
      expect(encFile).toBeTruthy();
      expect(fs.readFileSync(path.join(dir, 'respaldos', encFile), 'latin1')).not.toContain('CONTENIDO-DEL-RESPALDO');
      expect(fs.readdirSync(path.join(dir, 'respaldos')).some((f) => f.endsWith('.partial'))).toBe(false);

      const restore = run('restore-test.sh', [`respaldos/${encFile}`], { BACKUP_PASSPHRASE_FILE: passFile });
      expect(restore.status, restore.stderr).toBe(0);
      expect(fs.readFileSync(restored, 'utf8')).toBe('CONTENIDO-DEL-RESPALDO');
      expect(restore.stdout).toContain('Migración aplicada: 13');
      expect(restore.stdout).toContain('Restauración correcta');
      // La base temporal se crea y se borra; nunca se toca la de producción
      const calls = fs.readFileSync(log, 'utf8');
      expect(calls).toContain('createdb');
      expect(calls.trim().split('\n').pop()).toContain('dropdb --if-exists');
      expect(calls).not.toMatch(/dropdb[^\n]*POSTGRES_DB/);

      // Sin la clave, un respaldo cifrado no se puede probar
      const noKey = run('restore-test.sh', [`respaldos/${encFile}`], { BACKUP_PASSPHRASE_FILE: '' });
      expect(noKey.status).not.toBe(0);

      // La ruta de la clave entre comillas simples en .env.production (antes solo se quitaban las dobles)
      fs.writeFileSync(path.join(dir, '.env.production'), "APP_DOMAIN=cursos.example.org\nBACKUP_DIR=./respaldos\nBACKUP_PASSPHRASE_FILE='./clave.txt'\n");
      // (el nombre lleva la hora al segundo: se borra el anterior para no confundirlos)
      fs.rmSync(path.join(dir, 'respaldos', encFile));
      const quoted = run('backup.sh', [], { BACKUP_PASSPHRASE_FILE: '' });
      expect(quoted.status, quoted.stderr).toBe(0);
      expect(fs.readdirSync(path.join(dir, 'respaldos')).filter((f) => f.endsWith('.dump.enc'))).toHaveLength(1);
    } finally {
      fs.rmSync(dir, { recursive: true, force: true });
    }
  });

  test('Revisión del servidor: revisar-servidor.sh antes y después de arrancar, con comandos simulados', () => {
    test.skip(!hasCommand('sh', ['-c', 'exit 0']), 'Hace falta sh');
    // Unas 17 corridas del script: en Linux tardan 2 s en total; en Windows, con Git Bash, unos 25
    test.setTimeout(120_000);

    const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'arcoc-revision-'));
    try {
      for (const file of ['deploy/revisar-servidor.sh', 'client/src/lib/courseConfig.js', 'server/config/migrations.js']) {
        fs.mkdirSync(path.join(dir, path.dirname(file)), { recursive: true });
        fs.copyFileSync(path.resolve(file), path.join(dir, file));
      }
      // Comandos del servidor simulados, con salidas fijas: Docker sano, disco y reloj bien, puertos libres
      const bin = path.join(dir, 'bin');
      fs.mkdirSync(bin);
      const fake = (name, lines) => {
        fs.writeFileSync(path.join(bin, name), ['#!/bin/sh', ...lines, ''].join('\n'));
        fs.chmodSync(path.join(bin, name), 0o755);
      };
      const schema = Math.max(...[...read('server/config/migrations.js').matchAll(/version: ?(\d+)/g)].map((m) => Number(m[1])));
      fake('docker', [
        'case "$*" in',
        '  "compose version --short") echo 2.38.2 ;;',
        '  "version --format"*) echo 28.0.4 ;;',
        '  *" ps --format "*) case "$*" in *caddy|*frontend) echo "running " ;; *) echo "running healthy" ;; esac ;;',
        `  *"exec -T backend wget"*) echo "{\\"database\\":\\"postgresql\\",\\"schemaVersion\\":\${FAKE_SCHEMA:-${schema}},\\"mail\\":\\"\${FAKE_MAIL:-smtp}\\"}" ;;`,
        '  *"FROM questions"*) echo "${FAKE_QUESTIONS:-50}" ;;',
        "  *\"role = 'admin'\"*) echo 1 ;;",
        'esac',
        'exit 0',
      ]);
      fake('curl', ['echo 200']);
      fake('crontab', ['[ -n "$FAKE_CRON" ] && echo "$FAKE_CRON"', 'exit 0']);
      fake('df', ['echo "Filesystem 1024-blocks Used Available Capacity Mounted on"', 'echo "/dev/vda1 104857600 10485760 52428800 17% /"']);
      fake('timedatectl', ['case "$*" in *NTPSynchronized*) echo yes ;; *Timezone*) echo America/Bogota ;; esac']);
      fake('ss', ['exit 0']);
      // DNS sin red: ningún dominio resuelve (los casos usan localhost, que no se consulta)
      fake('getent', ['exit 2']);
      fake('dig', ['exit 0']);

      // Medios con la forma de los reales: los 15 videos de courseConfig.js y el build WebGL de producción
      const videos = [...new Set(read('client/src/lib/courseConfig.js').match(/\/videos\/modulo\d+\/[A-Za-z0-9_.-]+\.mp4/g))];
      expect(videos).toHaveLength(15);
      for (const video of videos) {
        const file = path.join(dir, 'media', video);
        fs.mkdirSync(path.dirname(file), { recursive: true });
        fs.closeSync(fs.openSync(file, 'w'));
        fs.truncateSync(file, 1_000_000);
      }
      const build = ['a1.loader.js', 'b2.data.unityweb', 'c3.framework.js.unityweb', 'd4.wasm.unityweb'];
      fs.mkdirSync(path.join(dir, 'media', 'webgl', 'Build'), { recursive: true });
      for (const file of build) fs.writeFileSync(path.join(dir, 'media', 'webgl', 'Build', file), 'x');
      const index = `<script>var buildUrl = "Build"; var loaderUrl = buildUrl + "/${build[0]}";
        var config = { dataUrl: buildUrl + "/${build[1]}", frameworkUrl: buildUrl + "/${build[2]}", codeUrl: buildUrl + "/${build[3]}" };</script>`;
      const indexFile = path.join(dir, 'media', 'webgl', 'index.html');
      fs.writeFileSync(indexFile, index);

      fs.writeFileSync(path.join(dir, 'clave-respaldos'), 'clave');
      const good = {
        APP_DOMAIN: 'localhost',
        ACME_EMAIL: 'ti@example.org',
        JWT_SECRET: 'a'.repeat(64),
        BIOMETRIC_ENCRYPTION_KEY: 'b'.repeat(64),
        INTEGRITY_SIGNING_KEY: 'c'.repeat(64),
        POSTGRES_PASSWORD: 'd'.repeat(64),
        ADMIN_EMAIL: 'admin@example.org',
        ADMIN_PASSWORD: 'ClaveDePrueba123',
        SMTP_HOST: 'smtp.example.org',
        SMTP_USER: 'usuario',
        MAIL_FROM: '"C-Arm Master <no-reply@example.org>"',
        EXAM_LOG_RETENTION_DAYS: '365',
        LEGAL_ENTITY_NAME: '"Empresa de Prueba S.A.S."',
        LEGAL_ENTITY_ID: '"NIT 900.000.000-0"',
        LEGAL_ENTITY_ADDRESS: '"Calle 1 # 2-3"',
        LEGAL_CONTACT_EMAIL: 'datos@example.org',
        LEGAL_CONTACT_PHONE: '"+57 600 000 0000"',
        LEGAL_HOSTING_PROVIDER: '"Hospedaje (Estados Unidos)"',
        LEGAL_EMAIL_PROVIDER: '"Correo (Irlanda)"',
        LEGAL_VIDEOCALL_PROVIDER: '"Videollamada (Estados Unidos)"',
        BACKUP_PASSPHRASE_FILE: './clave-respaldos',
      };
      const writeEnv = (values, eol = '\n') => fs.writeFileSync(path.join(dir, '.env.production'),
        `# Comentario con midominio.com: no cuenta\n${Object.entries(values).map(([k, v]) => `${k}=${v}`).join(eol)}${eol}`);
      const env = { ...process.env, PATH: `${bin}${path.delimiter}${process.env.PATH}`, FAKE_CRON: '' };
      const run = (phase = [], extraEnv = {}) => {
        const result = spawnSync('sh', ['deploy/revisar-servidor.sh', ...phase], { cwd: dir, env: { ...env, ...extraEnv }, encoding: 'utf8' });
        return { status: result.status, out: `${result.stdout}${result.stderr}` };
      };
      const expectFailure = (result, message) => {
        expect(result.status, result.out).toBe(1);
        expect(result.out).toContain(message);
      };

      // Todo bien antes de arrancar
      writeEnv(good);
      let result = run();
      expect(result.status, result.out).toBe(0);
      expect(result.out).toContain('Sin fallas');
      expect(result.out).toContain('Videos: 15 de 15');
      expect(result.out).toContain('Simulador: build de producción completo');

      // Lo que hacía fallar el primer arranque
      writeEnv({ ...good, POSTGRES_PASSWORD: 'abc/def+ghi=jkl0123456789012345' });
      expectFailure(run(), 'POSTGRES_PASSWORD tiene caracteres');
      writeEnv(good, '\r\n');
      expectFailure(run(), 'finales de línea de Windows');
      writeEnv({ ...good, APP_DOMAIN: 'cursos.midominio.com' });
      expectFailure(run(), 'Siguen los valores de ejemplo (midominio.com) en: APP_DOMAIN');
      writeEnv({ ...good, LEGAL_EMAIL_PROVIDER: '' });
      expectFailure(run(), 'Faltan valores en: LEGAL_EMAIL_PROVIDER');
      writeEnv({ ...good, INTEGRITY_SIGNING_KEY: good.JWT_SECRET });
      expectFailure(run(), 'deben ser distintos');
      writeEnv({ ...good, SMTP_PASS: 'abc$123' });
      expectFailure(run(), 'Llevan $ sin comillas simples (SMTP_PASS');
      writeEnv({ ...good, SMTP_PASS: "'abc$123'" });
      expect(run().status).toBe(0);
      writeEnv({ ...good, APP_DOMAIN: 'https://cursos.example.org' });
      expectFailure(run(), 'APP_DOMAIN debe ser solo el dominio');
      writeEnv(good);

      // Medios: un video que falta y el build de desarrollo del simulador
      const missing = path.join(dir, 'media', videos[14]);
      fs.renameSync(missing, `${missing}.aparte`);
      expectFailure(run(), `Faltan o están incompletos (menos de 1 MB): ${videos[14].replace('/videos/', '')}`);
      fs.renameSync(`${missing}.aparte`, missing);
      fs.writeFileSync(indexFile, `${index}<script>window.__carmUnity = unityInstance;</script>`);
      expectFailure(run(), 'es el build de DESARROLLO');
      fs.writeFileSync(indexFile, index);
      fs.rmSync(path.join(dir, 'media', 'webgl', 'Build', build[3]));
      expectFailure(run(), `index.html pide archivos que no están en Build/: ${build[3]}`);
      fs.writeFileSync(path.join(dir, 'media', 'webgl', 'Build', build[3]), 'x');

      // Con la plataforma arrancada: sin respaldos ni cron todavía son avisos, no fallas
      result = run(['despues']);
      expect(result.status, result.out).toBe(0);
      expect(result.out).toContain(`Migraciones al día (${schema})`);
      expect(result.out).toContain('Correo: SMTP');
      expect(result.out).toContain('Banco oficial de 50 preguntas');
      expect(result.out).toContain('Certificado HTTPS de localhost emitido');
      expect(result.out).toContain('Todavía no hay respaldos cifrados');
      expect(result.out).toContain('ADMIN_PASSWORD sigue en .env.production');
      expectFailure(run(['despues'], { FAKE_SCHEMA: String(schema - 1) }), `el código espera la ${schema}`);
      expectFailure(run(['despues'], { FAKE_MAIL: 'log' }), 'Correo en modo simulado');
      expectFailure(run(['despues'], { FAKE_QUESTIONS: '5' }), 'Hay 5 preguntas');

      // Cierre: respaldo hecho, cron programado y ADMIN_PASSWORD borrada
      fs.mkdirSync(path.join(dir, 'backups'));
      fs.writeFileSync(path.join(dir, 'backups', 'carm-20261217-023000.dump.enc'), 'x');
      writeEnv({ ...good, ADMIN_PASSWORD: '' });
      result = run(['despues'], { FAKE_CRON: '30 2 * * * /opt/carm/elearning-api/ArcoC/deploy/backup.sh >> backup.log 2>&1' });
      expect(result.status, result.out).toBe(0);
      expect(result.out).toContain('Respaldo diario programado en el cron');
      expect(result.out).toMatch(/Sin fallas \(\d+ aviso\(s\)\)/);
      expect(result.out).not.toContain('ADMIN_PASSWORD sigue');
    } finally {
      fs.rmSync(dir, { recursive: true, force: true });
    }
  });

  test('Build del simulador por separado: revisar-build-simulador revisa forma, versión y minijuegos', async () => {
    const listos = await pasosListos();
    expect(listos).toHaveLength(15);
    const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'carm-build-'));
    const nombres = { loader: 'a1.loader.js', framework: 'b2.framework.js.unityweb', data: 'c3.data.unityweb', wasm: 'd4.wasm.unityweb' };
    /** Build con la forma del de producción; `pasos` son las claves que el registro de Unity deja en el .data. */
    const armar = (pasos, { dev = false } = {}) => {
      fs.rmSync(dir, { recursive: true, force: true });
      fs.mkdirSync(path.join(dir, 'Build'), { recursive: true });
      const br = (b) => zlib.brotliCompressSync(b);
      fs.writeFileSync(path.join(dir, 'Build', nombres.loader), 'function createUnityInstance() {}\n');
      fs.writeFileSync(path.join(dir, 'Build', nombres.framework), br(Buffer.from('var unityFramework;')));
      fs.writeFileSync(path.join(dir, 'Build', nombres.data), br(Buffer.concat([crypto.randomBytes(5000), Buffer.from(`lvmm${pasos.join('')}`), crypto.randomBytes(5000)])));
      fs.writeFileSync(path.join(dir, 'Build', nombres.wasm), br(Buffer.concat([Buffer.from([0, 0x61, 0x73, 0x6d, 1, 0, 0, 0]), crypto.randomBytes(5000)])));
      fs.writeFileSync(path.join(dir, 'index.html'), `<script>${dev ? 'window.__carmUnity = {};' : ''}
        var buildUrl = "Build"; var loaderUrl = buildUrl + "/${nombres.loader}";
        var config = { dataUrl: buildUrl + "/${nombres.data}", frameworkUrl: buildUrl + "/${nombres.framework}", codeUrl: buildUrl + "/${nombres.wasm}" };</script>`);
    };
    try {
      // Completo, de producción y con los 15 minijuegos
      armar(listos);
      let r = revisarBuild(dir, listos);
      expect(r.fallas).toEqual([]);
      expect(r.pasos).toEqual(listos);
      expect(r.archivos).toHaveLength(5);
      // SHA256SUMS en el formato de sha256sum, con rutas relativas a la carpeta
      expect(escribirSumas(dir, r.archivos)).toBe(5);
      const sumas = fs.readFileSync(path.join(dir, 'SHA256SUMS'), 'utf8').trim().split('\n');
      expect(sumas).toContain(`${crypto.createHash('sha256').update(fs.readFileSync(path.join(dir, 'index.html'))).digest('hex')}  index.html`);
      expect(sumas.every((l) => /^[0-9a-f]{64} {2}(index\.html|Build\/[\w.-]+)$/.test(l))).toBe(true);

      // Un build anterior (sin los minijuegos nuevos): dice cuáles faltan
      armar(listos.filter((p) => !p.startsWith('m5_')));
      r = revisarBuild(dir, listos);
      expect(r.fallas.join('\n')).toMatch(/no trae 3 minijuego\(s\).*m5_s1, m5_s2, m5_s3/);

      // El de desarrollo: solo ese motivo
      armar(listos, { dev: true });
      r = revisarBuild(dir, listos);
      expect(r.fallas).toHaveLength(1);
      expect(r.fallas[0]).toMatch(/DESARROLLO/);

      // Copia incompleta, archivo dañado y restos de otro build
      armar(listos);
      fs.rmSync(path.join(dir, 'Build', nombres.wasm));
      expect(revisarBuild(dir, listos).fallas.join('\n')).toMatch(/no están en Build\/.*d4\.wasm\.unityweb/);
      armar(listos);
      fs.writeFileSync(path.join(dir, 'Build', nombres.framework), 'no es brotli');
      expect(revisarBuild(dir, listos).fallas.join('\n')).toMatch(/b2\.framework\.js\.unityweb no es Brotli válido/);
      armar(listos);
      fs.writeFileSync(path.join(dir, 'Build', 'viejo.wasm.unityweb'), 'x');
      r = revisarBuild(dir, listos);
      expect(r.fallas).toEqual([]);
      expect(r.avisos.join('\n')).toMatch(/1 archivo\(s\).*viejo\.wasm\.unityweb/);

      // La carpeta equivocada (la de arriba del build)
      expect(revisarBuild(os.tmpdir(), listos).fallas[0]).toMatch(/No está .*index\.html/);

      // Por la línea de comandos: código de salida
      armar(listos);
      const ok = spawnSync(process.execPath, ['scripts/revisar-build-simulador.mjs', dir, '--sumas'], { encoding: 'utf8' });
      expect(ok.status, ok.stdout + ok.stderr).toBe(0);
      expect(ok.stdout).toMatch(/Trae los 15 minijuegos/);
      armar(listos, { dev: true });
      expect(spawnSync(process.execPath, ['scripts/revisar-build-simulador.mjs', dir], { encoding: 'utf8' }).status).toBe(1);
    } finally {
      fs.rmSync(dir, { recursive: true, force: true });
    }
  });
});
