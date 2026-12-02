import { test, expect } from '@playwright/test';
import { productionConfigProblems } from '../../server/config/productionConfig.js';
import { encryptText, decryptText } from '../../server/utils/crypto.js';
import { maskEmail } from '../../server/services/logger.js';
import { isVideoPositionPath } from '../../server/middleware/rateLimiter.js';
import { API_ORIGIN } from '../helpers/urls.js';

/**
 * Auditoría 2026-11-30:
 *   S-09 clave biométrica obligatoria en producción y sin clave de respaldo fija
 *   S-11 correos enmascarados en los registros
 *   S-12 /api/health público sin detalles internos
 *   A-02 producción exige PostgreSQL
 *   A-03 el guardado de la posición de los videos no consume el límite general
 */
const BACKEND = `${API_ORIGIN}`;
const KEY = 'k'.repeat(40);
const JWT = 'j'.repeat(40);

test.describe('Endurecimiento de configuración y registros', () => {
  test('S-12: /api/health no expone detalles; /health (interno) sí', async ({ request }) => {
    const pub = await (await request.get(`${BACKEND}/api/health`)).json();
    expect(Object.keys(pub).sort()).toEqual(['status', 'timestamp']);
    expect(pub.status).toBe('healthy');
    const internal = await (await request.get(`${BACKEND}/health`)).json();
    expect(internal).toMatchObject({ status: 'healthy' });
    expect(internal).toHaveProperty('database');
    expect(internal).toHaveProperty('schemaVersion');
    expect(internal).toHaveProperty('mail');
  });

  test('S-09 y A-02: producción exige PostgreSQL y una clave biométrica propia', () => {
    const ok = { NODE_ENV: 'production', DATABASE_URL: 'postgresql://u:p@db:5432/x', JWT_SECRET: JWT, BIOMETRIC_ENCRYPTION_KEY: KEY };
    expect(productionConfigProblems(ok)).toEqual([]);
    expect(productionConfigProblems({ ...ok, DATABASE_URL: '' })).toHaveLength(1);
    expect(productionConfigProblems({ ...ok, BIOMETRIC_ENCRYPTION_KEY: undefined })).toHaveLength(1);
    expect(productionConfigProblems({ ...ok, BIOMETRIC_ENCRYPTION_KEY: 'corta' })).toHaveLength(1);
    expect(productionConfigProblems({ ...ok, BIOMETRIC_ENCRYPTION_KEY: JWT })).toHaveLength(1);
    // Fuera de producción no exige nada (SQLite y clave derivada para desarrollo)
    expect(productionConfigProblems({ NODE_ENV: 'development' })).toEqual([]);
    expect(productionConfigProblems({})).toEqual([]);
  });

  test('S-09: sin clave no hay cifrado (ya no existe una clave de respaldo fija)', () => {
    const saved = { NODE_ENV: process.env.NODE_ENV, BIO: process.env.BIOMETRIC_ENCRYPTION_KEY, JWT: process.env.JWT_SECRET };
    const restore = () => {
      for (const [k, v] of [['NODE_ENV', saved.NODE_ENV], ['BIOMETRIC_ENCRYPTION_KEY', saved.BIO], ['JWT_SECRET', saved.JWT]]) {
        if (v === undefined) delete process.env[k]; else process.env[k] = v;
      }
    };
    try {
      delete process.env.BIOMETRIC_ENCRYPTION_KEY;
      delete process.env.JWT_SECRET;
      process.env.NODE_ENV = 'development';
      expect(() => encryptText('[1,2,3]')).toThrow(/BIOMETRIC_ENCRYPTION_KEY/);

      // En producción no se deriva de JWT_SECRET
      process.env.JWT_SECRET = JWT;
      process.env.NODE_ENV = 'production';
      expect(() => encryptText('[1,2,3]')).toThrow(/BIOMETRIC_ENCRYPTION_KEY/);

      process.env.BIOMETRIC_ENCRYPTION_KEY = KEY;
      const cipher = encryptText('[1,2,3]');
      expect(cipher).not.toContain('[1,2,3]');
      expect(decryptText(cipher)).toBe('[1,2,3]');
    } finally {
      restore();
    }
  });

  test('S-11: los registros enmascaran el correo', () => {
    expect(maskEmail('maria.perez@hospital.org')).toBe('ma•••••••••@hospital.org');
    expect(maskEmail('a@b.co')).toBe('a•@b.co');
    expect(maskEmail('sin-arroba')).toBe('***');
    expect(maskEmail(null)).toBe('***');
  });

  test('A-03: el guardado de la posición del video tiene su propio límite', () => {
    expect(isVideoPositionPath('/progress/m1_v1/position')).toBe(true);
    expect(isVideoPositionPath('/progress/m1_v1')).toBe(false);
    expect(isVideoPositionPath('/progress/m1_v1/start')).toBe(false);
    expect(isVideoPositionPath('/progress/m1_v1/position/extra')).toBe(false);
  });
});
