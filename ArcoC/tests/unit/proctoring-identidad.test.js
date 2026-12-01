// S-01 (2026-12-01): la identidad del examen la decide el servidor comparando el vector facial en
// vivo con el registrado; lo que el navegador declare como «coincide» ya no cuenta.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import {
  evaluateHeartbeat, parseDescriptor, descriptorDistance, FACE_MATCH_MAX_DISTANCE,
} from '../../server/services/proctoring.js';

const reference = Array.from({ length: 128 }, (_, i) => Math.sin(i) / 4);
const same = reference.map((v) => v + 0.01);
const other = Array.from({ length: 128 }, (_, i) => Math.cos(i) / 4);

test('parseDescriptor solo acepta 128 números finitos', () => {
  assert.equal(parseDescriptor(reference), reference);
  assert.equal(parseDescriptor(reference.slice(1)), null);
  assert.equal(parseDescriptor([...reference.slice(1), Number.NaN]), null);
  assert.equal(parseDescriptor([...reference.slice(1), '0.1']), null);
  assert.equal(parseDescriptor(null), null);
});

test('la distancia separa el mismo rostro de otro', () => {
  assert.ok(descriptorDistance(reference, same) < FACE_MATCH_MAX_DISTANCE);
  assert.ok(descriptorDistance(reference, other) >= FACE_MATCH_MAX_DISTANCE);
});

test('el servidor compara el vector en vivo con el registrado', () => {
  assert.deepEqual(evaluateHeartbeat({ faceDetected: true, descriptor: same }, reference), { faceDetected: true, isMatch: true });
  assert.deepEqual(evaluateHeartbeat({ faceDetected: true, descriptor: other }, reference), { faceDetected: true, isMatch: false });
});

test('declarar «coincide» sin un vector válido no sirve en producción', () => {
  assert.deepEqual(evaluateHeartbeat({ faceDetected: true, isMatch: true }, reference), { faceDetected: true, isMatch: false });
  assert.deepEqual(evaluateHeartbeat({ faceDetected: true, descriptor: other, isMatch: true }, reference), { faceDetected: true, isMatch: false });
  assert.deepEqual(evaluateHeartbeat({ faceDetected: true, descriptor: [1, 2] }, reference), { faceDetected: true, isMatch: false });
});

test('solo el backend de pruebas acepta el isMatch declarado de la cámara simulada', () => {
  const opts = { allowDeclaredMatch: true };
  assert.deepEqual(evaluateHeartbeat({ faceDetected: true, isMatch: true }, reference, opts), { faceDetected: true, isMatch: true });
  // Con un vector real, manda la comparación aunque se declare otra cosa
  assert.deepEqual(evaluateHeartbeat({ faceDetected: true, descriptor: other, isMatch: true }, reference, opts), { faceDetected: true, isMatch: false });
});

test('sin rostro o sin vector registrado no hay comparación', () => {
  assert.deepEqual(evaluateHeartbeat({ faceDetected: false, descriptor: same }, reference), { faceDetected: false, isMatch: null });
  assert.deepEqual(evaluateHeartbeat({ faceDetected: true, descriptor: same }, null), { faceDetected: true, isMatch: null });
  assert.deepEqual(evaluateHeartbeat(null, reference), { faceDetected: false, isMatch: null });
});
