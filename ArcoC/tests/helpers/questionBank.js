// Respuestas oficiales del banco de preguntas, para las suites que rinden el examen (15 y 16).
//
// Solo lee. Con SQLite carga en memoria una copia del mismo archivo que usa el backend y nunca la
// guarda. Antes esas suites llamaban a initDb() en el proceso de Playwright. initDb() corre las
// migraciones y la retención de bitácoras, y cada escritura programa un guardado: 500 ms después,
// el proceso de las pruebas volcaba su copia al archivo del backend. Competía con el guardado del
// servidor por el mismo `.tmp` («Error saving DB: ENOENT … rename») y podía dejar en disco una copia
// más vieja que la del servidor.
import fs from 'node:fs';
import initSqlJs from 'sql.js';
import { DB_PATH, all, initDb } from '../../server/config/db.js';

const QUESTIONS_SQL = 'SELECT text, correct_answer FROM questions';

/** Filas { text, correct_answer } de todas las preguntas del banco. */
export async function readQuestionAnswers() {
  if (process.env.DATABASE_URL) {
    // PostgreSQL atiende a varios procesos a la vez: basta con abrir la conexión del servidor
    await initDb();
    return all(QUESTIONS_SQL);
  }
  const SQL = await initSqlJs();
  const db = new SQL.Database(fs.readFileSync(DB_PATH));
  try {
    const stmt = db.prepare(QUESTIONS_SQL);
    const rows = [];
    while (stmt.step()) rows.push(stmt.getAsObject());
    stmt.free();
    return rows;
  } finally {
    db.close();
  }
}
