// Bancos de casos clínicos de los minijuegos (decisión del 2026-12-02).
//
// Además del formato, comprueba que cada banco sirva para lo que se pidió: que la respuesta correcta
// cambie entre casos (si todos tienen la misma, copiar la respuesta de un compañero vuelve a funcionar)
// y que cada valor se pueda alcanzar con los controles del minijuego.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { PRACTICE_STEPS } from '../../server/config/curriculum.js';
import {
  CASES_PER_POOL, CASES_PER_GAME, getCasePool, drawCases, casesByIds, readCaseIds, validatePool, loadCasePools,
} from '../../server/services/simulatorCases.js';

const distinct = (values) => new Set(values.map((v) => JSON.stringify(v))).size;

test('cada minijuego de la malla tiene un banco válido de 6 casos', () => {
  const pools = loadCasePools();
  assert.deepEqual(Object.keys(pools).sort(), [...PRACTICE_STEPS].sort());
  for (const step of PRACTICE_STEPS) {
    const pool = getCasePool(step);
    assert.equal(pool.cases.length, CASES_PER_POOL, step);
    assert.deepEqual(validatePool(step, pool), [], step);
    assert.equal(pool.reviewStatus, 'pendiente_revision_clinica', `${step}: los casos esperan revisión clínica`);
    // Ningún texto delata la respuesta con palabras como «trampa» o «correcto»
    assert.doesNotMatch(JSON.stringify(pool.cases), /trampa|correct[oa]\b|incorrect/i, step);
  }
});

test('el sorteo: 3 casos distintos, y uno por grupo en Comando Isocentro', () => {
  for (const step of PRACTICE_STEPS) {
    for (let i = 0; i < 30; i++) {
      const cases = drawCases(step);
      const expected = getCasePool(step).casesPerGame ?? CASES_PER_GAME;
      assert.equal(cases.length, expected, step);
      assert.equal(new Set(cases.map((c) => c.id)).size, cases.length, `${step}: sin repetidos`);
    }
  }
  for (let i = 0; i < 30; i++) {
    assert.deepEqual(drawCases('m1_s3').map((c) => c.group), ['isocentro', 'angulacion', 'oblicua']);
  }
  // Todos los casos salen alguna vez (el sorteo no deja casos muertos)
  const seen = new Set();
  for (let i = 0; i < 400; i++) for (const c of drawCases('m4_s1')) seen.add(c.id);
  assert.equal(seen.size, CASES_PER_POOL);
  // El generador se puede inyectar: con 0 siempre, el sorteo es determinista
  assert.deepEqual(drawCases('m4_s1', 3, () => 0).map((c) => c.id), ['m4s1_c1', 'm4s1_c2', 'm4s1_c3']);
  assert.deepEqual(drawCases('m9_s9'), []);
});

test('los ids guardados reconstruyen los casos de la partida en su orden', () => {
  const drawn = drawCases('m2_s1');
  const ids = readCaseIds(JSON.stringify(drawn.map((c) => c.id)));
  assert.deepEqual(casesByIds('m2_s1', ids).map((c) => c.id), drawn.map((c) => c.id));
  assert.deepEqual(readCaseIds('no es json'), []);
  assert.deepEqual(readCaseIds(null), []);
  assert.deepEqual(casesByIds('m2_s1', ['inexistente']), []);
});

test('validatePool rechaza bancos mal formados', () => {
  const ok = { stepId: 'x', cases: Array.from({ length: 6 }, (_, i) => ({ id: `c_${i}`, title: 't', context: 'c' })) };
  assert.deepEqual(validatePool('x', ok), []);
  assert.ok(validatePool('x', { ...ok, stepId: 'y' }).length > 0);
  assert.ok(validatePool('x', { ...ok, cases: ok.cases.slice(0, 5) }).length > 0);
  assert.ok(validatePool('x', { ...ok, cases: [...ok.cases.slice(0, 5), { ...ok.cases[0] }] }).some((p) => p.includes('repetido')));
  assert.ok(validatePool('x', { ...ok, casesPerGame: 4 }).length > 0);
  const grouped = { ...ok, cases: ok.cases.map((c, i) => ({ ...c, group: `g${i % 2}` })) };
  assert.ok(validatePool('x', grouped).some((p) => p.includes('grupos')));
});

