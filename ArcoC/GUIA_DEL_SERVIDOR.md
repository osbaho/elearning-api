# Guía del servidor: del servidor nuevo al lanzamiento

Pasos para poner C-Arm Master en producción una vez contratados el servidor, el dominio y el correo. Va en orden: cada paso supone que el anterior está hecho.

La referencia técnica completa está en [`DOCUMENTATION.md`](DOCUMENTATION.md): requisitos para elegir proveedores (§12.7), arquitectura de producción (§12.8) y operación (§12.9). Esta guía no la reemplaza, la ordena en una lista de tareas.

> **Primero en un servidor de prueba.** La configuración de producción (`docker-compose.prod.yml`, Caddy, respaldos) está verificada por las pruebas automáticas, pero **nunca se ha ejecutado en un servidor real**. Haz el recorrido completo una vez en un servidor de prueba (puede ser un subdominio `staging.`) antes de abrirlo a estudiantes.

---

## 0. Antes de empezar: qué tener a mano

| Qué | Para qué | Dónde se usa |
| :--- | :--- | :--- |
| Servidor Linux (Ubuntu 24.04 LTS o más reciente) con IP fija y acceso root por SSH | Correr todo con Docker | Pasos 1–7 |
| Dominio o subdominio (p. ej. `cursos.institucion.edu.co`) con acceso al DNS | HTTPS; sin él la cámara no funciona | Paso 2 |
| Cuenta en un proveedor de correo transaccional: `SMTP_HOST`, `SMTP_PORT`, `SMTP_USER`, `SMTP_PASS` y el remitente verificado | Bienvenidas, recuperación de contraseña, refuerzos | Paso 4 |
| Datos del responsable del tratamiento: razón social, NIT, dirección, correo y teléfono de contacto | `/privacidad` y `/terminos` | Paso 4 |
| Plazo de retención de los registros de supervisión (en días), decidido con el abogado | `EXAM_LOG_RETENTION_DAYS` | Paso 4 |
| Correo y contraseña de la cuenta del administrador | Primer ingreso al panel | Pasos 4 y 6 |
| Los videos y el build WebGL, en tu equipo (`ArcoC/client/public/videos/modulo*` y `ArcoC/client/public/webgl`) | No están en git; se copian a mano | Paso 5 |
| Un gestor de contraseñas o un lugar seguro fuera del servidor | Guardar los secretos y la clave de los respaldos | Pasos 4 y 8 |

---

## 1. Preparar el servidor

Conéctate por SSH como root (o con `sudo`) y deja el sistema listo:

```bash
# Sistema al día y actualizaciones de seguridad automáticas
apt update && apt upgrade -y
apt install -y unattended-upgrades jq git
dpkg-reconfigure -plow unattended-upgrades

# Reloj sincronizado: las sesiones vencen y las promociones abren y cierran por fecha
timedatectl set-ntp true && timedatectl   # debe decir "System clock synchronized: yes"

# Cortafuegos: solo SSH, HTTP y HTTPS
ufw allow 22/tcp && ufw allow 80/tcp && ufw allow 443/tcp && ufw allow 443/udp
ufw enable
```

* **SSH solo con llave:** copia tu llave pública (`ssh-copy-id usuario@servidor`), comprueba que entras sin contraseña y luego pon `PasswordAuthentication no` en `/etc/ssh/sshd_config` y reinicia `ssh`.
* **Disco cifrado:** la base guarda un dato biométrico (Ley 1581 de 2012). Confirma con el proveedor que el disco y sus snapshots van cifrados, o actívalo al crear el servidor.
* **Docker Engine y el plugin Compose**, con el script oficial de Docker:
  ```bash
  curl -fsSL https://get.docker.com | sh
  docker --version && docker compose version
  ```
* **Salida de correo:** comprueba que el proveedor no bloquea los puertos SMTP (algunos lo hacen en cuentas nuevas):
  ```bash
  nc -vz smtp.tu-proveedor.com 587
  ```
  Si no conecta, pide el desbloqueo al proveedor del servidor antes de seguir.

## 2. Apuntar el dominio

1. En el DNS crea un registro **A** del dominio (y **AAAA** si el servidor tiene IPv6) con la IP del servidor.
2. Recomendado: un registro **CAA** `0 issue "letsencrypt.org"` para que solo Let's Encrypt emita certificados.
3. Espera a que propague y compruébalo desde el servidor:
   ```bash
   dig +short cursos.midominio.com    # debe devolver la IP del servidor
   ```

