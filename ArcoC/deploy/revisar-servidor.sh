#!/bin/sh
# Revisión del servidor de producción (docs/GUIA_DE_MONTAJE.md). Solo lee: no cambia nada.
#
#   ./deploy/revisar-servidor.sh             antes de arrancar: sistema, .env.production, DNS y medios
#   ./deploy/revisar-servidor.sh despues     con la plataforma arrancada: servicios, base, correo,
#                                            certificado, respaldos
#
# Cada línea sale con ✅ (bien), ⚠️  (aviso: revísalo, no impide seguir) o ❌ (falla: corrígela antes
# de seguir). Termina con código 1 si hay alguna falla.
set -u

cd "$(dirname "$0")/.."
ENV_FILE=.env.production
FASE=${1:-antes}
C="docker compose -f docker-compose.prod.yml --env-file $ENV_FILE"

FALLAS=0
AVISOS=0
ok() { printf '✅ %s\n' "$*"; }
aviso() { printf '⚠️  %s\n' "$*"; AVISOS=$((AVISOS + 1)); }
falla() { printf '❌ %s\n' "$*"; FALLAS=$((FALLAS + 1)); }
titulo() { printf '\n── %s\n' "$*"; }

# .env.production leído una sola vez, como lo lee Docker Compose: la última línea CLAVE=… gana, sin \r,
# sin comillas y, si no lleva comillas, sin el comentario final. Una línea CLAVE=valor por variable.
NL='
'
ENTORNO=$(awk -v q="'" '
  /^[A-Za-z_][A-Za-z0-9_]*=/ {
    sub(/\r+$/, "")
    i = index($0, "=")
    clave = substr($0, 1, i - 1)
    v = substr($0, i + 1)
    primera = substr(v, 1, 1)
    if (length(v) >= 2 && (primera == "\"" || primera == q) && substr(v, length(v), 1) == primera) {
      v = substr(v, 2, length(v) - 2)
    } else {
      sub(/[ \t]#.*$/, "", v)
      sub(/[ \t]+$/, "", v)
    }
    if (!(clave in valores)) orden[++n] = clave
    valores[clave] = v
  }
  END { for (j = 1; j <= n; j++) print orden[j] "=" valores[orden[j]] }
' "$ENV_FILE" 2>/dev/null)

# Valor de una variable, sin procesos externos: el script la consulta decenas de veces
valor() {
  case "$NL$ENTORNO" in
    *"$NL$1="*)
      v="$NL$ENTORNO"
      v=${v#*"$NL$1="}
      printf '%s' "${v%%"$NL"*}" ;;
  esac
}

# Migración más reciente del código (server/config/migrations.js)
ultima_migracion() {
  grep -oE 'version: ?[0-9]+' server/config/migrations.js | grep -oE '[0-9]+' | sort -n | tail -n 1
}

revisar_sistema() {
  titulo 'Sistema'
  if ! command -v docker >/dev/null 2>&1; then
    falla 'Docker no está instalado (paso 2 de la guía).'
  elif ! docker compose version >/dev/null 2>&1; then
    falla 'Falta el plugin Compose de Docker (paso 2 de la guía).'
  elif ! docker info >/dev/null 2>&1; then
    falla 'Docker no responde: ¿corre el servicio (systemctl start docker) y eres root?'
  else
    ok "Docker $(docker version --format '{{.Server.Version}}' 2>/dev/null) y $(docker compose version --short 2>/dev/null | sed 's/^/Compose /')"
  fi

  ram=$(awk '/^MemTotal:/ {print int($2 / 1024)}' /proc/meminfo 2>/dev/null || echo 0)
  swap=$(awk '/^SwapTotal:/ {print int($2 / 1024)}' /proc/meminfo 2>/dev/null || echo 0)
  if [ "$((ram + swap))" -lt 3500 ]; then
    aviso "Memoria: ${ram} MB de RAM y ${swap} MB de swap. Compilar el frontend necesita unos 3 GB: crea el swap del paso 2."
  else
    ok "Memoria: ${ram} MB de RAM y ${swap} MB de swap"
  fi

  libre=$(df -Pk . | awk 'NR == 2 {print int($4 / 1024 / 1024)}')
  if [ "$libre" -lt 10 ]; then
    falla "Disco: solo ${libre} GB libres. Hacen falta al menos 10 GB (imágenes, videos y respaldos)."
  elif [ "$libre" -lt 20 ]; then
    aviso "Disco: ${libre} GB libres. Alcanza para empezar; con los respaldos diarios conviene tener 20 GB o más."
  else
    ok "Disco: ${libre} GB libres"
  fi

  if command -v timedatectl >/dev/null 2>&1; then
    if [ "$(timedatectl show -p NTPSynchronized --value 2>/dev/null)" = yes ]; then
      ok 'Reloj sincronizado'
    else
      aviso 'El reloj no está sincronizado: timedatectl set-ntp true (las sesiones y las promociones dependen de la hora).'
    fi
    zona=$(timedatectl show -p Timezone --value 2>/dev/null)
    if [ "$zona" = America/Bogota ]; then
      ok 'Zona horaria America/Bogota'
    else
      aviso "Zona horaria ${zona:-desconocida}: con America/Bogota el respaldo de las 2:30 corre a las 2:30 de Colombia (timedatectl set-timezone America/Bogota)."
    fi
  fi

  if [ "$FASE" = antes ] && command -v ss >/dev/null 2>&1; then
    ocupados=$(ss -Hltn 2>/dev/null | awk '{print $4}' | grep -E ':(80|443)$' | sort -u | tr '\n' ' ')
    if [ -n "$ocupados" ] && ! docker ps --format '{{.Names}}' 2>/dev/null | grep -q '^carm-master-caddy'; then
      falla "Los puertos 80/443 ya están ocupados ($ocupados) por otro programa (¿Apache o Nginx del proveedor?). Detenlo: systemctl disable --now apache2 nginx"
    else
      ok 'Puertos 80 y 443 libres para Caddy'
    fi
  fi
}

revisar_entorno() {
  titulo 'Archivo .env.production'
  if [ ! -f "$ENV_FILE" ]; then
    falla 'No existe .env.production: cp .env.production.example .env.production (paso 5 de la guía).'
    return
  fi
  # tr y no grep: el grep de Git Bash ignora los \r
  if [ "$(tr -cd '\r' < "$ENV_FILE" | wc -c)" -gt 0 ]; then
    falla 'Tiene finales de línea de Windows (CRLF). Corrígelo con: sed -i "s/\r$//" .env.production'
  fi
  permisos=$(stat -c %a "$ENV_FILE" 2>/dev/null || echo '?')
  [ "$permisos" = 600 ] && ok 'Permisos 600 (solo root lo lee)' || aviso "Permisos $permisos: déjalo en 600 con chmod 600 .env.production (guarda secretos)."

  ejemplo=$(grep -E '^[A-Z_]+=.*midominio\.com' "$ENV_FILE" | cut -d= -f1 | tr '\n' ' ')
  [ -z "$ejemplo" ] || falla "Siguen los valores de ejemplo (midominio.com) en: $ejemplo"

  faltan=''
  for clave in APP_DOMAIN ACME_EMAIL JWT_SECRET BIOMETRIC_ENCRYPTION_KEY INTEGRITY_SIGNING_KEY POSTGRES_PASSWORD \
    ADMIN_EMAIL MAIL_FROM SMTP_HOST EXAM_LOG_RETENTION_DAYS LEGAL_ENTITY_NAME LEGAL_ENTITY_ID LEGAL_ENTITY_ADDRESS \
    LEGAL_CONTACT_EMAIL LEGAL_CONTACT_PHONE LEGAL_HOSTING_PROVIDER LEGAL_EMAIL_PROVIDER LEGAL_VIDEOCALL_PROVIDER \
    BACKUP_PASSPHRASE_FILE; do
    [ -n "$(valor "$clave")" ] || faltan="$faltan $clave"
  done
  [ -z "$faltan" ] && ok 'Todas las variables obligatorias tienen valor' || falla "Faltan valores en:$faltan"

  # Docker Compose reemplaza $NOMBRE dentro de los valores que no van entre comillas simples
  dolar=$(grep -E '^[A-Z_]+=' "$ENV_FILE" | grep -vE "^[A-Z_]+='" | grep -F '$' | cut -d= -f1 | tr '\n' ' ')
  [ -z "$dolar" ] || falla "Llevan \$ sin comillas simples ($dolar): Docker lo tomaría como una variable. Escribe el valor entre comillas simples: CLAVE='valor'"

  dominio=$(valor APP_DOMAIN)
  case "$dominio" in
    '') ;;
    *://* | */* | *' '*) falla "APP_DOMAIN debe ser solo el dominio, sin https:// ni barras (ahora: $dominio)." ;;
    *) ok "Dominio: $dominio" ;;
  esac

  jwt=$(valor JWT_SECRET); bio=$(valor BIOMETRIC_ENCRYPTION_KEY); integ=$(valor INTEGRITY_SIGNING_KEY)
  cortos=''
  [ "${#jwt}" -ge 32 ] || cortos="$cortos JWT_SECRET"
  [ "${#bio}" -ge 32 ] || cortos="$cortos BIOMETRIC_ENCRYPTION_KEY"
  [ "${#integ}" -ge 32 ] || cortos="$cortos INTEGRITY_SIGNING_KEY"
  if [ -n "$cortos" ]; then
    falla "Secretos de menos de 32 caracteres:$cortos. Genera cada uno con: openssl rand -hex 32"
  elif [ "$jwt" = "$bio" ] || [ "$jwt" = "$integ" ] || [ "$bio" = "$integ" ]; then
    falla 'JWT_SECRET, BIOMETRIC_ENCRYPTION_KEY e INTEGRITY_SIGNING_KEY deben ser distintos entre sí.'
  else
    ok 'Secretos de 32 caracteres o más, distintos entre sí'
  fi

  pg=$(valor POSTGRES_PASSWORD)
  if [ -n "$pg" ]; then
    if ! printf '%s' "$pg" | grep -qE '^[A-Za-z0-9._~-]+$'; then
      falla 'POSTGRES_PASSWORD tiene caracteres que rompen la dirección de la base (/, +, @, #…). Usa: openssl rand -hex 32'
    elif [ "${#pg}" -lt 24 ]; then
      aviso 'POSTGRES_PASSWORD es corta: usa openssl rand -hex 32.'
    else
      ok 'POSTGRES_PASSWORD válida para la dirección de la base'
    fi
  fi

  correo=$(valor ADMIN_EMAIL)
  if [ -n "$correo" ] && ! printf '%s' "$correo" | grep -qE '^[^@[:space:]]+@[^@[:space:]]+\.[^@[:space:]]+$'; then
    falla "ADMIN_EMAIL no parece un correo: $correo"
  fi
  clave_admin=$(valor ADMIN_PASSWORD)
  if [ "$FASE" = antes ]; then
    if [ -z "$clave_admin" ]; then
      aviso 'ADMIN_PASSWORD está vacía: hace falta para crear la cuenta del administrador (paso 8). Después se borra.'
    elif [ "${#clave_admin}" -lt 12 ]; then
      aviso 'ADMIN_PASSWORD tiene menos de 12 caracteres: usa una más larga (por ejemplo openssl rand -hex 12).'
    fi
  elif [ -n "$clave_admin" ]; then
    aviso 'ADMIN_PASSWORD sigue en .env.production: la cuenta ya existe, bórrala del archivo.'
  fi

  dias=$(valor EXAM_LOG_RETENTION_DAYS)
  if [ -n "$dias" ] && ! printf '%s' "$dias" | grep -qE '^[0-9]+$'; then
    falla "EXAM_LOG_RETENTION_DAYS debe ser un número de días (ahora: $dias)."
  fi

  if [ -n "$(valor SMTP_HOST)" ] && [ -z "$(valor SMTP_USER)" ]; then
    aviso 'SMTP_USER está vacío: casi todos los proveedores de correo piden usuario y contraseña.'
  fi
  remitente=$(valor MAIL_FROM)
  [ -z "$remitente" ] || ok "Los correos salen como: $remitente (ese dominio debe estar verificado en el proveedor, con SPF y DKIM)"

  clave_respaldo=$(valor BACKUP_PASSPHRASE_FILE)
  if [ -n "$clave_respaldo" ]; then
    if [ ! -s "$clave_respaldo" ]; then
      falla "No existe la clave de los respaldos ($clave_respaldo): créala como indica el paso 5."
    elif [ "$(stat -c %a "$clave_respaldo" 2>/dev/null)" != 600 ]; then
      aviso "La clave de los respaldos debería tener permisos 600: chmod 600 $clave_respaldo"
    else
      ok "Clave de los respaldos en $clave_respaldo"
    fi
  fi
}

