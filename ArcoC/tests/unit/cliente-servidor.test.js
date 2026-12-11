// Lo que el cliente (Next.js) y el servidor tienen que decir igual, y los nombres de las descargas.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { DEFAULT_COHORT } from '../../server/config/cohorts.js';
import { filenamePart } from '../../server/utils/filenames.js';

const here = path.dirname(fileURLToPath(import.meta.url));

test('la promoción por defecto del cliente es la del servidor', () => {
  // El cliente no importa código del servidor: se compara el texto de client/src/lib/cohorts.js
  const src = fs.readFileSync(path.resolve(here, '../../client/src/lib/cohorts.js'), 'utf8');
  const match = /export const DEFAULT_COHORT = '([^']+)'/.exec(src);
  assert.ok(match, 'client/src/lib/cohorts.js debe exportar DEFAULT_COHORT como texto');
  assert.equal(match[1], DEFAULT_COHORT);
});

test('nombres de archivo de las descargas: sin tildes ni caracteres que la cabecera no admite', () => {
  assert.equal(filenamePart('José Peña Núñez', 'Estudiante'), 'Jose_Pena_Nunez');
  assert.equal(filenamePart('Promoción 1', 'promocion'), 'Promocion_1');
  assert.equal(filenamePart('Promo-2026_B', 'x'), 'Promo-2026_B');
  assert.equal(filenamePart('  "a/b\\c";  ', 'x'), 'a_b_c');
  assert.equal(filenamePart(null, 'todas_promociones'), 'todas_promociones');
  assert.equal(filenamePart('¿?', 'Estudiante'), 'Estudiante');
});
