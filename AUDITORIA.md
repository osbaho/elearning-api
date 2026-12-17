# Auditoría técnica — C-Arm Master (elearning-api)

**Fecha:** 2026-11-30 · **Alcance:** todo el monorepo (`ArcoC/` y `Simulador_ArcoEnC_M01/`) en la rama principal (commit `d3ba9ee`).

**Método:**
- Lectura del código del backend, en especial autenticación, examen, simulador, progreso, administración, base de datos, cifrado y certificados.
- Revisión del cliente Next.js (proxy de sesión, proctoring y puente con Unity), del despliegue (Docker, Caddy, CI) y del proyecto Unity.
- Comprobaciones en vivo contra el backend levantado con SQLite: `npm audit`, lint del cliente y 5 archivos de la suite E2E (seguridad, payloads, integridad del examen, estructura del curso y flujo del examen): **24 de 24 pruebas aprobadas**.

Los hallazgos marcados **[verificado]** se reprodujeron con solicitudes reales a la API.

> **Estado de las correcciones (2026-11-30):** S-01 (con un límite conocido), S-02, S-03, S-04 y A-04 quedaron corregidos en la rama `claude/gallant-lovelace-sblatb`. El detalle está en cada hallazgo («✅ Corregido») y en `ArcoC/DOCUMENTATION.md` (secciones 7, 8, 11 y 13). Las pruebas están en `ArcoC/tests/e2e/44-audit-launch-fixes.test.js`. El resto de los hallazgos sigue abierto.
>
> **Estado al 2026-12-11:** todos los hallazgos de la sección 3 están cerrados.
> - **Corregidos:** S-02 a S-12, A-02 a A-04, Q-02 y Q-04. S-01 tiene un límite conocido (ver el hallazgo).
> - **Aceptado o documentado:** S-13 es un riesgo aceptado y A-01 queda documentado: una sola instancia.
> - **En parte:** Q-01 y Q-03.
> - **Contexto que cambió desde esta auditoría:** los 15 minijuegos se rehicieron en un simulador 2D nuevo, con una sola escena (`ArcoC/docs/rediseno_minijuegos.md`). El 2026-12-11 se hizo una pasada de deuda técnica sobre la API, el cliente y Unity (`ArcoC/DOCUMENTATION.md` §2.2 y §15.3.12).
> - **Tablas desactualizadas:** las cifras de §1.2 y §1.4 son del 2026-11-30. Las filas del simulador, los minijuegos y las pruebas dicen qué cambió.
>
> **Despliegue (2026-11-30):**
> - La migración 15 exime de la supervisión registrada a los intentos que estaban abiertos al actualizar (los abrió la versión anterior) y les da 30 min desde ese momento. Así se puede desplegar aunque haya exámenes en curso.
> - La suite E2E habilita sola los endpoints de prueba en el backend que levanta, así que `.env.example` los deja apagados (`ENABLE_TEST_ENDPOINTS=0`), seguro para copiar a producción.

---

## 1. Contexto del proyecto

### 1.1 Qué es
**C-Arm Master** es una plataforma web de capacitación médica sobre el **manejo del Arco en C (fluoroscopía intraoperatoria) y la protección radiológica**. Está pensada para el mercado colombiano: Ley 1581 de 2012, auditorías IES / MinEducación y fechas en `America/Bogota`. Combina:

- **Curso secuencial:** 5 módulos y 30 pasos obligatorios. Cada módulo intercala 3 videos y 3 minijuegos (`mX_v1 → mX_s1 → … → mX_s3`). La fuente única es `server/config/curriculum.js`.
- **Simulador Unity WebGL:** se embebe en un iframe y reporta cada fase con `postMessage` a la página. La página envía el resultado a la API, que decide los **Puntos de Reserva** (10/5/0 por fase, tope de 50 por minijuego y de 500 en total).
- **Examen final de certificación:** 10 preguntas por intento tomadas de un banco de 50, nota mínima del 90 % y 3 intentos (más los que conceda el admin). Tiene un comodín 50/50 que cuesta 100 puntos.
- **Proctoring biométrico:** reconocimiento facial en el navegador (`@vladmandic/face-api`) con latidos por Socket.IO. El servidor suspende el examen si se pierde la señal o si no coincide la identidad.
- **Certificado PDF** con código `CARM-XXXXXXXXXXXX`, QR y verificación pública (`GET /api/verify/:code`).
- **Panel de administración (IES):**
  - promociones con ventanas de acceso, matrícula individual o por CSV, activación por enlace de un solo uso;
  - seguimiento del avance, bandeja de alertas y correos de refuerzo, casos de soporte, reintentos auditados y estudiantes de prueba;
  - acta colectiva en PDF, sellado de promoción, CSV de auditoría y bitácora de acciones.
- **Cumplimiento legal:** política de datos, términos y autorización del dato biométrico, todos versionados, con registro de la aceptación (`data_consents`) y revocación.

### 1.2 Stack y tamaño

| Capa | Tecnología | Tamaño aprox. |
| :--- | :--- | :--- |
| Backend | Node (ESM), Express 4, Socket.IO 4, JWT, bcryptjs, helmet, express-rate-limit, PDFKit, nodemailer | ~10 000 líneas (`server.js` + `server/`) |
| Persistencia | PostgreSQL 16 (`pg`) en producción · SQLite en memoria con `sql.js` en desarrollo y pruebas · 13 migraciones versionadas | — |
| Frontend | Next.js 16.4 (App Router, salida *standalone*), React 19.2, SWR, driver.js, face-api | ~8 900 líneas (`client/src`) |
| Simulador | Unity 6000.6 (URP, Input System, Cinemachine, glTFast, UniTask), 5 escenas, puente `.jslib` (SCORM 2004 y `postMessage`). **Hoy:** una sola escena 2D (`Simulador`, uGUI + TextMeshPro) para los 15 minijuegos, sin Cinemachine, glTFast ni UniTask. El puente es `PuentePlataforma` + `ArcoEnC_Plataforma.jslib`, solo con `postMessage`: el camino SCORM se retiró el 2026-12-11 | ~13 900 líneas de C# |
| Pruebas | Playwright E2E: 43 archivos y 167 casos, sobre SQLite y PostgreSQL en CI. **Hoy (2026-12-11):** 59 archivos y 239 casos E2E en ambos motores, más 78 pruebas unitarias de Node (16 archivos) y 59 pruebas EditMode del simulador | ~6 400 líneas (hoy ~10 300: 8 800 E2E, 1 100 unitarias y 360 de ayudas) |
| Infra | Docker (backend y frontend en Node 26 Alpine), `docker-compose.prod.yml` con Caddy (HTTPS automático y `forward_auth` para los medios), scripts de respaldo y restauración, GitHub Actions | — |
| Docs | `ArcoC/DOCUMENTATION.md` (1 712 líneas), guiones de video por módulo y justificación comercial | — |

