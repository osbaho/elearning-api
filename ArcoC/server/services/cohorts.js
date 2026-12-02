import { all } from '../config/db.js';
import { accessStateFor } from './access.js';

/** Promociones: sellos, forma de respuesta y reglas de fechas (las usan adminCohorts.js y adminManagement.js). */

/** Nombres de las promociones cerradas y selladas (ya no admiten cambios ni matrículas). */
export async function getSealedCohorts() {
  return new Set((await all('SELECT cohort_name FROM cohort_closures')).map((r) => r.cohort_name));
}

export function cohortDto(row, stats = {}) {
  return {
    id: row.id,
    name: row.name,
    startsOn: row.starts_on || null,
    endsOn: row.ends_on || null,
    description: row.description || null,
    accessState: accessStateFor({ startsOn: row.starts_on, endsOn: row.ends_on }),
    ...stats,
  };
}

/** Error de las fechas de una promoción o null. undefined = fecha mal escrita (optionalDateValue). */
export function validateCohortDates(startsOn, endsOn) {
  if (startsOn === undefined) return 'La fecha de inicio no es válida (AAAA-MM-DD).';
  if (endsOn === undefined) return 'La fecha de cierre no es válida (AAAA-MM-DD).';
  if (startsOn && endsOn && startsOn > endsOn) return 'La fecha de cierre debe ser igual o posterior a la de inicio.';
  return null;
}
