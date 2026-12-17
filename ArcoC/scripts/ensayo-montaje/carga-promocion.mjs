#!/usr/bin/env node
/**
 * Carga de una promoción contra la plataforma montada (ensayo del montaje, ensayo.sh). Mide lo que
 * el servidor necesita cuando un grupo entero usa el curso a la vez, para docs/REQUERIMIENTOS_SERVIDOR.md.
 *
 *   node scripts/ensayo-montaje/carga-promocion.mjs <estudiantes> <segundos> [etiqueta]
 *
 * 1. El administrador matricula <estudiantes> estudiantes de prueba en una promoción nueva.
 * 2. Llegan los correos de bienvenida (Mailpit) y todos activan su cuenta a la vez.
 * 3. Cada uno carga el simulador (los tres archivos del build) y abre el socket de la supervisión.
 * 4. Durante <segundos>, cada uno ve video como el reproductor: un tramo de 512 KB por segundo
 *    (unos 4 Mbps, el video más pesado del curso), guarda la posición cada 10 s y consulta su avance.
 *
 * Informa latencias p50/p95/máx por tipo de solicitud y sale con 1 si hay errores, algún 429, un
 * p95 mayor que 1 s en el uso del curso o si el grupo tarda más de 5 s en activar su cuenta. La
 * activación va aparte: cada una calcula un hash bcrypt a propósito lento, así que un grupo que
 * activa en el mismo segundo hace fila en los hilos de contraseñas (unos 70 ms por persona y hilo). Variables: las de recorrido.mjs (ENSAYO_URL, ENSAYO_MAILPIT, ENSAYO_MEDIA,
 * ADMIN_EMAIL, ADMIN_PASSWORD) y NODE_EXTRA_CA_CERTS con la autoridad local de Caddy.
 */
import fs from 'node:fs';
import path from 'node:path';

const BASE = process.env.ENSAYO_URL || 'https://localhost';
const MAILPIT = process.env.ENSAYO_MAILPIT || 'http://127.0.0.1:8025';
const MEDIA = process.env.ENSAYO_MEDIA || 'media';
const ADMIN = { email: process.env.ADMIN_EMAIL, password: process.env.ADMIN_PASSWORD };
const cantidad = Number(process.argv[2] || 15);
const segundos = Number(process.argv[3] || 60);
const etiqueta = process.argv[4] || `carga${cantidad}`;
const manifiesto = JSON.parse(fs.readFileSync(path.join(MEDIA, '.ensayo.json'), 'utf8'));
const TRAMO = 512 * 1024;
const P95_MAXIMO_MS = 1000;
const ACTIVACION_MAXIMA_MS = 5000;
const ACTIVAR = 'activar la cuenta';

const medidas = {};
const fallas = [];
let limitados = 0;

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

/** Hace la solicitud, lee el cuerpo entero y anota la latencia en su tipo. */
async function medir(tipo, ruta, opciones, esperado) {
  const inicio = performance.now();
  try {
    const res = await pedir(ruta, opciones);
    const cuerpo = Buffer.from(await res.arrayBuffer());
    (medidas[tipo] ||= []).push(performance.now() - inicio);
    if (res.status === 429) limitados += 1;
    if (res.status !== esperado) fallas.push(`${tipo}: ${res.status} (esperaba ${esperado})`);
    return { res, cuerpo };
  } catch (err) {
    fallas.push(`${tipo}: ${err.message}`);
    return { res: null, cuerpo: Buffer.alloc(0) };
  }
}

const sesion = (res) => res?.headers.getSetCookie().find((c) => c.startsWith('token='))?.split(';')[0] || null;
const esperar = (ms) => new Promise((r) => setTimeout(r, ms));

