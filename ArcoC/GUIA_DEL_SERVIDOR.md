# Guía de operación del servidor

El día a día de C-Arm Master en producción: actualizar la plataforma, publicar contenido, revisar errores y respaldos, y el día de una actualización importante.

**El montaje de un servidor nuevo** (del servidor recién contratado a recibir estudiantes) está en [`docs/GUIA_DE_MONTAJE.md`](docs/GUIA_DE_MONTAJE.md). Esta guía supone que ya se hizo.

Los comandos van en el servidor, como root, en `/opt/carm/elearning-api/ArcoC`. `$C` es el comando de Docker Compose de la plataforma que el paso 8 del montaje deja en `~/.bashrc`:

```bash
C="docker compose -f /opt/carm/elearning-api/ArcoC/docker-compose.prod.yml --env-file /opt/carm/elearning-api/ArcoC/.env.production"
```

---

## 1. Reglas que no se rompen

* **Una sola instancia del backend.** Nunca `--scale backend=2`: la supervisión del examen vive en memoria.
* **Reinicia o actualiza cuando no haya exámenes en curso.** Un corte de más de 60 s deja los intentos abiertos sin poder calificarse. La sección 6 dice cómo comprobarlo.
* **No cambies `BIOMETRIC_ENCRYPTION_KEY` ni `INTEGRITY_SIGNING_KEY`.**
* **Nunca `$C down -v`:** borra la base de datos y los certificados. Para detener la plataforma basta `$C down`.
* **Un cambio en `.env.production` se aplica con `$C up -d`**, no con `$C restart`, que no relee el archivo.

## 2. Estado de la plataforma

```bash
$C ps                                        # los 4 servicios en running; postgres y backend en healthy
./deploy/revisar-servidor.sh despues         # revisión completa: servicios, base, correo, certificado, respaldos
$C exec backend wget -qO- localhost:5000/health
```

`/health` dice el motor de la base (`postgresql`), la última migración aplicada (`schemaVersion`) y si el correo sale de verdad (`"mail":"smtp"`).

## 3. Actualizar la plataforma

Después de fusionar cambios en `main` y con el **Ensayo del montaje** de GitHub en verde para ese commit:

```bash
cd /opt/carm/elearning-api/ArcoC
./deploy/backup.sh
git pull
$C up -d --build
$C exec backend wget -qO- localhost:5000/health
```

Las migraciones de la base se aplican solas al arrancar el backend. Para una actualización importante, o la primera después del lanzamiento, sigue la lista de la sección 6.

**Espacio en disco.** Cada actualización deja las imágenes anteriores y la caché de compilación: en el ensayo, unos 4 GB tras una sola actualización. Cuando la plataforma nueva ya funcione, libéralos (no toca la base, los medios ni los respaldos):

```bash
docker image prune -f
docker builder prune -f
docker system df
```

## 4. Publicar contenido nuevo

* **Videos:** prepáralos con `scripts/prepare-module-videos.ps1` en tu equipo, registra `videoSrc` y la duración en el código (DOCUMENTATION.md §5 y §12.5), fusiona ese cambio y actualiza la plataforma. Copia el `.mp4` a `media/videos/moduloN/` en el servidor con `scp`, como en el paso 6 del montaje.
* **Simulador:** tras un build WebGL nuevo, borra `media/webgl/` y copia de nuevo `client/public/webgl` completo. Los archivos de `Build/` llevan el *hash* de su contenido en el nombre: copiar encima dejaría los del build anterior ocupando espacio. Si el build activa minijuegos nuevos (`ready: true` en `simulatorCatalog.js`), actualiza también la plataforma.
* Después, `./deploy/revisar-servidor.sh` comprueba los 15 videos y el simulador, y avisa si quedaron archivos de un build anterior.

## 5. Registros, errores y respaldos

El backend escribe su registro en JSON. Docker antepone a cada línea el nombre del servicio (`backend-1  | `), así que para filtrarlo con `jq` hace falta `--no-log-prefix`:

```bash
$C logs -f backend                                                                         # en vivo
$C logs --no-log-prefix --since 1h backend | grep '^{' | jq -c 'select(.level == "error")'   # errores de la última hora
$C logs --no-log-prefix backend | grep '^{' | jq -c 'select(.requestId == "<código>")'       # el código que reporta un usuario
$C exec caddy tail -f /data/logs/access.log                                                # accesos (con IP; se conservan 30 días)
```

**Correos:** el panel → **✉️ Bitácora de Correos** muestra cada correo y, si falló, el motivo.

**Respaldos:**
- [ ] Cada mes, la **prueba de restauración**: `./deploy/restore-test.sh` debe terminar en «Restauración correcta».
- [ ] La **copia fuera del servidor** sigue corriendo (paso 10 del montaje).
- [ ] Tras publicar contenido nuevo, una copia de `media/`.

Cómo restaurar de verdad un respaldo: DOCUMENTATION.md §12.8, «Restaurar de verdad».

**Prueba de carga** (solo en una ventana sin clases), desde tu equipo, en `ArcoC/`:

```powershell
npm run load-test -- --url https://cursos.midominio.com --allow-remote --path /api/health --path /api/legal --concurrency 50 --duration 60
```

Anota p95 y solicitudes por segundo: sirven de referencia para comparar después de cada actualización.

---

## 6. El día del despliegue

Esta lista vale para cada actualización importante.

### Una semana antes
- [ ] **Elige la ventana:** un día y hora sin exámenes programados ni clases (revisa en el panel las promociones abiertas y los exámenes por videollamada programados). Reserva 2 horas, aunque tome menos.
- [ ] **Avisa a las instituciones** con la fecha y la hora, y que durante unos minutos la plataforma puede no responder.
- [ ] **El CI y el Ensayo del montaje de GitHub están en verde** para el commit que vas a desplegar. Anota su identificador (`git log -1 --format=%h`).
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
5. **Comprueba desde el servidor:** `./deploy/revisar-servidor.sh despues`, sin fallas.
6. **Comprueba desde tu equipo:** `npm run verify:deploy -- --url https://cursos.midominio.com`, sin fallas.
7. **Prueba con una persona de verdad:** entra como administrador; con el estudiante de prueba, abre un video y un minijuego. Revisa que en el registro no haya errores: `$C logs --no-log-prefix --since 15m backend | grep '^{' | jq -c 'select(.level == "error")'`.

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
