#!/bin/sh
# Respaldo de la base PostgreSQL de producción (docker-compose.prod.yml, DOCUMENTATION.md §12.8).
#
#   deploy/backup.sh                     (desde ArcoC/ en el servidor, o desde cualquier carpeta)
#   Cron diario a las 2:30:
#   30 2 * * * /ruta/ArcoC/deploy/backup.sh >> /ruta/ArcoC/backups/backup.log 2>&1
#
# Variables (del entorno o de .env.production):
#   BACKUP_DIR               carpeta de los respaldos (./backups)
#   BACKUP_KEEP_DAYS         días que se conservan (14)
#   BACKUP_PASSPHRASE_FILE   archivo con la clave: el respaldo se cifra (AES-256, openssl) y termina en .dump.enc.
#                            Es obligatorio: la política de datos promete copias cifradas (auditoría legal L-28).
#   BACKUP_ALLOW_PLAIN=1     solo para pruebas locales: permite un respaldo sin cifrar
#
# El respaldo es un pg_dump en formato custom (comprimido, se restaura con pg_restore). Comprueba
# que se puede restaurar con deploy/restore-test.sh.
set -eu

cd "$(dirname "$0")/.."
ENV_FILE=.env.production

# Valor de una variable: el entorno, luego .env.production, luego el valor por defecto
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
KEEP_DAYS=$(env_value BACKUP_KEEP_DAYS 14)
PASSPHRASE_FILE=$(env_value BACKUP_PASSPHRASE_FILE "")
compose() { docker compose -f docker-compose.prod.yml --env-file "$ENV_FILE" "$@"; }

ALLOW_PLAIN=$(env_value BACKUP_ALLOW_PLAIN "")
if [ -z "$PASSPHRASE_FILE" ] && [ "$ALLOW_PLAIN" != "1" ]; then
  echo "Falta BACKUP_PASSPHRASE_FILE: los respaldos deben ir cifrados (la política de datos lo promete)." >&2
  echo "Crea la clave como indica docs/GUIA_DE_MONTAJE.md (paso 5) y defínela en .env.production." >&2
  exit 1
fi
if [ -n "$PASSPHRASE_FILE" ] && [ ! -f "$PASSPHRASE_FILE" ]; then
  echo "No existe el archivo de la clave de los respaldos: $PASSPHRASE_FILE" >&2
  exit 1
fi

mkdir -p "$BACKUP_DIR"
chmod 700 "$BACKUP_DIR"
STAMP=$(date +%Y%m%d-%H%M%S)
PARTIAL="$BACKUP_DIR/.carm-$STAMP.partial"
trap 'rm -f "$PARTIAL"' EXIT

compose exec -T postgres sh -c 'pg_dump --format=custom -U "$POSTGRES_USER" -d "$POSTGRES_DB"' > "$PARTIAL"
if [ ! -s "$PARTIAL" ]; then
  echo "El respaldo quedó vacío: revisa que el contenedor postgres esté corriendo." >&2
  exit 1
fi

if [ -n "$PASSPHRASE_FILE" ]; then
  OUT="$BACKUP_DIR/carm-$STAMP.dump.enc"
  openssl enc -aes-256-cbc -pbkdf2 -iter 200000 -salt -pass "file:$PASSPHRASE_FILE" -in "$PARTIAL" -out "$OUT"
else
  OUT="$BACKUP_DIR/carm-$STAMP.dump"
  mv "$PARTIAL" "$OUT"
fi
chmod 600 "$OUT"

# Conserva solo los últimos KEEP_DAYS días
find "$BACKUP_DIR" -maxdepth 1 -name 'carm-*.dump*' -mtime +"$KEEP_DAYS" -exec rm -f {} \;

echo "$(date '+%Y-%m-%d %H:%M:%S') Respaldo listo: $OUT ($(du -h "$OUT" | cut -f1))"
