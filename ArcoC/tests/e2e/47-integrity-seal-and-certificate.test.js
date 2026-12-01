import { test, expect } from '@playwright/test';
import crypto from 'crypto';
import { API, adminSession, ensureCohort, uniqueSuffix } from '../helpers/adminHelper.js';
import { calculateVerificationCode } from '../../server/utils/certificate.js';
import { hmacHex, sealOf } from '../../server/utils/integrity.js';

/**
 * Auditoría 2026-11-30:
 *   S-07 el sello de la promoción es reproducible y verificable (HMAC del contenido canónico)
 *   S-08 el código del certificado es un HMAC con la clave del servidor, no un SHA-256 sin clave
 */
test.describe('Integridad: sello de promoción y código de certificado', () => {
  test('S-08: el código del certificado depende de la clave del servidor', () => {
    // El código se calcula aquí, en el proceso de Playwright, que no lee el .env: en local no tiene
    // JWT_SECRET (el CI sí lo define). Lo que se prueba es la propiedad del HMAC, no la clave del
    // servidor, así que sin clave en el entorno se usa una solo para esta prueba.
    const ownKey = !process.env.INTEGRITY_SIGNING_KEY && !process.env.JWT_SECRET;
    if (ownKey) process.env.INTEGRITY_SIGNING_KEY = 'clave-solo-para-la-prueba-s08';
    try {
      const args = [7, 'ana@test.com', 95, '2026-11-30T10:00:00.000Z'];
      const code = calculateVerificationCode(...args);
      expect(code).toMatch(/^CARM-[0-9A-F]{12}$/);
      expect(calculateVerificationCode(...args)).toBe(code);
      // Ya no es el SHA-256 sin clave de los mismos datos (que cualquiera podía recalcular)
      const plain = 'CARM-' + crypto.createHash('sha256').update(args.join('-')).digest('hex').substring(0, 12).toUpperCase();
      expect(code).not.toBe(plain);
      // Con otra clave, otro resultado
      expect(hmacHex('dato', { INTEGRITY_SIGNING_KEY: 'clave-a' })).not.toBe(hmacHex('dato', { INTEGRITY_SIGNING_KEY: 'clave-b' }));
      expect(sealOf('{}', { INTEGRITY_SIGNING_KEY: 'clave-a' })).toHaveLength(64);
    } finally {
      if (ownKey) delete process.env.INTEGRITY_SIGNING_KEY;
    }
  });

  test('S-07: el sello se verifica y detecta un cambio posterior al cierre', async () => {
    const admin = await adminSession();
    try {
      const cohort = `Sello E2E ${uniqueSuffix()}`;
      await ensureCohort(admin, { name: cohort });
      const created = await admin.post('/admin/students', {
        name: 'Dra. Sello Verificable', email: `sello_${uniqueSuffix()}@test.com`, cohort, idNumber: '1020304050',
      });
      expect(created.status()).toBe(201);
      const studentId = (await created.json()).student.id;

      const close = await admin.post(`/admin/cohorts/${encodeURIComponent(cohort)}/close`);
      expect(close.status()).toBe(200);
      const { sealHash } = await close.json();
      expect(sealHash).toMatch(/^[0-9a-f]{64}$/);

      const verify = async () => (await admin.get(`/admin/cohorts/${encodeURIComponent(cohort)}/seal/verify`)).json();
      expect(await verify()).toMatchObject({ valid: true, sealHash });
      // Se puede recalcular cuantas veces se quiera: es reproducible
      expect((await verify()).valid).toBe(true);

      // Un cambio en los datos certificados después del cierre rompe el sello
      const edit = await admin.patch(`/admin/students/${studentId}`, { name: 'Dra. Nombre Alterado', reason: 'prueba de integridad' });
      expect(edit.status()).toBe(200);
      expect((await verify()).valid).toBe(false);

      expect((await admin.get(`/admin/cohorts/${encodeURIComponent('No existe ' + uniqueSuffix())}/seal/verify`)).status()).toBe(404);
    } finally {
      await admin.dispose();
    }
  });
});