Historia: 72 commits entre el 2026-11-23 y el 2026-11-30, organizados por fases (Fase 3 a Fase 7) en ramas `feature/*` fusionadas a `main`.

### 1.3 Arquitectura

```
Navegador ──HTTPS──► Caddy ─┬─ /api/*, /socket.io/* ─► backend Express :5000 ─► PostgreSQL
                            ├─ /videos/*, /webgl/*  ─► forward_auth /internal/media-access → archivos en MEDIA_DIR
                            └─ resto                ─► frontend Next.js :3000 (proxy.js valida el JWT de la cookie)
iframe Unity ──postMessage──► SimulatorView ──fetch──► /api/simulator/attempts/:id/result
```

- **Sesión:** JWT de 12 h en la cookie `token` (HttpOnly, SameSite=Lax y Secure en producción). En cada solicitud se valida contra la base que la cuenta exista, esté activa y tenga la misma `token_version`. El rol se lee de la base, no del token.
- **Reglas de negocio centralizadas** en `server/config/` (`examRules.js`, `reservePoints.js`, `curriculum.js` y `simulatorCatalog.js`).
- **Endurecimiento según el entorno:** varias defensas solo rigen con `NODE_ENV=production`:
  - malla completa para presentar el examen;
  - tiempo mínimo de visualización de los videos;
  - duración mínima de las partidas;
  - desactivación de `/api/test-reset` y `/api/add-points`;
  - límites de solicitudes estrictos.

### 1.4 Estado actual (preparación del lanzamiento)
Esto es lo que reporta el propio sistema (`GET /api/admin/launch-readiness`) con una base recién sembrada:

| Verificación | Estado |
| :--- | :--- |
| Videos del curso | **3 de 15** publicados (solo el módulo 1). **Actualización:** **11 de 15** desde el PR #19 (módulos 1–3 y los videos 1 y 2 del módulo 4); faltan `m4_v3` y los 3 del módulo 5 |
| Minijuegos en el simulador | **3 de 15** con `ready: true`. Los módulos 2 a 5 tienen código y escenas, pero no están probados ni en el build WebGL. **Actualización:** **15 de 15** con `ready: true` desde el 2026-12-02. Se rehicieron en el simulador nuevo (F0–F6) y el 2026-12-11 se jugaron enteros en el navegador con la plataforma |
| Banco de preguntas | 50 de 50 ✅ |
| Documentos legales | **Borrador** (`2026-11-30-borrador`) sin revisión legal y sin los datos del responsable |
| Configuración del servidor | Depende del `.env.production` (el ejemplo cubre todo lo necesario). Paso a paso en `ArcoC/docs/GUIA_DE_MONTAJE.md` (ensayado en un Ubuntu limpio por el flujo «Ensayo del montaje»); la operación diaria en `ArcoC/GUIA_DEL_SERVIDOR.md` |

> **Bloqueante funcional:** en producción, un minijuego con `ready: false` no admite partidas. Ningún estudiante puede completar los 30 pasos y, por lo tanto, nadie puede presentar el examen ni certificarse hasta publicar los 12 minijuegos y los 12 videos restantes (`simulatorCatalog.js:67-72`, `exam.js:47-56`). Con los videos de los módulos 2 a 4 quedan 4 videos pendientes; los videos sin publicar no bloquean el avance (muestran un placeholder), pero sí la preparación del lanzamiento.

---

## 2. Resumen ejecutivo

El proyecto está **bien estructurado y por encima del promedio en seguridad básica**:
- consultas parametrizadas en todo el código;
- DTO explícitos;
- tokens de un solo uso guardados como hash;
- cifrado AES-256-GCM del vector facial;
- CORS estricto, helmet y límites de tamaño del cuerpo;
- migraciones versionadas;
- sesiones revocables por `token_version`;
- bitácora de acciones del admin;
- pruebas E2E amplias en dos motores de base de datos;
- `npm audit` sin vulnerabilidades y lint sin errores.

Los riesgos principales no son de inyección sino de **integridad académica y de configuración**:

1. **El proctoring biométrico se puede evadir por completo**, porque el servidor confía en lo que declara el navegador. El examen se puede presentar sin abrir ninguna sesión de supervisión. **[verificado]**
2. **La seguridad de producción depende de una sola variable** (`NODE_ENV`). Si falta, queda expuesto un endpoint que, sin credenciales, cambia la contraseña del admin.
3. **El CSV de auditoría permite inyección de fórmulas** con datos que escribe el propio estudiante. **[verificado]**
4. **Contenido incompleto para el lanzamiento:** faltan 12 minijuegos, 12 videos y la revisión legal.

### Tabla de hallazgos

