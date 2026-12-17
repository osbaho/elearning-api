#!/usr/bin/env bash
# Ensayo del montaje en un Linux limpio (.github/workflows/ensayo-montaje.yml). Sigue
# docs/GUIA_DE_MONTAJE.md con los mismos comandos, de la copia del repositorio a la restauración de
# un respaldo, y además reinicia Docker como si se reiniciara el servidor y actualiza la plataforma
# como indica GUIA_DEL_SERVIDOR.md.
#
# Lo único que cambia frente a un montaje real (no se puede ensayar en un runner):
#   - el dominio es localhost: Caddy firma su propio certificado en lugar de pedirlo a Let's Encrypt;
#   - el correo va a Mailpit, un buzón de prueba en la misma red de Docker, en lugar de un proveedor;
#   - los videos y el simulador son de prueba, con los nombres y la compresión de los reales.
#
# Corre como root desde la copia del repositorio en /opt/carm/elearning-api, como en la guía:
#   sudo -E env "PATH=$PATH" bash /opt/carm/elearning-api/ArcoC/scripts/ensayo-montaje/ensayo.sh
set -euo pipefail

cd "$(dirname "$0")/../.."
C="docker compose -f docker-compose.prod.yml --env-file .env.production"
INICIO=$(date +%s)

grupo() { if [ -n "${GITHUB_ACTIONS:-}" ]; then echo "::group::$*"; else printf '\n=== %s\n' "$*"; fi; }
fin_grupo() { if [ -n "${GITHUB_ACTIONS:-}" ]; then echo '::endgroup::'; fi; }
falla() { if [ -n "${GITHUB_ACTIONS:-}" ]; then echo "::error::$*"; else echo "❌ $*" >&2; fi; exit 1; }
paso() { printf '▶ %s (%ss)\n' "$*" "$(($(date +%s) - INICIO))"; }

# Cambia CLAVE=… en .env.production como lo haría una persona con un editor (conserva los permisos)
poner() {
  local clave=$1 valor=$2
  grep -qE "^$clave=" .env.production || falla "La plantilla no tiene $clave"
  awk -v k="$clave" -v v="$valor" 'index($0, k "=") == 1 { print k "=" v; next } { print }' .env.production > /tmp/env.tmp
  cat /tmp/env.tmp > .env.production && rm -f /tmp/env.tmp
}

# Espera a que backend y postgres estén "healthy" y Caddy responda por HTTPS (máximo 4 minutos)
esperar_salud() {
  local hasta=$(($(date +%s) + 240))
  while [ "$(date +%s)" -lt "$hasta" ]; do
    if [ "$($C ps --format '{{.Health}}' backend 2>/dev/null)" = healthy ] \
      && [ "$($C ps --format '{{.Health}}' postgres 2>/dev/null)" = healthy ] \
      && curl -sfk -o /dev/null --max-time 5 --resolve localhost:443:127.0.0.1 https://localhost/api/health; then
      return 0
    fi
    sleep 3
  done
  $C ps -a
  falla 'La plataforma no quedó en marcha en 4 minutos (backend y postgres "healthy" y Caddy respondiendo)'
}

# Errores del registro del backend: el comando de GUIA_DEL_SERVIDOR.md («Registros y errores»).
# Sin --no-log-prefix cada línea empieza con «backend-1  | » y grep '^{' no encuentra nada.
errores_del_registro() { $C logs --no-log-prefix "$@" backend | grep '^{' | jq -c 'select(.level == "error")' || true; }

# Comando de la línea del cron (lo que va después de los cinco campos del horario)
comando_cron() { crontab -l | grep 'deploy/backup.sh' | head -n 1 | cut -d' ' -f6-; }

# Mediciones para docs/REQUERIMIENTOS_SERVIDOR.md: memoria usada del sistema (MiB, sin la caché de
# disco) y, durante la carga, memoria y CPU de cada contenedor. Corren en segundo plano hasta que
# se detienen con kill.
memoria_usada() { free -m | awk '/^Mem:/ {print $3}'; }
muestrear_sistema() { while :; do memoria_usada >> "$1"; sleep 2; done; }
muestrear_contenedores() {
  while :; do
    docker stats --no-stream --format '{{.Name}} {{.MemUsage}} {{.CPUPerc}}' >> "$1" 2>/dev/null
  done
}
# Máximo por contenedor: memoria en MiB y CPU en % de un núcleo
resumir_contenedores() {
  awk '{
    nombre = $1; mem = $2; cpu = $NF; sub(/%/, "", cpu)
    valor = mem + 0
    if (mem ~ /GiB/) valor *= 1024; else if (mem ~ /KiB/) valor /= 1024; else if (mem ~ /[0-9]B$/) valor /= 1048576
    if (valor > memoria[nombre]) memoria[nombre] = valor
    if (cpu + 0 > maxcpu[nombre]) maxcpu[nombre] = cpu + 0
  } END { for (n in memoria) printf "%-28s memoria máx %6.0f MiB   CPU máx %5.0f %%\n", n, memoria[n], maxcpu[n] }' "$1" | sort
}