revisar_dns() {
  titulo 'DNS'
  dominio=$(valor APP_DOMAIN)
  case "$dominio" in
    '' | *midominio.com) aviso 'Sin dominio definido: no se revisa el DNS.'; return ;;
    localhost | *.localhost) ok "$dominio es local: Caddy usa su propio certificado (solo para ensayos)."; return ;;
  esac
  ips=$(getent ahostsv4 "$dominio" 2>/dev/null | awk '{print $1}' | sort -u | tr '\n' ' ')
  if [ -z "$ips" ]; then
    falla "$dominio todavía no resuelve a ninguna IP: crea el registro A (paso 3) y espera a que propague."
    return
  fi
  locales=$(hostname -I 2>/dev/null || ip -o addr show 2>/dev/null | awk '{print $4}' | cut -d/ -f1)
  coincide=''
  for ip in $ips; do
    for propia in $locales; do [ "$ip" = "$propia" ] && coincide=$ip; done
  done
  if [ -n "$coincide" ]; then
    ok "$dominio apunta a este servidor ($coincide)"
  else
    aviso "$dominio apunta a $ips y este servidor tiene $locales. Si tu proveedor usa IP pública con NAT (AWS, Google Cloud, Oracle), compárala con la IP del panel."
  fi

  ipv6=$(getent ahostsv6 "$dominio" 2>/dev/null | awk '{print $1}' | grep -v '^::ffff:' | sort -u | tr '\n' ' ')
  if [ -n "$ipv6" ]; then
    propio6=''
    for ip in $ipv6; do
      for propia in $locales; do [ "$ip" = "$propia" ] && propio6=$ip; done
    done
    [ -n "$propio6" ] && ok "Registro AAAA (IPv6) de este servidor" \
      || falla "$dominio tiene un registro AAAA ($ipv6) que no es de este servidor: Let's Encrypt lo prefiere y el certificado fallaría. Bórralo en el DNS."
  fi

  if command -v dig >/dev/null 2>&1; then
    nombre=$dominio
    caa=''
    while :; do
      caa=$(dig +short CAA "$nombre" 2>/dev/null | grep -i 'issue' || true)
      [ -n "$caa" ] && break
      case "$nombre" in *.*.*) nombre=${nombre#*.} ;; *) break ;; esac
    done
    if [ -z "$caa" ]; then
      ok 'Sin registros CAA: cualquier autoridad, Let'"'"'s Encrypt incluida, puede emitir el certificado'
    elif printf '%s' "$caa" | grep -qi 'letsencrypt.org'; then
      ok "CAA de $nombre permite Let's Encrypt"
    else
      falla "El registro CAA de $nombre no permite Let's Encrypt ($caa): pide que agreguen 0 issue \"letsencrypt.org\"."
    fi
  fi
}