// ── Variedad de las respuestas, minijuego por minijuego ─────────────────

const cases = (step) => getCasePool(step).cases;

test('módulo 1: tubo y pedal variables con operador en sala; rangos de consola coherentes; órdenes distintas', () => {
  assert.equal(distinct(cases('m1_s1').map((c) => c.tuboArriba)), 2);
  assert.equal(distinct(cases('m1_s1').map((c) => c.pedalContinuo)), 2);
  for (const c of cases('m1_s1')) {
    assert.ok(Array.isArray(c.personas) && c.personas.some((p) => p.id === 'op'), c.id);
  }
  for (const c of cases('m1_s2')) {
    assert.ok(['Shoulder', 'Femur', 'Pelvis'].includes(c.anatomy), c.id);
    assert.ok(c.minKvpForPenetration <= c.recommendedKvp && c.recommendedKvp <= c.maxKvp, c.id);
    assert.ok(c.minmA <= c.recommendedmA && c.recommendedmA <= c.maxSafemA, c.id);
    assert.ok(c.minKvpForPenetration >= 40 && c.maxKvp <= 120, `${c.id}: dentro del rango de la consola`);
  }
  assert.ok(distinct(cases('m1_s2').map((c) => [c.minKvpForPenetration, c.maxKvp])) >= 5);
  assert.equal(distinct(cases('m1_s3').map((c) => c.pacienteCabezaDerecha)), 2);
  const movements = { isocentro: 'LongitudinalTranslation', angulacion: 'Angulation', oblicua: 'OrbitalRotation' };
  for (const c of cases('m1_s3')) assert.equal(c.requiredMovement, movements[c.group], c.id);
  for (const g of Object.keys(movements)) {
    const variants = cases('m1_s3').filter((c) => c.group === g);
    assert.equal(distinct(variants.map((c) => [c.requiredDirection, c.requiredMagnitude])), variants.length, `${g}: variantes distintas`);
  }
});

test('módulo 2: ráfagas, tareas y equipo en Centinela; delantales y gestación variables; tubo, lado y vista variables', () => {
  for (const c of cases('m2_s1')) {
    assert.ok(c.duracionSegundos > 0, c.id);
    assert.ok(Array.isArray(c.rafagas) && c.rafagas.length > 0, c.id);
    assert.ok(Array.isArray(c.tareas) && c.tareas.length > 0, c.id);
    assert.ok(Array.isArray(c.personas) && c.personas.some((p) => p.id === 'cirujano') && c.personas.some((p) => p.id === 'ayudante'), c.id);
  }
  assert.equal(distinct(cases('m2_s1').map((c) => c.pacienteGrueso)), 2);
  assert.equal(distinct(cases('m2_s1').map((c) => c.empiezaContinuo)), 2);
  for (const c of cases('m2_s2')) {
    assert.equal(c.aprons.length, 4, c.id);
    assert.ok(c.aprons.some((a) => a.cracked), `${c.id}: al menos uno fisurado`);
    assert.doesNotMatch(c.aprons.map((a) => a.label).join(' '), /dobl|plegad|silla|estante|fisur|griet/i, `${c.id}: la etiqueta no delata`);
  }
  assert.ok(distinct(cases('m2_s2').map((c) => c.aprons.map((a) => a.cracked))) >= 5);
  assert.equal(distinct(cases('m2_s2').map((c) => c.pregnantStaff)), 2);
  assert.equal(distinct(cases('m2_s3').map((c) => c.isLateralView)), 2);
  assert.equal(distinct(cases('m2_s3').map((c) => c.tubeStartsAbove)), 2);
  assert.equal(distinct(cases('m2_s3').map((c) => c.ladoTubo)), 2);
  for (const c of cases('m2_s3')) {
    assert.ok(Array.isArray(c.personas) && c.personas.some((p) => p.id === 'op'), c.id);
  }
});

