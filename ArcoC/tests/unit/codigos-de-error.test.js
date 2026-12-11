// Códigos de error del simulador (Unity) contra el documento de diseño (docs/rediseno_minijuegos.md).
//
// Unity envía un código por error en phase-result; la API lo guarda y la ficha del admin lo muestra.
// Qué significa cada uno está en el apartado «Errores» de cada minijuego del documento. Hasta el
// 2026-12-11, DOCUMENTATION.md tenía además su propia tabla, que se quedó con los juegos anteriores.
// Esta prueba exige que el código de Unity y el documento coincidan: ningún código sin documentar y
// ninguno documentado que ya no exista.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const here = path.dirname(fileURLToPath(import.meta.url));
const LOGICA_DIR = path.resolve(here, '../../../Simulador_ArcoEnC_M01/Assets/Simulador/Logica');
const DOC_PATH = path.resolve(here, '../../docs/rediseno_minijuegos.md');
const CODE = /^[A-Z][A-Z0-9]*_[A-Z0-9_]+$/;

/** Constantes `public const string X = "AB_CODIGO"` de Simulador/Logica → archivo y nombre. */
function codesInUnity() {
  const codes = new Map();
  for (const file of fs.readdirSync(LOGICA_DIR).filter((f) => f.endsWith('.cs'))) {
    const src = fs.readFileSync(path.join(LOGICA_DIR, file), 'utf8');
    for (const m of src.matchAll(/public const string (\w+) = "([A-Z][A-Z0-9]*_[A-Z0-9_]+)"/g)) {
      codes.set(m[2], `${file}: ${m[1]}`);
    }
  }
  return codes;
}

/** Códigos entre comillas invertidas en los elementos de cada lista «- **Errores:**». */
function codesInDoc() {
  const codes = new Set();
  let inErrors = false;
  for (const line of fs.readFileSync(DOC_PATH, 'utf8').split(/\r?\n/)) {
    if (/^- \*\*Errores:\*\*/.test(line)) { inErrors = true; continue; }
    if (inErrors && /^ {2}- /.test(line)) {
      for (const m of line.matchAll(/`([^`]+)`/g)) if (CODE.test(m[1])) codes.add(m[1]);
      continue;
    }
    inErrors = false;
  }
  return codes;
}

test('los códigos de error del simulador son los del documento de diseño', () => {
  const unity = codesInUnity();
  const doc = codesInDoc();
  // Si cambia el formato de alguno de los dos, la prueba no debe pasar comparando conjuntos vacíos
  assert.ok(unity.size >= 45, `se esperaban los códigos de los 15 minijuegos en Simulador/Logica (hay ${unity.size})`);
  assert.ok(doc.size >= 45, `se esperaban las listas «Errores» de los 15 minijuegos en el documento (hay ${doc.size})`);

  const sinDocumentar = [...unity.keys()].filter((c) => !doc.has(c)).map((c) => `${c} (${unity.get(c)})`);
  const sinCodigo = [...doc].filter((c) => !unity.has(c));
  assert.deepEqual(sinDocumentar, [], 'códigos de Unity que faltan en docs/rediseno_minijuegos.md');
  assert.deepEqual(sinCodigo, [], 'códigos del documento que Unity ya no define');
});