| ID | Severidad | Hallazgo |
| :--- | :--- | :--- |
| S-01 | 🔴 Alta | El proctoring confía en el cliente: se puede presentar el examen sin supervisión **[verificado]** |
| S-02 | 🔴 Alta (si hay un error de configuración) | `/api/test-reset` sin autenticación cuando `NODE_ENV ≠ production`: toma de la cuenta del admin |
| S-03 | 🟠 Media | Inyección de fórmulas en el CSV de auditoría IES **[verificado]** |
| S-04 | 🟠 Media | El examen no tiene límite de tiempo en el servidor |
| S-05 | 🟠 Media | El cierre de sesión no revoca el JWT; además, el token viaja en el cuerpo del login y se acepta como `Bearer` **[verificado]** |
| S-06 | 🟠 Media | El comodín 50/50 cobra varias veces sobre la misma pregunta **[verificado]**, y en PostgreSQL puede dejar el saldo en negativo por una carrera |
| S-07 | 🟡 Baja | El sello de la promoción no se puede verificar (lleva `Date.now()` en el hash) |
| S-08 | 🟡 Baja | El código del certificado es un SHA-256 truncado y no un HMAC (la documentación dice HMAC) |
| S-09 | 🟡 Baja | Clave de cifrado biométrico de respaldo fija y derivada de `JWT_SECRET` |
| S-10 | 🟡 Baja | `/internal/media-access` y `proxy.js` solo verifican la firma del JWT, no si la sesión fue revocada |
| S-11 | 🟡 Baja | Los registros guardan los correos de los intentos de login fallidos (dato personal) |
| S-12 | 🟡 Baja | `/health` público expone el entorno, el motor, la versión del esquema y el modo del correo |
| S-13 | ⚪ Info | Los puntos del simulador los declara el cliente (riesgo aceptado y acotado por los topes) |
| A-01 | 🟠 Media | El estado del proctoring vive en memoria: no escala a varias instancias y un reinicio lo pierde |
| A-02 | 🟠 Media | SQLite con `sql.js`: la base entera se reescribe en cada guardado y el modelo de transacciones es frágil |
| A-03 | 🟡 Baja | El límite global de 200 solicitudes por 15 min y por estudiante es justo para el uso real |
| A-04 | 🟡 Baja | `submit-exam` valida el intento fuera de la transacción (doble envío concurrente) |
| Q-01 | 🟡 Baja | Imágenes duplicadas (12 MB × 2) y capturas de pantalla dentro del repositorio |
| Q-02 | 🟡 Baja | Dependencias de Unity desde Git sin una versión fijada (builds no reproducibles) |
| Q-03 | 🟡 Baja | La documentación no coincide con el código en varios puntos y tiene enlaces `file:///c:/…` rotos |
| Q-04 | ⚪ Info | Pocas pruebas unitarias: casi toda la cobertura es E2E (lenta) |

---

## 3. Hallazgos detallados

### S-01 🔴 El proctoring confía en el cliente: se puede presentar el examen sin supervisión [verificado]
**✅ Corregido (parcialmente: ver el límite conocido):**
- Cada latido con rostro se registra en el intento (`exam_attempts.proctoring_*`, migración 14, `server/services/proctoring.js`).
- `/submit-exam` solo califica con latidos desde el inicio hasta el envío y sin huecos de más de 60 s. Si no, responde `409 PROCTORING_MISSING` o `PROCTORING_GAP`, deja el intento `unsupervised` y registra la incidencia.
- Emitir `end_exam` ya no sirve para evadir la supervisión.
- La calificación revisa el intento dentro de una transacción con bloqueo (esto también resuelve A-04).
- **Comparación de identidad en el servidor (2026-12-01):** el navegador ya no recibe el vector facial registrado (`GET /api/student/descriptor` se retiró) ni decide si coincide. Envía en cada latido el vector del cuadro actual y el servidor lo compara con el registrado (`evaluateHeartbeat` en `server/services/proctoring.js`, umbral 0,6). Declarar `isMatch: true` ya no sirve.
- **Límite que queda:** un cliente modificado podría enviar un vector fabricado a partir de una foto del estudiante. Cerrarlo del todo exigiría instantáneas revisables por una persona (recomendación 3), que guardarían fotos: se descartó por ahora para no tratar más datos sensibles.

**Dónde:**
- `server.js:314-359`: el monitor en memoria y los eventos `start_exam`, `proctoring_heartbeat` y `end_exam`.
- `server/routes/exam.js:220` (`/submit-exam`) y `exam.js:356` (`/start-exam`).
- `client/src/hooks/useProctoring.js:287`: la comparación facial se hace en el navegador.

**Problema:** toda la supervisión depende de que el navegador colabore:
- La sesión de supervisión solo existe si el cliente emite `start_exam` por el socket. `/start-exam` y `/submit-exam` **no comprueban** que haya una sesión de proctoring activa.
- `faceDetected` e `isMatch` los calcula y los **declara el cliente**. Con `isMatch: null` el servidor ni siquiera evalúa la identidad.
- El cliente puede emitir `end_exam` en cualquier momento y el monitor deja de vigilar.
- El descriptor facial de referencia se entrega al navegador (`GET /api/student/descriptor`), así que la comparación también es manipulable.

**Prueba:** un estudiante con la malla completa ejecutó `POST /api/start-exam`, `GET /api/questions` y `POST /api/submit-exam` solo con `curl`, sin abrir ningún socket. El examen se calificó (`{"success":true,"score":30,...}`) y no se registró ninguna incidencia.

**Impacto:** el certificado, que se presenta como «supervisado biométricamente» ante IES y MinEducación, no prueba la identidad de quien presentó el examen. Es el riesgo de mayor peso reputacional y legal.

**Recomendación (en orden de esfuerzo):**
1. Exigir en el servidor una sesión de proctoring viva para calificar:
   - registrar en `exam_attempts` el primer latido y el último;
   - rechazar `/submit-exam` si el intento no tuvo latidos continuos (por ejemplo, ningún hueco mayor de 30 s entre `started_at` y el envío);
   - `end_exam` solo debe cerrar la supervisión una vez enviado el examen.
2. Enlazar el socket al intento: `start_exam` debe validar que exista un `exam_attempts.in_progress` del estudiante y guardar el `attemptId`.
3. Tomar instantáneas periódicas que se suban al servidor, para revisión humana o comparación en el servidor. Así hay evidencia auditable aunque la detección siga en el cliente.
4. Mientras tanto, describir el alcance real en la documentación y en los textos para las IES («supervisión asistida en el navegador»).

### S-02 🔴 `/api/test-reset` sin autenticación si `NODE_ENV` no es `production`
**✅ Corregido:**
- `server/config/testEndpoints.js`: los endpoints de prueba solo existen con `ENABLE_TEST_ENDPOINTS=1`, fuera de producción y con un `TEST_RESET_SECRET` de 16 o más caracteres.
- `test-reset` exige siempre el header `x-test-secret`, comparado en tiempo constante; ya no se acepta en el cuerpo.
- Saltarse los límites de solicitudes exige el mismo secreto.
- `/api/add-points` depende de la misma bandera.
- El servidor no arranca con `ENABLE_TEST_ENDPOINTS=1` en producción, sin un secreto suficiente, ni con `APP_PUBLIC_URL` en `https://` sin `NODE_ENV=production`.
- CI y `.env.example` habilitan la bandera para la suite.

