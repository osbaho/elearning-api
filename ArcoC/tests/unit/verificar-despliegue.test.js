// Verificación tras un despliegue (scripts/verificar-despliegue.mjs): las revisiones con un servidor
// simulado, sin red. Uno bien armado pasa; uno que entrega los videos sin sesión, expone /health o
// tiene los documentos con «[pendiente: …]» falla.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { parseArgs, runChecks, formatReport } from '../../scripts/verificar-despliegue.mjs';

const BASE = 'https://cursos.ejemplo.com';
const SECURITY = { 'strict-transport-security': 'max-age=31536000; includeSubDomains', 'x-content-type-options': 'nosniff' };

function response(status, { body = '', headers = {} } = {}) {
  return new Response(typeof body === 'string' ? body : JSON.stringify(body), { status, headers: { ...SECURITY, ...headers } });
}

/** Un servidor como el de producción; `overrides` cambia la respuesta de una ruta. */
function fakeServer(overrides = {}) {
  const legal = { version: '2027-01-15', draft: false, documents: { privacy: 'SKILLSUP S.A.S.', terms: 'Términos' } };
  const routes = {
    'http://cursos.ejemplo.com/': () => response(308, { headers: { location: `${BASE}/` } }),
    [`${BASE}/api/health`]: () => response(200, { body: { status: 'healthy' } }),
    [`${BASE}/health`]: () => response(200, { body: '<html>Next</html>' }),
    [`${BASE}/`]: () => response(200, { body: '<html></html>' }),
    [`${BASE}/robots.txt`]: () => response(200, { body: 'User-agent: *\nDisallow: /course\nDisallow: /admin\n' }),
    [`${BASE}/api/auth/session`]: () => response(200, { body: { loggedIn: false } }),
    [`${BASE}/api/admin/students?limit=1`]: () => response(401, { body: { error: 'Inicia sesión' } }),
    [`${BASE}/api/legal`]: () => response(200, { body: legal }),
    ...overrides,
  };
  return async (url, init = {}) => {
    const route = routes[url];
    if (route) return route(init);
    // Curso, videos y simulador: al abrirlos llevan al login; como archivo, 401
    if (/\/(course|videos|webgl)/.test(url)) {
      return (init.headers?.accept || '').includes('text/html')
        ? response(307, { headers: { location: '/login' } })
        : response(401);
    }
    return response(404);
  };
}

const certOk = async () => ({ days: 80, issuer: "Let's Encrypt" });

test('parseArgs exige --url y normaliza las direcciones', () => {
  assert.throws(() => parseArgs([]), /--url/);
  assert.throws(() => parseArgs(['--url', 'ftp://x.com']), /http/);
  assert.equal(parseArgs(['--url', `${BASE}/algo/`]).url, BASE);
  assert.equal(parseArgs(['--url', BASE, '--min-cert-days', '30']).minCertDays, 30);
});

test('Un servidor bien armado pasa sin fallas', async () => {
  const report = await runChecks(parseArgs(['--url', BASE]), { fetch: fakeServer(), certificateDays: certOk });
  assert.equal(report.failed, 0, formatReport(report));
  assert.equal(report.warnings, 0, formatReport(report));
  assert.ok(report.checks.length >= 11);
  assert.match(formatReport(report), /Sin fallas/);
});

test('Videos entregados sin sesión, /health expuesto y datos legales pendientes son fallas', async () => {
  const fetchImpl = fakeServer({
    [`${BASE}/videos/modulo1/verificacion.mp4`]: () => response(200, { body: 'video' }),
    [`${BASE}/health`]: () => response(200, { body: { schemaVersion: 26, database: 'postgresql' } }),
    [`${BASE}/api/legal`]: () => response(200, { body: { version: 'x', draft: true, documents: { privacy: '[pendiente: NIT o documento del responsable]' } } }),
  });
  const report = await runChecks(parseArgs(['--url', BASE]), { fetch: fetchImpl, certificateDays: certOk });
  const failed = report.checks.filter((c) => c.status === 'falla').map((c) => c.name);
  assert.deepEqual(failed.sort(), ['Detalle interno oculto', 'Documentos legales', 'Videos cerrados sin sesión']);
});

test('Sin HSTS, con certificado por vencer y documentos en borrador', async () => {
  const fetchImpl = fakeServer({
    [`${BASE}/`]: () => new Response('<html></html>', { status: 200, headers: { 'x-content-type-options': 'nosniff', 'x-powered-by': 'Next.js' } }),
    [`${BASE}/api/legal`]: () => response(200, { body: { version: 'b', draft: true, documents: { privacy: 'ok' } } }),
  });
  const report = await runChecks(parseArgs(['--url', BASE]), { fetch: fetchImpl, certificateDays: async () => ({ days: 5, issuer: '' }) });
  const byName = Object.fromEntries(report.checks.map((c) => [c.name, c]));
  assert.equal(byName.Portada.status, 'falla');
  assert.match(byName.Portada.detail, /HSTS.*X-Powered-By/);
  assert.equal(byName['Certificado HTTPS'].status, 'aviso');
  assert.equal(byName['Documentos legales'].status, 'aviso');
});

test('Un error de red en una revisión no detiene las demás', async () => {
  const fetchImpl = fakeServer({ [`${BASE}/robots.txt`]: () => { throw new TypeError('fetch failed'); } });
  const report = await runChecks(parseArgs(['--url', BASE]), { fetch: fetchImpl, certificateDays: certOk });
  assert.equal(report.checks.find((c) => c.name === 'robots.txt').status, 'falla');
  assert.equal(report.failed, 1);
});
