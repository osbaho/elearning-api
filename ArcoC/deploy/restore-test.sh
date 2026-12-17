#!/bin/sh
# Prueba que un respaldo se puede restaurar sin tocar la base de producción: lo carga en una base
# temporal dentro del mismo contenedor, muestra lo principal (migración, estudiantes, preguntas,
# certificados) y la borra. Conviene correrla cada mes y después de cambiar algo en los respaldos.
#
#   deploy/restore-test.sh                    el respaldo más reciente de BACKUP_DIR
#   deploy/restore-test.sh backups/carm-20261201-023000.dump
#
# Para un .dump.enc hace falta BACKUP_PASSPHRASE_FILE (del entorno o de .env.production).
set -eu

cd "$(dirname "$0")/.."
ENV_FILE=.env.production
TEST_DB=carm_restore_test

env_value() {
  eval "current=\${$1:-}"
  if [ -n "$current" ]; then printf '%s' "$current"; return; fi
  if [ -f "$ENV_FILE" ]; then
    line=$(grep -E "^$1=" "$ENV_FILE" | tail -n 1 || true)
    if [ -n "$line" ]; then
      value=${line#*=}
      case "$value" in
        \"*\") value=${value#\"}; value=${value%\"} ;;
        \'*\') value=${value#\'}; value=${value%\'} ;;
      esac
      if [ -n "$value" ]; then printf '%s' "$value"; return; fi
    fi
  fi
  printf '%s' "$2"
}

BACKUP_DIR=$(env_value BACKUP_DIR ./backups)
PASSPHRASE_FILE=$(env_value BACKUP_PASSPHRASE_FILE "")
compose() { docker compose -f docker-compose.prod.yml --env-file "$ENV_FILE" "$@"; }

FILE=${1:-$(ls -t "$BACKUP_DIR"/carm-*.dump* 2>/dev/null | head -n 1 || true)}
if [ -z "$FILE" ] || [ ! -f "$FILE" ]; then
  echo "No se encontró el respaldo (carpeta: $BACKUP_DIR)." >&2
  exit 1
fi
case "$FILE" in
  *.enc)
    if [ -z "$PASSPHRASE_FILE" ] || [ ! -f "$PASSPHRASE_FILE" ]; then
      echo "El respaldo está cifrado: define BACKUP_PASSPHRASE_FILE con el archivo de la clave." >&2
      exit 1
    fi
    ;;
esac

read_backup() {
  case "$FILE" in
    *.enc) openssl enc -d -aes-256-cbc -pbkdf2 -iter 200000 -pass "file:$PASSPHRASE_FILE" -in "$FILE" ;;
    *) cat "$FILE" ;;
  esac
}

drop_test_db() {
  compose exec -T postgres sh -c "dropdb --if-exists -U \"\$POSTGRES_USER\" $TEST_DB" >/dev/null 2>&1 || true
}
trap drop_test_db EXIT

echo "Restaurando $FILE en la base temporal $TEST_DB..."
drop_test_db
compose exec -T postgres sh -c "createdb -U \"\$POSTGRES_USER\" $TEST_DB"
read_backup | compose exec -T postgres sh -c "pg_restore --no-owner --exit-on-error -U \"\$POSTGRES_USER\" -d $TEST_DB"

compose exec -T postgres sh -c "psql -v ON_ERROR_STOP=1 -U \"\$POSTGRES_USER\" -d $TEST_DB -At \
  -c \"SELECT 'Migración aplicada: ' || MAX(version) FROM schema_migrations\" \
  -c \"SELECT 'Estudiantes: ' || COUNT(*) FROM students WHERE role = 'student'\" \
  -c \"SELECT 'Preguntas del examen: ' || COUNT(*) FROM questions\" \
  -c \"SELECT 'Certificados: ' || COUNT(*) FROM course_progress WHERE module_id = 'exam' AND status = 'completed'\""

echo "Restauración correcta. La base temporal $TEST_DB se borra al terminar."
