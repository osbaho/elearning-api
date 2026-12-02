/**
 * Aplica un esquema de zod (server/validation/schemas.js) a la entrada de una solicitud.
 * Devuelve { data } con los valores ya limpios o { error } con el mensaje de la primera regla que
 * falla, en el orden en que el esquema declara sus campos.
 */
export function parseInput(schema, input) {
  const result = schema.safeParse(input ?? {});
  if (result.success) return { data: result.data };
  return { error: result.error.issues[0]?.message || 'Solicitud no válida.' };
}

/**
 * Middleware: valida req.body y deja los valores limpios en req.valid. Si no pasa responde
 * 400 { error } (con `code` si se indica), igual que las validaciones a mano de antes.
 */
export function validateBody(schema, { code } = {}) {
  return (req, res, next) => {
    const { data, error } = parseInput(schema, req.body);
    if (error) return res.status(400).json(code ? { error, code } : { error });
    req.valid = data;
    next();
  };
}
