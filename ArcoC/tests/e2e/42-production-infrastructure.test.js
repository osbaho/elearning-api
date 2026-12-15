import { test, expect } from '@playwright/test';
import { spawnSync } from 'child_process';
import fs from 'fs';
import os from 'os';
import path from 'path';
import jwt from 'jsonwebtoken';
import { API, newApiContext, uniqueSuffix } from '../helpers/adminHelper.js';
import { MEDIA_ACCESS_PATH, MEDIA_DENIED_MESSAGE, mediaAccessDecision } from '../../server/routes/mediaAccess.js';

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
    for (const name of ['APP_DOMAIN', 'ACME_EMAIL', 'JWT_SECRET', 'BIOMETRIC_ENCRYPTION_KEY', 'POSTGRES_PASSWORD', 'MEDIA_DIR', 'LEGAL_CONTACT_EMAIL', 'EXAM_LOG_RETENTION_DAYS', 'INTEGRITY_SIGNING_KEY']) {
      expect(example, name).toMatch(new RegExp(`^${name}=`, 'm'));
    }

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
    // Los scripts del servidor van con LF también en Windows
    expect(read('.gitattributes')).toContain('*.sh text eol=lf');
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
    } finally {
      fs.rmSync(dir, { recursive: true, force: true });
    }
  });
});
