#!/usr/bin/env node
/**
 * Prueba de carga básica (Fase 7, DOCUMENTATION.md §12.9): N clientes concurrentes piden las rutas
 * indicadas durante unos segundos y se informa solicitudes por segundo, latencias (p50/p95/p99) y
 * códigos de respuesta. Sin dependencias: usa fetch de Node.
 *
 *   npm run load-test                                     /health en http://localhost:5000, 10 s, 10 clientes
 *   npm run load-test -- --path /health --path /api/legal --concurrency 25 --duration 30
 *   npm run load-test -- --cookie "token=…"               rutas con sesión (copiar la cookie del navegador)
 *   npm run load-test -- --json                           resultado en JSON (para comparar ejecuciones)
 *
 * Opciones: --url, --path (repetible), --duration (s), --concurrency, --timeout (ms), --header "K: V"
 * (repetible), --cookie, --max-error-rate (%, 1 por defecto), --max-p95 (ms), --json, --allow-remote.
 *
 * Solo apunta a localhost salvo con --allow-remote: probar un servidor real carga a sus usuarios y
 * el límite global de /api (en producción, 300 solicitudes cada 15 min por estudiante y 1000 por IP sin sesión) responde
 * 429, que se cuenta aparte. /health está fuera de /api y no tiene límite.
 * Sale con código 1 si se supera --max-error-rate (sin contar 429) o --max-p95.
 */

import { pathToFileURL } from 'node:url';

const HELP = `Uso: node scripts/load-test.mjs [--url http://localhost:5000] [--path /health]... [--duration 10]
       [--concurrency 10] [--timeout 10000] [--header "K: V"]... [--cookie "token=…"]
       [--max-error-rate 1] [--max-p95 ms] [--json] [--allow-remote]`;

export function parseArgs(argv) {
  const opts = {
    url: 'http://localhost:5000',
    paths: [],
    duration: 10,
    concurrency: 10,
    timeout: 10000,
    headers: {},
    maxErrorRate: 1,
    maxP95: null,
    json: false,
    allowRemote: false,
  };
  const numberArg = (name, value, { min = 0, integer = false } = {}) => {
    const n = Number(value);
    if (!Number.isFinite(n) || n <= min || (integer && !Number.isInteger(n))) {
      throw new Error(`${name} debe ser un número${integer ? ' entero' : ''} mayor que ${min}.`);
    }
    return n;
  };
  for (let i = 0; i < argv.length; i++) {
    const arg = argv[i];
    const next = () => {
      if (i + 1 >= argv.length) throw new Error(`Falta el valor de ${arg}.`);
      return argv[++i];
    };
    switch (arg) {
      case '--url': opts.url = next().replace(/\/+$/, ''); break;
      case '--path': {
        const p = next();
        opts.paths.push(p.startsWith('/') ? p : `/${p}`);
        break;
      }
      case '--duration': opts.duration = numberArg(arg, next()); break;
      case '--concurrency': opts.concurrency = numberArg(arg, next(), { integer: true }); break;
      case '--timeout': opts.timeout = numberArg(arg, next(), { integer: true }); break;
      case '--header': {
        const raw = next();
        const at = raw.indexOf(':');
        if (at < 1) throw new Error(`--header espera "Nombre: valor" (recibido: ${raw}).`);
        opts.headers[raw.slice(0, at).trim().toLowerCase()] = raw.slice(at + 1).trim();
        break;
      }
      case '--cookie': opts.headers.cookie = next(); break;
      case '--max-error-rate': opts.maxErrorRate = Number(next()); break;
      case '--max-p95': opts.maxP95 = numberArg(arg, next()); break;
      case '--json': opts.json = true; break;
      case '--allow-remote': opts.allowRemote = true; break;
      case '--help': case '-h': opts.help = true; break;
      default: throw new Error(`Opción desconocida: ${arg}\n${HELP}`);
    }
  }
  if (opts.paths.length === 0) opts.paths.push('/health');
  if (!Number.isFinite(opts.maxErrorRate) || opts.maxErrorRate < 0) throw new Error('--max-error-rate debe ser un porcentaje ≥ 0.');
  let host;
  try {
    host = new URL(opts.url).hostname;
  } catch {
    throw new Error(`--url no es válida: ${opts.url}`);
  }
  const isLocal = ['localhost', '127.0.0.1', '[::1]', '::1'].includes(host) || host.endsWith('.localhost');
  if (!isLocal && !opts.allowRemote) {
    throw new Error(`${host} no es local. Probar un servidor real afecta a sus usuarios: agrega --allow-remote si es intencional.`);
  }
  return opts;
}

