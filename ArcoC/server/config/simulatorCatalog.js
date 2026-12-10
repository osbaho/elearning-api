/**
 * Catálogo del simulador Unity WebGL: qué fase juega cada paso práctico.
 *
 * La API es la dueña de esta correlación. La página de práctica pide un intento, recibe
 * { scene, phase } y los pasa a Unity en la URL del iframe junto con el paso (step=m#_s#).
 * Desde la migración al simulador 2D (docs/rediseno_minijuegos.md, F0–F6) hay una sola escena,
 * «Simulador», que arma el minijuego según el paso; `scene` se conserva en la URL y en
 * simulator_attempts por compatibilidad del contrato y de los datos ya guardados.
 *
 * `minigameId` se mantiene estable aunque el juego se haya rediseñado (por ejemplo,
 * M04_MG2_KneeLaserAlignment es hoy «Ortogonalidad y Láser»): la analítica por minijuego
 * agrupa por este identificador y cambiarlo partiría el historial en dos.
 *
 * Todos los minijuegos de la malla (curriculum.js) tienen entrada aquí. `ready` indica si ya
 * se juegan en el build WebGL publicado:
 *   - ready: true  → la práctica carga Unity y se juega.
 *   - ready: false → la práctica se muestra "en desarrollo". En producción no admite partidas,
 *                    así que el estudiante no puede finalizarla ni avanzar más allá. Fuera de
 *                    producción la API sí las admite (pruebas y botones de simulación).
 *
 * Para publicar un minijuego nuevo:
 *   1. Registrarlo en Unity (Assets/Simulador/Nucleo/RegistroDeJuegos.cs) con su banco de casos.
 *   2. Ajustar aquí su minigameId y título, y poner ready: true.
 *   3. Volver a generar el build WebGL (menú CArm → Build WebGL para ArcoC).
 *
 * minSeconds: duración real mínima de una partida (desde que la API crea el intento, incluye la
 * carga de Unity). En producción, un resultado más rápido se rechaza: nadie juega la fase tan
 * rápido, así que solo puede venir de un envío automatizado. Ajústalo con datos reales de juego.
 */
const DEFAULT_MIN_SECONDS = 30;
/** Única escena del build WebGL (Assets/Simulador/Simulador.unity). */
const SCENE = 'Simulador';

function entry(fields) {
  return Object.freeze({ minSeconds: DEFAULT_MIN_SECONDS, ...fields });
}

export const SIMULATOR_CATALOG = Object.freeze({
  m1_s1: entry({ scene: SCENE, phase: 1, minigameId: 'MG1_SalaSegura', title: 'Sala Segura: S.E.R., ALARA y Dispersión', ready: true }),
  m1_s2: entry({ scene: SCENE, phase: 2, minigameId: 'MG2_ControlDelHaz', title: 'Control del Haz: Técnica, Imagen y Dosis', ready: true }),
  m1_s3: entry({ scene: SCENE, phase: 3, minigameId: 'MG3_IsocenterCommand', title: 'Comando Isocentro: Bucle Cerrado', ready: true }),
  m2_s1: entry({ scene: SCENE, phase: 1, minigameId: 'M02_MG1_DoseSentinel', title: 'Centinela Dosimétrico: Tiempo y Distancia', ready: true }),
  m2_s2: entry({ scene: SCENE, phase: 2, minigameId: 'M02_MG2_ShieldInspector', title: 'Escáner de Blindaje: EPP, Gestación y DRF', ready: true }),
  m2_s3: entry({ scene: SCENE, phase: 3, minigameId: 'M02_MG3_ScatterZone5P', title: 'Zona Segura 5-P: Posición, Proximidad y Perímetro', ready: true }),
  m3_s1: entry({ scene: SCENE, phase: 1, minigameId: 'M03_MG1_HardwareOptics', title: 'Arquitecto del Haz: FPD, Colimación y LIH', ready: true }),
  m3_s2: entry({ scene: SCENE, phase: 2, minigameId: 'M03_MG2_ConsoleMaster', title: 'Maestro de Consola: Pulsos, ABC y Pediatría', ready: true }),
  m3_s3: entry({ scene: SCENE, phase: 3, minigameId: 'M03_MG3_KinematicsNavigator', title: 'Navegador del Arco: Frenos, Manos y Bucle Cerrado', ready: true }),
  m4_s1: entry({ scene: SCENE, phase: 1, minigameId: 'M04_MG1_HipTractionAO3', title: 'Estación Cadera (AO 3): Tracción y Centro-Centro', ready: true }),
  m4_s2: entry({ scene: SCENE, phase: 2, minigameId: 'M04_MG2_KneeLaserAlignment', title: 'Ortogonalidad y Láser: Rodilla a 90°', ready: true }),
  m4_s3: entry({ scene: SCENE, phase: 3, minigameId: 'M04_MG3_AnkleMortise3D', title: 'Mortaja y Barrido 3D: Tobillo (AO 4)', ready: true }),
  m5_s1: entry({ scene: SCENE, phase: 1, minigameId: 'M05_MG1_ShoulderElbowViews', title: 'Hombro y Codo Ortogonal: Grashey y 90°', ready: true }),
  m5_s2: entry({ scene: SCENE, phase: 2, minigameId: 'M05_MG2_WristMiniCArmSafety', title: 'Muñeca y Manos Fuera del Haz: Mini C-Arm', ready: true }),
  m5_s3: entry({ scene: SCENE, phase: 3, minigameId: 'M05_MG3_SpineParallax3D', title: 'Desafío Espinal 3D: Paralelaje y Pedículos', ready: true }),
});

export function getSimulatorEntry(stepId) {
  if (typeof stepId !== 'string') return null;
  return Object.prototype.hasOwnProperty.call(SIMULATOR_CATALOG, stepId)
    ? SIMULATOR_CATALOG[stepId]
    : null;
}

/** true si la escena del minijuego está en el build WebGL publicado. */
export function isSimulatorStepReady(stepId) {
  return getSimulatorEntry(stepId)?.ready === true;
}

/**
 * Motivo por el que no se puede iniciar una partida de `stepId`, o null si se puede.
 * Función pura: el entorno se recibe como parámetro para poder probar ambos casos.
 */
export function attemptBlockReason(stepId, { production = process.env.NODE_ENV === 'production', entry } = {}) {
  // `entry` permite probar el caso «pendiente» aunque todos los minijuegos estén publicados
  const simEntry = entry !== undefined ? entry : getSimulatorEntry(stepId);
  if (!simEntry) return 'Este paso no tiene contenido de simulador.';
  if (!simEntry.ready && production) {
    return 'Este minijuego todavía no está disponible en el simulador.';
  }
  return null;
}