grupo 'Paso 2: sistema'
echo "Arquitectura: $(uname -m)"
timedatectl set-timezone America/Bogota
timedatectl set-ntp true || true
# Los paquetes del paso 2 de la guía: los runners traen casi todos, un servidor nuevo no
faltan=''
for par in git:git curl:curl jq:jq dig:dnsutils crontab:cron; do
  command -v "${par%%:*}" >/dev/null || faltan="$faltan ${par#*:}"
done
if [ -n "$faltan" ]; then
  apt-get update -qq
  # shellcheck disable=SC2086
  apt-get install -y -qq $faltan
fi
# Docker con el script oficial, como en la guía, si la imagen no lo trae
command -v docker >/dev/null || curl -fsSL https://get.docker.com | sh
docker --version && docker compose version
fin_grupo

grupo 'Paso 5: .env.production'
cp .env.production.example .env.production
chmod 600 .env.production
poner APP_DOMAIN localhost
poner ACME_EMAIL ti@ensayo.example.com
for clave in JWT_SECRET BIOMETRIC_ENCRYPTION_KEY INTEGRITY_SIGNING_KEY POSTGRES_PASSWORD; do
  poner "$clave" "$(openssl rand -hex 32)"
done
ADMIN_EMAIL=admin@ensayo.example.com
ADMIN_PASSWORD="Ensayo1$(openssl rand -hex 12)"
poner ADMIN_EMAIL "$ADMIN_EMAIL"
poner ADMIN_PASSWORD "$ADMIN_PASSWORD"
poner SMTP_HOST mailpit
poner SMTP_PORT 1025
poner SMTP_USER ensayo
poner SMTP_PASS "$(openssl rand -hex 8)"
poner MAIL_FROM '"C-Arm Master <no-reply@ensayo.example.com>"'
RESPONSABLE='Empresa de Ensayo S.A.S.'
poner LEGAL_ENTITY_NAME "\"$RESPONSABLE\""
poner LEGAL_ENTITY_ID '"NIT 900.000.000-0"'
poner LEGAL_ENTITY_ADDRESS '"Calle 1 # 2-3, Medellín"'
poner LEGAL_CONTACT_EMAIL datos@ensayo.example.com
poner LEGAL_CONTACT_PHONE '"+57 604 000 0000"'
poner LEGAL_HOSTING_PROVIDER '"Hospedaje de Ensayo (Estados Unidos)"'
poner LEGAL_EMAIL_PROVIDER '"Correo de Ensayo (Estados Unidos)"'
poner LEGAL_VIDEOCALL_PROVIDER '"Videollamada de Ensayo (Estados Unidos)"'
# Variable opcional: debe llegar al backend (docker-compose.prod.yml)
echo 'ADMIN_DIGEST_HOUR=6' >> .env.production
openssl rand -hex 32 > /root/.carm-backup-pass && chmod 600 /root/.carm-backup-pass
fin_grupo

grupo 'Paso 6: videos y simulador (de prueba)'
node scripts/ensayo-montaje/preparar-medios.mjs media
fin_grupo

grupo 'Paso 7: revisión previa'
./deploy/revisar-servidor.sh || falla 'La revisión previa encontró fallas'
fin_grupo

grupo 'Paso 8: primer arranque (compila las imágenes)'
# El buzón de prueba entra en la red de la plataforma antes que el backend: en un montaje real el
# proveedor de correo ya existe cuando el backend arranca
$C up -d postgres
docker run -d --name mailpit --network carm-master_default -p 127.0.0.1:8025:8025 \
  -e MP_SMTP_AUTH_ACCEPT_ANY=1 -e MP_SMTP_AUTH_ALLOW_INSECURE=1 axllent/mailpit:latest
