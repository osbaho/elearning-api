/**
 * Promoción por defecto: la de las cuentas creadas antes de las promociones y la que recibe una matrícula
 * sin promoción. Es el mismo texto que DEFAULT_COHORT en server/config/cohorts.js; la prueba unitaria
 * tests/unit/cliente-servidor.test.js falla si se separan.
 */
export const DEFAULT_COHORT = 'Promoción 1';

/** Promoción efectiva de un estudiante o un registro: la suya o la por defecto. */
export function cohortOf(cohort) {
  return cohort || DEFAULT_COHORT;
}