**Dónde:** `server.js:171-301`, `server/middleware/rateLimiter.js` y `server/routes/exam.js:91` (`/add-points`).

**Problema:**
- El endpoint existe siempre que `NODE_ENV !== 'production'`.
- Si `TEST_RESET_SECRET` **no está definido o vale `test-reset-secret-local`** (el valor del `.env.example`), no pide ningún secreto (`server.js:175`).
- Con `{"email":"admin@admin.com","password":"…"}` **cambia la contraseña del admin** sin autenticación. También crea estudiantes con el curso completo y el examen aprobado (`pass_exam`), es decir, certificados válidos.
- En el mismo modo, la cabecera `x-test-secret` con el valor por defecto **se salta todos los límites de solicitudes**, y otras defensas también quedan apagadas: la malla completa, el tiempo de los videos y la duración de las partidas.

Los `docker-compose*.yml` fijan `NODE_ENV=production`. Pero un despliegue manual (`npm start` en una VM o en un PaaS) con un `.env` copiado del ejemplo queda totalmente expuesto. La documentación (§11) afirma que el endpoint «se remueve por completo en compilaciones de producción» y que «exige la cabecera»: ninguna de las dos cosas es exacta.

**Recomendación:**
- Invertir la lógica: habilitar el endpoint solo con una bandera explícita (`ENABLE_TEST_ENDPOINTS=1`) **y** un `TEST_RESET_SECRET` obligatorio, comparado con `crypto.timingSafeEqual`.
- Hacer fallar el arranque si `NODE_ENV` no está definido y hay `DATABASE_URL` o `APP_PUBLIC_URL` con `https`.

### S-03 🟠 Inyección de fórmulas en el CSV de auditoría IES [verificado]
**✅ Corregido:**
- `csvCell` (`server/utils/csv.js`) pone comillas a cada celda del CSV de auditoría y un apóstrofo delante de lo que empiece por `= + - @`, tabulador o retorno de carro.
- El onboarding, la matrícula (individual y por CSV), la edición del estudiante y las promociones rechazan esos textos.
- El número de documento solo admite letras, números, espacios, puntos y guiones (3 a 30 caracteres).

**Dónde:** `server/routes/admin.js:380-398` (`GET /api/admin/export-audit`).

**Problema:** los campos que escribe el estudiante en el onboarding (`id_number`, `institution`) y los del admin (nombre y promoción) se exportan entre comillas, pero sin neutralizar `= + - @`, tabulador ni CR. Se probó con `institution: =HYPERLINK("http://x.test","clic")`, que se exportó tal cual. Excel y LibreOffice lo interpretan como fórmula al abrir el archivo.

**Impacto:** el archivo lo abre el personal administrativo de la IES. Permite exfiltrar datos por `HYPERLINK` o ejecutar DDE en configuraciones antiguas.

**Recomendación:**
- Anteponer `'` a toda celda que empiece por `= + - @ \t \r`.
- Validar también en el onboarding: que `id_number` sea alfanumérico y que `institution` no empiece por esos caracteres.

### S-04 🟠 El examen no tiene límite de tiempo en el servidor
**✅ Corregido:**
- Cada intento tiene 30 min (`EXAM_TIME_LIMIT_MINUTES`) y 60 s de margen de red.
- `deadline_at` se guarda en `exam_attempts` (migración 14), lo devuelven `/start-exam` y `/student/me`, y la página muestra la cuenta regresiva.
- Al llegar a cero, la página envía sola el examen si todo está respondido.
- Pasado el límite, `questions`, `use-wildcard` y `submit-exam` responden `409 EXAM_EXPIRED` y el intento queda `expired`.
- Reiniciar no da más tiempo: el intento nuevo hereda la hora límite.

**Dónde:** `exam.js:220-354`.

**Problema:** un intento abierto se puede enviar horas o días después. Con S-01, eso permite investigar las respuestas sin restricción.

**Recomendación:** definir `EXAM_TIME_LIMIT_MINUTES` en `examRules.js`, guardar la fecha de vencimiento al iniciar y rechazar (o marcar como `expired`) el envío posterior. Hay que mostrar la cuenta regresiva en el cliente.

### S-05 🟠 El cierre de sesión no revoca el token, que además viaja en el cuerpo del login [verificado]
**✅ Corregido:**
- El token ya no se devuelve en el cuerpo de `/api/login` ni de `/api/auth/activate`: vive solo en la cookie HttpOnly.
- `/api/logout` incrementa `token_version`, así que el token deja de valer aunque se haya copiado. Cierra también las sesiones de otros dispositivos de la cuenta.
- Las pruebas que usan `Bearer` leen el token de la cookie (`sessionTokenFrom`).
- Prueba: `tests/e2e/45-session-revocation.test.js`.

**Dónde:** `server/routes/auth.js:175` (`res.json({ …, token })`), `auth.js:183` (`/logout`) y `server/middleware/auth.js:34` (acepta `Authorization: Bearer`).

**Problema:**
- `/logout` solo borra la cookie. El mismo JWT siguió respondiendo `200` en `/api/student/me` después de cerrar sesión. Sigue vigente hasta 12 h.
- El token también se devuelve en el JSON del login y de la activación. Así, un XSS puede leerlo aunque la cookie sea HttpOnly.
- La documentación (§11) dice «tokens resguardados exclusivamente en cookies HttpOnly».

**Recomendación:**
- Dejar de devolver `token` en el cuerpo (el cliente ya usa la cookie; `localStorage` solo se limpia por compatibilidad).
- Aceptar `Bearer` solo si hay un caso de uso real.
- En `/logout`, incrementar `token_version` o guardar una lista de `jti` revocados. Lo primero cierra todas las sesiones, algo aceptable para una plataforma de examen.

### S-06 🟠 El comodín 50/50 cobra varias veces y puede dejar saldo negativo
**✅ Corregido:**
- Cada comodín usado queda en el intento (`exam_attempts.wildcards_used`, migración 16). Repetirlo sobre la misma pregunta devuelve las mismas opciones sin cobrar.
- El cobro bloquea la fila del estudiante (`FOR UPDATE` en PostgreSQL) y descuenta solo si el saldo alcanza: varios comodines simultáneos no lo dejan en negativo.
- Los comodines usados se restauran al recargar (`eliminated_options` en `/api/questions`).
- Prueba: `tests/e2e/48-wildcard-idempotent.test.js`, verificada sobre SQLite y PostgreSQL.

