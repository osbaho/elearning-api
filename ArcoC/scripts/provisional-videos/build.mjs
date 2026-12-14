#!/usr/bin/env node
// Genera un video provisional (sin presentadora) a partir de su narración y sus escenas.
//
//   node scripts/provisional-videos/build.mjs m4_v3 --out "C:\Oscar\Src_arcoenc\Video\Provisional\M04"
//   node scripts/provisional-videos/build.mjs m4_v3 --stills 12,40,95   (solo cuadros sueltos, para revisar)
//
// 1. Voz: Piper (https://github.com/rhasspy/piper), local. Carpeta con piper.exe y la voz: PIPER_DIR
//    (por defecto C:\Oscar\Aplicativo\tools\piper_dl) y PIPER_VOICE (es_MX-claude-high).
// 2. Línea de tiempo: cada frase dura lo que dura su audio; pausas fijas entre frases y escenas.
// 3. Imagen: player.html + <id>.scenes.js dibujados cuadro a cuadro en el Chromium de Playwright.
// 4. FFmpeg une imagen y voz en un master 1920×1080 a 30 fps. La versión web la hace
//    scripts/prepare-module-videos.ps1, igual que con los videos de HeyGen.
import { spawn, spawnSync } from 'node:child_process';
import { createHash } from 'node:crypto';
import { existsSync, mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import path from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';
import { chromium } from 'playwright';

const HERE = path.dirname(fileURLToPath(import.meta.url));
const FPS = 30;
const LEAD = 0.7;          // silencio al empezar cada escena con voz
const GAP = 0.45;          // pausa entre frases
const SCENE_TAIL = 0.9;    // pausa al final de cada escena
const TARGET_LUFS = -17.5; // sonoridad de los videos de HeyGen ya publicados

const args = process.argv.slice(2);
const id = args[0];
if (!id) { console.error('Uso: build.mjs <id> [--out carpeta] [--stills t1,t2]'); process.exit(2); }
const opt = (name) => { const i = args.indexOf(name); return i >= 0 ? args[i + 1] : undefined; };
const outDir = opt('--out') || path.join(HERE, '.out');
const stills = opt('--stills');

const spec = JSON.parse(readFileSync(path.join(HERE, `${id}.narration.json`), 'utf8'));
const work = path.join(HERE, '.work', id);
mkdirSync(path.join(work, 'audio'), { recursive: true });
mkdirSync(outDir, { recursive: true });

const PIPER_DIR = process.env.PIPER_DIR || 'C:/Oscar/Aplicativo/tools/piper_dl';
const VOICE = process.env.PIPER_VOICE || 'es_MX-claude-high';
const piperExe = path.join(PIPER_DIR, 'piper', process.platform === 'win32' ? 'piper.exe' : 'piper');

function run(cmd, argv, input) {
  const r = spawnSync(cmd, argv, { input, encoding: 'utf8', maxBuffer: 64 * 1024 * 1024 });
  if (r.status !== 0) throw new Error(`${cmd} falló (${r.status}): ${r.stderr}`);
  return r.stdout;
}
const durationOf = (file) => Number(run('ffprobe', ['-v', 'error', '-show_entries', 'format=duration', '-of', 'csv=p=0', file]).trim());

// ---------- 1 y 2: voz y línea de tiempo ----------
let t = 0;
const timeline = { id: spec.id, label: spec.label, title: spec.title, scenes: [] };
const clips = [];
for (const scene of spec.scenes) {
  const start = t;
  const sentences = [];
  if (scene.sentences.length) t += LEAD;
  for (const s of scene.sentences) {
    const say = s.say || s.caption;
    const hash = createHash('sha1').update(`${VOICE}|${say}`).digest('hex').slice(0, 12);
    const wav = path.join(work, 'audio', `${hash}.wav`);
    if (!existsSync(wav)) {
      if (!existsSync(piperExe)) throw new Error(`No está Piper en ${piperExe} (define PIPER_DIR).`);
      run(piperExe, ['-m', path.join(PIPER_DIR, `${VOICE}.onnx`), '-f', wav, '--sentence_silence', '0.25'], say);
    }
    const duration = durationOf(wav);
    sentences.push({ caption: s.caption, start: t, duration });
    clips.push({ wav, start: t });
    t += duration + GAP;
  }
  if (scene.sentences.length) t += SCENE_TAIL - GAP;
  t += scene.silence || 0;
  t += scene.tail || 0;
  timeline.scenes.push({ id: scene.id, heading: scene.heading || '', start, end: t, sentences });
}
timeline.duration = t;
writeFileSync(path.join(work, 'timeline.json'), JSON.stringify(timeline, null, 2));
console.log(`Duración: ${t.toFixed(1)} s (${clips.length} frases)`);

// Mezcla de la voz: cada frase en su instante, 48 kHz estéreo, con la sonoridad de los demás videos.
const narration = path.join(work, 'narration.wav');
{
  const inputs = clips.flatMap((c) => ['-i', c.wav]);
  const delays = clips.map((c, i) => `[${i}:a]adelay=${Math.round(c.start * 1000)}:all=1[a${i}]`).join(';');
  const mix = `${clips.map((_, i) => `[a${i}]`).join('')}amix=inputs=${clips.length}:normalize=0:duration=longest,apad=whole_dur=${t.toFixed(3)},atrim=0:${t.toFixed(3)},aresample=48000,pan=stereo|c0=c0|c1=c0[out]`;
  const raw = path.join(work, 'narration_raw.wav');
  run('ffmpeg', ['-y', '-loglevel', 'error', ...inputs, '-filter_complex', `${delays};${mix}`, '-map', '[out]', raw]);
  // Ganancia fija hasta TARGET_LUFS (como los videos de HeyGen, ~-17,5 LUFS), medida con EBU R128.
  const meter = spawnSync('ffmpeg', ['-hide_banner', '-i', raw, '-af', 'ebur128', '-f', 'null', '-'], { encoding: 'utf8' }).stderr;
  const measured = Number(meter.match(/I:\s+(-?[\d.]+) LUFS\s*\n\s*Threshold/)?.[1]);
  if (!Number.isFinite(measured)) throw new Error('No se pudo medir la sonoridad de la narración.');
  const gain = TARGET_LUFS - measured;
  run('ffmpeg', ['-y', '-loglevel', 'error', '-i', raw, '-af', `volume=${gain.toFixed(2)}dB,alimiter=limit=0.89`, narration]);
  console.log(`Sonoridad: ${measured.toFixed(1)} LUFS -> ${TARGET_LUFS} LUFS`);
}

// ---------- 3 y 4: imagen y montaje ----------
const browser = await chromium.launch();
const page = await browser.newPage({ viewport: { width: 1920, height: 1080 } });
await page.goto(pathToFileURL(path.join(HERE, 'player.html')).href);
await page.addScriptTag({ path: path.join(HERE, 'lib.js') }); // piezas comunes (window.PV)
await page.addScriptTag({ path: path.join(HERE, `${id}.scenes.js`) });
await page.evaluate((tl) => { window.TIMELINE = tl; }, timeline);
await page.evaluate(() => document.fonts.ready);
const frameAt = async (sec) => Buffer.from((await page.evaluate((x) => window.renderAt(x), sec)).split(',')[1], 'base64');

if (stills) {
  for (const s of stills.split(',').map(Number)) {
    const file = path.join(work, `still_${String(s).padStart(5, '0')}.jpg`);
    writeFileSync(file, await frameAt(s));
    console.log(file);
  }
  await browser.close();
  process.exit(0);
}

const master = path.join(outDir, spec.output);
const ff = spawn('ffmpeg', [
  '-y', '-loglevel', 'error',
  '-f', 'image2pipe', '-framerate', String(FPS), '-c:v', 'mjpeg', '-i', '-',
  '-i', narration,
  '-c:v', 'libx264', '-preset', 'medium', '-crf', '17', '-pix_fmt', 'yuv420p', '-r', String(FPS),
  '-c:a', 'aac', '-b:a', '192k', '-shortest', '-movflags', '+faststart', master,
], { stdio: ['pipe', 'inherit', 'inherit'] });
const total = Math.ceil(t * FPS);
for (let i = 0; i < total; i++) {
  const buf = await frameAt(i / FPS);
  if (!ff.stdin.write(buf)) await new Promise((r) => ff.stdin.once('drain', r));
  if (i % (FPS * 10) === 0) process.stdout.write(`\r${Math.round((i / total) * 100)} %`);
}
ff.stdin.end();
await new Promise((resolve, reject) => ff.on('close', (code) => (code === 0 ? resolve() : reject(new Error(`ffmpeg ${code}`)))));
await browser.close();
console.log(`\nMaster: ${master} (${durationOf(master).toFixed(2)} s)`);