Caddy pide el certificado HTTPS solo, en el primer arranque (paso 6). Si el DNS aún no apunta al servidor, falla y lo reintenta.

El correo necesita además los registros **SPF, DKIM y DMARC** que indique el proveedor de correo para el dominio del remitente (§12.7). Sin ellos los correos terminan en spam.

## 3. Traer el código

```bash
mkdir -p /opt/carm && cd /opt/carm
git clone https://github.com/osbaho/elearning-api.git
cd elearning-api/ArcoC
```

Si el repositorio es privado, usa una *deploy key* de solo lectura (GitHub → Settings → Deploy keys) en lugar de tus credenciales personales.

## 4. Completar `.env.production`

```bash
cp .env.production.example .env.production
chmod 600 .env.production
openssl rand -base64 48    # ejecútalo una vez por cada secreto
```

| Variable | Valor |
| :--- | :--- |
| `APP_DOMAIN` | El dominio del paso 2, sin `https://` |
| `ACME_EMAIL` | Correo de TI que recibe los avisos del certificado |
| `JWT_SECRET` | Secreto nuevo (`openssl rand -base64 48`) |
| `BIOMETRIC_ENCRYPTION_KEY` | Otro secreto, distinto del anterior. **No se puede cambiar nunca:** sin ella no se leen los vectores faciales guardados |
| `INTEGRITY_SIGNING_KEY` | Otro secreto. Firma los códigos de las constancias y los sellos de las promociones; si no se define se usa `JWT_SECRET`, y entonces rotar `JWT_SECRET` invalidaría los sellos ya emitidos. **Tampoco se cambia después** |
| `POSTGRES_PASSWORD` | Otro secreto |
| `ADMIN_NAME`, `ADMIN_EMAIL`, `ADMIN_PASSWORD` | La cuenta del administrador. La contraseña se puede borrar del archivo después del paso 6 |
| `SMTP_HOST`, `SMTP_PORT`, `SMTP_SECURE`, `SMTP_USER`, `SMTP_PASS`, `MAIL_FROM` | Los datos del proveedor de correo. `MAIL_FROM` con el remitente verificado |
| `ADMIN_DIGEST_EMAILS`, `ADMIN_DIGEST_HOUR` | Opcionales. El resumen diario de pendientes sale a las 7 al correo de la cuenta del administrador; con estas variables va a otros correos (separados por comas) o a otra hora. `ADMIN_DIGEST_ENABLED=0` lo apaga |
| `EXAM_LOG_RETENTION_DAYS` | 365 (ya viene en la plantilla; la política de datos lo cita) |
| `LEGAL_ENTITY_NAME`, `LEGAL_ENTITY_ID`, `LEGAL_ENTITY_ADDRESS`, `LEGAL_CONTACT_EMAIL`, `LEGAL_CONTACT_PHONE` | Los datos del responsable del tratamiento, tal como aparecen en su certificado de existencia y representación legal (razón social, NIT, dirección, correo y teléfono). Salen en la política, los términos y la constancia |
| `MEDIA_DIR` | Deja `./media` salvo que los videos vayan en otro disco |
| `BACKUP_PASSPHRASE_FILE` | Ruta al archivo con la clave de los respaldos (paso 8). **Obligatoria:** sin ella `backup.sh` se detiene, porque la política de datos promete copias cifradas |

**Guarda todos los secretos fuera del servidor** (gestor de contraseñas). Si se pierde `BIOMETRIC_ENCRYPTION_KEY`, los estudiantes tienen que volver a registrar su rostro; si se pierde `INTEGRITY_SIGNING_KEY`, los sellos de las promociones cerradas ya no se pueden verificar.

`.env.production` está en `.gitignore`: nunca lo subas al repositorio.

## 5. Copiar los videos y el simulador

Los medios no van en git ni en las imágenes de Docker. En el servidor deben quedar así:

```
ArcoC/media/
├── videos/
│   ├── modulo1/  M01_V01_….mp4 …  (y sus .vtt, si los hay)
│   ├── modulo2/
│   ├── modulo3/
│   └── modulo4/
└── webgl/        index.html, Build/, TemplateData/ … (el contenido de client/public/webgl)
```

Desde tu equipo Windows (PowerShell, en `C:\Oscar\Aplicativo\elearning-api\ArcoC`):

