# Guía de montaje: C-Arm Master en un servidor nuevo

Esta guía lleva la plataforma de un servidor recién contratado a recibir estudiantes. Se sigue en orden y cada paso termina con una comprobación. Si una comprobación falla, no sigas: el [anexo A](#anexo-a-si-algo-falla) dice qué hacer.

Todo lo que pide está en esta guía; no hace falta abrir otra documentación. Para el día a día después del montaje (actualizar, publicar contenido, revisar errores) está [`GUIA_DEL_SERVIDOR.md`](../GUIA_DEL_SERVIDOR.md).

> **Esta guía se ensaya sola.** El flujo **Ensayo del montaje** de GitHub (`.github/workflows/ensayo-montaje.yml`) repite estos pasos en dos Ubuntu limpios, uno x86_64 y otro ARM64, cada vez que cambia el código y cada lunes. Monta la plataforma, recorre el curso como un estudiante, prueba los respaldos, reinicia el servidor y actualiza. Antes de empezar, confirma que el último ensayo de `main` está en verde (GitHub → Actions → Ensayo del montaje).

**Tiempo:** unas 2 horas, más la espera del DNS (paso 3) y la subida de los videos (paso 6, unos 730 MB).

**Convenciones:**
- `cursos.midominio.com` es el ejemplo de dominio y `203.0.113.10` el de IP del servidor: cámbialos por los tuyos.
- Los bloques `bash` van en el servidor, como root. Los bloques `powershell` van en tu equipo Windows.

---

## 0. Qué tener listo antes de empezar

| Qué | Detalle |
| :--- | :--- |
| **Servidor** | Ubuntu 24.04 LTS, x86_64 (Intel/AMD) o ARM64: el ensayo prueba los dos. Para el piloto (promociones de 15, hasta 4 a la vez): 2 vCPU, 4 GB de RAM y 50 GB de disco SSD; el detalle y cuándo crecer, en [REQUERIMIENTOS_SERVIDOR.md](REQUERIMIENTOS_SERVIDOR.md). IP pública fija y acceso root por SSH. **Disco cifrado:** la base guarda un dato biométrico (Ley 1581 de 2012); confirma con el proveedor que el disco y sus copias van cifrados, o actívalo al crear el servidor. |
| **Dominio** | Un dominio o subdominio (p. ej. `cursos.midominio.com`) y acceso a su DNS. Sin HTTPS el navegador no deja usar la cámara del examen. |
| **Correo transaccional** | Cuenta en un proveedor de correo (SMTP): servidor, puerto, usuario y contraseña, y el dominio del remitente verificado con sus registros SPF, DKIM y DMARC. |
| **Responsable del tratamiento** | Razón social, NIT, dirección, correo y teléfono de contacto, tal como aparecen en el certificado de existencia y representación legal. |
| **Encargados** | Nombre y país de tres proveedores: el del servidor, el del correo y el de la videollamada. Aparecen en la política de datos. |
| **Administrador** | El correo real de quien administra la plataforma (le llegan el resumen diario y los avisos). |
| **Videos y simulador** | En tu equipo: `C:\Oscar\Aplicativo\elearning-api\ArcoC\client\public\videos\modulo1` … `modulo5` (15 videos) y `client\public\webgl` (el build de producción del simulador), o el paquete del simulador si se hizo aparte ([GUIA_BUILD_MINIJUEGOS.md](GUIA_BUILD_MINIJUEGOS.md)). No están en git. |
| **Gestor de contraseñas** | Para guardar los secretos del paso 5 fuera del servidor. |

**Hazlo con anticipación:** el registro DNS del paso 3 puede tardar horas en propagarse. Créalo en cuanto tengas la IP del servidor, aunque montes otro día.

---

## 1. Entrar al servidor

Desde PowerShell, en tu equipo:

```powershell
ssh root@203.0.113.10
```

Si el proveedor te dio un usuario con `sudo` en lugar de root, entra con ese usuario y ejecuta `sudo -i`: todos los comandos de la guía van como root.

**Llave SSH** (recomendado). Si todavía no tienes una, créala en tu equipo y cópiala al servidor:

```powershell
ssh-keygen -t ed25519
type $env:USERPROFILE\.ssh\id_ed25519.pub | ssh root@203.0.113.10 "mkdir -p ~/.ssh && cat >> ~/.ssh/authorized_keys"
```

Muchos proveedores permiten agregar la llave al crear el servidor; si lo hiciste, no hace falta copiarla.

- [ ] Entras al servidor y el indicador termina en `#` (eres root).

## 2. Preparar el sistema

**Paquetes, actualizaciones automáticas y hora:**

```bash
apt update && apt upgrade -y
apt install -y git curl jq dnsutils cron unattended-upgrades
dpkg-reconfigure -plow unattended-upgrades      # responde «Yes»

timedatectl set-timezone America/Bogota
timedatectl set-ntp true
timedatectl
```

La zona horaria hace que el respaldo programado a las 2:30 corra a las 2:30 de Colombia. El reloj sincronizado importa porque las sesiones vencen y las promociones abren y cierran por fecha.

**Memoria de intercambio (swap).** Compilar la plataforma usa más memoria que tenerla en marcha: en el ensayo, 1 GB por encima de lo normal, con picos que el muestreo puede no ver. Con 4 GB de RAM, crea 4 GB de swap para que una compilación no se corte; con 8 GB o más es opcional:

```bash
free -h                                          # si la fila «Swap» dice 0B, crea el archivo:
fallocate -l 4G /swapfile && chmod 600 /swapfile && mkswap /swapfile && swapon /swapfile
echo '/swapfile none swap sw 0 0' >> /etc/fstab  # para que siga después de reiniciar
```

**Cortafuegos.** Hay dos, y los dos deben dejar pasar SSH, HTTP y HTTPS:

1. **El del panel del proveedor** (algunos lo llaman *firewall*, *security group* o *grupo de seguridad*): permite entrada TCP 22, 80 y 443, y UDP 443.
2. **El del servidor** (ufw). Si tu SSH usa otro puerto distinto de 22, cámbialo en la primera línea antes de activar ufw, o te quedarás afuera:

```bash
ufw allow 22/tcp
ufw allow 80/tcp && ufw allow 443/tcp && ufw allow 443/udp
ufw enable                                       # responde «y»
ufw status
```

**Nada más ocupando los puertos 80 y 443.** Algunos proveedores instalan Apache o Nginx. Si este comando muestra algo, detenlos con la segunda línea:

```bash
ss -ltnp | grep -E ':(80|443) '
systemctl disable --now apache2 nginx 2>/dev/null
```

**Docker** (el script oficial instala Docker Engine y el plugin Compose):

```bash
curl -fsSL https://get.docker.com | sh
docker --version && docker compose version
```

**La salida de correo no está bloqueada.** Algunos proveedores cierran los puertos de correo en cuentas nuevas. Cambia el servidor y el puerto por los de tu proveedor de correo:

```bash
timeout 5 bash -c '</dev/tcp/smtp.proveedor-de-correo.com/587' && echo 'Puerto de correo abierto'
```

Si no dice «Puerto de correo abierto», pide al proveedor del servidor que lo desbloquee antes de seguir.

**SSH solo con llave** (si hiciste la llave del paso 1). Abre **otra** ventana de PowerShell y comprueba que entras sin contraseña. Solo entonces desactiva las contraseñas. El archivo empieza por `00-` para que gane sobre el que dejan algunos proveedores (`50-cloud-init.conf`):

```bash
echo 'PasswordAuthentication no' > /etc/ssh/sshd_config.d/00-solo-llave.conf
systemctl restart ssh
sshd -T | grep -i '^passwordauthentication'     # debe decir «passwordauthentication no»
```

- [ ] `timedatectl` dice `Time zone: America/Bogota` y `System clock synchronized: yes`.
- [ ] `docker compose version` responde.
- [ ] `ufw status` muestra 22, 80 y 443 permitidos.

## 3. Apuntar el dominio

En el DNS del dominio:

1. **Registro A** de `cursos.midominio.com` con la IP del servidor.
2. **Sin registros AAAA ajenos.** Si el dominio tiene un registro AAAA (IPv6) que no es de tu servidor, por ejemplo uno de una página de estacionamiento del registrador, bórralo: Let's Encrypt prefiere IPv6 y el certificado fallaría. Si tu servidor tiene IPv6 propia, puedes crear el AAAA con ella.
3. **Sin redirecciones ni páginas de estacionamiento** del registrador para ese nombre.
4. **CAA:** si el dominio, o el dominio de la institución del que cuelga, tiene registros CAA, uno debe ser `0 issue "letsencrypt.org"`. Si no hay ninguno, no hace falta crearlo.
5. **Correo:** los registros SPF, DKIM y DMARC que indique el proveedor de correo para el dominio del remitente. Sin ellos los correos llegan a spam.

Comprueba desde el servidor:

```bash
dig +short A cursos.midominio.com       # la IP del servidor
dig +short AAAA cursos.midominio.com    # vacío, o la IPv6 del servidor
dig +short CAA midominio.com            # vacío, o una línea con letsencrypt.org
```

- [ ] El registro A devuelve la IP del servidor.

No sigas al paso 8 hasta que el DNS esté bien: Caddy pide el certificado HTTPS en el primer arranque, y Let's Encrypt bloquea por una hora el dominio después de varios intentos fallidos. La revisión del paso 7 comprueba todo esto.

## 4. Traer el código

```bash
mkdir -p /opt/carm && cd /opt/carm
git clone https://github.com/osbaho/elearning-api.git
cd elearning-api/ArcoC
git log -1 --format='%h %cd'
```

El código queda en `/opt/carm/elearning-api/ArcoC`. Los comandos de los pasos siguientes se ejecutan ahí.

- [ ] El identificador que muestra `git log` es el de un commit con el **Ensayo del montaje** en verde.

Si algún día el repositorio pasa a ser privado, usa una *deploy key* de solo lectura (GitHub → Settings → Deploy keys) en lugar de tus credenciales.

## 5. Completar `.env.production`

Este archivo guarda la configuración y los secretos. Créalo a partir de la plantilla, con permisos solo para root:

```bash
cp .env.production.example .env.production
chmod 600 .env.production
```

**Genera los secretos.** El primer comando escribe cuatro, uno por línea: uno para cada una de las cuatro primeras filas de la tabla. El segundo crea la clave de los respaldos en su propio archivo:

```bash
for i in 1 2 3 4; do openssl rand -hex 32; done
openssl rand -hex 32 > /root/.carm-backup-pass && chmod 600 /root/.carm-backup-pass
cat /root/.carm-backup-pass
```

**Copia los cinco valores al gestor de contraseñas ahora**, con su nombre. Usa `openssl rand -hex 32` y no otro formato: una contraseña de la base con `/`, `+` o `@` rompe la conexión con la base de datos.

**Edita el archivo** con `nano .env.production` (guardas con Ctrl+O y Enter, sales con Ctrl+X). Edítalo en el servidor: un archivo editado en Windows y copiado lleva finales de línea que la plataforma no lee bien.

| Variable | Qué poner |
| :--- | :--- |
| `JWT_SECRET` | Secreto 1. Firma las sesiones. |
| `BIOMETRIC_ENCRYPTION_KEY` | Secreto 2. Cifra los vectores faciales. **No se cambia nunca:** sin ella no se leen los vectores guardados. |
| `INTEGRITY_SIGNING_KEY` | Secreto 3. Firma los códigos de las constancias y los sellos de las promociones. **Tampoco se cambia.** |
| `POSTGRES_PASSWORD` | Secreto 4. Contraseña de la base de datos. |
| `APP_DOMAIN` | El dominio del paso 3, sin `https://`: `cursos.midominio.com` |
| `ACME_EMAIL` | Correo de TI que recibe los avisos del certificado HTTPS. |
| `ADMIN_NAME` | Nombre de la cuenta del administrador (ya trae «Coordinación del curso»). |
| `ADMIN_EMAIL` | Correo real del administrador. |
| `ADMIN_PASSWORD` | Contraseña de esa cuenta: 12 caracteres o más, con letras y números. Se usa una vez en el paso 8 y se borra del archivo en el paso 12. Guárdala en el gestor. |
| `SMTP_HOST`, `SMTP_PORT`, `SMTP_USER`, `SMTP_PASS` | Los datos SMTP del proveedor de correo. El puerto suele ser `587`; si el proveedor indica `465`, pon además `SMTP_SECURE=true`. |
| `MAIL_FROM` | Remitente con el dominio verificado: `"C-Arm Master <no-reply@midominio.com>"` |
| `LEGAL_ENTITY_NAME`, `LEGAL_ENTITY_ID`, `LEGAL_ENTITY_ADDRESS`, `LEGAL_CONTACT_EMAIL`, `LEGAL_CONTACT_PHONE` | Los datos del responsable del tratamiento: razón social, `"NIT …"`, dirección, correo y teléfono. Salen en la política de datos, los términos y las constancias. |
| `LEGAL_HOSTING_PROVIDER`, `LEGAL_EMAIL_PROVIDER`, `LEGAL_VIDEOCALL_PROVIDER` | Proveedor y país de cada encargado, p. ej. `"DigitalOcean (Estados Unidos)"`. Salen en la política de datos. |

Lo demás ya viene listo en la plantilla y se deja como está: `POSTGRES_USER`, `POSTGRES_DB`, `APP_TIMEZONE`, `MEDIA_DIR`, `EXAM_LOG_RETENTION_DAYS` (365 días, citado en la política de datos), `BACKUP_DIR`, `BACKUP_KEEP_DAYS` y `BACKUP_PASSPHRASE_FILE`.

**Opcional:** el resumen diario de pendientes sale a las 7 al correo del administrador. Para enviarlo a otros correos o a otra hora, quita el `#` de `ADMIN_DIGEST_EMAILS` (correos separados por comas) o de `ADMIN_DIGEST_HOUR`.

**Reglas del formato:**
- `CLAVE=valor`, sin espacios alrededor del `=`.
- Un valor con espacios va entre comillas dobles: `LEGAL_ENTITY_NAME="Mi Empresa S.A.S."`.
- Un valor que lleve `$` (pasa con algunas contraseñas SMTP) va entre comillas simples: `SMTP_PASS='abc$123'`. Si no, Docker lo toma como una variable y lo cambia.

- [ ] Los cinco secretos están en el gestor de contraseñas, junto con `ADMIN_PASSWORD`.

## 6. Subir los videos y el simulador

Los videos y el simulador no van en git: se copian desde tu equipo a la carpeta `media/` del servidor. En PowerShell, en tu equipo:

```powershell
cd C:\Oscar\Aplicativo\elearning-api\ArcoC
ssh root@203.0.113.10 "mkdir -p /opt/carm/elearning-api/ArcoC/media/videos"
scp -r client\public\videos\modulo1 client\public\videos\modulo2 client\public\videos\modulo3 client\public\videos\modulo4 client\public\videos\modulo5 root@203.0.113.10:/opt/carm/elearning-api/ArcoC/media/videos/
scp -r client\public\webgl root@203.0.113.10:/opt/carm/elearning-api/ArcoC/media/
```

Son unos 730 MB. Con una subida de 10 Mbps tarda unos 10 minutos.

- **Solo el build de producción** del simulador: `client\public\webgl`. Nunca el de desarrollo (`Simulador_ArcoEnC_M01\Builds\WebGL-Dev`), que trae atajos para las pruebas automáticas.
- **Si el build del simulador se hizo aparte** (en otro equipo, como un paquete `simulador-<fecha>-<commit>.tar.gz`), no uses el último `scp`: sigue la parte C de [GUIA_BUILD_MINIJUEGOS.md](GUIA_BUILD_MINIJUEGOS.md), que comprueba que el paquete llegó entero y que el build va con esta versión de la plataforma.
- **Copia con `scp`**, que no modifica los archivos. No los pases por otros programas que puedan convertirlos.
- No hace falta copiar `client\public\videos\placeholder.mp4`.

En el servidor debe quedar así:

```
/opt/carm/elearning-api/ArcoC/media/
├── videos/
│   ├── modulo1/   M01_V01_SER.mp4, M01_V02_Fisica.mp4, M01_V03_Geometria.mp4
│   ├── modulo2/   … (3 videos por módulo)
│   ├── modulo3/
│   ├── modulo4/
│   └── modulo5/
└── webgl/         index.html y Build/ (4 archivos)
```

La revisión del paso 7 comprueba que estén los 15 videos y que el simulador sea el build de producción completo.

## 7. Revisión previa

En el servidor:

```bash
cd /opt/carm/elearning-api/ArcoC
./deploy/revisar-servidor.sh
```

Revisa el sistema (Docker, memoria, disco, hora y puertos), `.env.production` (valores de ejemplo, secretos, formato y permisos), el DNS (A, AAAA y CAA) y los medios (los 15 videos y el simulador). Solo lee: no cambia nada.

Cada línea sale con ✅ (bien), ⚠️ (aviso: revísalo, pero no impide seguir) o ❌ (falla). Cada falla dice cómo corregirla. Corrige y vuelve a ejecutarla hasta que termine en «Sin fallas».

- [ ] La revisión termina en «Sin fallas».

## 8. Primer arranque

Guarda el comando de Docker Compose de la plataforma en la variable `C`. Así queda definida también en las próximas sesiones:

```bash
echo 'C="docker compose -f /opt/carm/elearning-api/ArcoC/docker-compose.prod.yml --env-file /opt/carm/elearning-api/ArcoC/.env.production"' >> ~/.bashrc
source ~/.bashrc
```

Arranca la plataforma. La primera vez compila todo y tarda entre 5 y 15 minutos:

```bash
$C up -d --build
$C ps
```

`$C ps` debe mostrar los 4 servicios (`caddy`, `postgres`, `backend` y `frontend`) en `running`, y `postgres` y `backend` en `healthy`. El backend tarda unos segundos en quedar `healthy`: si dice `starting`, espera y repite `$C ps`.

Crea la cuenta del administrador y carga el banco oficial de 50 preguntas del examen:

```bash
$C exec backend node server/scripts/seed.js
$C exec backend node server/scripts/seed_50_questions.js
```

`seed_50_questions.js` reemplaza todas las preguntas del examen: úsalo solo en este primer arranque, nunca con estudiantes presentando el examen.

Las migraciones de la base se aplican solas al arrancar el backend. Caddy pide el certificado HTTPS en el primer minuto.

- [ ] Los 4 servicios están en `running`, y `postgres` y `backend` en `healthy`.
- [ ] `seed.js` respondió «✅ Admin created with email: …» con el correo de `ADMIN_EMAIL`.

## 9. Comprobar

**En el servidor**, la revisión con la plataforma arrancada (servicios, base, migraciones, correo, preguntas, administrador, certificado y respuesta por HTTPS):

```bash
./deploy/revisar-servidor.sh despues
```

Los avisos sobre respaldos y el cron son normales en este punto: se resuelven en el paso 10.

**En tu equipo**, la verificación desde internet: certificado, redirección a HTTPS, cabeceras de seguridad, que el curso, los videos, el simulador y el panel estén cerrados sin sesión, y que los documentos legales no tengan datos pendientes. Solo lee: no inicia sesión ni crea nada.

```powershell
cd C:\Oscar\Aplicativo\elearning-api\ArcoC
npm run verify:deploy -- --url https://cursos.midominio.com
```

Mientras los documentos legales sigan en borrador (falta la revisión del abogado), sale un aviso ⚠️; no es una falla.

**En el navegador**, en `https://cursos.midominio.com`:

- [ ] El candado de HTTPS aparece sin advertencias.
- [ ] Entras con `ADMIN_EMAIL` y `ADMIN_PASSWORD`, y la tarjeta **🚀 Preparación del lanzamiento** muestra en verde los videos, los minijuegos, el banco de preguntas y la configuración del servidor. Los documentos legales siguen pendientes hasta la revisión del abogado.
- [ ] Matricula un estudiante con un correo tuyo y marca **🧪 Estudiante de prueba**. El correo de bienvenida llega (revisa también spam) y su enlace abre `https://cursos.midominio.com`.
- [ ] Con ese estudiante: activa la cuenta, haz el registro facial con la cámara, abre un video (se adelanta y se retoma), juega el minijuego del módulo 1 y abre una lectura en PDF.
- [ ] En una ventana privada, sin sesión, la dirección de un video (`https://cursos.midominio.com/videos/modulo1/M01_V01_SER.mp4`) te lleva a la página de inicio de sesión.
- [ ] `/privacidad` muestra los datos del responsable y los tres encargados, sin «[pendiente: …]».

## 10. Respaldos

Cada respaldo es un volcado cifrado de la base con la clave del paso 5. Haz el primero a mano y comprueba que se puede restaurar:

```bash
./deploy/backup.sh          # crea backups/carm-AAAAMMDD-HHMMSS.dump.enc
./deploy/restore-test.sh    # lo carga en una base temporal y muestra lo que contiene
```

`restore-test.sh` debe terminar en «Restauración correcta» y mostrar las 50 preguntas del examen.

**Respaldo diario a las 2:30.** Abre el cron con `crontab -e` (la primera vez pide un editor: elige `nano`), pega esta línea al final y guarda:

```
30 2 * * * /opt/carm/elearning-api/ArcoC/deploy/backup.sh >> /opt/carm/elearning-api/ArcoC/backups/backup.log 2>&1
```

Cada respaldo se conserva 14 días (`BACKUP_KEEP_DAYS`).

- [ ] `crontab -l` muestra la línea.
- [ ] Al día siguiente, `tail -n 1 backups/backup.log` dice «Respaldo listo».

**Copia fuera del servidor.** Un respaldo que vive solo en el servidor se pierde con el servidor. Programa una copia diaria de `backups/` a otro lugar, como el almacenamiento de objetos del proveedor u otro servidor; el destino depende del proveedor. Guarda también una copia de `media/` cada vez que publiques contenido nuevo, o conserva los originales en tu equipo.

## 11. Monitor de disponibilidad

Configura un servicio externo con plan gratuito, como UptimeRobot o Better Stack, para que te avise si la plataforma deja de responder:

- **Qué revisa:** `https://cursos.midominio.com/api/health`, de tipo «palabra clave» (*keyword*): que la respuesta contenga `healthy`. Así avisa también si responde otra cosa, como una página de error.
- **Cada cuánto:** lo que permita el plan gratuito (suele ser cada 5 minutos).
- **A quién avisa:** al correo del administrador y, si se puede, a un segundo contacto.
- **Certificado:** si el servicio lo ofrece, que avise cuando falten 14 días para que venza. Caddy lo renueva solo; el aviso es por si algo falla.

**Opcional, para los respaldos:** un servicio de «cron que debe reportarse», como Healthchecks.io con plan gratuito, avisa si el respaldo diario no corrió. Agrega al final de la línea del cron `&& curl -fsS -m 10 --retry 3 <la URL que te da el servicio>`.

## 12. Cierre

**Borra la contraseña del administrador del servidor.** La cuenta ya existe; la contraseña queda solo en el gestor. En `nano .env.production` deja la línea vacía, `ADMIN_PASSWORD=`, y aplica el cambio:

```bash
$C up -d
./deploy/revisar-servidor.sh despues
```

`$C up -d` recrea el backend con la configuración nueva. `$C restart` no basta: reinicia los contenedores sin releer `.env.production`.

**Lista final antes de abrir a estudiantes:**

- [ ] `./deploy/revisar-servidor.sh despues` termina sin fallas y sin avisos.
- [ ] `npm run verify:deploy -- --url https://cursos.midominio.com` termina sin fallas.
- [ ] La tarjeta **🚀 Preparación del lanzamiento** está toda en verde, incluidos los documentos legales revisados por el abogado.
- [ ] El estudiante de prueba completó el curso, presentó el examen con la cámara y descargó su constancia. Su constancia sale marcada como de prueba y su código no se valida en la página pública: es lo esperado.
- [ ] Los correos llegan a la bandeja de entrada de Gmail y de Outlook, no a spam.
- [ ] Hay **un segundo administrador** activo (panel → 🛡️ Administradores), por si tu cuenta tiene un problema.
- [ ] Hay respaldo diario, una copia fuera del servidor y una restauración probada.
- [ ] Los secretos, la clave de los respaldos y `ADMIN_PASSWORD` están en el gestor de contraseñas.
- [ ] El monitor de disponibilidad está activo.

Desde aquí, el día a día sigue en [`GUIA_DEL_SERVIDOR.md`](../GUIA_DEL_SERVIDOR.md).

---

## Anexo A. Si algo falla

| Qué pasa | Qué hacer |
| :--- | :--- |
| La revisión dice que los puertos 80/443 están ocupados | Otro programa los usa (Apache o Nginx del proveedor): `systemctl disable --now apache2 nginx` y repite la revisión. |
| Un servicio no queda en `running` o se reinicia una y otra vez | Mira su registro: `$C logs --tail 50 backend` (o `caddy`, `frontend`, `postgres`). El backend dice ahí qué falta de `.env.production`. |
| La compilación se corta con `Killed` o *out of memory* | Falta memoria: crea el swap del paso 2 y repite `$C up -d --build`. |
| No hay certificado HTTPS | `$C logs caddy \| grep -i error`. Casi siempre es el DNS (registro A, AAAA ajeno o CAA, paso 3) o el cortafuegos del proveedor (paso 2). Corrígelo y ejecuta `$C restart caddy`. Si Let's Encrypt dice *too many failed authorizations*, espera una hora antes de reintentar. |
| `/health` dice `"mail":"log"` | Falta `SMTP_HOST` en `.env.production`. Corrígelo y aplica con `$C up -d`. |
| No llegan los correos | Panel → **✉️ Bitácora de Correos**: cada correo fallido dice el motivo. Revisa `SMTP_*` y la prueba del puerto de correo del paso 2. Si llegan a spam, faltan SPF, DKIM o DMARC (paso 3). |
| Cambiaste `.env.production` y no pasa nada | Aplica con `$C up -d` (no con `restart`). |
| Un video no carga | `./deploy/revisar-servidor.sh` dice qué video falta. Los nombres deben ser exactamente los de `client\public\videos`. |
| El simulador no carga | Que sea el build de producción completo: borra `media/webgl` en el servidor y cópialo otra vez (paso 6). En el navegador, recarga con Ctrl+F5. |
| `up: command not found` (o `logs:`, `exec:`…), o `$C ps` muestra procesos del sistema en vez de los 4 servicios | La variable `C` no está definida en esta sesión: `source ~/.bashrc` (paso 8). |
| `./deploy/...: Permission denied` | `chmod +x deploy/*.sh` y vuelve a intentarlo. |

## Anexo B. Lo que no se hace nunca

- **`$C down -v`**: borra la base de datos y los certificados (los volúmenes). Para detener la plataforma basta `$C down`, sin `-v`.
- **Cambiar `BIOMETRIC_ENCRYPTION_KEY` o `INTEGRITY_SIGNING_KEY`** después del montaje: los vectores faciales y los sellos ya emitidos dejan de leerse.
- **Más de una instancia del backend** (`--scale backend=2`): la supervisión del examen vive en la memoria de un solo proceso.
- **`seed_50_questions.js` con la plataforma en uso**: reemplaza todas las preguntas del examen.
- **Subir el build de desarrollo del simulador** o editar `.env.production` en Windows.
- **Reiniciar o actualizar con exámenes en curso**: un corte de más de 60 segundos deja los intentos abiertos sin poder calificarse. La guía de operación explica cómo comprobarlo antes.
