// El QR de la constancia abre la página pública /verificar/CARM-… (no el JSON de /api/verify).
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { verificationPageUrl } from '../../server/utils/certificate.js';

test('la dirección del QR usa la URL pública de la plataforma', () => {
  assert.equal(verificationPageUrl('CARM-ABC123DEF456', { APP_PUBLIC_URL: 'https://cursos.ejemplo.co/' }),
    'https://cursos.ejemplo.co/verificar/CARM-ABC123DEF456');
  assert.equal(verificationPageUrl('CARM-ABC123DEF456', { PUBLIC_VERIFY_BASE_URL: 'https://verifica.ejemplo.co', APP_PUBLIC_URL: 'https://otra' }),
    'https://verifica.ejemplo.co/verificar/CARM-ABC123DEF456');
  assert.equal(verificationPageUrl('CARM-ABC123DEF456', { ALLOWED_ORIGINS: 'https://a.co,https://b.co' }),
    'https://a.co/verificar/CARM-ABC123DEF456');
  assert.equal(verificationPageUrl('CARM-ABC123DEF456', {}), 'http://localhost:3000/verificar/CARM-ABC123DEF456');
});