**Dónde:** `exam.js:150-217`.

**Problemas:**
1. **[verificado]** Usar el comodín dos veces sobre la misma pregunta cobra 100 puntos cada vez (500 → 400 → 300) y devuelve las mismas opciones. Es una pérdida para el estudiante (por doble clic o reintento de red).
2. En PostgreSQL la lectura del saldo (`SELECT reserve_points`) va sin `FOR UPDATE`. Dos solicitudes simultáneas pueden pasar la comprobación y dejar el saldo en negativo, y no hay un `CHECK (reserve_points >= 0)`.

**Recomendación:**
- Guardar en el intento los comodines usados (por ejemplo, `exam_attempts.wildcards_used` en JSON) y devolver el mismo resultado sin cobrar si se repite.
- Usar `UPDATE … SET reserve_points = reserve_points - ? WHERE id = ? AND reserve_points >= ?` y comprobar las filas afectadas, o `FOR UPDATE` en PostgreSQL.

### S-07 🟡 El sello de la promoción no es verificable
**✅ Corregido:**
- El sello es un HMAC-SHA256 (`server/utils/integrity.js`) sobre el contenido canónico de la promoción y la fecha de cierre guardada.
- `GET /api/admin/cohorts/:cohort/seal/verify` lo recalcula y detecta cualquier cambio posterior al cierre.
- Prueba: `tests/e2e/47-integrity-seal-and-certificate.test.js`.

**Dónde:** `admin.js:465`.

**Problema:** el hash incluye `Date.now()`, que no se guarda. Nadie puede recalcularlo para comprobar que el acta no se alteró, así que el sello solo sirve como identificador.

**Recomendación:**
- Calcular el hash sobre datos canónicos (JSON ordenado de id, nombre, documento, nota y código del certificado, más la promoción y `closed_at` guardado).
- Guardar ese contenido o hacerlo reproducible.
- Firmarlo con HMAC (con una clave del servidor) si se quiere evitar que lo falsifique quien tenga acceso a la base.

### S-08 🟡 El código del certificado no es HMAC
**✅ Corregido:**
- El código es un HMAC-SHA256 con la clave del servidor (`INTEGRITY_SIGNING_KEY` o derivada de `JWT_SECRET`). Los códigos ya emitidos siguen valiendo porque se validan contra la base.
- Se retiró el recorrido O(n) de los certificados sin código en cada consulta pública.

**Dónde:** `server/utils/certificate.js:194`.

**Problema:** el código es `SHA-256(id-email-nota-fecha)` truncado a 48 bits. La verificación busca el código en la base, así que no se puede falsificar desde fuera. Pero el panel muestra «Código HMAC-SHA256» (`admin.js`, criterio STD_CRYPTO_CERT) y la documentación habla de firma. Además, el respaldo de `verifyCertificateCode` recorre todos los certificados antiguos sin código (O(n) por consulta pública).

**Recomendación:**
- Usar `HMAC(CERT_SECRET, …)` o un aleatorio de 128 bits guardado.
- Corregir los textos.
- Migrar una vez los registros sin código y quitar el respaldo.

### S-09 🟡 Clave biométrica de respaldo
**✅ Corregido:** sin clave de respaldo fija. En producción el servidor no arranca sin una `BIOMETRIC_ENCRYPTION_KEY` propia (32+ caracteres, distinta de `JWT_SECRET`): ver `server/config/productionConfig.js`. Además, `crypto.js` no deriva la clave de `JWT_SECRET` en producción. El `docker-compose.yml` local también la exige.

**Dónde:** `server/utils/crypto.js:8`.

**Problema:** sin `BIOMETRIC_ENCRYPTION_KEY`, la clave se deriva de `JWT_SECRET` (rotar el JWT dejaría ilegibles los vectores). Sin ninguna de las dos, usa la cadena fija `fallback-secret-at-least-32-chars-long!`. El compose de producción exige la variable, pero el código debería negarse a cifrar sin ella en producción. Además, `decryptText` acepta texto plano heredado (`[`/`{`) sin avisar.

**Recomendación:**
- Exigir la clave en producción (fallar al arrancar).
- Eliminar el literal.
- Migrar y cifrar los vectores en texto plano que queden.

### S-10 🟡 La validación de los medios no consulta la revocación
**✅ Corregido:**
- `/internal/media-access` verifica la firma y además que la sesión siga vigente (`validateSession`).
- Ese resultado se guarda 30 s por cuenta y versión de sesión, porque un video pide muchos rangos. Cerrar sesión lo borra al instante.
- Desactivar la cuenta o cambiar la contraseña se aplica en a lo sumo 30 s.
- `client/src/proxy.js` (solo en desarrollo) sigue verificando únicamente la firma.

**Dónde:** `server/routes/mediaAccess.js:26` y `client/src/proxy.js`.

**Problema:** solo se verifica la firma y el vencimiento del JWT. Una cuenta desactivada o con la contraseña cambiada sigue descargando videos y el build WebGL hasta 12 h. El código lo explica (rendimiento), pero conviene documentarlo como riesgo aceptado o cachear `validateSession` unos segundos por `id + tv`.

### S-11 🟡 Datos personales en los registros
**✅ Corregido:** el login fallido y el correo simulado registran el correo enmascarado (`maskEmail`, `server/services/logger.js`).

**Dónde:** `auth.js:150`, que registra el correo de cada login fallido, incluidos los intentos de inyección; también el log del correo simulado en `mailer.js:125`.

**Problema:** según la Ley 1581 y el principio de minimización de la propia política, no deberían quedar correos en el registro.

**Recomendación:** registrar un hash o el correo enmascarado (`maskEmail` ya existe).

### S-12 🟡 Divulgación en `/health`
**✅ Corregido:** `/api/health` (público) solo responde `{ status, timestamp }`. El detalle queda en `/health`, fuera de `/api`, que Caddy no publica.

**Problema:** `GET /api/health` es público y devuelve el entorno, el motor de base de datos, `schemaVersion` y si el correo está en modo simulado.