/** Percentil (0–100) de una lista ya ordenada, por el método del rango más cercano. */
export function percentile(sorted, p) {
  if (sorted.length === 0) return null;
  const rank = Math.ceil((p / 100) * sorted.length);
  return sorted[Math.min(sorted.length, Math.max(1, rank)) - 1];
}

export function summarize({ latencies, statuses, failures, elapsedMs, opts }) {
  const sorted = [...latencies].sort((a, b) => a - b);
  const total = sorted.length + failures;
  const rateLimited = statuses[429] || 0;
  const errors = failures + Object.entries(statuses)
    .filter(([code]) => Number(code) >= 400 && Number(code) !== 429)
    .reduce((sum, [, count]) => sum + count, 0);
  const counted = total - rateLimited;
  const errorRate = counted > 0 ? (errors / counted) * 100 : 0;
  const round = (n) => (n === null ? null : Math.round(n * 10) / 10);
  const result = {
    url: opts.url,
    paths: opts.paths,
    concurrency: opts.concurrency,
    durationSeconds: round(elapsedMs / 1000),
    requests: total,
    requestsPerSecond: round(total / (elapsedMs / 1000)),
    statuses,
    networkFailures: failures,
    rateLimited,
    errorRatePercent: round(errorRate),
    latencyMs: {
      min: round(sorted[0] ?? null),
      p50: round(percentile(sorted, 50)),
      p95: round(percentile(sorted, 95)),
      p99: round(percentile(sorted, 99)),
      max: round(sorted[sorted.length - 1] ?? null),
    },
  };
  const problems = [];
  if (total === 0) problems.push('No se completó ninguna solicitud.');
  if (errorRate > opts.maxErrorRate) problems.push(`Errores ${round(errorRate)} % > ${opts.maxErrorRate} %.`);
  if (opts.maxP95 && result.latencyMs.p95 !== null && result.latencyMs.p95 > opts.maxP95) {
    problems.push(`p95 ${result.latencyMs.p95} ms > ${opts.maxP95} ms.`);
  }
  result.ok = problems.length === 0;
  result.problems = problems;
  return result;
}

export async function runLoadTest(opts) {
  const latencies = [];
  const statuses = {};
  let failures = 0;
  let turn = 0;
  const startedAt = performance.now();
  const deadline = startedAt + opts.duration * 1000;

  async function worker() {
    while (performance.now() < deadline) {
      const path = opts.paths[turn++ % opts.paths.length];
      const t0 = performance.now();
      try {
        const res = await fetch(`${opts.url}${path}`, {
          headers: opts.headers,
          redirect: 'manual',
          signal: AbortSignal.timeout(opts.timeout),
        });
        await res.arrayBuffer();
        latencies.push(performance.now() - t0);
        statuses[res.status] = (statuses[res.status] || 0) + 1;
      } catch {
        failures++;
      }
    }
  }

  await Promise.all(Array.from({ length: opts.concurrency }, worker));
  return summarize({ latencies, statuses, failures, elapsedMs: performance.now() - startedAt, opts });
}

function printText(r) {
  const lines = [
    `Prueba de carga → ${r.url} (${r.paths.join(', ')})`,
    `  ${r.concurrency} clientes durante ${r.durationSeconds} s: ${r.requests} solicitudes (${r.requestsPerSecond}/s)`,
    `  Latencia (ms): p50 ${r.latencyMs.p50} · p95 ${r.latencyMs.p95} · p99 ${r.latencyMs.p99} · máx ${r.latencyMs.max}`,
    `  Respuestas: ${Object.entries(r.statuses).map(([code, n]) => `${code}×${n}`).join(' ') || 'ninguna'}` +
      (r.networkFailures ? ` · fallos de red ${r.networkFailures}` : ''),
    `  Errores: ${r.errorRatePercent} %` + (r.rateLimited ? ` (aparte, ${r.rateLimited} respuestas 429 por el límite de solicitudes)` : ''),
    r.ok ? '  ✅ Dentro de los umbrales.' : `  ❌ ${r.problems.join(' ')}`,
  ];
  console.log(lines.join('\n'));
}

async function main() {
  let opts;
  try {
    opts = parseArgs(process.argv.slice(2));
  } catch (err) {
    console.error(err.message);
    process.exit(2);
  }
  if (opts.help) {
    console.log(HELP);
    return;
  }
  const result = await runLoadTest(opts);
  if (opts.json) console.log(JSON.stringify(result, null, 2));
  else printText(result);
  process.exitCode = result.ok ? 0 : 1;
}

if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href) {
  main();
}
