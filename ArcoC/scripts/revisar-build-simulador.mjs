#!/usr/bin/env node
/**
 * Revisa un build WebGL del simulador que llega por separado (otro equipo, un .zip) antes de
 * juntarlo con la plataforma. Guía: docs/GUIA_BUILD_MINIJUEGOS.md.
 *
 *   npm run revisar:simulador -- <carpeta del build>             revisa
 *   npm run revisar:simulador -- <carpeta del build> --sumas     revisa y escribe SHA256SUMS
 *
 * Comprueba, sin abrir Unity:
 *   - la forma: index.html y los cuatro archivos de Build/ que pide (loader, framework, data, wasm);
 *   - que es el build de PRODUCCIÓN (el de desarrollo trae los atajos de las pruebas automáticas);
 *   - que cada .unityweb es Brotli válido y el .wasm, una vez descomprimido, es WebAssembly;
 *   - que el build trae todos los minijuegos que la plataforma da por listos
 *     (server/config/simulatorCatalog.js, ready: true): el registro de juegos de Unity guarda la
 *     clave de cada paso (m1_s1 … m5_s3) en los metadatos del .data.
 *
 * Con --sumas escribe <carpeta>/SHA256SUMS: en el servidor, `sha256sum -c SHA256SUMS` confirma que
 * la copia llegó entera. Sale con 1 si algo falla.
 */
import crypto from 'node:crypto';
import fs from 'node:fs';
import path from 'node:path';
import zlib from 'node:zlib';
import { fileURLToPath, pathToFileURL } from 'node:url';

const RAIZ = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const FIRMA_WASM = Buffer.from([0x00, 0x61, 0x73, 0x6d]);

export async function pasosListos(catalogo = path.join(RAIZ, 'server/config/simulatorCatalog.js')) {
  const { SIMULATOR_CATALOG } = await import(pathToFileURL(catalogo).href);
  return Object.entries(SIMULATOR_CATALOG).filter(([, e]) => e.ready).map(([paso]) => paso).sort();
}