```powershell
ssh usuario@servidor "mkdir -p /opt/carm/elearning-api/ArcoC/media/videos"
scp -r client\public\videos\modulo1 client\public\videos\modulo2 client\public\videos\modulo3 client\public\videos\modulo4 usuario@servidor:/opt/carm/elearning-api/ArcoC/media/videos/
scp -r client\public\webgl usuario@servidor:/opt/carm/elearning-api/ArcoC/media/
```

Son unos 700 MB hoy (1,4 GB con los 5 módulos). Los archivos nuevos quedan disponibles al instante, sin reiniciar nada. No copies `client/public/videos/placeholder.mp4` ni nada fuera de `modulo*`: eso sí va en la imagen del frontend.

## 6. Primer arranque

```bash
cd /opt/carm/elearning-api/ArcoC
C="docker compose -f docker-compose.prod.yml --env-file .env.production"

$C up -d --build                  # la primera vez tarda varios minutos (compila Next.js)
$C ps                             # los 4 servicios deben estar "running" (postgres "healthy")

# Datos iniciales, una sola vez
$C exec backend node server/scripts/seed.js                 # cuenta del administrador
$C exec backend node server/scripts/seed_50_questions.js    # banco oficial de 50 preguntas
```

Las migraciones de la base se aplican solas al arrancar el backend. Si un servicio no arranca, revisa su registro: `$C logs backend` (o `caddy`, `frontend`, `postgres`). El backend se niega a arrancar si falta un secreto obligatorio o si es demasiado corto, y lo dice en el registro.

Después del seed puedes borrar el valor de `ADMIN_PASSWORD` de `.env.production`.

## 7. Comprobar que todo funciona

**Desde el servidor:**
```bash
$C exec backend wget -qO- localhost:5000/health
```
Debe responder `"database":"postgresql"`, la `schemaVersion` más reciente y `"mail":"smtp"`.

**Desde tu equipo**, en `ArcoC/`, la verificación automática (solo lee: no inicia sesión ni crea nada):
```bash
npm run verify:deploy -- --url https://cursos.midominio.com
```
Revisa el certificado, que `http://` lleve a `https://`, que la API responda, las cabeceras de seguridad, que `/health` no se vea desde internet, que el curso, los videos, el simulador y el panel estén cerrados sin sesión, `robots.txt` y que los documentos legales no tengan «[pendiente: …]». Cada línea sale en ✅, ⚠️ (aviso) o ❌ (falla), y termina con código 1 si hay alguna falla. Los documentos en borrador son un aviso hasta la revisión del abogado.

**Desde el navegador** (`https://cursos.midominio.com`):

- [ ] El candado de HTTPS aparece sin advertencias.
- [ ] Entras como administrador y la tarjeta **🚀 Preparación del lanzamiento** muestra en verde `question_bank` y `server_config`. Lo que siga pendiente lo indica **Ver pendientes**.
- [ ] Crea un **estudiante de prueba** desde el panel (§10.12) y recorre con él el curso: el correo de bienvenida llega (revisa también spam), el registro facial pide la cámara, un video se adelanta y se retoma, y el simulador del módulo 1 carga y se juega.
- [ ] Al abrir un video directamente (`/videos/modulo1/…mp4`) en una ventana privada, sin sesión, te lleva a `/login`.
- [ ] `/privacidad` y `/terminos` muestran los datos del responsable, sin «[pendiente: …]».

**Prueba de carga** (solo en el servidor de prueba o en una ventana sin clases), desde tu equipo, en `ArcoC/`:
```bash
npm run load-test -- --url https://cursos.midominio.com --allow-remote --path /api/health --path /api/legal --concurrency 50 --duration 60
```
Anota p95 y solicitudes por segundo: sirven de referencia para comparar después de cada actualización (§12.9).

## 8. Respaldos

```bash
# Clave de cifrado de los respaldos: guárdala también fuera del servidor
openssl rand -base64 48 > /root/.carm-backup-pass && chmod 600 /root/.carm-backup-pass
# En .env.production: BACKUP_PASSPHRASE_FILE=/root/.carm-backup-pass

./deploy/backup.sh          # primer respaldo a mano: crea backups/carm-AAAAMMDD-HHMMSS.dump.enc
./deploy/restore-test.sh    # lo carga en una base temporal y muestra cuántos estudiantes y preguntas tiene
```

