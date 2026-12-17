#!/usr/bin/env node
/**
 * Medios de prueba para el ensayo del montaje (scripts/ensayo-montaje/ensayo.sh). Los videos y el
 * build WebGL reales no están en git, así que el ensayo usa archivos con la misma forma:
 *   - los 15 videos con los nombres de client/src/lib/courseConfig.js (1,1 MB cada uno);
 *   - un build WebGL como el de producción: index.html que pide Build/<hash>.loader.js y tres
 *     .unityweb comprimidos con Brotli (el .wasm empieza con la firma de WebAssembly, así el
 *     recorrido comprueba que el navegador recibe el archivo descomprimido).
 *
 *   node scripts/ensayo-montaje/preparar-medios.mjs media
 *
 * Escribe además media/.ensayo.json con los nombres, para el recorrido. Caddy no lo publica.
 */
import crypto from 'node:crypto';
import fs from 'node:fs';
import path from 'node:path';
import zlib from 'node:zlib';

const destino = path.resolve(process.argv[2] || 'media');
const config = fs.readFileSync('client/src/lib/courseConfig.js', 'utf8');
const videos = [...new Set(config.match(/\/videos\/modulo\d+\/[A-Za-z0-9_.-]+\.mp4/g) || [])].sort();
if (videos.length === 0) throw new Error('No se encontraron videos en client/src/lib/courseConfig.js');

for (const ruta of videos) {
  const archivo = path.join(destino, ruta);
  fs.mkdirSync(path.dirname(archivo), { recursive: true });
  // La revisión previa (deploy/revisar-servidor.sh) toma por incompleto un video de menos de 1 MB
  fs.writeFileSync(archivo, crypto.randomBytes(1_100_000));
}

const webgl = path.join(destino, 'webgl');
fs.mkdirSync(path.join(webgl, 'Build'), { recursive: true });
const hash = () => crypto.randomBytes(16).toString('hex');
const build = {
  loader: `${hash()}.loader.js`,
  data: `${hash()}.data.unityweb`,
  framework: `${hash()}.framework.js.unityweb`,
  code: `${hash()}.wasm.unityweb`,
};
const brotli = (buffer) => zlib.brotliCompressSync(buffer);
const escribir = (nombre, contenido) => fs.writeFileSync(path.join(webgl, 'Build', nombre), contenido);
escribir(build.loader, 'function createUnityInstance() { return Promise.resolve(); }\n');
escribir(build.code, brotli(Buffer.concat([Buffer.from([0x00, 0x61, 0x73, 0x6d, 0x01, 0x00, 0x00, 0x00]), crypto.randomBytes(200_000)])));
escribir(build.data, brotli(crypto.randomBytes(100_000)));
escribir(build.framework, brotli(Buffer.from('var unityFramework = function () {};\n')));

// Misma forma que el index.html del build real (ArcoCWebGLBuilder): buildUrl + "/<archivo>"
fs.writeFileSync(path.join(webgl, 'index.html'), `<!DOCTYPE html>
<html lang="es">
  <head><meta charset="utf-8"><title>Simulador (ensayo del montaje)</title></head>
  <body>
    <canvas id="unity-canvas"></canvas>
    <script>
      var buildUrl = "Build";
      var loaderUrl = buildUrl + "/${build.loader}";
      var config = {
        dataUrl: buildUrl + "/${build.data}",
        frameworkUrl: buildUrl + "/${build.framework}",
        codeUrl: buildUrl + "/${build.code}",
      };
    </script>
  </body>
</html>
`);

fs.writeFileSync(path.join(destino, '.ensayo.json'), `${JSON.stringify({ videos, webgl: build }, null, 2)}\n`);
console.log(`Medios de prueba en ${destino}: ${videos.length} videos y un build WebGL comprimido con Brotli.`);
