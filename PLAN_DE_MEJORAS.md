# Plan de mejoras y optimización — API ArcoC y simulador Unity

Revisión del 2026-12-01 sobre `main` (`524e463`). Cubre la API Express (`ArcoC/server`) y los minijuegos del simulador (`Simulador_ArcoEnC_M01`, Unity 6000.6.10f1, WebGL). Cada punto dice qué se encontró, con evidencia, qué hacer y su estado.

**Niveles:**
- **N1:** ganancia segura y cambio pequeño. Se hace ya.
- **N2:** limpieza segura que necesita el editor de Unity o una prueba en el navegador.
- **N3:** cambio estructural. Solo se recomienda; se hace cuando haya una razón concreta.

Las conclusiones del simulador salen de leer el código y la configuración. Falta medirlas con el Profiler de Unity sobre un build WebGL de desarrollo en el navegador; el editor no sirve como medida.

---

## 1. Simulador Unity (minijuegos)

### Premisas verificadas
- **Plataforma WebGL:** IL2CPP (el único backend de WebGL), `webWasm2023: 1`, sin hilos (`webGLThreadsSupport: 0`) y `allowUnsafeCode: 0`.
- **GC incremental activo** (`gcIncremental: 1`): reparte las pausas, pero no elimina el costo de asignar memoria.
- **Interfaz:** uGUI con `Text` heredado y *Best Fit* (`CyanNeonUiFactory`), construida por código. Asignar un texto distinto reconstruye su malla; con *Best Fit*, además prueba varios tamaños de letra.
- **Assets:** el proyecto casi no trae assets pesados. No hay audio ni modelos importados (la geometría es procedural) y las 5 texturas tienen un tamaño máximo de 2048.
- **Servidor:** la compresión de WebGL está desactivada en Unity (`webGLCompressionFormat: 2`) a propósito, porque Caddy comprime al servir (`encode zstd gzip`). `webGLDataCaching: 1` guarda el `.data` en IndexedDB.

### Hallazgos por impacto

| # | Dónde | Problema | Arreglo | Nivel | Estado |
| :--- | :--- | :--- | :--- | :--- | :--- |
| U1 | `UI/Binders/Module02HudBinder.cs` (`HandleMg1Dosimetry`), disparado en cada `Update` de `M02_MG1_DoseSentinel.cs` | Cada cuadro arma un texto con dos `float` y lo asigna: unas 60 asignaciones por segundo y una reconstrucción de la malla con *Best Fit* por cuadro, aunque a un decimal el valor casi no cambia | Redibujar solo cuando cambia lo visible (semáforo, dosis y distancia redondeadas a 0,1) | N1 | ✅ Hecho |
| U2 | `UI/CArmUIController.cs` (`UpdateMonitorTelemetry`, en cada `Update`) | Arma 1 o 2 textos por cuadro (`$"PROY: … ({seg})"` y `$"{proy} \| {iso}"`) solo para compararlos con el anterior: unas 120 asignaciones por segundo en el módulo 1 | Comparar una clave entera (pestaña, caso, proyección y alineación) y armar el texto solo cuando cambia | N1 | ✅ Hecho |
| U3 | `UI/CArmUIController.cs` (`UpdateConsoleDisplay`) | Compara la dosis con `Mathf.Approximately` sobre un `float` que crece en cada cuadro con el haz activo: redibuja cada cuadro aunque muestre `F1` | Comparar el valor redondeado a décimas, lo que se muestra | N1 | ✅ Hecho |
| U4 | `ProjectSettings` (`m_StackTraceTypes`) | `Debug.Log` y `Debug.LogWarning` capturan la pila (*ScriptOnly*) también en el build: hay 54 llamadas, ninguna por cuadro, la mayoría en eventos | En el build WebGL de producción, pila «None» para Log y Warning (Error y Exception la conservan) | N2 | Pendiente (editor) |
| U5 | `Packages/manifest.json` | Módulos y paquetes sin uso aparente: Cloth, Terrain, Vehicles, Wind, XR, AndroidJNI, Tilemap, Physics2D, Unity Analytics, Adaptive Performance, Vector Graphics, Cinemachine y glTFast | Confirmar en el editor que no se usan (escenas y *prefabs*) y quitarlos. `stripEngineCode` ya descarta lo que no se referencia, así que la ganancia en el build es pequeña; sobre todo baja el tiempo de compilación | N2 | Pendiente (editor) |
| U6 | `ProjectSettings` (`managedStrippingLevel` por defecto) | Se puede recortar más código del `.wasm` | Probar «Medium» o «High» con un `link.xml` para lo que use reflexión (`JsonUtility`), y medir el tamaño | N2 | Pendiente (editor) |
| U7 | `ProjectSettings` (`webGLNameFilesAsHashes: 0`) y `Caddyfile` (`max-age=0, must-revalidate` en `/webgl/*`) | Cada carga revalida los archivos del build (respuestas 304) | Nombres con *hash* y `Cache-Control: immutable` para `/webgl/Build/*`: el navegador no vuelve a preguntar | N2 | Pendiente (build + Caddy) |
| U8 | Interfaz con `Text` heredado y *Best Fit* | *Best Fit* cuesta en cada cambio de texto y el `Text` heredado se ve borroso al escalar | Migrar el HUD a TextMeshPro, que ya está en el proyecto, por la fábrica `CyanNeonUiFactory` | N3 | Recomendado |
| U9 | Canvas único del HUD | Un texto que cambia (temporizador o dosis) reconstruye el lote de todo el Canvas | Separar en un Canvas hijo lo que cambia seguido (temporizador, dosis y semáforo) | N3 | Recomendado: medir primero `Canvas.SendWillRenderCanvases` |