revisar_medios() {
  titulo 'Videos y simulador'
  medios=$(valor MEDIA_DIR)
  [ -n "$medios" ] || medios=./media
  total=0
  listos=0
  faltan=''
  for ruta in $(grep -oE "/videos/modulo[0-9]+/[A-Za-z0-9_.-]+\.mp4" client/src/lib/courseConfig.js | sort -u); do
    total=$((total + 1))
    archivo="$medios$ruta"
    if [ -f "$archivo" ] && [ "$(stat -c %s "$archivo")" -ge 1000000 ]; then
      listos=$((listos + 1))
    else
      faltan="$faltan ${ruta#/videos/}"
    fi
  done
  if [ "$total" -eq 0 ]; then
    falla 'No se encontró la lista de videos en client/src/lib/courseConfig.js.'
  elif [ -z "$faltan" ]; then
    ok "Videos: $listos de $total en $medios/videos"
  else
    falla "Videos: $listos de $total. Faltan o están incompletos (menos de 1 MB):$faltan (paso 6)"
  fi

  webgl="$medios/webgl"
  if [ ! -f "$webgl/index.html" ]; then
    falla "Simulador: no está $webgl/index.html (paso 6)."
    return
  fi
  if grep -q '__carmUnity' "$webgl/index.html"; then
    falla 'Simulador: es el build de DESARROLLO (trae los atajos de las pruebas automáticas). Copia el de producción: client/public/webgl.'
    return
  fi
  pedidos=$(grep -oE '"/[A-Za-z0-9_.-]+\.(loader\.js|unityweb)"' "$webgl/index.html" | tr -d '"/' | sort -u)
  ausentes=''
  n=0
  for archivo in $pedidos; do
    n=$((n + 1))
    [ -s "$webgl/Build/$archivo" ] || ausentes="$ausentes $archivo"
  done
  if [ "$n" -lt 4 ]; then
    falla 'Simulador: index.html no menciona los 4 archivos del build comprimido (.loader.js y .unityweb). ¿Es el build de producción?'
  elif [ -n "$ausentes" ]; then
    falla "Simulador: index.html pide archivos que no están en Build/:$ausentes. Borra $webgl y cópialo completo de nuevo."
  else
    sobran=$(( $(find "$webgl/Build" -maxdepth 1 -type f | wc -l) - n ))
    fecha=$(date -r "$webgl/index.html" '+%Y-%m-%d %H:%M' 2>/dev/null)
    ok "Simulador: build de producción completo (index.html del $fecha)"
    [ "$sobran" -le 0 ] || aviso "Simulador: Build/ tiene $sobran archivo(s) de un build anterior. No estorban, pero ocupan espacio: borra $webgl y cópialo completo."
  fi
}

