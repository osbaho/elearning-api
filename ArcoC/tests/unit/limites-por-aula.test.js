/**
 * Límites de frecuencia pensados para un grupo que entra desde la misma red (NAT del hospital):
 * las claves estrictas van por persona y los cupos por IP sola son holgados.
 */
import { test } from 'node:test';
import assert from 'node:assert/strict';
import jwt from 'jsonwebtoken';

process.env.JWT_SECRET = process.env.JWT_SECRET || 'secreto-de-prueba-unitaria-de-32-caracteres';
const { ipAndEmailKey, emailKey, globalLimitFor, studentOrIpKey } = await import('../../server/middleware/rateLimiter.js');

const req = (over = {}) => ({ ip: '200.1.2.3', body: {}, cookies: {}, ...over });

test('el inicio de sesión cuenta los fallos por IP y correo: una persona no frena a su grupo', () => {
  const ana = ipAndEmailKey(req({ body: { email: ' Ana@Hospital.org ' } }));
  const luis = ipAndEmailKey(req({ body: { email: 'luis@hospital.org' } }));
  assert.notEqual(ana, luis);
  assert.equal(ana, ipAndEmailKey(req({ body: { email: 'ana@hospital.org' } })), 'normaliza mayúsculas y espacios');
  assert.notEqual(ana, ipAndEmailKey(req({ ip: '200.9.9.9', body: { email: 'ana@hospital.org' } })));
});

test('«¿Olvidaste tu contraseña?» cuenta por correo, venga de la IP que venga', () => {
  assert.equal(emailKey(req({ body: { email: 'Ana@hospital.org' } })), emailKey(req({ ip: '1.1.1.1', body: { email: 'ana@hospital.org' } })));
  assert.ok(!emailKey(req({ body: {} })).startsWith('email:'), 'sin correo, por IP');
  assert.ok(!emailKey(req({ body: { email: 42 } })).startsWith('email:'));
});

test('el límite global da 300 por estudiante y 1000 por IP sin sesión en producción', () => {
  const token = jwt.sign({ id: 7 }, process.env.JWT_SECRET);
  const conSesion = req({ cookies: { token } });
  assert.equal(studentOrIpKey(conSesion), 'student:7');
  assert.equal(globalLimitFor(conSesion, true), 300);
  assert.equal(globalLimitFor(req(), true), 1000);
  assert.equal(globalLimitFor(req({ cookies: { token: 'basura' } }), true), 1000);
  assert.equal(globalLimitFor(req(), false), 5000);
});