### Ya cumple: no tocar
- `ModuleSceneHudController.UpdateAttemptsBadge` y `CArmUIController.UpdateReticleCrosshair` salen enseguida si nada cambió.
- `MinigameBase.Update` avisa el tiempo una vez por segundo, no por cuadro.
- `UpdateTimer` y la calidad y la temperatura del ánodo en `UpdateConsoleDisplay` comparan antes de asignar.
- Las suscripciones a eventos son simétricas: cada `+=` de los *binders* tiene su `-=` en `Unbind`.
- `ResponsiveHUDLayout` solo recalcula cuando cambia el tamaño de la pantalla.
- `CyanNeonUiFactory.ApplyButtonColors` pinta el botón una sola vez (corrección anterior).

### Riesgos de correctitud
Ninguno nuevo. Las suscripciones y desuscripciones están pareadas y no hay código de prueba en rutas de producción: los resultados simulados son solo de la web, en desarrollo.

### Cómo verificarlo en Unity (pendiente, lo hace quien tenga el editor)
1. **Build de desarrollo:** WebGL con *Development Build* y *Autoconnect Profiler*, abierto en Chrome.
2. **Módulo 2, minijuego 1:** con el haz activo, *GC Alloc* por cuadro debe quedar en 0 B (antes eran unos cientos de bytes) y `Canvas.SendWillRenderCanvases` solo debe aparecer cuando cambia la décima.
3. **Módulo 1:** *GC Alloc* en 0 B por cuadro con el monitor visible.

---

## 2. API (Express + SQLite/PostgreSQL)

### Ya cumple: no tocar
- **Listado del panel paginado** (`LIMIT/OFFSET`), con el avance de los estudiantes en una sola consulta `IN (...)`: no hay N+1.
- **Índices en las claves de consulta frecuentes:** `student_id` de cada tabla, `email_logs.status`, `alert_inbox.status`…
- **Seguridad:** `helmet`, *rate limit* global y por login, sesión en cookie `HttpOnly` revocable y `npm audit` en 0 en los tres lockfiles.
- **Operación:** registros JSON con `X-Request-Id`, *health* y *readiness*, migraciones versionadas y la misma suite E2E sobre SQLite y PostgreSQL.

