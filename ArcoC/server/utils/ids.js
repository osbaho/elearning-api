// Identificadores numéricos que llegan en la URL (/students/:id, /certificate/:studentId…).
//
// parseInt es demasiado permisivo: «1.5» y «1abc» daban 1, y «99999999999999999999» daba un número
// que no cabe en un INTEGER de PostgreSQL, que respondía con un error y la ruta con un 500 (SQLite
// lo toleraba, por eso solo se veía en la suite sobre PostgreSQL). Aquí solo pasa un entero
// positivo escrito con dígitos y dentro del rango de INTEGER; cualquier otra cosa da NaN, que las
// rutas ya rechazan con 400 o 404.
const MAX_INTEGER_ID = 2147483647;

/** Entero positivo de la URL o NaN si no lo es. */
export function idParam(raw) {
  if (typeof raw !== 'string' || !/^\d{1,10}$/.test(raw)) return NaN;
  const id = Number(raw);
  return id >= 1 && id <= MAX_INTEGER_ID ? id : NaN;
}