revisar_servicios() {
  titulo 'Servicios'
  for servicio in caddy postgres backend frontend; do
    estado=$($C ps --format '{{.State}} {{.Health}}' "$servicio" 2>/dev/null | head -n 1)
    case "$estado" in
      'running healthy') ok "$servicio: en marcha (healthy)" ;;
      'running ') ok "$servicio: en marcha" ;;
      'running starting') aviso "$servicio: arrancando. Espera un minuto y vuelve a revisar." ;;
      '') falla "$servicio: no existe. ¿Corriste $C up -d --build?" ;;
      *) falla "$servicio: $estado. Mira su registro: $C logs --tail 50 $servicio" ;;
    esac
  done

  salud=$($C exec -T backend wget -qO- localhost:5000/health 2>/dev/null)
  if [ -z "$salud" ]; then
    falla "El backend no responde en /health: $C logs --tail 50 backend"
    return
  fi
  printf '%s' "$salud" | grep -q '"database":"postgresql"' && ok 'Base: PostgreSQL' || falla "El backend no usa PostgreSQL: $salud"
  version=$(printf '%s' "$salud" | grep -oE '"schemaVersion":[0-9]+' | grep -oE '[0-9]+$')
  esperada=$(ultima_migracion)
  [ "$version" = "$esperada" ] && ok "Migraciones al día ($version)" || falla "Migración $version; el código espera la $esperada. Mira: $C logs backend"
  printf '%s' "$salud" | grep -q '"mail":"smtp"' && ok 'Correo: SMTP (los correos salen de verdad)' \
    || falla 'Correo en modo simulado: falta SMTP_HOST en .env.production.'

  psql() { $C exec -T postgres sh -c "psql -U \"\$POSTGRES_USER\" -d \"\$POSTGRES_DB\" -tAc \"$1\"" 2>/dev/null | tr -d '[:space:]'; }
  preguntas=$(psql 'SELECT COUNT(*) FROM questions')
  [ "$preguntas" = 50 ] && ok 'Banco oficial de 50 preguntas' \
    || falla "Hay ${preguntas:-?} preguntas: carga el banco oficial ($C exec backend node server/scripts/seed_50_questions.js)."
  admins=$(psql "SELECT COUNT(*) FROM students WHERE role = 'admin' AND COALESCE(is_active, 1) = 1")
  [ "${admins:-0}" -ge 1 ] 2>/dev/null && ok "Cuentas de administrador activas: $admins" \
    || falla "No hay cuenta de administrador: $C exec backend node server/scripts/seed.js"

  dominio=$(valor APP_DOMAIN)
  if $C exec -T caddy sh -c 'ls /data/caddy/certificates/*/"$APP_DOMAIN"/"$APP_DOMAIN".crt' >/dev/null 2>&1; then
    ok "Certificado HTTPS de $dominio emitido"
  else
    falla "Caddy aún no tiene el certificado de $dominio. Mira: $C logs caddy | grep -i error (DNS, puertos 80/443 o CAA)"
  fi
  $C exec -T caddy test -f /srv/media/webgl/index.html 2>/dev/null && ok 'Caddy ve la carpeta de medios' \
    || falla 'Caddy no ve media/webgl/index.html: revisa MEDIA_DIR y el paso 6.'

  case "$dominio" in localhost | *.localhost) inseguro=-k ;; *) inseguro='' ;; esac
  codigo=$(curl -sS $inseguro -o /dev/null -w '%{http_code}' --max-time 15 --resolve "$dominio:443:127.0.0.1" "https://$dominio/api/health" 2>/dev/null)
  [ "$codigo" = 200 ] && ok "https://$dominio/api/health responde 200" || falla "https://$dominio/api/health respondió ${codigo:-nada}: $C logs caddy"

  titulo 'Respaldos'
  if ls backups/carm-*.dump.enc >/dev/null 2>&1; then
    ok "Último respaldo: $(ls -t backups/carm-*.dump.enc | head -n 1)"
  else
    aviso 'Todavía no hay respaldos cifrados en backups/: corre ./deploy/backup.sh (paso 10).'
  fi
  if crontab -l 2>/dev/null | grep -q 'deploy/backup.sh'; then
    ok 'Respaldo diario programado en el cron'
  else
    aviso 'El respaldo diario no está en el cron (crontab -e, paso 10).'
  fi
}

case "$FASE" in
  antes)
    printf 'Revisión antes de arrancar (%s)\n' "$(pwd)"
    revisar_sistema
    revisar_entorno
    revisar_dns
    revisar_medios
    ;;
  despues)
    printf 'Revisión con la plataforma arrancada (%s)\n' "$(pwd)"
    revisar_sistema
    revisar_entorno
    revisar_servicios
    ;;
  *)
    echo 'Uso: ./deploy/revisar-servidor.sh [antes|despues]' >&2
    exit 2
    ;;
esac

printf '\n'
if [ "$FALLAS" -gt 0 ]; then
  printf '%s falla(s) y %s aviso(s). Corrige las fallas antes de seguir.\n' "$FALLAS" "$AVISOS"
  exit 1
fi
printf 'Sin fallas (%s aviso(s)).\n' "$AVISOS"