Prográmalo cada día con `crontab -e`:
```
30 2 * * * /opt/carm/elearning-api/ArcoC/deploy/backup.sh >> /opt/carm/elearning-api/ArcoC/backups/backup.log 2>&1
```

- [ ] **Copia fuera del servidor:** los respaldos deben salir del servidor cada día (almacenamiento de objetos del proveedor, otro servidor, etc.). El destino depende del proveedor elegido.
- [ ] **Medios:** guarda una copia de `media/` (o conserva los originales en tu equipo) cada vez que publiques contenido nuevo.
- [ ] **Prueba de restauración** con `./deploy/restore-test.sh` cada mes.

Cómo restaurar de verdad: §12.8 de `DOCUMENTATION.md`.

## 9. Operación diaria

**Reglas que no se rompen:**
* **Una sola instancia del backend.** Nunca `--scale backend=2`: la supervisión del examen vive en memoria (§12).
* **Reinicia o actualiza cuando no haya exámenes en curso.** Un corte de más de 60 s deja los intentos abiertos sin poder calificarse.
* **No cambies `BIOMETRIC_ENCRYPTION_KEY` ni `INTEGRITY_SIGNING_KEY`.**

**Actualizar la plataforma** (después de fusionar cambios en `main`):
```bash
cd /opt/carm/elearning-api/ArcoC
./deploy/backup.sh
git pull
$C up -d --build
$C exec backend wget -qO- localhost:5000/health
```

**Publicar contenido nuevo:**
* **Videos:** prepáralos con `scripts/prepare-module-videos.ps1` en tu equipo, registra `videoSrc` y la duración en el código (§5 y §12.5), fusiona ese cambio y actualiza la plataforma. Copia el `.mp4` a `media/videos/moduloN/` en el servidor.
* **Simulador:** tras un build WebGL nuevo, borra `media/webgl/` y copia de nuevo `client/public/webgl` completo. Los archivos de `Build/` llevan el *hash* de su contenido en el nombre, así que copiar encima dejaría los del build anterior ocupando espacio. Si el build activa minijuegos nuevos (`ready: true` en `simulatorCatalog.js`), actualiza también la plataforma.

**Registros y errores:**
```bash
$C logs -f backend                                                          # en vivo
$C logs backend --since 1h | grep '^{' | jq -c 'select(.level == "error")'   # errores de la última hora
$C logs backend | grep '^{' | jq -c 'select(.requestId == "<código>")'       # el código que reporta un usuario
$C exec caddy tail -f /data/logs/access.log                                 # accesos (con IP; se conservan 30 días)
```

**Monitor de disponibilidad:** configura un servicio externo con plan gratuito (UptimeRobot, Better Stack o el del proveedor):
* **Qué revisa:** `https://cursos.midominio.com/api/health`, tipo *palabra clave* (*keyword*), que la respuesta contenga `healthy`. Así avisa también si responde otra cosa (una página de error de Caddy, por ejemplo), no solo si se cae.
* **Cada cuánto:** lo que permita el plan gratuito (suele ser cada 5 minutos).
* **A quién avisa:** al correo del administrador y, si el servicio lo permite, a un segundo contacto.
* **Certificado:** si el servicio lo ofrece, que avise también cuando falten 14 días para que venza.
* **Respaldos:** un servicio de «cron que debe reportarse» (por ejemplo Healthchecks.io, con plan gratuito) avisa si el respaldo diario no corrió. Agrega al final de la línea del cron `&& curl -fsS -m 10 --retry 3 <la URL que te da el servicio>`.

## 10. Lista final antes de abrir a estudiantes

- [ ] La tarjeta **🚀 Preparación del lanzamiento** está toda en verde: 15 videos, 15 minijuegos, banco de preguntas, documentos legales revisados (`LEGAL_DRAFT = false`) y configuración del servidor.
- [ ] Un estudiante de prueba completó el curso entero, presentó el examen con la cámara y descargó su constancia. Su constancia sale marcada «CONSTANCIA DE PRUEBA — SIN VALIDEZ» y su código no se valida en la página pública: es lo esperado (§10.12).
- [ ] Los correos llegan a la bandeja de entrada de Gmail y de Outlook/Microsoft 365, no a spam.
- [ ] Hay respaldos diarios, una copia fuera del servidor y una restauración probada.
- [ ] Los secretos y la clave de los respaldos están guardados fuera del servidor.
- [ ] El monitor de disponibilidad está activo.
- [ ] Borraste los estudiantes de prueba o los dejaste marcados como de prueba (§10.12).
- [ ] `npm run verify:deploy -- --url https://cursos.midominio.com` termina sin fallas.