**Recomendación:** dejar `/health` mínimo (`{status}`) y mover el detalle a `/internal/health` o detrás del admin.

### S-13 ⚪ Puntos del simulador declarados por el cliente (riesgo aceptado)
**Problema:** el resultado de cada fase lo envía la página. Con `curl` se pueden obtener los puntos máximos.

**Por qué es aceptable:** está documentado y acotado por:
- el tope de 50 por minijuego y de 500 en total;
- la duración mínima de 30 s en producción;
- la coherencia de fase y tiempo;
- la idempotencia.

El peor caso son 5 comodines (de 10 preguntas), lo que **no basta para aprobar** sin conocimiento. Se recomienda mantener el riesgo documentado.

**✅ Riesgo aceptado por el dueño del producto (2026-12-01).** No se cambia el código. Se revisa si cambian los topes, el costo del comodín o el número de preguntas del examen.

### A-01 🟠 El proctoring en memoria no escala
**✅ Documentado (despliegue en una sola instancia):**
- `DOCUMENTATION.md` §12 y §8 y `docker-compose.prod.yml` explican que el backend no se escala a varias réplicas, qué estado vive en memoria y qué pasa al reiniciar.
- La sección 12 ya no dice que la solución esté preparada para Kubernetes.
- Desde la Fase 7, la supervisión registrada en el intento (S-01) protege la calificación aunque el monitor en vivo se pierda en un reinicio.
- Escalar a varias instancias requiere Redis para Socket.IO y para los límites de solicitudes: queda para cuando haga falta.

**Dónde:** `server.js:314` (`const activeExams = new Map()`).

**Problema:**
- Con dos réplicas del backend, el socket y el monitor pueden quedar en procesos distintos.
- Un reinicio (despliegue o `uncaughtException`, que cierra el proceso) borra todas las sesiones de supervisión. Los exámenes en curso siguen sin vigilancia (falla abierta).

**Recomendación:**
- Mientras el despliegue sea de una sola instancia, documentarlo como requisito.
- A mediano plazo, guardar los latidos en la base (lo que también resuelve S-01) o usar el adaptador de Redis de Socket.IO.

### A-02 🟠 SQLite con `sql.js` (desarrollo y pruebas)
**✅ Corregido:**
- Con `NODE_ENV=production` el servidor no arranca sin PostgreSQL (`DATABASE_URL`).
- **Transacciones en fila (2026-12-01):** en SQLite, `withTransaction` espera a que se cierre la transacción abierta y `run()` de fuera también espera; una transacción anidada o un `run()` dentro del callback se une a la del contexto (`AsyncLocalStorage`). Lo prueba `tests/unit/sqlite-transacciones.test.js`, que falla con el código anterior.
- El guardado completo de la base en cada escritura sigue igual: afecta solo a desarrollo y pruebas.

**Dónde:** `server/config/db.js`.

**Problemas:**
- La base vive en memoria y **se exporta y reescribe completa** en cada `run()` (con 500 ms de espera). Si el proceso muere, se pierden hasta 500 ms de escrituras, y el costo crece con el tamaño.
- `withTransaction` abre `BEGIN` sobre la única conexión. Si un callback esperara E/S real (red, bcrypt asíncrono), otra solicitud podría intercalar escrituras dentro de esa transacción o fallar con «cannot start a transaction within a transaction». Hoy ningún callback lo hace (se revisaron los 39 usos), pero no hay nada que lo impida.

La producción usa PostgreSQL, así que el riesgo se limita a desarrollo y pruebas.

**Recomendación:**
- Prohibir SQLite con `NODE_ENV=production` (fallar al arrancar).
- Añadir un mutex de transacción en la rama SQLite.

### A-03 🟡 Límite global justo
**✅ Corregido:**
- El guardado de la posición de los videos tiene su propio límite (360 cada 15 min) y no consume el general.
- El límite general sube a 300 solicitudes cada 15 min.

**Dónde:** `rateLimiter.js:24` (200 solicitudes cada 15 min por estudiante).

**Problema:** solo el guardado de la posición del video consume 90 solicitudes por cada 15 min de reproducción (`VideoPlayer.js`, cada 10 s). Sumadas la navegación, SWR, el simulador y los avisos, un estudiante intenso puede recibir 429 durante el curso.

**Recomendación:** separar un límite propio y más alto para `/progress/:id/position` y para los latidos, o subir el global (por ejemplo, a 600) y vigilar las métricas.

### A-04 🟡 Doble envío concurrente del examen
**✅ Corregido:** la fila del estudiante y el intento abierto se leen dentro de la transacción del envío, con `FOR UPDATE` en PostgreSQL (`server/routes/exam.js`). La suite 58 manda el examen 5 veces a la vez: espera una sola respuesta 200, ningún error 500 y un solo intento usado.

**Dónde:** `exam.js:290-345`.

**Problema:** `getOpenAttempt` se lee fuera de la transacción y sin bloqueo. Dos envíos simultáneos se califican ambos y generan dos `EXAM_SUBMITTED`. La nota final usa `MAX`, así que el impacto es bajo, pero la bitácora queda inconsistente.

**Recomendación:** hacer la lectura con `FOR UPDATE` dentro de la transacción y abortar si `exam_in_progress = 0`.

### Q-01 🟡 Peso del repositorio
**✅ Corregido en parte:** las macros de `Simulador_ArcoEnC_M01/.gitattributes` quedan expandidas en cada línea, así que los atributos de Unity se aplican (escenas y assets con LF y `unityyamlmerge`, binarios sin conversión) y desaparece el aviso de Git. La renormalización no cambió ningún archivo. Las imágenes duplicadas también se resolvieron (ver abajo). **Git LFS: no se adopta (decisión del 2026-12-01).** El repositorio pesa unos 23 MB y ningún archivo versionado supera los 5 MB. Los videos y el build WebGL siguen fuera de git, con sus originales respaldados aparte.
- **Imágenes duplicadas:** se retira `ArcoC/public/images` (12 MB, idéntica a `client/public/images`). Las lecturas en Markdown apuntan a `../../client/public/images/` (también `scripts/enrich_lecturas_with_images.py`, un script de un solo uso que se borró el 2026-12-11). Se regeneraron los 6 PDF con `convert.js` y sus imágenes son idénticas a las publicadas: mismas dimensiones, tipo y tamaño (24, 30, 0, 8, 12 y 0).
- `public/screenshots` (3,8 MB) se mantuvo entonces como capturas versionadas del recorrido del estudiante. **Se borró el 2026-12-11:** eran del recorrido anterior y nada las enlazaba (`DOCUMENTATION.md` §15.3.13).

