// Casos clínicos de los minijuegos (decisión del 2026-12-02).
//
// Cada fase del simulador tiene un banco de 6 casos en server/config/simulatorCases/<paso>.json y
// cada partida juega 3, sorteados por el servidor. Así dos compañeros no reciben los mismos datos y
// no pueden pasarse las respuestas: en cada caso cambian los datos que deciden la respuesta (lado,
// contextura, espesor, posición de inicio, qué elemento está dañado…), no la técnica que se enseña.
//
// El build de Unity no trae los casos: los recibe de la página de práctica, que los obtiene de la
// API al crear el intento. Sin un intento válido no hay casos y la fase no se puede jugar.
//
// Formato de cada archivo:
//   { "stepId": "m4_s1", "reviewStatus": "pendiente_revision_clinica", "cases": [
//       { "id": "m4s1_c1", "title": "…", "context": "…", …datos propios del minijuego } ] }
// Opcionales:
//   "casesPerGame": 1..3 (por defecto 3). Protocolo Cero juega 1: repetir el reconocimiento del arco
//                   tres veces no aporta.
//   "group" en cada caso: se sortea uno por grupo, en el orden en que aparecen los grupos. Comando
//                   Isocentro lo usa porque cada posición de la partida es un tipo de maniobra.
import fs from 'fs';
import path from 'path';
import crypto from 'crypto';
import { fileURLToPath } from 'url';

export const CASES_PER_POOL = 6;
export const CASES_PER_GAME = 3;
const CASE_ID_PATTERN = /^[a-z0-9_]{3,40}$/;
const CASES_DIR = path.join(path.dirname(fileURLToPath(import.meta.url)), '..', 'config', 'simulatorCases');

/** Valida un banco; devuelve la lista de problemas (vacía si está bien). */
export function validatePool(stepId, pool) {
  const problems = [];
  if (!pool || pool.stepId !== stepId) problems.push(`${stepId}: el archivo debe declarar "stepId": "${stepId}"`);
  const cases = Array.isArray(pool?.cases) ? pool.cases : [];
  const perGame = gamesCountOf(pool);
  if (!Number.isInteger(perGame) || perGame < 1 || perGame > CASES_PER_GAME) {
    problems.push(`${stepId}: casesPerGame debe ser un entero de 1 a ${CASES_PER_GAME}`);
  }
  const grouped = cases.some((c) => c && c.group !== undefined);
  if (grouped) {
    const groups = new Map();
    for (const c of cases) {
      if (typeof c?.group !== 'string' || !c.group) { problems.push(`${stepId}/${c?.id}: si un caso tiene group, todos deben tenerlo`); continue; }
      groups.set(c.group, (groups.get(c.group) || 0) + 1);
    }
    if (groups.size !== perGame) problems.push(`${stepId}: con grupos, debe haber ${perGame} grupos (hay ${groups.size})`);
    for (const [g, n] of groups) if (n < 2) problems.push(`${stepId}: el grupo ${g} necesita al menos 2 casos para variar`);
  }
  if (cases.length !== CASES_PER_POOL) problems.push(`${stepId}: debe tener ${CASES_PER_POOL} casos (tiene ${cases.length})`);
  const ids = new Set();
  for (const c of cases) {
    if (!c || typeof c !== 'object') { problems.push(`${stepId}: un caso no es un objeto`); continue; }
    if (!CASE_ID_PATTERN.test(String(c.id))) problems.push(`${stepId}: id de caso inválido (${c.id})`);
    if (ids.has(c.id)) problems.push(`${stepId}: id de caso repetido (${c.id})`);
    ids.add(c.id);
    if (typeof c.title !== 'string' || !c.title.trim()) problems.push(`${stepId}/${c.id}: falta title`);
    if (typeof c.context !== 'string' || !c.context.trim()) problems.push(`${stepId}/${c.id}: falta context`);
  }
  return problems;
}

/** Casos por partida de un banco (3 salvo que declare casesPerGame). */
function gamesCountOf(pool) {
  return pool?.casesPerGame === undefined ? CASES_PER_GAME : pool.casesPerGame;
}

let pools = null;

/** Carga y valida todos los bancos (una vez). Un banco inválido detiene el arranque con el motivo. */
export function loadCasePools(dir = CASES_DIR) {
  const loaded = {};
  const problems = [];
  for (const file of fs.readdirSync(dir).filter((f) => f.endsWith('.json')).sort()) {
    const stepId = file.replace(/\.json$/, '');
    let pool;
    try {
      pool = JSON.parse(fs.readFileSync(path.join(dir, file), 'utf8'));
    } catch (err) {
      problems.push(`${file}: JSON inválido (${err.message})`);
      continue;
    }
    problems.push(...validatePool(stepId, pool));
    loaded[stepId] = pool;
  }
  if (problems.length) throw new Error(`Bancos de casos del simulador inválidos:\n- ${problems.join('\n- ')}`);
  return loaded;
}

function allPools() {
  if (!pools) pools = loadCasePools();
  return pools;
}

/** Banco de un paso o null. */
export function getCasePool(stepId) {
  return Object.prototype.hasOwnProperty.call(allPools(), stepId) ? allPools()[stepId] : null;
}

/**
 * Sortea `count` casos distintos del banco (Fisher-Yates parcial con crypto). `randomInt` se puede
 * inyectar en las pruebas. Devuelve [] si el paso no tiene banco.
 */
export function drawCases(stepId, count, randomInt = crypto.randomInt) {
  const pool = getCasePool(stepId);
  if (!pool) return [];
  const wanted = count ?? gamesCountOf(pool);
  // Con grupos: uno por grupo, en el orden en que aparecen los grupos en el banco
  if (pool.cases.some((c) => c.group !== undefined)) {
    const order = [];
    const byGroup = new Map();
    for (const c of pool.cases) {
      if (!byGroup.has(c.group)) { byGroup.set(c.group, []); order.push(c.group); }
      byGroup.get(c.group).push(c);
    }
    return order.slice(0, wanted).map((g) => {
      const options = byGroup.get(g);
      return options[randomInt(options.length)];
    });
  }
  const cases = pool.cases.slice();
  const n = Math.min(wanted, cases.length);
  for (let i = 0; i < n; i++) {
    const j = i + randomInt(cases.length - i);
    [cases[i], cases[j]] = [cases[j], cases[i]];
  }
  return cases.slice(0, n);
}

/** Casos de un intento a partir de los ids guardados (en ese orden); omite ids que ya no existan. */
export function casesByIds(stepId, ids) {
  const pool = getCasePool(stepId);
  if (!pool || !Array.isArray(ids)) return [];
  const byId = new Map(pool.cases.map((c) => [c.id, c]));
  return ids.map((id) => byId.get(id)).filter(Boolean);
}

/** Lee los ids guardados en simulator_attempts.case_ids. */
export function readCaseIds(stored) {
  if (!stored) return [];
  try {
    const ids = JSON.parse(stored);
    return Array.isArray(ids) ? ids.filter((id) => typeof id === 'string') : [];
  } catch {
    return [];
  }
}
