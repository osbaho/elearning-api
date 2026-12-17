#!/usr/bin/env node
/**
 * Recorrido de una persona de verdad contra la plataforma montada con docker-compose.prod.yml
 * (ensayo del montaje, scripts/ensayo-montaje/ensayo.sh). Todo pasa por Caddy y HTTPS, como en
 * producción: el administrador entra y matricula un estudiante de prueba, el correo de bienvenida
 * llega por SMTP (a Mailpit) con el enlace de la dirección pública, el estudiante activa su cuenta,
 * ve un video, carga el simulador y un PDF, y al cerrar sesión los medios se cierran.
 *
 *   node scripts/ensayo-montaje/recorrido.mjs completo        el recorrido entero (una vez)
 *   node scripts/ensayo-montaje/recorrido.mjs tras-reinicio   después de reiniciar: los datos siguen
 *
 * Variables: ENSAYO_URL (https://localhost), ENSAYO_MAILPIT (http://127.0.0.1:8025), ENSAYO_MEDIA
 * (media), ADMIN_EMAIL, ADMIN_PASSWORD, ENSAYO_REMITENTE y ENSAYO_RESPONSABLE (para comparar).
 * Con NODE_EXTRA_CA_CERTS apuntando a la autoridad local de Caddy, el certificado se valida.
 */
import fs from 'node:fs';
import path from 'node:path';

const BASE = process.env.ENSAYO_URL || 'https://localhost';
const MAILPIT = process.env.ENSAYO_MAILPIT || 'http://127.0.0.1:8025';
const MEDIA = process.env.ENSAYO_MEDIA || 'media';
const ADMIN = { email: process.env.ADMIN_EMAIL, password: process.env.ADMIN_PASSWORD };
const STUDENT = { email: 'estudiante.ensayo@example.com', password: 'Ensayo2026clave' };
const modo = process.argv[2] || 'completo';
const manifiesto = JSON.parse(fs.readFileSync(path.join(MEDIA, '.ensayo.json'), 'utf8'));
const host = new URL(BASE).host;

let fallas = 0;
function revisar(nombre, condicion, detalle = '') {
  console.log(`${condicion ? '✅' : '❌'} ${nombre}${detalle ? `: ${detalle}` : ''}`);
  if (!condicion) fallas += 1;
  return condicion;
}

async function pedir(ruta, { method = 'GET', body, cookie, headers = {} } = {}) {
  return fetch(new URL(ruta, BASE), {
    method,
    redirect: 'manual',
    headers: {
      origin: BASE,
      ...(body ? { 'content-type': 'application/json' } : {}),
      ...(cookie ? { cookie } : {}),
      ...headers,
    },
    body: body ? JSON.stringify(body) : undefined,
  });
}

/** Cookie de sesión de la respuesta ('token=…') y sus atributos. */
function sesion(res) {
  const cruda = res.headers.getSetCookie().find((c) => c.startsWith('token='));
  return cruda ? { cookie: cruda.split(';')[0], atributos: cruda } : null;
}

async function entrar(cuenta, quien) {
  const res = await pedir('/api/login', { method: 'POST', body: cuenta });
  const s = sesion(res);
  revisar(`${quien} inicia sesión`, res.status === 200 && Boolean(s), `respondió ${res.status}`);
  return s;
}

/** Redirección al inicio de sesión dentro del mismo dominio público (no a la dirección interna). */
function vaAlLogin(res) {
  const destino = res.headers.get('location') || '';
  const url = new URL(destino, BASE);
  return [302, 303, 307, 308].includes(res.status) && url.protocol === new URL(BASE).protocol
    && url.host === host && url.pathname === '/login';
}

async function correoDe(destinatario, limiteMs = 90_000) {
  const hasta = Date.now() + limiteMs;
  while (Date.now() < hasta) {
    const lista = await (await fetch(`${MAILPIT}/api/v1/messages?limit=50`)).json();
    const mensaje = (lista.messages || []).find((m) => (m.To || []).some((t) => t.Address === destinatario));
    if (mensaje) return (await fetch(`${MAILPIT}/api/v1/message/${mensaje.ID}`)).json();
    await new Promise((r) => setTimeout(r, 2000));
  }
  return null;
}