**Problemas:**
- `ArcoC/public/images` y `ArcoC/client/public/images` son copias idénticas (12 MB cada una).
- `ArcoC/public/screenshots` suma 3,8 MB de capturas.
- Hay un `placeholder.mp4` versionado.

**Recomendación:** dejar una sola fuente de las imágenes (o un script que copie) y considerar Git LFS para los binarios del curso y de Unity. El `.gitattributes` de Unity ya declara macros LFS, pero Git avisa que no están permitidas en subdirectorios: sus atributos no se están aplicando.

### Q-02 🟡 Dependencias de Unity sin versión fijada
**✅ Corregido:**
* Primero se fijaron `com.atteneder.gltfast` y `com.cysharp.unitask` (`#<commit>`) en el commit exacto que ya resolvía `packages-lock.json`.
* El 2026-12-01 los dos salieron del manifiesto (commit `fe69c31`), con Cinemachine y siete módulos que el build no usaba.
* El 2026-12-11 se quitó `com.unity.collab-proxy` (Unity Version Control; el repositorio usa git). Se validó en el editor: compila sin avisos y pasan las 59 pruebas de EditMode.
* `com.unity.pipeline` (experimental) se queda a propósito: es el paquete por el que la CLI de Unity maneja el editor para compilar, probar, jugar y generar el build.

**Dónde:** `Packages/manifest.json`.

**Problema:** `com.atteneder.gltfast` y `com.cysharp.unitask` apuntan a la rama por defecto de Git. Hay además un paquete experimental (`com.unity.pipeline 0.8.0-exp.1`) y `com.unity.collab-proxy`, que no se usa.

**Recomendación:** fijar las versiones con `#vX.Y.Z` y quitar los paquetes que no se usan.

### Q-03 🟡 Documentación desalineada
**✅ Corregido en parte:**
- Los enlaces `file:///c:/…` de `DOCUMENTATION.md` pasan a rutas relativas al repositorio. El de `crypto.js` lo corrige el PR de endurecimiento, para no generar un conflicto.
- El README de la raíz resume el proyecto, la estructura, el inicio rápido, las pruebas y el flujo de Git.
- Los textos desalineados de S-05, S-02 y S-08 se corrigen en sus propios PR.

Puntos de `DOCUMENTATION.md` que no coinciden con el código:
- Dice «HttpOnly exclusivo» (ver S-05).
- Dice que test-reset «se remueve en producción» y que «exige la cabecera» (ver S-02).
- Llama «HMAC» al código del certificado (ver S-08).
- Tiene enlaces `file:///c:/Oscar/ArcoC/…` que no funcionan fuera del equipo original.
- El README raíz tiene una sola línea. Convendría resumir allí el contexto de la §1 de este informe y enlazar `ArcoC/DOCUMENTATION.md`.

### Q-04 ⚪ Estrategia de pruebas
**✅ Corregido:** `npm run test:unit` (`tests/unit/`, `node --test`) prueba la lógica pura en segundos: 13 pruebas sobre Puntos de Reserva, selección de preguntas, reglas y hora límite del examen, malla, ventana de acceso, videos, errores del simulador, CSV y `convertSqlForPg`. El CI las corre junto al lint.

**Problema:** las 167 pruebas E2E cubren muy bien los flujos, pero la lógica pura (`classifyPhaseResult`, `pickExamQuestionIds`, `accessStateFor`, `convertSqlForPg` y `parseCsvRows`) no tiene pruebas unitarias rápidas. Cada cambio exige levantar Next y el backend, y el CI permite hasta 60 min por motor.

**Recomendación:** añadir `node --test` para `server/config` y `server/services`, que se ejecuta en segundos.

---

## 4. Fortalezas observadas
- **Inyección SQL:** todas las consultas usan parámetros. Los fragmentos dinámicos (`STATUS_FILTERS` y nombres de columna en las migraciones) salen de listas cerradas. La suite incluye cargas `UNION` y `DROP`, que se rechazan.
- **Autenticación:**
  - bcrypt con comparación de tiempo constante también cuando el usuario no existe;
  - mismo mensaje para «no existe» y para «contraseña incorrecta»;
  - política de contraseñas;
  - enlaces de activación y restablecimiento de 256 bits, guardados como hash, de un solo uso y con vencimiento;
  - bloqueo `FOR UPDATE OF t` en PostgreSQL;
  - invalidación de los enlaces hermanos.
- **Autorización:**
  - `requireAdmin` aplicado con `router.use` en todos los routers del admin y por ruta en `admin.js` (se revisaron todas las rutas);
  - el rol se lee de la base;
  - las herramientas de prueba solo actúan sobre cuentas `is_test`.
- **Examen:**
  - el set de preguntas lo fija el servidor;
  - no se expone `correct_answer`;
  - el envío debe coincidir exactamente con el set;
  - las preguntas no se repiten entre intentos;
  - el comodín solo funciona dentro del intento;
  - el resultado no dice qué respuestas fueron correctas.
- **Simulador:** el servidor decide los puntos, con idempotencia, `FOR UPDATE`, coherencia de tiempo y fase, y topes.
- **Datos personales:**
  - AES-256-GCM con IV aleatorio;
  - consentimiento versionado y bloqueante;
  - revocación del vector facial;
  - documento enmascarado en la verificación pública.
- **Operación:**
  - guardado atómico de SQLite y detección de una base dañada;
  - candado de migraciones en PostgreSQL;
  - apagado ordenado;
  - registros JSON con `requestId`;
  - respaldos y una prueba de restauración;
  - Caddy con HSTS y `forward_auth`;
  - contenedores sin root;
  - CI en los dos motores.
- **Calidad:** `npm audit` 0 vulnerabilidades (producción y desarrollo) · `eslint` 0 errores (2 avisos por `<img>`) · la regla de negocio de cada valor vive en un solo archivo.

---