paso 'up -d --build'
MEMORIA_BASE=$(memoria_usada)
: > /tmp/memoria-compilacion.txt
muestrear_sistema /tmp/memoria-compilacion.txt & MUESTREO=$!
$C up -d --build
kill "$MUESTREO"
esperar_salud
echo "Memoria del sistema al compilar las imágenes: pico de $(sort -n /tmp/memoria-compilacion.txt | tail -n 1) MiB (antes $MEMORIA_BASE MiB)"
paso 'servicios en marcha'
$C ps
$C exec -T backend node server/scripts/seed.js
$C exec -T backend node server/scripts/seed_50_questions.js
[ "$($C exec -T backend printenv ADMIN_DIGEST_HOUR)" = 6 ] || falla 'ADMIN_DIGEST_HOUR no llega al backend'
[ "$($C exec -T backend printenv BACKUP_KEEP_DAYS)" = 14 ] || falla 'BACKUP_KEEP_DAYS no llega al backend'
fin_grupo

grupo 'Paso 9: comprobar'
$C exec -T backend wget -qO- localhost:5000/health
echo
./deploy/revisar-servidor.sh despues || falla 'La revisión con la plataforma arrancada encontró fallas'
# Autoridad local de Caddy (solo para localhost): con ella Node valida el certificado como un navegador
$C cp caddy:/data/caddy/pki/authorities/local/root.crt /tmp/caddy-raiz.crt
export NODE_EXTRA_CA_CERTS=/tmp/caddy-raiz.crt
# Los certificados de la autoridad local duran horas, no 90 días: --min-cert-days 0
npm run verify:deploy -- --url https://localhost --min-cert-days 0 || falla 'verify:deploy encontró fallas'
ADMIN_EMAIL="$ADMIN_EMAIL" ADMIN_PASSWORD="$ADMIN_PASSWORD" ENSAYO_REMITENTE=no-reply@ensayo.example.com \
  ENSAYO_RESPONSABLE="$RESPONSABLE" node scripts/ensayo-montaje/recorrido.mjs completo || falla 'El recorrido encontró fallas'
fin_grupo

grupo 'Paso 10: respaldos'
paso 'primer respaldo'
./deploy/backup.sh
./deploy/restore-test.sh | tee /tmp/restauracion.txt
grep -q 'Preguntas del examen: 50' /tmp/restauracion.txt || falla 'La restauración no tiene las 50 preguntas'
# La línea del cron de la guía, con el entorno mínimo del cron (sin el PATH de la sesión)
(crontab -l 2>/dev/null || true; echo '30 2 * * * /opt/carm/elearning-api/ArcoC/deploy/backup.sh >> /opt/carm/elearning-api/ArcoC/backups/backup.log 2>&1') | crontab -
antes=$(ls backups/carm-*.dump.enc | wc -l)
sleep 1
env -i SHELL=/bin/sh HOME=/root LOGNAME=root PATH=/usr/bin:/bin sh -c "$(comando_cron)"
[ "$(ls backups/carm-*.dump.enc | wc -l)" -gt "$antes" ] || { cat backups/backup.log; falla 'La línea del cron no creó un respaldo nuevo'; }
tail -n 1 backups/backup.log
./deploy/revisar-servidor.sh despues || falla 'La revisión tras los respaldos encontró fallas'
fin_grupo

grupo 'Carga: una promoción de 15 y cuatro a la vez (60)'
echo "En reposo, con la plataforma arrancada:"
docker stats --no-stream --format '{{.Name}} {{.MemUsage}} {{.CPUPerc}}' | sed 's/^/  /'
for estudiantes in 15 60; do
  : > "/tmp/contenedores-$estudiantes.txt"
  muestrear_contenedores "/tmp/contenedores-$estudiantes.txt" & MUESTREO=$!
  ADMIN_EMAIL="$ADMIN_EMAIL" ADMIN_PASSWORD="$ADMIN_PASSWORD" \
    node scripts/ensayo-montaje/carga-promocion.mjs "$estudiantes" 60 "carga$estudiantes" || { kill "$MUESTREO"; falla "La carga de $estudiantes estudiantes encontró fallas"; }
  kill "$MUESTREO"
  echo "Consumo durante la carga de $estudiantes estudiantes:"
  resumir_contenedores "/tmp/contenedores-$estudiantes.txt" | sed 's/^/  /'
done
echo "Disco:"
docker system df | sed 's/^/  /'
$C exec -T postgres sh -c 'psql -U "$POSTGRES_USER" -d "$POSTGRES_DB" -tAc "SELECT pg_size_pretty(pg_database_size(current_database())) || '"'"' con '"'"' || (SELECT COUNT(*) FROM students) || '"'"' estudiantes'"'"'"' | sed 's/^/  Base de datos: /'
fin_grupo