async function medios(cookie, etiqueta) {
  const video = manifiesto.videos[0];
  const res = await pedir(video, { cookie, headers: { range: 'bytes=0-1023', accept: '*/*' } });
  const cuerpo = Buffer.from(await res.arrayBuffer());
  revisar(`${etiqueta}: video por rangos`, res.status === 206 && cuerpo.length === 1024
    && (res.headers.get('content-type') || '').startsWith('video/mp4'),
  `${res.status}, ${res.headers.get('content-type')}, ${cuerpo.length} bytes`);
}

async function completo() {
  console.log(`Recorrido completo contra ${BASE}`);

  // Administrador
  const admin = await entrar(ADMIN, 'El administrador');
  if (!admin) return;
  revisar('Cookie de sesión segura', /;\s*Secure/i.test(admin.atributos) && /HttpOnly/i.test(admin.atributos) && /SameSite=Lax/i.test(admin.atributos), admin.atributos.replace(/token=[^;]+/, 'token=…'));

  const preparacion = await (await pedir('/api/admin/launch-readiness', { cookie: admin.cookie })).json();
  const punto = (id) => (preparacion.checks || []).find((c) => c.id === id) || {};
  for (const id of ['videos', 'minigames', 'question_bank', 'server_config']) {
    revisar(`Preparación del lanzamiento: ${punto(id).label || id}`, punto(id).ok === true, punto(id).detail);
  }
  // Lo único pendiente debe ser la revisión del abogado (LEGAL_DRAFT): los datos del responsable están completos
  revisar('Preparación del lanzamiento: datos del responsable completos', Array.isArray(punto('legal').missing) && punto('legal').missing.length === 0, punto('legal').detail);

  const legal = await (await pedir('/api/legal')).json();
  const responsable = process.env.ENSAYO_RESPONSABLE || '';
  revisar('La política muestra al responsable', JSON.stringify(legal.documents || {}).includes(responsable) && !/\[pendiente:/.test(JSON.stringify(legal.documents || {})), responsable);

  // Matrícula de un estudiante de prueba y su correo de bienvenida
  const alta = await pedir('/api/admin/students', {
    method: 'POST',
    cookie: admin.cookie,
    body: { name: 'Estudiante de Ensayo', email: STUDENT.email, cohort: 'Ensayo del montaje', isTest: true },
  });
  const altaJson = await alta.json().catch(() => ({}));
  revisar('El administrador matricula un estudiante de prueba', alta.status === 201, `${alta.status} ${altaJson.error || ''}`.trim());
  revisar('El correo sale por SMTP', altaJson.emailTransport === 'smtp', altaJson.emailTransport);

  const correo = await correoDe(STUDENT.email);
  if (!revisar('Llega el correo de bienvenida', Boolean(correo))) return;
  revisar('Remitente del correo', correo.From?.Address === process.env.ENSAYO_REMITENTE, correo.From?.Address);
  revisar('El correo trae el aviso de privacidad', (correo.Text || '').includes(`${BASE}/privacidad`));
  const escapado = BASE.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');
  const enlace = (correo.Text || '').match(new RegExp(`${escapado}/[^\\s"'<>]*\\?token=[^\\s"'<>&]+`))?.[0];
  if (!revisar('El enlace de activación usa la dirección pública', Boolean(enlace), enlace ? enlace.replace(/token=.+$/, 'token=…') : 'no se encontró')) return;

  // El estudiante activa su cuenta con el enlace del correo
  const token = decodeURIComponent(new URL(enlace).searchParams.get('token'));
  const activacion = await pedir('/api/auth/activate', { method: 'POST', body: { token, password: STUDENT.password } });
  const estudiante = sesion(activacion);
  if (!revisar('El estudiante activa su cuenta', activacion.status === 200 && Boolean(estudiante), `respondió ${activacion.status}`)) return;

  // Medios que sirve Caddy con la sesión del backend
  await medios(estudiante.cookie, 'Con sesión');
  const sinSesion = await pedir(manifiesto.videos[0], { headers: { accept: '*/*' } });
  revisar('Sin sesión, el reproductor recibe 401', sinSesion.status === 401, `${sinSesion.status}`);
  const pestana = await pedir(manifiesto.videos[0], { headers: { accept: 'text/html', 'sec-fetch-dest': 'document' } });
  revisar('Sin sesión, la pestaña lleva al inicio de sesión', vaAlLogin(pestana), `${pestana.status} → ${pestana.headers.get('location')}`);

  const tipos = { code: 'application/wasm', framework: 'application/javascript', data: 'application/octet-stream' };
  for (const [parte, tipo] of Object.entries(tipos)) {
    const res = await pedir(`/webgl/Build/${manifiesto.webgl[parte]}`, { cookie: estudiante.cookie, headers: { accept: '*/*' } });
    const cuerpo = Buffer.from(await res.arrayBuffer());
    const firmaOk = parte !== 'code' || cuerpo.subarray(0, 4).equals(Buffer.from([0x00, 0x61, 0x73, 0x6d]));
    revisar(`Simulador: ${parte} llega comprimido con Brotli y se descomprime`,
      res.status === 200 && res.headers.get('content-encoding') === 'br' && (res.headers.get('content-type') || '').startsWith(tipo)
        && /immutable/.test(res.headers.get('cache-control') || '') && firmaOk,
      `${res.status}, ${res.headers.get('content-encoding')}, ${res.headers.get('content-type')}, ${res.headers.get('cache-control')}`);
  }
  const indice = await pedir('/webgl/index.html', { cookie: estudiante.cookie });
  revisar('Simulador: index.html se revalida en cada carga', indice.status === 200 && /must-revalidate/.test(indice.headers.get('cache-control') || ''), `${indice.status}, ${indice.headers.get('cache-control')}`);

  // Contenido que protege el frontend (Next.js) con el mismo JWT_SECRET
  const pdf = await pedir('/documents/lectura_parte1.pdf', { cookie: estudiante.cookie });
  revisar('Lectura en PDF con sesión', pdf.status === 200 && (pdf.headers.get('content-type') || '').includes('pdf'), `${pdf.status}, ${pdf.headers.get('content-type')}`);
  const pdfSinSesion = await pedir('/documents/lectura_parte1.pdf', { headers: { accept: 'text/html', 'sec-fetch-dest': 'document' } });
  revisar('Lectura sin sesión: lleva al inicio de sesión', vaAlLogin(pdfSinSesion), `${pdfSinSesion.status} → ${pdfSinSesion.headers.get('location')}`);
  const curso = await pedir('/course', { cookie: estudiante.cookie, headers: { accept: 'text/html' } });
  revisar('El curso abre con sesión', curso.status === 200, `${curso.status}`);
  const cursoSinSesion = await pedir('/course', { headers: { accept: 'text/html' } });
  revisar('El curso sin sesión lleva al inicio de sesión del dominio público', vaAlLogin(cursoSinSesion), `${cursoSinSesion.status} → ${cursoSinSesion.headers.get('location')}`);

  // Socket de la supervisión del examen, por Caddy
  const socket = await pedir('/socket.io/?EIO=4&transport=polling', { cookie: estudiante.cookie });
  const saludo = await socket.text();
  revisar('El socket de la supervisión responde por Caddy', socket.status === 200 && saludo.startsWith('0'), `${socket.status} ${saludo.slice(0, 20)}`);

  // Al cerrar sesión, la cookie anterior ya no abre los medios
  const salida = await pedir('/api/logout', { method: 'POST', cookie: estudiante.cookie });
  revisar('El estudiante cierra sesión', salida.status === 200, `${salida.status}`);
  const despues = await pedir(manifiesto.videos[0], { cookie: estudiante.cookie, headers: { accept: '*/*' } });
  revisar('Tras cerrar sesión, los medios se cierran', despues.status === 401, `${despues.status}`);
}

async function trasReinicio() {
  console.log(`Recorrido tras el reinicio contra ${BASE}`);
  const admin = await entrar(ADMIN, 'El administrador');
  if (admin) {
    const preparacion = await (await pedir('/api/admin/launch-readiness', { cookie: admin.cookie })).json();
    const banco = (preparacion.checks || []).find((c) => c.id === 'question_bank') || {};
    revisar('El banco de preguntas sigue completo', banco.ok === true, banco.detail);
  }
  const estudiante = await entrar(STUDENT, 'El estudiante de prueba');
  if (estudiante) await medios(estudiante.cookie, 'Tras el reinicio');
}

try {
  if (modo === 'completo') await completo();
  else if (modo === 'tras-reinicio') await trasReinicio();
  else throw new Error(`Modo desconocido: ${modo}`);
} catch (err) {
  revisar('El recorrido terminó sin errores', false, err.cause?.code || err.message);
}
console.log(fallas ? `\n${fallas} falla(s) en el recorrido.` : '\nRecorrido sin fallas.');
process.exitCode = fallas ? 1 : 0;