---

## 11. El día del despliegue

Esta lista vale para el primer despliegue y para cada actualización importante. Asume que los pasos 1–10 ya se hicieron una vez en el servidor de prueba.

### Una semana antes
- [ ] **Elige la ventana:** un día y hora sin exámenes programados ni clases (revisa en el panel las promociones abiertas y los exámenes por videollamada programados). Reserva 2 horas, aunque tome menos.
- [ ] **Avisa a las instituciones** con la fecha y la hora, y que durante unos minutos la plataforma puede no responder.
- [ ] **Ensaya en el servidor de prueba** exactamente la misma versión de `main` que vas a desplegar: actualizar, `npm run verify:deploy`, recorrer el curso con un estudiante de prueba.
- [ ] **El CI de GitHub está en verde** para ese commit. Anota su identificador (`git log -1 --format=%h`).
- [ ] Hay **un segundo administrador activo** (🛡️ Administradores, manual §14.4) por si tu cuenta tiene un problema ese día.

### El día anterior
- [ ] El respaldo de anoche existe y la **prueba de restauración** pasa: `./deploy/restore-test.sh`.
- [ ] Revisa espacio en disco (`df -h`): al menos el doble del tamaño de la base más 2 GB libres.
- [ ] Ten a mano: acceso SSH, los secretos (fuera del servidor) y el contacto de la persona técnica.

### Durante (en el servidor, en `ArcoC/`)
1. **Confirma que nadie está presentando el examen.** Cuenta los intentos que empezaron en las últimas 2 horas y siguen abiertos; si el resultado no es 0, espera:
   ```bash
   $C exec -T postgres sh -c 'psql -U "$POSTGRES_USER" -d "$POSTGRES_DB" -tAc "SELECT COUNT(*) FROM exam_attempts WHERE status = '"'"'in_progress'"'"' AND started_at::timestamptz > now() - interval '"'"'2 hours'"'"'"'
   ```
2. **Anota la versión actual** para poder volver: `git rev-parse HEAD > ~/carm-version-anterior.txt`
3. **Respaldo justo antes:** `./deploy/backup.sh`. Anota el nombre del archivo que crea.
4. **Actualiza:** `git pull` y `$C up -d --build`. Las migraciones se aplican solas.
5. **Comprueba desde el servidor:** `$C exec backend wget -qO- localhost:5000/health`. Debe decir `postgresql`, la `schemaVersion` esperada y `smtp`.
6. **Comprueba desde tu equipo:** `npm run verify:deploy -- --url https://cursos.midominio.com`, sin fallas.
7. **Prueba con una persona de verdad:** entra como administrador; con el estudiante de prueba, abre un video y un minijuego. Revisa que en el registro no haya errores: `$C logs backend --since 15m | grep '^{' | jq -c 'select(.level == "error")'`.

### Si algo falla: volver atrás
Decide en los primeros 30 minutos. Es mejor volver a la versión anterior y revisar con calma que arreglar con prisa en producción.

* **Sin cambio de `schemaVersion`** (la actualización no tocó la base):
  ```bash
  git checkout $(cat ~/carm-version-anterior.txt)
  $C up -d --build
  ```
* **Con cambio de `schemaVersion`:** la versión anterior no conoce la base nueva. Vuelve al código anterior como arriba **y** restaura el respaldo del paso 3 (DOCUMENTATION.md §12.8, «Restaurar de verdad»). Se pierde lo registrado desde ese respaldo; por eso la ventana es sin clases.
* Después, `npm run verify:deploy` otra vez, y cuando todo esté estable `git checkout main` para que el próximo `git pull` funcione.
* Avisa a las instituciones que la plataforma volvió, y anota qué falló para revisarlo antes del siguiente intento.

### Después
- [ ] **Avisa** a las instituciones que la plataforma está disponible.
- [ ] **Esa tarde y al día siguiente:** revisa los errores del registro, la **✉️ Bitácora de Correos** del panel (que no haya correos fallidos) y que el monitor de disponibilidad no haya avisado.
- [ ] **El primer lunes:** el resumen diario llega al correo del administrador y el respaldo de cada noche existe.
- [ ] Si fue el primer despliegue: marca en tu calendario la prueba de restauración mensual y la renovación del dominio.