/** Revisa la carpeta y devuelve { fallas, avisos, archivos, pasos, descarga }. No escribe nada. */
export function revisarBuild(carpeta, listos) {
  const fallas = [];
  const avisos = [];
  const indice = path.join(carpeta, 'index.html');
  if (!fs.existsSync(indice)) return { fallas: [`No está ${indice}: la carpeta debe ser la del build (la que tiene index.html y Build/)`], avisos, archivos: [], pasos: [], descarga: 0 };
  const html = fs.readFileSync(indice, 'utf8');
  if (html.includes('__carmUnity')) {
    // El de desarrollo no usa Brotli ni la forma del de producción: el resto de la revisión solo confundiría
    fallas.push('Es el build de DESARROLLO (trae los atajos de las pruebas automáticas). Hace falta el de producción: menú CArm → Build WebGL para ArcoC.');
    return { fallas, avisos, archivos: [], pasos: [], descarga: 0 };
  }

  const pedidos = [...new Set(html.match(/[A-Za-z0-9_.-]+\.(?:loader\.js|unityweb)/g) || [])].sort();
  const tipos = {
    loader: pedidos.find((a) => a.endsWith('.loader.js')),
    framework: pedidos.find((a) => a.endsWith('.framework.js.unityweb')),
    data: pedidos.find((a) => a.endsWith('.data.unityweb')),
    wasm: pedidos.find((a) => a.endsWith('.wasm.unityweb')),
  };
  for (const [tipo, nombre] of Object.entries(tipos)) {
    if (!nombre) fallas.push(`index.html no pide el archivo ${tipo}: no es un build de la plantilla CArmEmbed con Brotli`);
  }
  const ausentes = pedidos.filter((a) => !(fs.statSync(path.join(carpeta, 'Build', a), { throwIfNoEntry: false })?.size > 0));
  if (ausentes.length) fallas.push(`index.html pide archivos que no están en Build/ (o están vacíos): ${ausentes.join(', ')}. Copia la carpeta completa otra vez.`);
  const enBuild = fs.existsSync(path.join(carpeta, 'Build')) ? fs.readdirSync(path.join(carpeta, 'Build')) : [];
  const sobran = enBuild.filter((a) => !pedidos.includes(a));
  if (sobran.length) avisos.push(`Build/ tiene ${sobran.length} archivo(s) que index.html no pide, de un build anterior: ${sobran.join(', ')}. No estorban, pero ocupan espacio.`);

  let descarga = 0;
  let pasos = [];
  for (const [tipo, nombre] of Object.entries(tipos)) {
    if (!nombre || ausentes.includes(nombre)) continue;
    const crudo = fs.readFileSync(path.join(carpeta, 'Build', nombre));
    descarga += crudo.length;
    if (tipo === 'loader') continue;
    let contenido;
    try {
      contenido = zlib.brotliDecompressSync(crudo);
    } catch {
      fallas.push(`${nombre} no es Brotli válido: el archivo llegó dañado o el build no se hizo con ArcoCWebGLBuilder`);
      continue;
    }
    if (tipo === 'wasm' && !contenido.subarray(0, 4).equals(FIRMA_WASM)) fallas.push(`${nombre} no es WebAssembly al descomprimirlo`);
    if (tipo === 'data') pasos = [...new Set(contenido.toString('latin1').match(/m[1-9]_s[1-9]/g) || [])].sort();
  }
  if (tipos.data && !ausentes.includes(tipos.data)) {
    const faltan = listos.filter((p) => !pasos.includes(p));
    if (faltan.length) fallas.push(`El build no trae ${faltan.length} minijuego(s) que la plataforma da por listos: ${faltan.join(', ')}. Compila el simulador desde el mismo commit que la plataforma.`);
  }
  const archivos = ['index.html', ...enBuild.map((a) => `Build/${a}`)];
  return { fallas, avisos, archivos, pasos, descarga };
}

/** SHA256SUMS en el formato de sha256sum (dos espacios entre la suma y la ruta). */
export function escribirSumas(carpeta, archivos) {
  const lineas = archivos.map((a) => `${crypto.createHash('sha256').update(fs.readFileSync(path.join(carpeta, a))).digest('hex')}  ${a}`);
  fs.writeFileSync(path.join(carpeta, 'SHA256SUMS'), `${lineas.join('\n')}\n`);
  return lineas.length;
}

async function main() {
  const args = process.argv.slice(2);
  const carpeta = args.find((a) => !a.startsWith('--'));
  if (!carpeta) {
    console.error('Uso: npm run revisar:simulador -- <carpeta del build> [--sumas]');
    process.exit(2);
  }
  const listos = await pasosListos();
  const r = revisarBuild(path.resolve(carpeta), listos);
  for (const f of r.fallas) console.log(`❌ ${f}`);
  for (const a of r.avisos) console.log(`⚠️  ${a}`);
  if (r.fallas.length) {
    console.log(`\nEl build de ${carpeta} NO está listo para juntarlo con la plataforma.`);
    process.exit(1);
  }
  const fecha = fs.statSync(path.join(carpeta, 'index.html')).mtime.toISOString().slice(0, 16).replace('T', ' ');
  console.log(`✅ Build de producción completo (${r.archivos.length} archivos, ${(r.descarga / 1e6).toFixed(1)} MB de descarga, index.html del ${fecha})`);
  console.log(`✅ Trae los ${listos.length} minijuegos que la plataforma da por listos (${r.pasos.length} en el build)`);
  if (args.includes('--sumas')) {
    const n = escribirSumas(path.resolve(carpeta), r.archivos);
    console.log(`✅ SHA256SUMS escrito con ${n} archivos: en el servidor, cd media/webgl && sha256sum -c SHA256SUMS`);
  }
}

if (import.meta.url === pathToFileURL(process.argv[1]).href) main();