## 5. Plan de acción recomendado

| Prioridad | Acción | Hallazgos |
| :--- | :--- | :--- |
| **Antes del lanzamiento** | Exigir en el servidor la supervisión continua para calificar y enlazar el socket al intento | S-01, A-01 |
| | Endpoints de prueba solo con bandera explícita y secreto obligatorio; fallar al arrancar si la configuración es insegura | S-02, S-09, A-02 |
| | Neutralizar las fórmulas en el CSV y validar los campos del onboarding | S-03 |
| | Límite de tiempo del examen | S-04 |
| | Publicar los 12 minijuegos y los 12 videos (quedan 4 videos: `m4_v3` y el módulo 5), cerrar la revisión legal y completar el `.env.production` | §1.4 |
| **Corto plazo** | Revocar el token al cerrar sesión, quitarlo del cuerpo del login y alinear la documentación | S-05, Q-03 |
| | Comodín idempotente y saldo atómico | S-06 |
| | Sello reproducible y código del certificado con HMAC | S-07, S-08 |
| | Minimizar los datos personales en los registros y en `/health` | S-11, S-12 |
| | Ajustar los límites de solicitudes por ruta | A-03 |
| **Mediano plazo** | Pruebas unitarias de la lógica pura, deduplicar las imágenes y usar LFS, fijar los paquetes de Unity | Q-01, Q-02, Q-04 |
| | Bloqueo en `submit-exam` y revalidación de la sesión en los medios | A-04, S-10 |

---

## 6. Revisión legal (2026-12-01)

> **Actualizada el 2026-12-15** en [`ArcoC/docs/AUDITORIA_LEGAL.md`](ArcoC/docs/AUDITORIA_LEGAL.md): seguimiento de L-01 a L-17 y hallazgos nuevos L-18 a L-37.

Revisión de la política de datos, los términos, la autorización, la constancia y lo que hace el sistema frente a lo que prometen los textos (Ley 1581 de 2012, Decreto 1377 de 2013, Ley 1480 de 2011, Decreto 1075 de 2015, Resolución 1811 de 2025 de MinSalud). No reemplaza la revisión de un abogado: los documentos siguen como borrador (`LEGAL_DRAFT`).

Decisiones del dueño del producto: responsable SKILLSUP S.A.S. (datos solo en `LEGAL_*` del entorno); venta solo B2B por ahora; práctica presencial en simulador de VR con auditor como requisito; referencia normativa colombiana: Resolución 1811 de 2025 (la ACHS chilena queda como guía); el curso no es de protección radiológica; contenidos creados con HeyGen; modalidad sin biometría por videollamada en 30 días, sujeta a disponibilidad.

| ID | Severidad | Hallazgo | Estado |
| :--- | :--- | :--- | :--- |
| L-01 | 🔴 | El certificado dependía de autorizar el dato biométrico (Decreto 1377, art. 6) | ✅ Modalidad por videollamada (`DOCUMENTATION.md` §10.18) |
| L-02 | 🔴 | La supervisión prometida no era robusta (S-01) | ✅ Identidad comparada en el servidor; textos con el alcance real |
| L-03 | 🔴 | «Certificado… suficiencia teórica y práctica» en un curso en línea | ✅ «Constancia de aprobación», 8 horas, quién la expide y nota de alcance (Res. 1811 de 2025) |
| L-04 | 🔴 | Norma chilena presentada como ley colombiana | ✅ Términos, lecturas, guía de bolsillo, preguntas y `DOCUMENTATION.md` §14 citan la ACHS como guía de referencia y la Resolución 1811 de 2025 como norma. ⏳ Un experto en protección radiológica debe confirmar las cifras atribuidas a la Res. 1811 de 2025, y hay que regenerar los PDF de las lecturas y recargar el banco (`npm run seed:questions`) |
| L-05 | 🟠 | Papel de la institución sin definir; empleador y dato biométrico | ✅ La institución recibe datos como responsable y no puede exigir el dato biométrico. ⏳ Contrato de transmisión o corresponsabilidad con cada institución (fuera del sistema) |
| L-06 | 🟠 | Conservación indefinida | ✅ Plazos en la política (`server/config/retention.js`) y aplicados cada día por `server/services/retention.js` (vector a los 30 días, actividad y anonimización a los 2 años, constancia a los 10) |
| L-07 | 🟠 | «La IP no se guarda», pero los registros de Caddy la guardaban sin límite | ✅ Accesos rotados a 30 días y registros de Docker acotados |
| L-08 | 🟠 | Sanciones automáticas sin debido proceso | ✅ Procedimiento en los términos: revisión humana en 5 días hábiles, descargos, decisión motivada y reconsideración |
| L-09 | 🟠 | Sin procedimiento de incidentes de seguridad | ✅ Compromiso de aviso a la SIC (15 días hábiles) y a los titulares. ⏳ Protocolo interno y, si aplica, inscripción en el RNBD |
| L-10 | 🟠 | Accesibilidad: sin subtítulos y cámara obligatoria | ✅ Ajustes razonables y videollamada. ⏳ Subtítulos VTT de los videos (exportar de HeyGen) |
| L-11 | 🟠 | Origen de los contenidos | ✅ Creados con HeyGen; los términos lo declaran y citan las marcas de fabricantes como referencia. El atlas del simulador ya no presenta esas imágenes como «oficiales de la AO Foundation» ni «Casos Reales AO Trauma»: las identifica como ilustrativas creadas con IA. ⏳ Confirmar que el plan de HeyGen permite uso comercial |
| L-12 | 🟠 | La verificación pública mostraba la nota | ✅ Ya no la muestra |
| L-13 | 🟠 | No se archivaba el texto de cada versión aceptada | ✅ `legal_document_versions` con SHA-256 (migración 19) |
| L-14 | 🟡 | No se identificaba la relación contractual | ✅ B2B: lo contrata la institución, sin cobro al estudiante |
| L-15 | 🟡 | Mayoría de edad sin declarar | ✅ El estudiante declara ser mayor de edad al aceptar; no se admite tarjeta de identidad |
| L-16 | 🟡 | «Esta política cumple la Ley 1581» | ✅ «se rige por» |
| L-17 | 🟡 | Terceros frente a la cámara | ✅ La política lo explica (solo se registra que hubo más de un rostro) |
