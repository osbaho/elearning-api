/**
 * Promoción por defecto: la que tienen las cuentas creadas antes de las promociones (migración 6) y la que
 * recibe una matrícula sin promoción. Antes el texto estaba repetido en cada consulta y correo; ahora todo
 * lo que la usa pasa por aquí. Las migraciones conservan su propio texto: son historia y no deben cambiar.
 *
 * Las reglas de las promociones (sellos, fechas, forma de respuesta) están en services/cohorts.js.
 */
export const DEFAULT_COHORT = 'Promoción 1';

/** Expresión SQL con la promoción efectiva del estudiante (alias de la tabla students como parámetro). */
export function cohortSql(alias = '') {
  return `COALESCE(${alias ? `${alias}.` : ''}cohort, '${DEFAULT_COHORT}')`;
}

/** Promoción efectiva de un estudiante: la suya o la por defecto. */
export function cohortOf(cohort) {
  return cohort || DEFAULT_COHORT;
}
