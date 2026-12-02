import { API_ORIGIN } from './urls.js';
const API = `${API_ORIGIN}/api`;

// Minijuegos de la malla (m<módulo>_s<n>). Todos exigen una partida terminada para finalizarse.
// Fuera de producción la partida se registra por API (lo que hacen los botones de simulación),
// que es como corre la suite; un minijuego sin publicar (ready: false) también lo admite.
const PRACTICE_STEP_PATTERN = /^m\d+_s\d+$/;

export const PERFECT_RESULT = { score: 100, maxScore: 100, passed: true, errorCount: 0, doseMsv: 0, timeSeconds: 1 };

/**
 * Juega una partida del simulador vía API, igual que hace la página de práctica cuando
 * Unity reporta una fase: crea el intento y envía su resultado.
 * `request` debe estar autenticado (p. ej. page.request después de iniciar sesión).
 */
export async function playSimulatorPhase(request, stepId, result = {}, { practice = false } = {}) {
  const startRes = await request.post(`${API}/simulator/attempts`, { data: { stepId, ...(practice ? { practice: true } : {}) } });
  if (!startRes.ok()) {
    throw new Error(`No se pudo crear el intento para ${stepId}: ${startRes.status()} ${await startRes.text()}`);
  }
  const attempt = await startRes.json();
  const resultRes = await request.post(`${API}/simulator/attempts/${attempt.attemptId}/result`, {
    data: { phase: attempt.phase, ...PERFECT_RESULT, ...result },
  });
  if (!resultRes.ok()) {
    throw new Error(`No se pudo registrar el resultado de ${stepId}: ${resultRes.status()} ${await resultRes.text()}`);
  }
  return { attempt, result: await resultRes.json() };
}

/**
 * Partida de práctica libre (con la fase ya jugada): se registra con su nivel y no suma puntos.
 * Desde 2026-12-02 cada fase tiene una sola partida con puntos; las demás son práctica.
 */
export function playPracticePhase(request, stepId, result = {}) {
  return playSimulatorPhase(request, stepId, result, { practice: true });
}

/**
 * En la página de práctica: «Comenzar minijuego» abre el aviso de la partida única
 * (cerrar o recargar la deja con 0 puntos) y «Empezar la partida» la crea.
 */
export async function startScoredGameFromPage(page) {
  await page.click('#btn-start-minigame');
  await page.click('#btn-confirm-start');
}

/**
 * Marca un paso como completado. Si es un minijuego, juega su única partida con puntos (que ya
 * completa el paso; el POST de progreso responde alreadyCompleted).
 */
export async function completeStep(request, stepId) {
  if (PRACTICE_STEP_PATTERN.test(stepId)) {
    await playSimulatorPhase(request, stepId);
  }
  const res = await request.post(`${API}/progress/${stepId}`);
  if (!res.ok()) {
    throw new Error(`No se pudo completar ${stepId}: ${res.status()} ${await res.text()}`);
  }
  return res;
}