### Hallazgos por impacto

| # | Dónde | Problema | Arreglo | Nivel | Estado |
| :--- | :--- | :--- | :--- | :--- | :--- |
| A1 | `routes/auth.js` (login y recuperación) y `routes/adminManagement.js` (matrícula y edición) | `WHERE LOWER(email) = ?` no puede usar `idx_students_email`. El plan de SQLite lo confirma: `SCAN students` con 2612 estudiantes en la base local. El login y la recuperación son públicos, así que cada intento recorre toda la tabla | Índice de expresión `LOWER(email)` (migración 23). El plan pasa a `SEARCH … (<expr>=?)` en SQLite y en PostgreSQL | N1 | ✅ Hecho |
| A2 | `server.js` (627 líneas) | La supervisión por socket (`activeExams`, latidos y suspensión) vive en el punto de entrada junto con el arranque y los endpoints de prueba | Pasarla a `server/services/proctoringSocket.js`, con su prueba unitaria. Hecho: `server.js` bajó de 627 a 455 líneas; la prueba encontró que el aviso de cámara débil se enviaba dos veces | N3 | ✅ Hecho |
| A3 | `routes/adminManagement.js` (696), `routes/exam.js` (652) y `routes/admin.js` (590) | Archivos grandes que mezclan validación, SQL y respuesta | Separar la lógica en servicios, como ya se hizo con `progressTracking` y `alertInbox`. Hecho: `services/examAttempts.js` (intento, comodines, calificación), `services/adminStudentList.js` (listado sin filtros repetidos), `routes/adminCohorts.js` y `services/cohorts.js`. Quedan `adminManagement.js` 505, `exam.js` 491 y `admin.js` 474 líneas, con la lógica pura probada en `tests/unit/servicios-rutas.test.js` | N3 | ✅ Hecho |
| A4 | Validación de las solicitudes | Cada ruta valida a mano (`typeof`, `Number.isInteger`…): hay reglas repetidas y el mismo error con textos distintos | Esquemas declarativos (p. ej. `zod`) en un *middleware*, empezando por login, matrícula y examen. Hecho con `zod` 4 en `server/validation/`: login, recuperación, matrícula (individual y CSV), examen y resultado del simulador, con los mismos mensajes; el resto se pasa cuando se toque | N3 | ✅ Hecho |
| A5 | Búsqueda del panel (`LOWER(name) LIKE '%x%'`) | Un comodín al inicio no puede usar índices | No hace falta con cientos o pocos miles de estudiantes. Si crece, `pg_trgm` en PostgreSQL | N3 | Vigilar |
| A6 | Documentación de la API | Los endpoints están descritos en `DOCUMENTATION.md`, pero no hay un contrato que se pueda probar | OpenAPI (`openapi.yaml`), validado en el CI contra las rutas | N2 | Recomendado |
| A7 | `ws` fijado con `overrides` | `engine.io-client` 6.6.8 aún pide `ws ~8.21.0` | Quitar el *override* cuando `engine.io-client` acepte `ws` 8.23.1 o posterior | N1 | Vigilar |

---

## 3. Orden recomendado
1. ✅ **N1 de los dos lados (U1–U3 y A1):** hechos en sus ramas, con pruebas.
2. **Con el editor de Unity abierto:**
   1. Prueba de los módulos 2–5 (pendiente de antes).
   2. U4–U6.
   3. Regenerar el WebGL y medir con el Profiler según la sección 1.
   4. Poner `ready: true` en el catálogo.
3. **U7 junto con el despliegue:** nombres con *hash* en el build y `immutable` en Caddy.
4. **N3 de la API (A2–A4) antes de sumar funciones grandes:** una rama por punto y con la suite completa en los dos motores.
5. **U8–U9 solo si el Profiler muestra que la interfaz pesa en equipos modestos.**
