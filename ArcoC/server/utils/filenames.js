/**
 * Parte de un nombre de archivo descargado (Content-Disposition) a partir de un texto libre: el nombre del
 * estudiante o de la promoción. Quita las tildes («José Peña» → «Jose_Pena», antes «Jos__Pe_a») y deja solo
 * letras, números, guion y guion bajo, que la cabecera admite sin codificar. Si no queda nada, `fallback`.
 *
 * El cliente usa el nombre que manda el servidor (downloadFromApi en client/src/lib/api.js), así que este
 * es el único lugar donde se decide.
 */
export function filenamePart(text, fallback) {
  const ascii = String(text ?? '').normalize('NFD').replace(/[\u0300-\u036f]/g, '');
  return ascii.replace(/[^a-zA-Z0-9_-]+/g, '_').replace(/^_+|_+$/g, '') || fallback;
}