/** Enlaces de activación de los correos recibidos, por destinatario. */
async function enlaces(destinatarios, limiteMs = 120_000) {
  const pendientes = new Set(destinatarios);
  const encontrados = new Map();
  const hasta = Date.now() + limiteMs;
  while (pendientes.size && Date.now() < hasta) {
    const lista = await (await fetch(`${MAILPIT}/api/v1/messages?limit=1000`)).json();
    for (const m of lista.messages || []) {
      const para = (m.To || []).map((t) => t.Address).find((a) => pendientes.has(a));
      if (!para) continue;
      const mensaje = await (await fetch(`${MAILPIT}/api/v1/message/${m.ID}`)).json();
      const token = (mensaje.Text || '').match(/[?&]token=([^\s"'<>&]+)/)?.[1];
      if (token) { encontrados.set(para, decodeURIComponent(token)); pendientes.delete(para); }
    }
    if (pendientes.size) await esperar(2000);
  }
  return encontrados;
}

function percentil(valores, p) {
  const orden = [...valores].sort((a, b) => a - b);
  return orden.length ? orden[Math.min(orden.length - 1, Math.ceil((p / 100) * orden.length) - 1)] : 0;
}

/** Un estudiante viendo el curso: video, posición y avance, durante el tiempo de la prueba. */
async function verCurso(cookie, indice, hasta) {
  const video = manifiesto.videos[indice % manifiesto.videos.length];
  const paso = 'm1_v1'; // el primer video: los demás exigen haber terminado los pasos anteriores
  const tamano = fs.statSync(path.join(MEDIA, video)).size;
  let segundo = 0;
  // Arranques escalonados dentro del primer segundo, como personas reales
  await esperar(Math.random() * 1000);
  while (Date.now() < hasta) {
    const inicioVuelta = Date.now();
    const desde = (segundo * TRAMO) % Math.max(1, tamano - TRAMO);
    await medir('video (tramo de 512 KB)', video, { cookie, headers: { range: `bytes=${desde}-${desde + TRAMO - 1}`, accept: '*/*' } }, 206);
    if (segundo % 10 === 0) {
      await medir('guardar posición', `/api/progress/${paso}/position`, { method: 'POST', cookie, body: { position: segundo, maxWatched: segundo } }, 200);
      await medir('avance del estudiante', '/api/student/progress', { cookie }, 200);
    }
    segundo += 1;
    await esperar(Math.max(0, 1000 - (Date.now() - inicioVuelta)));
  }
}

async function main() {
  console.log(`Carga «${etiqueta}»: ${cantidad} estudiantes durante ${segundos} s contra ${BASE}`);
  const login = await pedir('/api/login', { method: 'POST', body: ADMIN });
  const admin = sesion(login);
  if (!admin) throw new Error(`El administrador no pudo entrar (${login.status})`);

  const promocion = `Carga ${etiqueta}`;
  const correos = Array.from({ length: cantidad }, (_, i) => `${etiqueta}.${i + 1}@carga.example.com`);
  for (const [i, email] of correos.entries()) {
    const alta = await pedir('/api/admin/students', {
      method: 'POST', cookie: admin, body: { name: `Estudiante de carga ${i + 1}`, email, cohort: promocion, isTest: true },
    });
    if (alta.status !== 201) throw new Error(`Matrícula de ${email}: ${alta.status} ${await alta.text()}`);
  }
  const tokens = await enlaces(correos);
  if (tokens.size !== cantidad) throw new Error(`Llegaron ${tokens.size} de ${cantidad} correos de bienvenida`);
  console.log(`Matriculados y con su correo: ${cantidad}`);

  // Todos activan su cuenta a la vez, como un grupo que recibe el correo en clase
  const inicioActivacion = performance.now();
  const sesiones = await Promise.all(correos.map(async (email) => {
    const { res } = await medir(ACTIVAR, '/api/auth/activate', { method: 'POST', body: { token: tokens.get(email), password: 'CargaPromocion2026' } }, 200);
    return sesion(res);
  }));
  const grupoAdentro = performance.now() - inicioActivacion;
  if (sesiones.some((s) => !s)) throw new Error('Alguna activación no devolvió sesión');

  // Todos cargan el simulador y abren el socket de la supervisión a la vez
  await Promise.all(sesiones.map(async (cookie) => {
    for (const parte of ['code', 'framework', 'data']) {
      await medir('simulador (archivo del build)', `/webgl/Build/${manifiesto.webgl[parte]}`, { cookie, headers: { accept: '*/*' } }, 200);
    }
    await medir('socket de la supervisión', '/socket.io/?EIO=4&transport=polling', { cookie }, 200);
  }));

  const hasta = Date.now() + segundos * 1000;
  await Promise.all(sesiones.map((cookie, i) => verCurso(cookie, i, hasta)));

  const filas = Object.entries(medidas).map(([tipo, v]) => ({
    tipo, solicitudes: v.length, p50: Math.round(percentil(v, 50)), p95: Math.round(percentil(v, 95)), max: Math.round(Math.max(...v)),
  }));
  console.log(`El grupo completo activó su cuenta en ${(grupoAdentro / 1000).toFixed(1)} s`);
  console.log('| Solicitud | Cantidad | p50 (ms) | p95 (ms) | máx (ms) |');
  console.log('| :--- | ---: | ---: | ---: | ---: |');
  for (const f of filas) console.log(`| ${f.tipo} | ${f.solicitudes} | ${f.p50} | ${f.p95} | ${f.max} |`);
  const total = filas.reduce((s, f) => s + f.solicitudes, 0);
  console.log(`Total: ${total} solicitudes, ${fallas.length} con error, ${limitados} limitadas (429)`);
  fs.writeFileSync(`/tmp/carga-${etiqueta}.json`, JSON.stringify({ etiqueta, cantidad, segundos, grupoAdentroMs: Math.round(grupoAdentro), filas, fallas: fallas.length, limitados }, null, 2));

  const lentas = filas.filter((f) => f.tipo !== ACTIVAR && f.p95 > P95_MAXIMO_MS);
  const activacionLenta = grupoAdentro > ACTIVACION_MAXIMA_MS;
  if (fallas.length || limitados || lentas.length || activacionLenta) {
    for (const f of [...new Set(fallas)].slice(0, 20)) console.log(`❌ ${f}`);
    for (const f of lentas) console.log(`❌ ${f.tipo}: p95 ${f.p95} ms (máximo ${P95_MAXIMO_MS})`);
    if (activacionLenta) console.log(`❌ El grupo tardó ${(grupoAdentro / 1000).toFixed(1)} s en activar su cuenta (máximo ${ACTIVACION_MAXIMA_MS / 1000} s)`);
    process.exit(1);
  }
  console.log('✅ Sin errores ni 429, p95 bajo 1 s en el uso del curso y el grupo activó su cuenta en menos de 5 s');
}

main().catch((err) => { console.error(`❌ ${err.message}`); process.exit(1); });