grupo 'Registro del backend'
lineas=$($C logs --no-log-prefix backend | grep -c '^{' || true)
[ "$lineas" -gt 0 ] || falla 'El registro del backend no está en JSON (LOG_FORMAT)'
errores=$(errores_del_registro)
[ -z "$errores" ] || { echo "$errores"; falla 'El registro del backend tiene errores (arranque, recorrido y respaldos)'; }
echo "Registro del backend: $lineas líneas JSON, ninguna de error."
fin_grupo

grupo 'Paso 12: cierre (ADMIN_PASSWORD fuera del archivo y del contenedor)'
poner ADMIN_PASSWORD ''
$C up -d
esperar_salud
[ -z "$($C exec -T backend printenv ADMIN_PASSWORD)" ] || falla 'ADMIN_PASSWORD sigue en el contenedor'
# Lo que crea el montaje (.env.production, media/, backups/) no aparece como cambio en git
[ -z "$(git status --porcelain)" ] || { git status --porcelain; falla 'git status muestra archivos del montaje: faltan en .gitignore'; }
fin_grupo

grupo 'Reinicio del servidor (systemctl restart docker)'
paso 'reinicio'
# Conexiones abiertas en el pool del backend justo antes (inicios de sesión que consultan la base):
# al detenerse, PostgreSQL las corta y el backend debe descartarlas, no caerse (lo encontró el
# ensayo en ARM64 el 2026-12-17)
for _ in 1 2 3; do
  curl -sk -o /dev/null --max-time 10 --resolve localhost:443:127.0.0.1 -H 'Content-Type: application/json' \
    -H 'Origin: https://localhost' -d '{"email":"sin.cuenta@ensayo.example.com","password":"no-es-la-clave-123"}' \
    https://localhost/api/login &
done
wait
REINICIO=$(date -u +%Y-%m-%dT%H:%M:%SZ)
systemctl restart docker
esperar_salud
DESDE=$(date -u +%Y-%m-%dT%H:%M:%SZ)
docker start mailpit >/dev/null
# Tras un reinicio Docker arranca los contenedores sin esperar a la base: el backend puede fallar
# una o dos veces al conectarse y Docker lo vuelve a arrancar (restart: unless-stopped). Eso se
# muestra y no es falla; caerse al apagarse o cerrar la base dos veces, sí.
reinicio=$(errores_del_registro --since "$REINICIO" --until "$DESDE")
[ -z "$reinicio" ] || echo "$reinicio"
if printf '%s' "$reinicio" | grep -qE 'Excepción no capturada|Error closing database'; then
  falla 'El backend se cayó al reiniciar Docker en lugar de apagarse en orden'
fi
./deploy/revisar-servidor.sh despues || falla 'Tras el reinicio la revisión encontró fallas'
ADMIN_EMAIL="$ADMIN_EMAIL" ADMIN_PASSWORD="$ADMIN_PASSWORD" node scripts/ensayo-montaje/recorrido.mjs tras-reinicio || falla 'Tras el reinicio el recorrido encontró fallas'
fin_grupo

grupo 'Actualizar la plataforma (GUIA_DEL_SERVIDOR.md)'
paso 'actualización'
./deploy/backup.sh
git pull --ff-only
$C up -d --build
esperar_salud
$C exec -T backend wget -qO- localhost:5000/health
echo
fin_grupo

grupo 'Comandos de operación de la guía'
# Exámenes en curso antes de una actualización (GUIA_DEL_SERVIDOR.md, «El día del despliegue»)
en_curso=$($C exec -T postgres sh -c 'psql -U "$POSTGRES_USER" -d "$POSTGRES_DB" -tAc "SELECT COUNT(*) FROM exam_attempts WHERE status = '"'"'in_progress'"'"' AND started_at::timestamptz > now() - interval '"'"'2 hours'"'"'"')
[ "$(echo "$en_curso" | tr -d '[:space:]')" = 0 ] || falla "La consulta de exámenes en curso respondió: $en_curso"
errores=$(errores_del_registro --since "$DESDE")
[ -z "$errores" ] || { echo "$errores"; falla 'El registro del backend tiene errores después del reinicio'; }
$C exec -T caddy test -s /data/logs/access.log || falla 'Caddy no escribe el registro de accesos'
$C exec -T caddy tail -n 1 /data/logs/access.log | jq -c '{status, uri: .request.uri}'
fin_grupo

printf '\n✅ Ensayo del montaje completo en %s s.\n' "$(($(date +%s) - INICIO))"