test('módulo 3: receptor, altura, consola, frenos, lado de las manos y órdenes variables', () => {
  assert.equal(distinct(cases('m3_s1').map((c) => c.receptor)), 2);
  for (const c of cases('m3_s1')) assert.equal(Math.abs(c.heightOffsetCm % 4), 0, `${c.id}: se corrige en pasos de 4 cm`);
  assert.ok(distinct(cases('m3_s1').map((c) => c.heightOffsetCm)) >= 4);
  for (const c of cases('m3_s2')) assert.ok(['GE_OEC', 'Philips', 'Siemens', 'Ziehm'].includes(c.brand), c.id);
  for (const field of ['miniCArm', 'metalRemovable', 'pediatric']) assert.equal(distinct(cases('m3_s2').map((c) => c[field])), 2, field);
  const axes = ['OrbitalRotation', 'WigWagSwivel', 'HorizontalExtension', 'VerticalElevation'];
  for (const c of cases('m3_s3')) {
    assert.ok(axes.includes(c.requiredAxis), c.id);
    assert.notEqual(c.exactOrder, c.nearOrder, c.id);
    assert.ok(Array.isArray(c.leyendaFrenos) && c.leyendaFrenos.length === 4, `${c.id}: leyenda de 4 frenos`);
    assert.ok(c.leyendaFrenos.some((f) => f.ejeId === c.requiredAxis), `${c.id}: la leyenda incluye el eje pedido`);
  }
  assert.ok(distinct(cases('m3_s3').map((c) => c.fabricante)) >= 4);
  assert.equal(distinct(cases('m3_s3').map((c) => c.requiredAxis)), 4);
  assert.equal(distinct(cases('m3_s3').map((c) => c.handsSide)), 2);
});

test('módulo 4: lado y TAD, láser, cóndilos y desplazamiento, articulación invadida', () => {
  assert.equal(distinct(cases('m4_s1').map((c) => c.side)), 2);
  assert.equal(distinct(cases('m4_s1').map((c) => c.tadApMm + c.tadLatMm < 25)), 2, 'hay TAD aceptables y no aceptables');
  for (const c of cases('m4_s2')) {
    assert.ok(c.initialCondylarErrorDeg !== 0 && c.initialCondylarErrorDeg % 4 === 0, `${c.id}: se corrige en pasos de 4°`);
    assert.ok(Math.abs(c.initialCondylarErrorDeg) <= 28, c.id);
  }
  assert.equal(distinct(cases('m4_s2').map((c) => c.initialCondylarErrorDeg > 0)), 2);
  assert.equal(distinct(cases('m4_s2').map((c) => c.hiddenDisplacementMm > 0)), 2);
  assert.equal(distinct(cases('m4_s2').map((c) => c.hipPatientObese)), 2);
  for (const c of cases('m4_s3')) assert.ok(['subastragalina', 'tibioastragalina', 'ninguna'].includes(c.invadedJoint), c.id);
  assert.equal(distinct(cases('m4_s3').map((c) => c.invadedJoint)), 3);
});

test('módulo 5: glena, calcar, codo, tornillos de muñeca, pinzas, nivel espinal y perforación', () => {
  for (const c of cases('m5_s1')) assert.ok(c.glenoidTiltDeg >= 30 && c.glenoidTiltDeg <= 45, c.id);
  assert.ok(distinct(cases('m5_s1').map((c) => c.glenoidTiltDeg)) >= 5);
  assert.equal(distinct(cases('m5_s1').map((c) => c.calcarBreach)), 2);
  assert.equal(distinct(cases('m5_s1').map((c) => c.elbowCanFlex)), 2);
  assert.equal(distinct(cases('m5_s2').map((c) => [c.drujBreach, c.eplProtrusion])), 4, 'las 4 combinaciones de DRUJ y EPL');
  for (const c of cases('m5_s2')) {
    assert.equal(c.forcepsOptionsCm.filter((cm) => cm > 15).length, 1, `${c.id}: una sola pinza sirve`);
  }
  assert.equal(distinct(cases('m5_s3').map((c) => c.cervicothoracic)), 2);
  assert.equal(distinct(cases('m5_s3').map((c) => c.breach)), 3);
  for (const c of cases('m5_s3')) assert.ok(Math.abs(c.initialVertebraOffset) > 0.08 && Math.abs(c.initialVertebraOffset) <= 1, c.id);
});
