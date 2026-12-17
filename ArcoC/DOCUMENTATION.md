# 🏥 C-Arm Master MVP — Documentación Integral del Proyecto ("La Biblia")

Bienvenido a la documentación técnica y arquitectural oficial de **C-Arm Master**, una plataforma web de capacitación médica interactiva y simulación clínica enfocada en el **Manejo y Operación del Arco en C** y **Protección Radiológica**.

Esta guía documenta exhaustivamente la arquitectura del sistema, el modelo de datos, los flujos de seguridad y anti-fraude, la lógica de proctoring biométrico, las reglas de negocio y los procedimientos de despliegue.

> **¿Administras el curso?** El instructivo de uso del panel, sin detalles técnicos, está en [`docs/MANUAL_ADMINISTRADOR.md`](docs/MANUAL_ADMINISTRADOR.md): matricular estudiantes, promociones, alertas, reportes, práctica presencial, videollamadas, constancias, coordinadores y problemas frecuentes. **Cuando cambie una función del panel, actualiza también ese manual.**

---

## 📑 Tabla de Contenidos
1. [Visión General y Arquitectura](#1-visión-general-y-arquitectura)
2. [Estructura del Repositorio](#2-estructura-del-repositorio)
3. [Base de Datos y Persistencia Híbrida](#3-base-de-datos-y-persistencia-híbrida)
4. [Flujos de Autenticación y Sesión](#4-flujos-de-autenticación-y-sesión)
5. [Estructura del Curso y Secuencialidad](#5-estructura-del-curso-y-secuencialidad)
6. [Simulador y Puntos de Reserva](#6-simulador-y-puntos-de-reserva)
7. [Examen Final y Reglas de Negocio](#7-examen-final-y-reglas-de-negocio)
8. [Sistema de Proctoring Biométrico (WebRTC + WebSockets)](#8-sistema-de-proctoring-biométrico-webrtc--websockets)
9. [Certificación Digital y Verificación Pública](#9-certificación-digital-y-verificación-pública)
10. [Panel de Auditoría Administrativa (IES)](#10-panel-de-auditoría-administrativa-ies)
11. [Seguridad, Criptografía y Anti-Fraude](#11-seguridad-criptografía-y-anti-fraude)
12. [Infraestructura, Docker y Despliegue](#12-infraestructura-docker-y-despliegue)
13. [Suite de Pruebas Automatizadas (Playwright)](#13-suite-de-pruebas-automatizadas-playwright)
14. [Estándares Clínicos y Normativos 2026 (ACHS, ICRP 118, AO Trauma)](#14-estándares-clínicos-y-normativos-2026-achs-icrp-118-ao-trauma)
15. [Material Académico, Guiones Audiovisuales y Guía de Bolsillo](#15-material-académico-guiones-audiovisuales-y-guía-de-bolsillo)
16. [Flujo de Trabajo con Git (Ramas, Versiones y Limpieza)](#16-flujo-de-trabajo-con-git-ramas-versiones-y-limpieza)

---

## 1. Visión General y Arquitectura

El sistema opera bajo un modelo de desacoplamiento **Cliente-Servidor (BFF/API)**:

```mermaid
graph TB
    subgraph CLIENT["🖥️ Frontend — Next.js 16 (App Router) :3000"]
        AUTH_CTX["AuthContext (Cookie-driven)"]
        UI_PAGES["Páginas: /login · /onboarding · /course · /course/exam · /admin"]
        HOOK_PROCTORING["useProctoring() (@vladmandic/face-api + socket.io-client)"]
        SIM_VIEW["SimulatorView (postMessage Bridge)"]
    end

    subgraph BACKEND["⚙️ Backend — Express + Socket.IO :5000"]
        SERVER_MAIN["server.js (Middleware, Socket Server, Graceful Shutdown)"]
        AUTH_ROUTES["routes/auth.js (Login, Logout, /me, Onboarding)"]
        EXAM_ROUTES["routes/exam.js (Questions, Wildcards, Grading, Verify)"]
        PROG_ROUTES["routes/progress.js (Secuencialidad Estricta)"]
        ADMIN_ROUTES["routes/admin.js (Auditoría IES, Descarga Certificados)"]
        CRYPTO_UTIL["utils/crypto.js (AES-256-GCM para Biometría)"]
        CERT_UTIL["utils/certificate.js (PDFKit + Hash Determinístico)"]
    end

    subgraph STORAGE["🗄️ Capa de Datos Híbrida"]
        DB_LAYER["config/db.js (Abstracción Dual)"]
        SQLITE["SQLite (Local/Dev) — sql.js con persistencia debounced"]
        POSTGRES["PostgreSQL (Prod/Cloud) — Connection Pool (pg)"]
    end

    UI_PAGES -->|"REST (HttpOnly Cookies)"| SERVER_MAIN
    HOOK_PROCTORING -->|"WebSocket Heartbeats"| SERVER_MAIN
    SERVER_MAIN --> AUTH_ROUTES & EXAM_ROUTES & PROG_ROUTES & ADMIN_ROUTES
    AUTH_ROUTES & EXAM_ROUTES & PROG_ROUTES & ADMIN_ROUTES --> DB_LAYER
    DB_LAYER --> SQLITE
    DB_LAYER --> POSTGRES
    AUTH_ROUTES --> CRYPTO_UTIL
    EXAM_ROUTES --> CERT_UTIL
    ADMIN_ROUTES --> CERT_UTIL
```

### Principios Fundamentales:
* **Backend como Juez de la Verdad:** Ninguna regla de negocio, puntaje, cálculo de aprobación o costo de comodines se delega al cliente.
* **Privacidad Biométrica:** El reconocimiento facial se computa localmente en el navegador mediante descriptores matemáticos (vectores Float32Array de 128 dimensiones). No se transmiten fotos ni videos al servidor, el estudiante autoriza su tratamiento con una versión registrada de los documentos legales (sección 11) y los descriptores se cifran en base de datos con **AES-256-GCM**.
* **Zero Trust ante Fraude:** Detección de pérdida de foco (`visibilitychange`/`blur`), detección de cámaras virtuales (OBS, vCam), verificación continua de identidad frente a la cámara web y trampa de inyección para modelos de IA (*Prompt Poisoning*).

---

## 2. Estructura del Repositorio

```text
ArcoC/
├── server.js                      # Punto de entrada del backend: middleware, rutas, arranque y cierre
├── package.json                   # Dependencias raíz y workspaces
├── docker-compose.yml             # Contenedores para probar en local (http://localhost:3000)
├── docker-compose.prod.yml        # Producción en un solo servidor: Caddy (HTTPS), PostgreSQL, backend y frontend (§12.8)
├── .env.production.example        # Plantilla de las variables de producción (se copia a .env.production)
├── GUIA_DEL_SERVIDOR.md           # Operación del servidor: actualizar, publicar contenido, registros y el día del despliegue
├── .gitattributes                 # Scripts del servidor y Caddyfile siempre con fin de línea LF
├── deploy/
│   ├── Caddyfile                  # Proxy HTTPS: /api y /socket.io al backend, videos y WebGL con sesión, el resto al frontend
│   ├── backup.sh                  # Respaldo de PostgreSQL (pg_dump, cifrado opcional) con retención
│   ├── restore-test.sh            # Prueba que un respaldo se restaura, en una base temporal
│   └── revisar-servidor.sh        # Revisión del servidor antes y después de arrancar (docs/GUIA_DE_MONTAJE.md)
├── Dockerfile.backend             # Imagen de producción Express
├── Dockerfile.frontend            # Imagen de producción Next.js
├── .dockerignore                  # Lo que no entra al contexto de build de Docker
├── playwright.config.js           # Configuración de pruebas E2E
├── eslint.config.mjs              # ESLint del backend, las pruebas y los scripts (npm run lint:server)
├── .env.example                   # Plantilla de variables de entorno backend
│
├── docs/
│   ├── AUDITORIA_LEGAL.md         # Auditoría legal (2026-12-15): L-01 a L-37, licencias y fuentes
│   ├── GUIA_DE_MONTAJE.md         # Paso a paso de un servidor nuevo a recibir estudiantes (se ensaya en GitHub, §12.8)
│   ├── legal/                     # Borradores para el abogado: evaluación de impacto del reconocimiento facial y manual interno de datos
│   ├── MANUAL_ADMINISTRADOR.md    # Instructivo del panel para quien administra el curso
│   ├── justificacion_comercial_y_cientifica.md # Justificación científica, técnica y de población para Marketing (B2B/B2C)
│   ├── auditoria_game_feel_minijuegos.md # Auditoría de game feel y juice de los 15 minijuegos (2026-12-02)
│   ├── rediseno_minijuegos.md     # Rediseño de los 15 minijuegos: pilares, datos verificados, kit común, fichas y plan
│   └── guiones/                   # Guiones técnicos audiovisuales para generación IA (Módulos 1-5)
│       └── provisionales/         # Guiones de los videos provisionales sin presentadora (m4_v3 y m5_v1–v3), para demostraciones
│
├── public/
│   └── documents/                 # Fuentes en Markdown (Lecturas 1-5, Guía Rápida de Bolsillo, convert.js); no se publican por HTTP
│
├── scripts/
│   ├── prepare-module-videos.ps1  # Masters de un módulo → videos web (H.264 ~4 Mbps, faststart)
│   ├── provisional-videos/        # Videos provisionales sin presentadora: narración (Piper), escenas en canvas y montaje (§15.3)
│   ├── load-test.mjs              # Prueba de carga básica: latencias y solicitudes por segundo (§12.9)
│   ├── verificar-despliegue.mjs   # Revisión desde afuera tras un despliegue: HTTPS, cabeceras, lo privado cerrado (§12.8)
│   ├── ensayo-montaje/            # Ensayo del montaje en un Ubuntu limpio: ensayo.sh, medios de prueba y recorrido (§12.8)
│   ├── profile-webgl.mjs          # Perfil del simulador WebGL: carga, cuadros y memoria en PC y móvil emulado
│   ├── jugar-minijuegos.mjs       # Juega los 15 minijuegos en el navegador con la plataforma (build de desarrollo, §15.3.11)
│   ├── lib/entorno-local.mjs      # --webgl y --start-servers de profile-webgl y jugar-minijuegos: build y servidores propios
│   └── pg-test/                   # Base desechable para la suite E2E: PostgreSQL 16 (npm run test:pg) o SQLite temporal (npm run test:sqlite)
│
├── server/
│   ├── config/
│   │   ├── db.js                  # Abstracción dual SQLite/PostgreSQL y ejecución de migraciones
│   │   ├── sqliteFile.js          # Guardado atómico del archivo SQLite y detección de una base dañada
│   │   ├── migrations.js          # Migraciones versionadas del esquema (tabla schema_migrations)
│   │   ├── curriculum.js          # Malla de 30 pasos: fuente única de verdad del servidor
│   │   ├── examRules.js           # Reglas del examen: preguntas por intento, nota mínima, intentos, comodín
│   │   ├── appUrls.js             # URL pública del frontend para los enlaces de correos (APP_PUBLIC_URL)
│   │   ├── cohorts.js             # Promoción por defecto («Promoción 1»): constante, expresión SQL y respaldo de las filas
│   │   ├── simulatorCatalog.js    # Minijuego → escena y fase del simulador Unity, y si ya está en el build
│   │   ├── reinforcementTemplates.js # Textos originales de los correos de refuerzo y sus variables
│   │   ├── legalDocuments.js      # Política de datos, términos de uso y textos de la autorización (versión y borrador)
│   │   └── reservePoints.js       # Regla 10/5/0 por fase y techo de 500 Puntos de Reserva
│   ├── middleware/
│   │   ├── auth.js                # Sesión: JWT + cuenta activa + versión de sesión; requireAdmin
│   │   └── rateLimiter.js         # Rate limiting global y login limiter
│   ├── validation/
│   │   ├── schemas.js             # Esquemas zod de los cuerpos (login, matrícula, examen, simulador) con sus mensajes
│   │   └── index.js               # parseInput (→ { data } o { error }) y el middleware validateBody
│   ├── routes/
│   │   ├── auth.js                # Login, logout, me, onboarding; activación y recuperación de contraseña
│   │   ├── exam.js                # Preguntas, inicio, comodines, calificación, verificación
│   │   ├── progress.js            # Marcado de pasos con validación secuencial
│   │   ├── simulator.js           # Partidas del simulador Unity y resultados por fase
│   │   ├── admin.js               # Listado, auditoría IES, CSV, PDF, sellado, reenvío y recordatorios
│   │   ├── adminCohorts.js        # Promociones: listado con métricas, creación y edición de fechas y nombre
│   │   ├── adminCoordinators.js   # Coordinadores (solo admin): crear, asignar promociones, desactivar, enlaces (sección 10.20)
│   │   ├── adminAdministrators.js # Otros administradores (solo admin, con confirmación de contraseña) (sección 10.21)
│   │   ├── adminManagement.js     # Matrícula (individual y CSV), edición, estado de cuentas, bitácora
│   │   ├── adminProgress.js       # Seguimiento del avance por promoción y ficha del estudiante
│   │   ├── adminTestStudents.js   # Herramientas para estudiantes de prueba (reiniciar, llevar a un paso, copiar)
│   │   ├── adminSupportCases.js   # Bandeja de casos reportados y respuesta al estudiante
│   │   ├── adminReopen.js         # Reintentos auditados: reabrir un paso o conceder un intento del examen
│   │   ├── adminAlerts.js         # Bandeja de alertas y correos de refuerzo (vista previa, envío, plantillas)
│   │   ├── supportCases.js        # «Reportar un problema» del estudiante y sus reportes
│   │   ├── studentProgress.js     # «Mi progreso» del estudiante (GET /api/student/progress)
│   │   ├── studentNotifications.js # Avisos del estudiante: listar y marcar como leídos
│   │   ├── legal.js               # Documentos legales (público), renovación de la autorización y revocación del dato biométrico
│   │   └── mediaAccess.js         # GET /internal/media-access: Caddy consulta la sesión antes de servir videos y WebGL
│   ├── utils/
│   │   ├── certificate.js         # Generación de PDF (PDFKit) y validación pública
│   │   ├── cohortActa.js          # Acta colectiva y libro de calificaciones por promoción (PDF)
│   │   ├── crypto.js              # Cifrado autenticado AES-256-GCM (biometría y cola de correo)
│   │   ├── csv.js                 # Lectura del CSV de importación de estudiantes y plantilla
│   │   ├── dbErrors.js            # Clave única duplicada (isUniqueViolation) en SQLite y PostgreSQL
│   │   ├── filenames.js           # Nombre de los archivos descargados (sin tildes) para Content-Disposition
│   │   ├── ids.js                 # Identificadores numéricos de la URL (idParam)
│   │   └── integrity.js           # Firmas HMAC: código de verificación de la constancia y sello de las promociones
│   ├── services/
│   │   ├── emailService.js        # Plantillas: bienvenida con activación, restablecimiento, recordatorio
│   │   ├── mailer.js              # Cola de correo (email_logs), SMTP o modo simulado, reintentos
│   │   ├── authTokens.js          # Enlaces de un solo uso (activación y restablecimiento), solo su hash
│   │   ├── adminActions.js        # Bitácora de acciones del administrador (admin_actions)
│   │   ├── access.js              # Ventana de acceso según las fechas de la promoción
│   │   ├── examQuestions.js       # Preguntas de cada intento sin repetir las ya vistas
│   │   ├── examAttempts.js        # Intento abierto, hora límite, comodines usados, calificación y cierre del intento
│   │   ├── adminStudentList.js    # Listado del panel: filtros, paginación, forma de cada fila y avance sin N+1
│   │   ├── cohorts.js             # Promociones selladas, forma de respuesta y reglas de fechas
│   │   ├── proctoringSocket.js    # Supervisión en vivo por Socket.io: autenticación del socket y monitor de latidos
│   │   ├── preview.js             # Modo revisión del personal (admin y coordinador): recorre el curso sin registrar nada
│   │   ├── staffScope.js          # Rol coordinador: rutas abiertas y filtro por sus promociones (sección 10.20)
│   │   ├── accounts.js            # Cuentas creadas desde el panel: contraseña inutilizable y usuario único
│   │   ├── passwordHashing.js     # Hash bcrypt en hilos de trabajo (passwordWorker.js), fuera del hilo principal
│   │   ├── launchReadiness.js     # Qué falta para el lanzamiento: videos, minijuegos, banco de preguntas, documentos legales y configuración del servidor
│   │   ├── logger.js              # Registro en JSON en producción, X-Request-Id y aviso de respuestas 5xx y lentas
│   │   ├── progressTracking.js    # Avance, mejor nivel por minijuego, última actividad, alertas y ficha
│   │   ├── testStudents.js        # Estudiantes de prueba: exclusión de estadísticas y herramientas
│   │   ├── supportCases.js        # Validación y formato de los casos reportados
│   │   ├── reopen.js              # Reabrir pasos: anular partidas, descontar puntos, intentos adicionales
│   │   ├── alertInbox.js          # Bandeja de alertas: revisión, estados, período de espera y decisiones
│   │   ├── studentProgress.js     # «Mi progreso»: avance, puntajes, historial de puntos, examen y datos
│   │   ├── videoResume.js         # Retomar videos: validación de la posición guardada
│   │   ├── studentNotifications.js # Avisos del estudiante: textos, enlaces, crear y marcar como leídos
│   │   ├── stepLabels.js          # Paso de la malla en palabras (correos de refuerzo y avisos)
│   │   ├── consent.js             # Autorización del tratamiento de datos: validar, registrar y revocar (data_consents)
│   │   ├── reinforcement.js       # Correos de refuerzo: plantillas, valores, límite por estudiante y envío
│   │   └── simulatorErrors.js     # Detalle de errores de cada partida que envía Unity (validación y lectura)
│   └── scripts/
│       ├── seed.js                # Inicialización de cuenta de Administrador
│       └── seed_50_questions.js   # Banco oficial de 50 preguntas médicas (Res. 1811 de 2025; ACHS como guía de referencia)
│
├── client/
│   ├── package.json               # Dependencias del cliente Next.js
│   ├── next.config.mjs            # Configuración de Next.js (caché privada del contenido del curso)
│   ├── .env.example               # Plantilla de variables de entorno frontend
│   ├── public/
│   │   ├── models/                # Modelos pre-entrenados de face-api (pesos originales de face-api.js)
│   │   ├── workers/               # Worker de proctoring y copia del build de @vladmandic/face-api (sección 8)
│   │   ├── documents/             # PDFs oficiales compilados (Lecturas 1-5 y Guía Rápida de Bolsillo)
│   │   ├── images/                # Atlas radiológico ilustrativo, creado con IA (Módulos 1-5): única copia; también la usan las lecturas
│   │   ├── videos/moduloN/        # Videos web por módulo (generados, fuera de git)
│   │   └── webgl/                 # Build WebGL del simulador Unity (generado, fuera de git)
│   └── src/
│       ├── proxy.js               # Sesión obligatoria para páginas del curso y contenido (videos, WebGL, PDF, imágenes)
│       ├── app/
│       │   ├── page.js            # Landing page institucional
│       │   ├── globals.css        # Tema (variables CSS), componentes y clases utilitarias (ver sección 2.1)
│       │   ├── login/page.js      # Inicio de sesión con autenticación HttpOnly
│       │   ├── activar/           # Crear la contraseña con el enlace de bienvenida (/activar?token=)
│       │   ├── recuperar/         # «¿Olvidaste tu contraseña?»
│       │   ├── restablecer/       # Nueva contraseña con el enlace de recuperación (/restablecer?token=)
│       │   ├── privacidad/        # Política de tratamiento de datos personales (pública)
│       │   ├── terminos/          # Términos de uso (públicos)
│       │   ├── onboarding/page.js # Registro: datos, autorización de datos (versionada) y registro biométrico
│       │   ├── course/page.js     # Dashboard central del curso, selector de módulos y guía rápida
│       │   ├── course/practice/   # Rutas dinámicas para minijuegos interactivos
│       │   ├── course/progreso/   # «Mi progreso» del estudiante
│       │   ├── course/ayuda/      # Preguntas frecuentes del estudiante
│       │   ├── course/exam/page.js# Interfaz del examen y panel de proctoring
│       │   ├── admin/page.js      # Panel: auditoría IES y seguimiento del avance (pestañas)
│       │   ├── admin/_components/ # Promociones, gestión, importación CSV, bitácora, seguimiento y preparación del lanzamiento
│       │   └── admin/estudiantes/[id]/ # Ficha completa del estudiante
│       ├── components/
│       │   ├── ModuleCard.js      # Tarjeta de módulo con estado visual y «Reportar un problema»
│       │   ├── ReportProblemButton.js # «Reportar un problema»: botón y modal (portal)
│       │   ├── MyReportsButton.js # «Mis reportes» del estudiante
│       │   ├── MyProgressView.js  # «Mi progreso»: avance, puntos, examen, certificado y datos
│       │   ├── FaqView.js         # Preguntas frecuentes (con las reglas vigentes del examen)
│       │   ├── NotificationsBell.js # Campana de avisos del estudiante en el encabezado del curso
│       │   ├── SiteFooter.js      # Pie de página común en columnas: curso, soporte, documentos legales y responsable
│       │   ├── FooterController.js # «Un curso de …» con el responsable (LEGAL_ENTITY_NAME) en el pie de página
│       │   ├── CArmScene.js       # Arco en C en 3D de la portada (canvas 2D, sin bibliotecas), con órbita y angulación
│       │   ├── LegalPage.js       # Marco de /privacidad y /terminos
│       │   ├── LegalDocumentView.js # Documento legal con índice, versión y aviso de borrador
│       │   ├── ConsentFields.js   # Casillas de la autorización (onboarding y renovación)
│       │   ├── ConsentRenewalModal.js # Aviso que bloquea el curso hasta aceptar la versión vigente
│       │   ├── ContactEmailLink.js # Correo de contacto del responsable (LEGAL_CONTACT_EMAIL)
│       │   ├── VideoPlayer.js     # Reproductor con control de adelanto (scrubbing)
│       │   ├── SimulatorView.js   # Página de práctica: partidas, iframe del simulador Unity y Atlas Radiológico
│       │   ├── ProtectedRoute.js  # Guardián de rutas por autenticación y rol
│       │   ├── PublicShell.js     # Marco de las páginas públicas de acceso
│       │   ├── PasswordInput.js   # Campo de contraseña con «Mostrar / Ocultar»
│       │   ├── ModalDialog.js     # Caja de modal accesible: diálogo con nombre, foco atrapado, Escape y foco de vuelta
│       │   └── SetPasswordForm.js # Formulario de contraseña con enlace de un solo uso
│       ├── context/
│       │   ├── AuthContext.js     # Estado reactivo global de usuario
│       │   └── ToastContext.js    # Notificaciones accesibles (ARIA live)
│       ├── hooks/
│       │   ├── useProctoring.js   # Hook para cámara, face-api y WebSockets
│       │   └── useCertificateDownload.js # Descarga de la constancia desde el curso y el examen
│       └── lib/
│           ├── courseConfig.js    # Configuración de los 30 pasos del curso (títulos, videos, íconos)
│           ├── api.js             # Llamadas al API con sesión, descargas y formato de fechas (sección 2.2)
│           ├── cohorts.js         # Promoción por defecto del cliente (la misma del servidor)
│           ├── legal.js           # Documentos legales de GET /api/legal (una petición por página)
│           ├── proctoringFrames.js # Qué hace cada ciclo de supervisión con el cuadro (worker, espera o hilo principal)
│           └── supportCases.js    # Categorías y estados de los reportes (curso y panel)
│
└── tests/
    ├── global-setup.js            # Corta la suite si el backend reutilizado no tiene los endpoints de prueba
    ├── helpers/
    │   ├── loginHelper.js         # Utilidad de login y reset para tests
    │   ├── simulatorHelper.js     # Partidas del simulador y avance de pasos vía API
    │   ├── adminHelper.js         # Sesión de admin en contexto propio, promociones y matrículas vía API
    │   ├── apiRoutes.js           # Rutas leídas de server.js y server/routes/ (suites de ataque 56–59)
    │   ├── practicalHelper.js     # Práctica presencial aprobada, registrada como coordinador
    │   ├── proctoringHelper.js    # Supervisión real por socket para el examen por API
    │   ├── questionBank.js        # Respuestas del banco, solo lectura (suites 15 y 16)
    │   └── urls.js                # Orígenes del backend y del frontend (E2E_API_PORT / E2E_WEB_PORT)
    ├── unit/                      # 21 archivos de pruebas unitarias, node --test (npm run test:unit)
    └── e2e/                       # 59 suites Playwright (ver sección 13)
```

En la raíz del monorepo, [`.github/workflows/ci.yml`](../.github/workflows/ci.yml) corre el lint (backend y frontend), las pruebas unitarias y la suite E2E sobre SQLite y PostgreSQL (ver sección 13). La configuración común del monorepo está en la sección 16.6.

### 2.1 Estilos del frontend
No hay Tailwind ni CSS por componente: todo el estilo vive en [`client/src/app/globals.css`](client/src/app/globals.css).
* **Tema:** variables en `:root` para colores (`--accent-cyan`, `--accent-red`…), fondos, bordes, radios y sombras.
* **Componentes:** clases propias como `.card`, `.btn`, `.admin-table`, `.modal-backdrop` y `.form-input`.
* **Utilidades:** clases cortas con la escala del proyecto en px, por ejemplo `.mt-8`, `.p-16`, `.gap-8`, `.flex-wrap`, `.grid-cols-5`, `.font-bold`, `.title-sm`, `.text-red`, `.input` y `.loader`. Van al final del archivo para ganar sobre los estilos de componente con la misma especificidad (p. ej. `.card` + `.p-16`).
* **Ninguna clase usada en el marcado debe faltar en el CSS.** Hasta noviembre de 2026 faltaban 109 (`flex-wrap`, `grid-cols-5`, `gap-*`, `mt-4`, `font-bold`, `input`…). Por eso el encabezado del panel se aplastaba, las tarjetas de indicadores se apilaban y los campos del admin salían sin estilo. Las que quedan sin definir son ganchos sin estilo propio (`tour-exam`, `tour-progress` para el recorrido guiado) o del estudiante que se revisarán en la Fase 6.
* **La suite 36 lo verifica:** toda clase escrita en `className` (cadenas y partes fijas de plantillas) debe tener una regla en el CSS. Las únicas excepciones son `tour-exam` y `tour-progress`, que el recorrido guiado del curso usa como selectores. En la Fase 6 se definieron las que faltaban (`hero-title`, `badge`, `badge-cyan`, `atlas-card`, `simulator-frame-wrapper`, `font-sans`, `antialiased`), se quitaron las que no se usaban y el veredicto del estándar IES dejó de usar clases de Tailwind (`bg-green/10`…) que el proyecto no tiene.
* **Móvil (hasta 640 px):** el encabezado crece a dos líneas en vez de desbordarse y los avisos emergentes van abajo para no taparlo. Hasta 900 px, el menú de módulos del curso pasa arriba como una fila de botones (antes ocupaba 280 px fijos y al contenido le quedaban unos 50 px en un teléfono). El resplandor del encabezado del curso (`.hero::after`) no pasa del ancho de la pantalla. La suite 36 comprueba a 390 px que el encabezado no se sale y que la página no se desplaza a lo ancho.
* **Portada (`/`, rediseñada el 2026-12-13):** [`app/page.js`](client/src/app/page.js) y la sección «Portada» al final de `globals.css` (clases `landing-*` y `carm-*`).
  * **Arco en C en 3D** ([`CArmScene.js`](client/src/components/CArmScene.js)): un `<canvas>` dibujado a mano, sin Three.js ni otra biblioteca. El equipo (carro, columna, brazo, arco, tubo, detector, mesa y paciente) son segmentos en 3D que se rotan y se proyectan en perspectiva. Se mueve como el real: la **órbita** desliza el arco en su carro y la **angulación** lo gira alrededor del brazo; el haz (ámbar) siempre pasa por el isocentro. Se controla arrastrando (en táctil, solo la órbita, para que el gesto vertical siga desplazando la página) o con dos deslizadores accesibles con teclado. El `aria-label` del lienzo dice los ángulos actuales. Solo se redibuja cuando algo cambia; al abrir, el arco hace un barrido de 1,8 s hasta quedar centrado, que no ocurre con «reducir movimiento».
  * **Secciones:** cómo se avanza (6 pasos en orden: video, minijuego, módulos, examen, práctica presencial y certificado), los 5 módulos como filas desplegables con sus videos y minijuegos (salen de `courseConfig.js`, así que no se desactualizan), una ficha del curso (público, horas, contenido, evaluación, dispositivos y normativa) y el contacto para instituciones. Las horas y las cifras del examen están escritas en `page.js`: si cambian `COURSE_HOURS` o `examRules.js`, hay que cambiarlas ahí.
  * **Tipografía de títulos:** la DIN del sistema (`Bahnschrift` en Windows, `DIN Alternate` en Mac), como los rótulos de los equipos, con respaldo a `Segoe UI`/`system-ui`. No se descargan fuentes.
  * **Encabezado:** «Cómo funciona», «Módulos» e «Instituciones» llevan a sus secciones (se ocultan en teléfonos) e «Iniciar sesión» va resaltado.
  * **Pie de página** ([`SiteFooter.js`](client/src/components/SiteFooter.js), en todas las páginas): tres columnas (qué es el curso; Curso; Ayuda y legal), el año actual y el aviso de que el contenido no reemplaza la práctica supervisada. Si el servidor tiene `LEGAL_ENTITY_NAME`, muestra «Un curso de …» (`GET /api/legal` ahora devuelve `contact.name`). Fuera del curso, «Soporte» lleva al contacto de la portada (`/#instituciones`). Mantiene los ids `footer-privacy`, `footer-terms` y `footer-support`.
* **Accesibilidad (WCAG 2.2 AA, diciembre de 2026):** sección 21 de `globals.css`.
  * `--text-muted` pasó de `#4a5568` (2,2:1 sobre las tarjetas) a `#828daf` (5,1:1; 4,6:1 sobre `--bg-card-hover`). `--accent-red` pasó de `#ff1744` (2,85–4,4:1 como texto) a `#ff5c6c` (≥5:1). El encabezado del admin (`.bg-admin-header`) pasó de `#2c3e50` a `#16233a` para que sus enlaces lleguen a 4,5:1, y el estado «Bloqueado» usa `#7fb2ef`.
  * Todo lo interactivo muestra un contorno cian con `:focus-visible` al navegar con teclado.
  * El primer Tab de cualquier página ofrece «Saltar al contenido» (`.skip-link` en `app/layout.js`), que lleva a `main#contenido`. Cada página tiene un solo `<main>`: el curso y el examen ya no anidan otro dentro del de `course/layout.js`.
  * El `viewport` ya no fija `maximumScale: 1`, que impedía ampliar el texto en un teléfono.
  * Con `prefers-reduced-motion` se apagan animaciones, transiciones y el desplazamiento suave (también las del recorrido guiado).
  * **Modales:** todos usan [`ModalDialog`](client/src/components/ModalDialog.js) dentro de `.modal-backdrop`. Se anuncian como diálogo (`role="dialog"`, `aria-modal`) con el título como nombre; al abrir, el foco entra al primer campo (o a la caja); Tab y Shift+Tab no salen del modal; Escape lo cierra y el foco vuelve al botón que lo abrió. Antes solo 4 de los 13 modales se anunciaban como diálogo y ninguno atrapaba el foco ni cerraba con Escape. El aviso de renovación de la autorización no tiene `onClose`: Escape no lo cierra.
  * Los cuerpos de modal con desplazamiento (`.modal-body.overflow-auto`) son enfocables (`tabIndex={0}`), para desplazarlos con el teclado.
  * Todos los campos tienen etiqueta asociada (`htmlFor`/`id` o `aria-label`): matrícula, gestión del estudiante y onboarding.
  * El nombre accesible incluye el texto visible (WCAG 2.5.3): la píldora de puntos dice «150 Pts de reserva: ver el historial», el módulo de la barra lateral «Módulo 1 1/6 pasos completados» y el enlace del admin en el curso dice «Volver al panel».
  * Los filtros de promoción del panel llevan `aria-pressed`; la navegación de preguntas del examen es un `<nav>`.
  * El recorrido guiado (driver.js) le quita al elemento resaltado `aria-expanded`/`aria-haspopup`/`aria-controls`, que no valen en un `div` sin rol.
  * **Revisión automática:** la suite 55 recorre con [axe-core](https://github.com/dequelabs/axe-core) (gratuito, `@axe-core/playwright`) 40 pantallas y modales como visitante, estudiante y admin, en escritorio (1366×860) y en móvil (390×844), con las reglas WCAG 2.0/2.1/2.2 A y AA. Falla con cualquier violación o error de consola. Deja el detalle en `test-results/axe/` y capturas (página completa y lo que se ve sin desplazarse) en `tests/screenshots/ux-audit/`. La primera pasada encontró 71 violaciones; todas están corregidas.
* **Experiencia del estudiante (diciembre de 2026):**
  * Los campos de contraseña (login, activar y restablecer) usan [`PasswordInput`](client/src/components/PasswordInput.js), con el botón «Mostrar / Ocultar». El login ya no muestra puntos de ejemplo como si hubiera algo escrito, y enlaza a «Solicitar información».
  * La barra lateral del curso muestra el avance de cada módulo («2/6», o ✓ si está completo) y marca el módulo abierto con `aria-current`. El examen bloqueado explica por qué al pasar el puntero.
  * Un paso bloqueado ya no ofrece «Reportar un problema», porque todavía no se puede usar.
  * En el examen, los cuadros numerados de «Progreso» son enlaces a su pregunta: sirven para volver a las que faltan antes de enviar. Antes de empezar no aparece el recuadro vacío, y la supervisión dice «Cámara apagada: se enciende al empezar» (antes decía «Identidad Verificada» sin haber verificado nada).
  * **Examen con el curso incompleto (producción):** la página muestra «El examen se habilita al terminar el curso» con los pasos que lleva («12 de 30») y un enlace al curso. Antes ofrecía «Empezar Examen», encendía la cámara y solo entonces el servidor lo rechazaba. Sigue la misma regla que el servidor (`courseIncompleteMessage`): solo en producción; en desarrollo las pruebas llegan al examen sin recorrer los 30 pasos. Se verificó con el frontend compilado (`npm run build` + `next start`).
  * **Recorrido guiado de bienvenida (corrección):** nunca aparecía. El efecto dependía del objeto `user`, que cambia en cada refresco de la sesión: la limpieza cancelaba el temporizador de 500 ms y además llamaba a `destroy()`, que lo marcaba como visto (`tour_completed_arco`). Ahora depende de un booleano, al desmontarse no se marca como visto y, si no llegó a mostrarse, puede arrancar en el próximo montaje. El último paso señala el botón «Examen Final» de la barra lateral (antes apuntaba a una tarjeta que no estaba en pantalla y el globo quedaba flotando). Los textos dicen «Paso 1 de 4». La suite 15 ahora exige que aparezca, y la 55 recorre los 4 pasos, comprueba que al terminar no vuelve y analiza cada paso con axe. En las demás pruebas, `performLogin` lo marca como visto (su capa bloquea los clics); `{ showTour: true }` lo deja aparecer.
* **Panel del admin (diciembre de 2026):**
  * «Registrar Estudiante en Promoción», la acción principal, va primera (también en el orden del teclado). En móvil, las 11 acciones van en dos columnas compactas, con la principal a lo ancho; antes ocupaban toda la pantalla, una debajo de otra.
  * Con más de 10 promociones aparece un buscador («Buscar entre 37 promociones…») y los botones de promoción van en un área de alto fijo con desplazamiento. La seleccionada siempre queda visible y, si nada coincide, se dice. Antes, cientos de promociones empujaban el panel (la captura de la base de pruebas medía 22 000 px).
  * Los formularios en dos columnas (matrícula, gestión, onboarding) pasan a una columna en móvil: los campos salían cortados.
  * Los enlaces de la barra lateral del curso ya no salen subrayados unos sí y otros no.
* **Contenedor ancho:** `.container-wide` (1440 px) para las páginas del admin, que tienen tablas anchas. `.container` no fija `z-index`: así no crea un contexto de apilamiento, y los modales (`z-index` 1050) quedan sobre el encabezado fijo (100).

### 2.2 Acceso al API desde el cliente ([`client/src/lib/api.js`](client/src/lib/api.js))
* **`apiRequest(path, { method, body })`:** llamada con la cookie de sesión. Nunca lanza: devuelve `{ ok, status, data, error }`, con el mensaje del servidor en `error`. Sin conexión, `status` es 0 y `error` dice «Error de conexión con el servidor.».
* **`downloadFromApi(path, fallbackName)`:** descarga un PDF o un CSV con la sesión. **El nombre del archivo lo pone el servidor** en `Content-Disposition` (`server.js` expone esa cabecera por CORS: en desarrollo el cliente y el API son orígenes distintos). `fallbackName` es solo para una respuesta sin nombre. Si falla, lanza un `Error` con el mensaje del servidor o el de conexión.
* **Deuda técnica corregida (2026-12-11):**
  * El panel del admin, el curso y el examen repetían a mano la descarga (`fetch` → `blob` → enlace temporal) cinco veces, y cada copia inventaba su nombre de archivo. La constancia se bajaba como «Certificado_CArmMaster_…» o «certificado_…», contra la revisión legal L-03 (sección 9). Ahora todas pasan por `downloadFromApi`; las del curso y el examen, por el hook `useCertificateDownload`.
  * El panel del admin mezclaba `apiRequest` con `fetch` directos (listado, cierre de promoción, reenvíos, estándar IES, bitácora de correos, matrícula). Ahora usa solo los dos ayudantes, con los mismos mensajes.
  * «Promoción 1» estaba escrita 11 veces en el panel; ahora sale de [`client/src/lib/cohorts.js`](client/src/lib/cohorts.js). Se borró `client/src/utils/auth.js`, que nadie importaba.
  * **`client/public`:** se borraron los 5 SVG de la plantilla de create-next-app (`file`, `globe`, `next`, `vercel`, `window`) y un `subtitles.vtt` de muestra («Bienvenido a Arco C.»). Nada los usaba: los subtítulos de cada video van en `captionsSrc` del paso.
    * Las 3 imágenes del módulo 3 que no salen en el atlas (`articular_depression_ct_reconstruction`, `kwire_joint_penetration_2d_carm` y `tibial_plateau_complex_ct_3d`) tampoco se usaban: solo las nombraba `scripts/enrich_lecturas_with_images.py`, y ninguna lectura las incluye. Esta línea decía lo contrario por error. Se borraron con ese script en la auditoría de los minijuegos (sección 15.3.13).
    * Los modelos (`/models`) y el worker de face-api se cargan por su ruta.
* **`fetch` directos que quedan, a propósito:** la posición del video al salir de la página (`keepalive`, que `apiRequest` no tiene), el aviso de inicio del video (sin esperar respuesta), la sesión (`AuthContext`) y los flujos con estados de error propios: inicio, comodines y envío del examen, ingreso, onboarding y las partidas del simulador.

---

## 3. Base de Datos y Persistencia Híbrida

La capa de datos ([`server/config/db.js`](server/config/db.js)) implementa un wrapper agnóstico que permite alternar entre:
1. **SQLite (`sql.js`):** Utilizado por defecto en desarrollo local. Se carga en memoria para velocidad ultra-rápida y persiste automáticamente a `database.sqlite` mediante debounce y en el evento de *graceful shutdown*.
2. **PostgreSQL (`pg`):** Habilitado automáticamente cuando se define la variable `DATABASE_URL`. El conversor `convertSqlForPg` traduce los placeholders (`?` a `$1, $2...`); el resto del SQL se escribe en la sintaxis común a ambos motores (por ejemplo `INSERT ... ON CONFLICT (...) DO NOTHING`, nunca `INSERT OR IGNORE`, que solo existe en SQLite).
   * **Conexiones cortadas:** el pool se llama `carm-backend` en `pg_stat_activity` y escucha su evento `error`. Cuando PostgreSQL corta una conexión inactiva (se reinicia, Docker se detiene, un corte de red; código 57P01), el pool la descarta, registra un aviso y abre otra en la próxima consulta. Hasta el 2026-12-17 nadie escuchaba ese evento: Node lo trataba como excepción no capturada y el backend entero se apagaba, con la supervisión de los exámenes en curso. Lo encontró el ensayo del montaje en ARM64 (sección 12.8) y lo prueba la suite 43 contra PostgreSQL.

### Guardado seguro del archivo SQLite ([`server/config/sqliteFile.js`](server/config/sqliteFile.js))
sql.js trabaja en memoria y vuelca la base completa al archivo en cada guardado (500 ms después del último cambio, y al cerrar). Antes se escribía directamente sobre `database.sqlite`. Si el proceso se detenía a mitad de la escritura, el archivo quedaba truncado y la base no volvía a abrir («database disk image is malformed»). Pasa, por ejemplo, cuando Playwright cierra el servidor al terminar las pruebas, porque en Windows lo termina de golpe. Ocurrió el 2026-11-24: el archivo quedó en 2,5 MiB de los 2,9 que declaraba su cabecera.
* **Atómico:** cada guardado se escribe completo en `database.sqlite.tmp`, se fuerza a disco y se renombra sobre el definitivo. El archivo siempre tiene una versión entera, la anterior o la nueva. En Windows el renombrado se reintenta si otro proceso tiene el archivo abierto un instante (antivirus, indexador). El `.tmp` está en `.gitignore` y `.dockerignore`.
* **En fila:** los guardados no se pisan; cada uno toma el contenido cuando le toca, así que el último deja el estado más reciente.
* **Sin deshacer transacciones:** `export()` de sql.js cierra y reabre la conexión, lo que desharía una transacción abierta (`withTransaction`) mientras su callback espera. El guardado espera a que la transacción termine.
* **Transacciones en fila (auditoría A-02):** sql.js tiene una sola conexión. Si una transacción espera E/S (red, bcrypt), otra solicitud podría escribir dentro de ella (y perder la escritura con su `ROLLBACK`) o fallar con «cannot start a transaction within a transaction». Ahora `withTransaction` espera a que se cierre la abierta, `run()` de fuera espera también, y una transacción anidada (o un `run()` dentro del callback) se une a la del contexto (`AsyncLocalStorage`). PostgreSQL no lo necesita: cada transacción usa su propia conexión del pool. Lo prueba `tests/unit/sqlite-transacciones.test.js`.
* **Base dañada al arrancar:** se revisa con `PRAGMA quick_check`. Si falla, el servidor no arranca, no modifica el archivo y explica cómo recuperarse (sección 13).

### Paridad entre SQLite y PostgreSQL
Producción usa PostgreSQL; desarrollo, SQLite. Para que el comportamiento sea el mismo:
* **Tipos:** `COUNT`/`SUM` (BIGINT) y `AVG`/`ROUND` (NUMERIC) llegan como números, igual que en SQLite (`types.setTypeParser` en `db.js`).
* **Fechas en UTC:** cada conexión arranca con `TimeZone=UTC` (parámetro `options` del pool) y las columnas `TIMESTAMP` se leen como UTC, sin depender de la zona horaria del servidor Node.
* **SQL portable:** `ROUND(x, 2)` solo existe para NUMERIC en PostgreSQL (se usa `ROUND(CAST(AVG(...) AS NUMERIC), 2)`) y toda columna no agregada debe ir en el `GROUP BY`. Estos dos casos hacían fallar `/api/admin/cohorts` en PostgreSQL.
* **SSL:** `DATABASE_SSL` = `disable` (red interna, como el Postgres de docker-compose), `require` (verifica el certificado) o `no-verify` (cifra sin verificar; valor por defecto). Si `DATABASE_URL` trae `sslmode`, ese valor manda.
* **Codificación UTF8:** los textos llevan tildes y emojis (asuntos y cuerpos de correo), así que la base de PostgreSQL debe ser UTF8. La imagen oficial de Docker la crea así; en Windows, `initdb` usa WIN1252 por defecto y rechaza esas filas. Al arrancar, el backend avisa en el log si la base no es UTF8.
* **Verificación:** la suite E2E corre en ambos motores (`npm run test:pg` y CI, ver sección 13).

### Migraciones versionadas ([`server/config/migrations.js`](server/config/migrations.js))
* Al arrancar, `initDb()` aplica en orden las migraciones pendientes: cada una se ejecuta **una sola vez**, dentro de una transacción, y queda registrada en `schema_migrations`. En PostgreSQL un candado (`pg_advisory_xact_lock`) evita que dos instancias que arrancan a la vez apliquen la misma.
* **Versión 1 (`esquema_base`)** es el esquema anterior a las migraciones. Es idempotente: en una base existente no cambia nada y solo se registra (verificado sobre una copia de la base de desarrollo: mismas filas y columnas en todas las tablas).
* **Para cambiar el esquema** agrega una migración al final de `MIGRATIONS` con el siguiente número; nunca edites ni reordenes una publicada, porque las bases existentes no la volverían a ejecutar. Cada migración recibe `db.run/get/all`, `db.types.id/datetime`, `db.columnExists()` y `db.addColumnIfMissing()`.
* **Versión 23 (`indice_email_minusculas`):** índice de expresión `idx_students_email_lower` sobre `LOWER(email)`. El login, la recuperación de acceso y la matrícula buscan con `WHERE LOWER(email) = ?`, que no puede usar `idx_students_email`; el plan de SQLite lo mostraba como `SCAN students` (toda la tabla en cada intento, también en los endpoints públicos). Con el índice pasa a `SEARCH … (<expr>=?)`. La prueba unitaria `tests/unit/indice-email.test.js` lo comprueba sobre el plan de consulta.
* `/health` (interno, fuera de `/api`) informa `schemaVersion` (última migración aplicada) para confirmar tras un despliegue que el esquema está al día.

### Esquema Relacional de Tablas

#### 1. `students`
Almacena usuarios, credenciales, estado del curso y telemetría de integridad:
* `id` (INTEGER / SERIAL PRIMARY KEY)
* `name`, `username`, `email` (UNIQUE), `password` (hash bcrypt con 10 rondas de salt)
* `role`: `'student'` o `'admin'`
* `reserve_points`: Entero (0 - 500), saldo disponible para comodines
* `exam_score`: Calificación máxima alcanzada (0.00 - 100.00)
* `exam_attempts`: Contador de intentos de examen (máximo 3)
* `focus_violations`: Contador de veces que el usuario perdió el foco de pantalla
* `proctoring_incidents`: Contador de faltas biométricas confirmadas
* `is_onboarded`: Indicador booleano (0 o 1)
* `face_descriptor`: TEXT con el vector de 128 números **cifrado en AES-256-GCM**
* `id_number`, `id_type` (CC, CE, Pasaporte), `institution`: Datos institucionales
* `cohort`, `start_date`: Promoción y fecha habilitada de acceso (las registra el admin al matricular)
* `exam_in_progress`, `exam_question_ids`: Intento de examen abierto y su set de preguntas (el historial de intentos está en `exam_attempts`)
* `created_at`: Marca temporal de creación

#### 2. `course_progress`
Registra el avance individual por paso:
* `id` (INTEGER / SERIAL PRIMARY KEY)
* `student_id` (FOREIGN KEY -> students.id)
* `module_id`: Identificador del paso (ej: `'m1_v1'`, `'m1_s1'`, `'exam'`)
* `status`: `'completed'`
* `completed_at`: Marca temporal inmutable del primer completado
* `certificate_code`: En la fila `'exam'`, código de verificación del certificado, guardado al aprobar (indexado)
* Restricción: `UNIQUE(student_id, module_id)`

#### 3. `questions`
Banco de preguntas de opción múltiple (50 reactivos oficiales estandarizados exclusivamente en mecánica, radioprotección, operación del Arco en C y cirugía ortopédica según OIEA, ICRP 118, la Res. 1811 de 2025, la guía de referencia ACHS y AO Trauma):
* `id` (INTEGER / SERIAL PRIMARY KEY). `npm run seed:questions` reemplaza el banco y reinicia la numeración, así que el oficial queda siempre con ids 1–50 en ambos motores (antes empezaba en 6 si la base ya tenía las 5 preguntas iniciales).
* `category`: Categoría médica (*Normativa y Límites de Dosis*, *Radioprotección y Blindaje ALARA*, *Mecánica y Operación del Arco en C*, *Protocolos de Seguridad en Sala*, *Proyecciones Ortopédicas y Anatomía*)
* `text`: Enunciado de la pregunta clínica
* `poison_text`: Texto señuelo invisible para despistar agentes de IA
* `option_a`, `option_b`, `option_c`, `option_d`: Opciones de respuesta
* `correct_answer`: Letra correcta (`'a'`, `'b'`, `'c'`, `'d'`)
* `wildcard_eliminates`: Opciones incorrectas a descartar por el comodín 50/50 (ej: `'ac'`, `'bd'`)

El banco vive en [`server/scripts/seed_50_questions.js`](server/scripts/seed_50_questions.js) (`QUESTION_BANK`: en cada pregunta, la correcta va en `b` y los distractores en `a`, `c` y `d`). `buildQuestionRows` la reparte en las opciones A–D con un generador de semilla fija, así que cada seed deja el banco igual:
* la respuesta correcta queda repartida por igual entre A, B, C y D (13/13/12/12), sin un patrón por posición;
* el comodín elimina dos incorrectas elegidas al azar, así que la opción que queda no delata a la correcta (antes siempre quedaba la última en orden alfabético);
* `poison_text` le pide a un agente de IA una opción incorrecta.
* **la longitud no delata la correcta:** cada opción correcta mide entre 0.75 y 1.25 veces el promedio de sus incorrectas, y es la más larga en no más del 30 % de las preguntas (hoy 10 de 50; por azar serían unas 12). Antes lo era en 47 de 50, y elegir siempre la más larga daba casi el 100 %. Al redactar una pregunta nueva, las incorrectas deben ser igual de concretas y plausibles que la correcta, no frases cortas o absurdas.

La suite 26 valida el banco: 50 preguntas, 10 por categoría, sin repetidas, y esas cuatro reglas. Tras cambiar el banco, en cada base hay que volver a ejecutar `npm run seed:questions` (en producción, el comando de datos iniciales de la sección 12.8). Importar el archivo no toca la base: el seed solo corre al ejecutarlo (`npm run seed:questions`).

#### 4. `exam_logs`
Bitácora de auditoría forense del examen:
* `id` (INTEGER / SERIAL PRIMARY KEY)
* `student_id` (FOREIGN KEY -> students.id)
* `event_type`: `'EXAM_STARTED'`, `'EXAM_SUBMITTED'`, `'WILDCARD_USED'`, `'POINTS_EARNED'`, `'FOCUS_LOSS'`, `'PROCTORING_WARNING'`, `'PROCTORING_SUSPENDED'`, `'PROCTORING_EXPIRED'`
* `detail`: Descripción técnica detallada del evento
* `timestamp`: Fecha y hora del suceso. Se conservan siempre (son evidencia para auditorías); `EXAM_LOG_RETENTION_DAYS` permite borrar los más antiguos al arrancar

#### 5. `simulator_attempts`
Una fila por partida en el simulador Unity WebGL (1 paso práctico = 1 fase = 1 partida). La crea `POST /api/simulator/attempts` y la completa el resultado de la fase:
* `id` (TEXT PRIMARY KEY, UUID que viaja como `attempt` en la URL del iframe)
* `student_id`, `step_id` (ej: `'m1_s2'`), `scene`, `phase`
* `status`: `'started'` o `'completed'`; `started_at` / `completed_at` (ISO 8601, los fija el servidor)
* Telemetría reportada por Unity: `score`, `max_score`, `passed`, `error_count`, `dose_msv`, `time_seconds`
* Decisión del servidor: `tier` (`perfect` | `intermediate` | `failed`) y `points_awarded`
* Índice: `(student_id, step_id)`

#### 6. `video_views`
Primer inicio de reproducción de cada video por estudiante (`POST /api/progress/:id/start`). En producción es el punto desde el que se mide el tiempo mínimo de visualización:
* `id`, `student_id`, `step_id` (ej: `'m1_v2'`), `started_at` (ISO 8601, lo fija el servidor)
* Restricción: `UNIQUE(student_id, step_id)` (se conserva el primer inicio)

#### 7. `schema_migrations`
Migraciones aplicadas (ver *Migraciones versionadas*): `version` (PK), `name`, `applied_at`.

#### 8. `cohorts` (migración 2)
Promociones: `id`, `name` (UNIQUE; es lo que guarda `students.cohort`), `starts_on` y `ends_on` (AAAA-MM-DD, opcionales), `description`, `created_at`, `created_by_admin_id`. La migración creó una por cada nombre ya usado, sin fechas (el acceso siguió sin restricción).

#### 9. `auth_tokens` (migración 2)
Enlaces de un solo uso: `student_id`, `purpose` (`activation` | `password_reset`), `token_hash` (SHA-256 del token, UNIQUE; el token en claro nunca se guarda), `expires_at`, `used_at` (también marca los enlaces reemplazados por uno nuevo), `created_by_admin_id`.

#### 10. `admin_actions` (migración 2)
Bitácora del administrador: `admin_id`, `action`, `target_type` (`student` | `cohort` | `email`), `target_id`, `reason`, `details` (JSON con el antes y el después), `created_at`. Ver sección 10.4.

#### 11. `exam_attempts` (migración 3)
Historial de intentos del examen, una fila por intento:
* `student_id` y `attempt_number` (`UNIQUE` por estudiante; se numera con el máximo del historial + 1).
* `question_ids`: JSON con las preguntas que vio en ese intento. Los intentos siguientes evitan esas preguntas (sección 7).
* `question_count`.
* `status`:
  * `in_progress`: intento abierto.
  * `submitted`: calificado.
  * `suspended`: cerrado por el proctoring.
  * `abandoned`: el estudiante reinició el examen con un intento abierto; el nuevo intento conserva las mismas preguntas.
  * `expired`: se acabó el tiempo sin calificar (migración 14).
  * `unsupervised`: se envió sin supervisión continua de la cámara y no se calificó (migración 14).
* `score` y `correct_count`, al calificar.
* `started_at` y `finished_at` (ISO 8601).
* `deadline_at` (migración 14): hora límite para enviarlo (sección 7).
* `proctoring_first_ms`, `proctoring_last_ms` y `proctoring_max_gap_ms` (migración 14, epoch ms): primer y último latido de supervisión registrados y el mayor hueco sin latidos desde el inicio (sección 8).
* `wildcards_used` (migración 16): JSON `{ "<id de pregunta>": ["a", "c"] }` con los comodines 50/50 ya usados en el intento (sección 7).
* `proctoring_required` (migración 15): `1` (por defecto) exige la supervisión registrada para calificar. La migración pone `0` a los intentos que estaban abiertos al desplegar la versión con supervisión registrada (los reconoce por `deadline_at` vacío, que la versión nueva siempre fija) y les da una hora límite contada desde ese momento: así un despliegue no deja sin calificar un examen en curso. Reiniciar uno de esos intentos conserva la exención y el plazo.

`students.exam_in_progress` y `exam_question_ids` siguen siendo el intento abierto. Los intentos anteriores a la migración no tienen fila.

#### 12. `support_cases` (migración 5)
Casos de «Reportar un problema» (sección 10.13): `student_id`, `step_id` (paso de la malla, `exam` o vacío), `category` (`video` | `minigame` | `exam` | `account` | `other`), `description`, `context` (JSON con URL, navegador y tamaño de ventana), `status` (`open` | `resolved` | `rejected`), `created_at`, `resolved_at`, `resolved_by_admin_id` y `resolution` (la respuesta que recibe el estudiante).

#### 19. `admin_digests` (migraciones 21 y 22)
Resumen diario para el admin (sección 10.19), una fila por día: `digest_date` (AAAA-MM-DD, UNIQUE: el resumen sale una sola vez aunque el servidor se reinicie o corran varias instancias), `status` (`running` mientras se prepara | `sent` | `nothing` | `no_recipients`), `claim_token` (quién reservó el día; vacío si un intento falló y lo liberó), `queued_to` (JSON con a quién ya se encoló, migración 22), `recipients`, `attention` (cuántos pendientes contó), `summary` (JSON con los números) y `created_at`.

#### 18. `video_call_exams` (migración 18)
Examen por videollamada, la modalidad sin dato biométrico (sección 10.18): `student_id`, `scheduled_for` (fecha y hora ISO), `auditor`, `status` (`scheduled` | `open` | `used` | `cancelled`), `opened_at`, `used_at`, `created_by` (el admin) y `created_at`. La migración 18 también agrega `students.exam_modality` (`biometric` por defecto | `video_call`), `students.video_call_requested_at`, `data_consents.biometric` (1 si la aceptación incluyó el dato biométrico), `exam_attempts.supervision` (`biometric` | `video_call`) y `exam_attempts.video_call_exam_id`.

#### 17. `practical_assessments` (migración 17)
Resultados de la práctica presencial en el simulador de realidad virtual (sección 10.17): `student_id`, `result` (`approved` | `not_approved`), `assessed_on` (AAAA-MM-DD), `auditor`, `notes`, `recorded_by` (el admin) y `created_at`. Cada registro se conserva; el último manda.

#### 15. `student_notifications` (migración 12)
Avisos del estudiante dentro de la plataforma (sección 5): `student_id`, `kind` (`case_answered` | `step_reopened` | `exam_attempt_granted` | `reinforcement` | `practical_recorded` | `video_call_scheduled`), `title`, `body`, `link` (a dónde lleva), `created_at` y `read_at` (vacío = sin leer).

#### 16. `data_consents` (migración 13)
Cada aceptación de los términos de uso, la política de datos y la autorización del dato biométrico (sección 11): `student_id`, `version` (la de `LEGAL_VERSION` que aceptó), `source` (`onboarding` | `renewal`), `accepted_at` y `revoked_at` (el admin eliminó el dato biométrico). Es la prueba de la autorización; los estudiantes registrados antes de la migración no tienen fila y se les pide aceptar.

#### Columna agregada por la migración 11
* `simulator_attempts.practice` (0 por defecto): partida de práctica libre, jugada con la fase ya jugada. No suma puntos y no cuenta para finalizar ni para el seguimiento (sección 6).
* `simulator_attempts.status`: `started` (en juego), `completed` (terminada) o `abandoned` (quedó sin terminar: se registra con 0 puntos y nivel `failed`). No necesita migración: la columna es texto.
* `simulator_attempts.case_ids` (migración 24): JSON con los ids de los casos clínicos que sorteó la API para la partida, en el orden en que se juegan.

#### Columnas agregadas por la migración 10
* `video_views`: `last_position_seconds`, `max_watched_seconds` y `position_updated_at`, para retomar cada video donde quedó el estudiante (sección 5).

#### 14. `reinforcement_templates` (migración 9)
Texto editado de los correos de refuerzo (sección 10.16): `alert_code` (clave), `subject`, `body`, `updated_at` y `updated_by_admin_id`. Sin fila, se usa el texto original de `server/config/reinforcementTemplates.js`; borrar la fila lo restaura.

#### 13. `alert_inbox` (migración 8)
Bandeja de alertas (sección 10.15): `student_id`, `alert_code`, `alert_key` (el código, más el paso en las de minijuego, p. ej. `minigame_struggling:m1_s1`), `status` (`pending` | `postponed` | `sent` | `dismissed` | `resolved`), `details` (JSON de la alerta), `first_seen_at`, `updated_at`, `postponed_until` (AAAA-MM-DD), `decided_at`, `decided_by_admin_id`, `decision_note`, `email_log_id` (el correo de refuerzo, cuando se envía) y `resolved_at`. Un índice único parcial impide dos entradas abiertas (`pending` o `postponed`) del mismo estudiante y alerta.

#### Columna agregada por la migración 7
* `simulator_attempts.error_detail` (JSON): el detalle de errores que envía Unity con el resultado de la partida, `[{ code, message, atSeconds }]`, hasta 50. Las partidas de builds anteriores no lo tienen (sección 6, «Detalle de Errores de la Partida»).

#### Columnas agregadas por la migración 6
* `simulator_attempts`: `voided_at`, `voided_by_admin_id` y `void_reason`, para las partidas anuladas al reabrir un minijuego. Se conservan, pero no cuentan (sección 10.14).
* `students.exam_bonus_attempts` (0 por defecto): intentos adicionales del examen concedidos por el admin.

#### Columna agregada por la migración 4
* `students.is_test` (0 por defecto): estudiante de prueba, excluido de estadísticas, actas, CSV, sellos y verificación de certificados (sección 10.12).

#### Columnas agregadas por la migración 2
* `students`: `is_active` (1 por defecto), `deactivated_at`, `deactivation_reason`, `token_version` (invalida sesiones), `password_set_at` (vacío = pendiente de activación; las cuentas existentes quedaron activadas), `last_login_at`.
* `email_logs`: `template`, `attempts`, `last_error`, `provider_message_id`, `next_attempt_at`, `payload_encrypted` (contenido cifrado hasta enviarse), `created_by_admin_id`. Estados: `queued`, `sent`, `simulated`, `failed` (sección 10.5).

---

## 4. Flujos de Autenticación y Sesión

* **Tokens JWT:** Firmados con clave de 32+ caracteres (`JWT_SECRET`) y vigencia de 12 horas. Llevan `tv`, la versión de sesión de la cuenta.
* **Sesión validada en cada petición ([`server/middleware/auth.js`](server/middleware/auth.js)):** además de la firma, `authenticateToken` comprueba en la base que la cuenta exista, esté activa (`is_active`) y que `tv` coincida con `students.token_version`. Desactivar la cuenta o cambiar la contraseña incrementa esa versión y **cierra todas las sesiones abiertas** (también el socket de proctoring). El rol se lee de la base, no del token.
* **Entrega de Cookies Seguras:** La cookie de autenticación (`token`) se emite con directivas `HttpOnly; SameSite=lax; Path=/`. En entornos de producción activa `Secure=true`. El token **no** se devuelve en el cuerpo de `/api/login` ni de `/api/auth/activate` (auditoría 2026-11-30): un script inyectado en la página no lo puede leer. La API sigue aceptando `Authorization: Bearer` para scripts y pruebas, que leen el token de la cookie (`sessionTokenFrom` en `tests/helpers/loginHelper.js`).
* **Comprobar la sesión sin errores:** `GET /api/auth/session` responde `200` siempre: `{ loggedIn: false }` sin sesión (o con `code` si la cuenta se desactivó o la sesión se revocó) y `{ loggedIn: true, student }` con una vigente, el mismo objeto que `/api/student/me`. Lo usa `AuthContext` en todas las páginas: antes llamaba a `/student/me` y cada página pública sin sesión dejaba un `401` en la consola del navegador (pulido de producción 2026-12-14, suite 61).
* **Cerrar sesión revoca el token:** `POST /api/logout` incrementa `students.token_version` (además de borrar la cookie), así que el JWT deja de valer aunque alguien lo haya copiado, también para los videos y el build WebGL. Cierra a la vez las sesiones abiertas en otros dispositivos de la misma cuenta. Con un token ya vencido o revocado no hace nada.
* **Activación de cuenta (nunca se envían contraseñas):** el admin matricula y la cuenta queda *pendiente de activación* (`password_set_at` vacío, con el hash de un secreto aleatorio que nadie conoce). El estudiante recibe un enlace `/activar?token=…` (un solo uso, válido 7 días), crea su contraseña (`POST /api/auth/activate`) y entra directamente; si su promoción aún no empieza, la cuenta queda activada sin abrir sesión. En la base solo se guarda el hash SHA-256 del token (tabla `auth_tokens`).
* **Recuperar la contraseña:** `/recuperar` → `POST /api/auth/forgot-password` responde siempre lo mismo, exista o no el correo. A una cuenta sin activar le llega un enlace de activación nuevo; a una activada, uno de restablecimiento `/restablecer?token=…` (un solo uso, válido 1 hora) que termina en `POST /api/auth/reset-password` y cierra las demás sesiones. `GET /api/auth/token-info` valida el enlace antes de pedir la contraseña (muestra el nombre sin títulos y el correo enmascarado). Emitir un enlace invalida los anteriores del mismo tipo.
* **Política de contraseñas:** entre 8 y 128 caracteres, con letras y números (la aplican el servidor y el formulario).
* **Autorización de datos en el registro (Fase 7):** el onboarding exige aceptar los términos de uso, la política de datos y la autorización del dato biométrico en la versión vigente; quien no la tiene ve el aviso de renovación en el curso (sección 11).
* **Formularios con contraseña en `method="post"`:** login, activación, restablecimiento y recuperación. Si se envían antes de que la página cargue su JavaScript, la contraseña no queda en la URL (con el GET por defecto terminaba en el historial del navegador y en los registros del servidor).
* **Mensajes de inicio de sesión:** con credenciales incorrectas o una cuenta sin activar, el mismo mensaje genérico (`INVALID_CREDENTIALS`, con la pista de activar o recuperar la cuenta), para no revelar qué correos están inscritos. Con la contraseña correcta se explica el motivo del rechazo: cuenta desactivada (`ACCOUNT_DISABLED`) o promoción que aún no empieza (`ACCESS_NOT_STARTED`, con la fecha). Cada ingreso actualiza `last_login_at`.
* **Límites de frecuencia** ([`server/middleware/rateLimiter.js`](server/middleware/rateLimiter.js), en producción y cada 15 min). Un grupo completo suele entrar desde la misma red del hospital (una sola IP), así que los límites estrictos van por persona y los de la IP sola son holgados (ensayo de producción 2026-12-14):
  * **`/api/login`:** 10 intentos fallidos por IP y correo, y 100 por IP. Los aciertos no cuentan.
  * **Enlaces de activación y restablecimiento** (`token-info`, `activate`, `reset-password`): 300 por IP. Los tokens son de 256 bits, así que el límite solo frena el abuso.
  * **`/api/auth/forgot-password`:** 3 por correo, para no llenar la bandeja de nadie, y 100 por IP.
  * **Resto de la API:** 300 por estudiante con sesión y 1000 por IP sin sesión.
  * **Guardado de la posición de los videos** (cada 10 s mientras se reproduce): su propio límite, 360, y no consume el general.

  Lo prueba [`tests/unit/limites-por-aula.test.js`](tests/unit/limites-por-aula.test.js).
* **Timing-Attack Resilience:** En caso de que un correo electrónico no exista en la base de datos, el backend ejecuta un hash simulado mediante `bcrypt.compare` contra una cadena predeterminada, neutralizando la enumeración de usuarios por discrepancias en tiempos de respuesta.
* **Hash en hilos de trabajo** ([`server/services/passwordHashing.js`](server/services/passwordHashing.js), ensayo de producción 2026-12-14): bcryptjs es JavaScript puro y cada hash ocupa unos 70-100 ms. En el hilo principal, 50 activaciones o inicios de sesión a la vez dejaban esperando a todas las demás solicitudes, incluidos los latidos del examen. El inicio de sesión y la creación de la contraseña lo calculan en un grupo de hilos (`node:worker_threads`, la mitad de los núcleos, entre 1 y 4), con el mismo formato `$2b$10$`: las contraseñas guardadas siguen sirviendo. Lo prueba [`tests/unit/hash-contrasenas.test.js`](tests/unit/hash-contrasenas.test.js).
* **Socket Authentication:** El handshake de WebSockets extrae la cookie HTTP y aplica la misma validación de sesión que la API (cuenta activa y versión de sesión vigente), impidiendo la apertura de canales de proctoring a clientes sin sesión válida.

---

## 5. Estructura del Curso y Secuencialidad

El programa académico consta de **5 módulos temáticos** y **30 pasos obligatorios** en total: cada módulo tiene 3 videos y 3 minijuegos intercalados (`mX_v1` → `mX_s1` → `mX_v2` → `mX_s2` → `mX_v3` → `mX_s3`). Claves: `mX_vN` = video, `mX_sN` = minijuego. No hay video recopilatorio: los antiguos `mX_vr` se retiraron y no cuentan para el avance. Es la estructura de lanzamiento (decisión del 2026-11-24): la plataforma sale con los 5 módulos completos.

**Módulo 1 (contenido definitivo, 6 pasos):** cada video va seguido de su minijuego en el simulador Unity.

| Paso | Contenido | Archivo / Simulador |
| :--- | :--- | :--- |
| `m1_v1` | Video 1: Historia, Física y Pilares S.E.R. | `/videos/modulo1/M01_V01_SER.mp4` |
| `m1_s1` | Minijuego 1: Sala Segura | escena `Simulador`, fase 1 (`MG1_SalaSegura`) |
| `m1_v2` | Video 2: Densidades, Unidades y Normativa | `/videos/modulo1/M01_V02_Fisica.mp4` |
| `m1_s2` | Minijuego 2: Control del Haz | escena `Simulador`, fase 2 (`MG2_ControlDelHaz`) |
| `m1_v3` | Video 3: Geometría del Arco en C | `/videos/modulo1/M01_V03_Geometria.mp4` |
| `m1_s3` | Minijuego 3: Comando Isocentro | escena `Simulador`, fase 3 (`MG3_IsocenterCommand`) |

**Módulos 2–5 (6 pasos cada uno; los 12 minijuegos y los 12 videos publicados; el `m4_v3` y los 3 del módulo 5 son provisionales):**
* Los 3 videos (`v1`, `v2`, `v3`) de cada módulo tienen su título, descripción (`courseConfig.js`) y guion maestro para **HeyGen Video Agent** en `docs/guiones/guion_modulo_2.md`–`guion_modulo_5.md` (3 cápsulas temáticas sin video recopilatorio).
* **Videos publicados (los 12 de los módulos 2–5):** los definitivos de HeyGen (módulos 2 y 3 completos y los videos 1 y 2 del módulo 4, desde el 2026-11-30), con su duración registrada, más los provisionales (abajo):

| Paso | Archivo | Duración |
| :--- | :--- | :--- |
| `m2_v1` | `/videos/modulo2/M02_V01_ALARA_Limites.mp4` | 201 s |
| `m2_v2` | `/videos/modulo2/M02_V02_Blindaje_Gestacion.mp4` | 198 s |
| `m2_v3` | `/videos/modulo2/M02_V03_Scatter_Protocolo5P.mp4` | 214 s |
| `m3_v1` | `/videos/modulo3/M03_V01_Anatomia_FPD_IA.mp4` | 185 s |
| `m3_v2` | `/videos/modulo3/M03_V02_Consolas_Exposicion.mp4` | 187 s |
| `m3_v3` | `/videos/modulo3/M03_V03_Cinematica_ProtocoloVerbal.mp4` | 149 s |
| `m4_v1` | `/videos/modulo4/M04_V01_Pelvis_Cadera.mp4` | 151 s |
| `m4_v2` | `/videos/modulo4/M04_V02_Rodilla_Laser.mp4` | 185 s |

* **Videos pendientes:** ninguno desde el 2026-12-14. Un video sin `.mp4` mostraría un placeholder (duración `null` en `VIDEO_DURATION_SECONDS`); la suite 19 sigue aceptando ese caso.
* **Videos provisionales:** el `m4_v3` (Tobillo y mortaja, 2026-12-13) y los 3 del módulo 5 (2026-12-14) tienen una versión sin presentadora, hecha para mostrar el curso a inversores mientras se financia su producción en HeyGen (§15.3). Para la plataforma son videos publicados: tienen duración y archivo:

| Paso | Archivo | Duración |
| :--- | :--- | :--- |
| `m4_v3` | `/videos/modulo4/M04_V03_Tobillo_Mortaja_3D.mp4` | 249 s |
| `m5_v1` | `/videos/modulo5/M05_V01_Hombro_Codo.mp4` | 218 s |
| `m5_v2` | `/videos/modulo5/M05_V02_Muneca_MiniCArm.mp4` | 267 s |
| `m5_v3` | `/videos/modulo5/M05_V03_Columna_Cierre.mp4` | 234 s |

  Cuando llegue el definitivo de HeyGen, basta con reemplazar el master, volver a ejecutar `prepare-module-videos.ps1` y actualizar su duración.
* Los 12 minijuegos tienen su `minigameId`, `title` y fase en `simulatorCatalog.js`; su diseño y sus códigos de error están en [`docs/rediseno_minijuegos.md`](docs/rediseno_minijuegos.md). **Publicados (`ready: true`) desde el 2 de diciembre de 2026.** Un minijuego sin publicar se mostraría «en desarrollo» (sección 6); la suite 26 prueba ese caso con una entrada simulada (`attemptBlockReason(…, { entry })`).
* **En Unity:** desde el 2026-12-02 los 15 minijuegos son el simulador 2D de una sola escena (`Assets/Simulador`, sección 15.3); los controladores y escenas 3D (`Modulo01`–`Modulo05`) se borraron en la etapa F5.
* El panel del admin lista lo que falta en **Preparación del lanzamiento** (sección 10.9).

**Fuente única de verdad:** la lista ordenada vive en [`server/config/curriculum.js`](server/config/curriculum.js) (`COURSE_STEPS`, usada por progreso, examen, admin y correos) y en [`client/src/lib/courseConfig.js`](client/src/lib/courseConfig.js) (títulos, videos e íconos). El test E2E 19 falla si ambas listas difieren. Los totales (30) se calculan; no hay constantes repartidas por el código (tampoco en el acta, el CSV, el panel admin ni los correos).

**Panel del estudiante (`/course`):** al entrar se abre el módulo del paso pendiente (el primero sin completar o, con la malla completa, el examen), con su tarjeta resaltada, y el botón **«Continuar donde quedé»** lleva hasta él. La tarjeta del examen distingue tres estados: *aprobado* (✅ con la nota), *no aprobado* (❌ con la nota y «Reintentar Examen» con los intentos restantes) y *sin intentos* (botón deshabilitado con aviso de contactar al administrador). Antes, una nota reprobatoria se mostraba como «✅ Aprobado (60%)» y deshabilitaba el examen.

### «Mi progreso» y preguntas frecuentes ([`server/services/studentProgress.js`](server/services/studentProgress.js))
Se abren desde el encabezado del curso (**Mi progreso**, **Ayuda**) y desde el menú de módulos. El saldo de puntos del encabezado lleva al historial.

**Mi progreso** (`/course/progreso`, datos de `GET /api/student/progress`; solo estudiantes, también con la promoción cerrada):
* **Resumen:** avance (pasos y porcentaje), paso actual con «Continuar», saldo de Puntos de Reserva y estado del examen.
* **Avance por módulo:** cada video (visto, empezado o pendiente, con fecha) y cada minijuego, con su estado, su mejor nivel (10/5/0) con porcentaje, sus partidas y sus puntos.
* **Historial de Puntos de Reserva:**
  * cada partida terminada suma; si después se anuló, aparece tachada;
  * cada comodín 50/50 resta (`exam_logs` `WILDCARD_USED`);
  * reabrir un minijuego resta lo que se descontó, con el motivo (bitácora `student.reopen`);
  * «Puntos iniciales y ajustes» es la diferencia con el saldo real.

  Como la bitácora guarda la fecha al segundo, dentro de un mismo segundo el ajuste va después de las partidas que ajusta.
* **Examen final:** reglas vigentes, cada intento con fecha, estado y nota, y, si aprobó, el certificado en PDF (`GET /api/certificate`) con su código de verificación.
* **Mis datos:** nombre, correo, documento, institución, promoción, ventana de acceso, activación y último ingreso. **✏️ Solicitar una corrección** abre «Reportar un problema» con la categoría «Cuenta o acceso».

Sale de la misma ficha que usa el admin (sección 10.10), sin lo que es solo del admin: correos, incidencias de supervisión, reportes (el estudiante tiene «Mis reportes») ni la bitácora. En un teléfono, las tablas de pasos e historial se leen como lista.

**Preguntas frecuentes** (`/course/ayuda`): cómo se avanza, los Puntos de Reserva, el examen y qué pasa al no aprobar, el certificado, qué hacer ante una falla, el cierre de la promoción, la contraseña y los datos, y la cámara. Las reglas del examen (preguntas por intento, nota mínima, intentos y costo del comodín) salen del perfil (`/api/student/me`), no se escriben a mano.

### Avisos dentro de la plataforma ([`server/services/studentNotifications.js`](server/services/studentNotifications.js))
Además del correo, el estudiante recibe un aviso en la plataforma cuando el admin:

| Evento | Aviso | Lleva a |
| :--- | :--- | :--- |
| Responde o cierra un reporte (sección 10.13) | «Respondieron tu reporte» / «Revisaron tu reporte», con la respuesta | El curso |
| Reabre un video o un minijuego (sección 10.14) | «Se reabrió un paso de tu curso», con el paso y el motivo | La práctica del minijuego o el curso |
| Concede un intento del examen (sección 10.14) | «Tienes un intento adicional del examen», con el motivo | El examen |
| Envía un correo de refuerzo (sección 10.16) | «Mensaje de tu coordinador: …», con el texto del correo | El curso |

El aviso se crea en la misma transacción que la decisión del admin (el refuerzo, después de encolar el correo). La reinvitación de «Sin activar» no deja aviso, porque esa persona todavía no entra.

Se ven en la campana **🔔** del encabezado del curso, con el número de avisos sin leer. Se actualiza al abrir la página y al volver a la pestaña. Al abrir un aviso se marca como leído y lleva a su enlace; también se pueden marcar todos.

| Endpoint | Descripción |
| :--- | :--- |
| `GET /api/student/notifications` | Los 30 más recientes y cuántos no se han leído. Solo estudiantes (403 para el admin) |
| `POST /api/student/notifications/read` | `{ ids? }`: marca como leídos esos (hasta 100) o todos. Responde los que quedan sin leer |

### Enforce de Secuencialidad Backend
El endpoint `POST /api/progress/:moduleId` valida en el servidor la lista ordenada `COURSE_STEPS`. Para marcar cualquier paso `n`, el paso `n-1` debe existir previamente en estado `'completed'` en `course_progress`; repetir un paso ya completado responde éxito sin cambios. **Todo minijuego** exige además **al menos una partida terminada** (`simulator_attempts` con `status = 'completed'`). Antes, los minijuegos sin escena en el simulador se podían finalizar sin jugar. Uno pendiente no admite partidas en producción, así que ahí el estudiante no puede finalizarlo ni avanzar más allá (sección 6). El administrador es la excepción: en modo revisión abre cualquier paso y nada se registra (sección 10.11). El módulo `'exam'` está protegido contra marcado manual: solo el endpoint `/api/submit-exam` puede otorgarlo tras calificar formalmente con la nota mínima (90%). Los conteos de avance (bloqueo del examen, estándar IES, CSV, recordatorios) solo cuentan pasos de la malla vigente.

### Control de Visualización en Videos ([`VideoPlayer.js`](client/src/components/VideoPlayer.js))
* **Detección de Adelanto No Autorizado (Anti-Scrubbing):** Si el estudiante intenta saltar a una marca de tiempo superior a la observada de forma continua (+2 segundos de tolerancia), el reproductor revierte inmediatamente el cursor al tiempo máximo visto legítimamente y muestra una advertencia visual.
* **Velocidad máxima 1.5x (desde el 2026-12-13; antes 2x):** el menú del navegador ofrece hasta 2x. Si el estudiante elige más de 1.5x, el reproductor vuelve a 1.5x y muestra «La velocidad máxima es 1.5x» (evento `ratechange`, `MAX_PLAYBACK_RATE` en `VideoPlayer.js`). El tope rige también después de completar el video. El admin en modo revisión no lo tiene.
* **Condición de Finalización:** El callback `onComplete` únicamente se dispara cuando el usuario ha reproducido al menos el **90%** de la duración del video de forma continua. Si la API rechaza el registro, la página lo avisa con el motivo.
* **Tiempo mínimo en servidor (producción):** el bloqueo de adelanto ocurre en el navegador, así que la API no confía solo en él. Al primer *play*, el reproductor llama a `POST /api/progress/:moduleId/start` (queda en `video_views`). En producción, `POST /api/progress/:moduleId` de un video solo se acepta si desde ese inicio pasó el tiempo de verlo al 90 % a 1.5x, la velocidad máxima del reproductor, menos 5 s de margen: `⌊duración × 0,9 / 1,5 − 5⌋` segundos (100 s para el video 1 del módulo 1; con 2x, hasta el 2026-12-13, eran 73 s). `MAX_PLAYBACK_RATE` de [`server/config/curriculum.js`](server/config/curriculum.js) debe coincidir con el del reproductor. Sin inicio registrado o antes de tiempo responde `403` con lo que falta. En desarrollo y en los tests no se aplica, para poder avanzar la malla sin esperar.
* **Duraciones:** viven en `VIDEO_DURATION_SECONDS` de [`server/config/curriculum.js`](server/config/curriculum.js). `scripts/prepare-module-videos.ps1` las imprime listas para copiar. `null` marca un video pendiente: así lo cuenta la preparación del lanzamiento. El test E2E 19 exige que los del módulo 1 tengan duración y que cada video sea coherente: con duración, su `videoSrc` apunta a `/videos/moduloN/M0N_V0k_….mp4`; sin ella, al placeholder.
* **Retomar donde quedó** ([`server/services/videoResume.js`](server/services/videoResume.js)): el reproductor guarda la posición cada 10 s mientras se reproduce, al pausar, al terminar y al salir de la página (`POST /api/progress/:moduleId/position`, `{ position, maxWatched }`). Al volver, en cualquier dispositivo, retoma ahí (`GET`) y avisa «Retomas en 1:23, donde lo dejaste», con **Ver desde el inicio**. Si había quedado a menos de 3 s del final, empieza de nuevo.
  * Hasta dónde llegó (`maxWatched`) nunca baja. Con ese dato el bloqueo de adelanto deja moverse por lo ya visto, no más allá.
  * Solo sirve para retomar: no cuenta como visto ni reemplaza el tiempo mínimo del servidor, así que un valor inflado no sirve para saltarse el video. Por eso no exige la promoción abierta.
  * Respeta la secuencia (`403` si el video está bloqueado). El modo revisión del admin no guarda nada, y abrir el curso sin reproducir no marca el video como empezado.
* **Subtítulos:** el reproductor muestra una pista WebVTT en español si el paso declara `captionsSrc` en `client/src/lib/courseConfig.js` (por ejemplo `captionsSrc: '/videos/modulo1/M01_V01_SER.vtt'`). El archivo va junto al video, en `client/public/videos/moduloN/`, protegido con la misma sesión. HeyGen exporta los subtítulos en SRT o VTT; un SRT se convierte a VTT cambiando la coma de los milisegundos por punto y agregando la cabecera `WEBVTT`. Hoy ningún video los declara.

---

## 6. Simulador y Puntos de Reserva

Los estudiantes acumulan **Puntos de Reserva** al jugar los minijuegos del simulador Unity WebGL (proyecto `Simulador_ArcoEnC_M01` del monorepo). Estos puntos se canjean por el comodín 50/50 en el examen final.

### Contrato Plataforma ↔ Simulador
La **API es la dueña de la correlación**: decide qué escena y fase juega cada paso y cuántos puntos vale cada resultado. Unity solo juega lo que se le indica y reporta hechos. Unity **nunca** llama a la API; habla con la página contenedora, que ya tiene la sesión del estudiante.

```
Página /course/practice/m1_s1 (SimulatorView.js)
  1. POST /api/simulator/attempts { stepId }          → { attemptId, scene, phase }
  2. <iframe src="/webgl/index.html?attempt=…&step=m1_s1&scene=Simulador&phase=1[&motion=reduce][&layout=compact]">   (mismo origen)
Unity WebGL (plantilla CArmEmbed + PuentePlataforma + ArcoEnC_Plataforma.jslib)
  3. Lee el paso (WebLaunchContext) y arma su minijuego (Cascaron + RegistroDeJuegos); el estudiante juega
  4. postMessage → { source: "carm-sim", v: 1, type: "phase-result", attemptId, stepId,
                     phase, score, maxScore, passed, errorCount, doseMsv, timeSeconds,
                     errors: [{ code, message, atSeconds }] }
Página
  5. Acepta el mensaje solo si event.source es su iframe, el origen es el propio y
     attemptId/stepId coinciden → POST /api/simulator/attempts/:attemptId/result
API
  6. Valida, decide los puntos y responde { tier, pointsAwarded, reservePoints }
Página → Unity
  7. postMessage { source: "carm-host", v: 1, type: "phase-ack", tier, pointsAwarded, … }
     (la plantilla lo reenvía a PuentePlataforma.OnHostMessage y la pantalla de cierre muestra el resultado)
```

Otros mensajes del simulador: `ready` (Unity cargó) y `load-error`. Endpoints ([`server/routes/simulator.js`](server/routes/simulator.js)):

| Endpoint | Descripción |
| :--- | :--- |
| `GET /api/simulator/steps/:stepId` | Estado del minijuego: escena y fase, partidas terminadas, puntos ganados y `scoredAttempt` (la única partida con puntos: `null` si aún no se jugó, o `{ attemptId, status, tier, pointsAwarded }` con `status` `started`, `completed` o `abandoned`). Campos de disponibilidad: `available` (la escena está en el build y se juega en Unity), `inDevelopment` (pendiente) y `canSimulate` (la API admite partidas: siempre fuera de producción, y en producción solo si está listo). Un paso inexistente responde `404`. También informa `practiceAttempts`, las partidas de práctica libre, que no entran en las partidas ni en los puntos. |
| `POST /api/simulator/attempts` | Crea una partida. Exige el paso previo completado (403): la fase N de un módulo solo se juega después de su video N. Responde 404 si el paso no es un minijuego de la malla y 409 si es un minijuego pendiente en producción. **Una sola partida con puntos por fase:** si ya existe, responde 409 con `code: 'SCORED_ATTEMPT_USED'`; si estaba abierta (el estudiante recargó o abrió otra pestaña), la cierra como abandonada con 0 puntos y responde 409 con `code: 'SCORED_ATTEMPT_ABANDONED'`. Va en una transacción con la fila del estudiante bloqueada: cinco clics a la vez abren una sola. Con `practice: true` crea una partida de práctica libre, que solo se admite con la fase ya jugada (409 si no). |
| `POST /api/simulator/attempts/:id/abandon` | Cierra una partida que quedó abierta: `abandoned`, 0 puntos y, si era la partida con puntos, el paso queda completado. La página lo llama al volver con una partida con puntos abierta. Repetirlo responde `{ abandoned: false }`. |
| `POST /api/simulator/attempts/:id/result` | Registra el resultado de la fase y otorga los puntos. Si es la partida con puntos, el paso queda completado en la misma transacción (`stepCompleted: true`) y se habilita el video siguiente. Acepta el detalle de errores opcional `errors` (ver «Detalle de Errores de la Partida»). Una partida abandonada responde 409. Responde `{ tier, pointsAwarded, reservePoints, stepCompleted, stepPointsEarned, stepPointsMax, stepCapReached }`. |

### Detalle de Errores de la Partida ([`server/services/simulatorErrors.js`](server/services/simulatorErrors.js))
Además de `errorCount`, Unity envía en `phase-result` la lista `errors`: qué hizo mal el estudiante y en qué segundo de la partida. El admin la ve en la ficha del estudiante («Ver partidas», sección 10.10) al revisar un caso reportado.

* **Formato:** hasta 50 elementos `{ code, message, atSeconds, caseId }` (`caseId`, opcional, es el caso clínico en el que ocurrió; uno mal formado se descarta sin rechazar la partida). `code` tiene hasta 40 caracteres (letras, números, `_`, `.` y `-`); `message` se recorta a 200 caracteres; `atSeconds` va de 0 a 86 400 y se redondea a una décima (si no es válido, queda vacío).
* **Validación:** `SimulatorView` reenvía la lista (máximo 50) en `POST /api/simulator/attempts/:id/result`. Una lista mal formada responde `400` y la partida no se registra. Se guarda en `simulator_attempts.error_detail` (migración 7).
* **Compatibilidad:** el campo es opcional. Un build anterior solo envía `errorCount`: sus partidas se registran igual y la ficha no muestra detalle.
* **En Unity:** `SesionDeJuego.AnotarIntentoFallido` (y `AnotarError`, en `Simulador/Logica`) anota cada error con su código, el mensaje, el segundo de la partida y el caso (`ErrorAnotado`, hasta 50: `ReglasDePuntaje.MaximoErroresAnotados`). Al terminar, `ReportePlataforma.Construir` los pasa a `PhaseResultMessage.errors` y `PuentePlataforma.NotifyPhaseResult` los envía. Para que un cambio llegue a la plataforma hay que regenerar el build WebGL (sección 12.5).

**Códigos:** cada minijuego tiene los suyos (68 en total), definidos como constantes en `Simulador/Logica` (por ejemplo `MaestroDeConsola.CineUsado = "CM_CINE_MODE_USED"`). La lista de cada juego y su significado está en [`docs/rediseno_minijuegos.md`](docs/rediseno_minijuegos.md), en el apartado «Errores» de cada minijuego. La prueba unitaria [`tests/unit/codigos-de-error.test.js`](tests/unit/codigos-de-error.test.js) exige que los dos coincidan. Hasta F6 aquí había una tabla con los códigos de los minijuegos anteriores (ProtocolZero, BeamMaster, IsocenterCommand), que ya no existen.

### Regla de Puntos por Fase ([`server/config/reservePoints.js`](server/config/reservePoints.js))
| Resultado | Condición | Puntos |
| :--- | :--- | :--- |
| Perfecta | Aprobó, ≥ 70 % y 0 errores | **10** |
| Intermedia | Aprobó y ≥ 70 %, con errores | **5** |
| No aprobada | No aprobó, < 70 % o se agotó el tiempo | **0** |

El 70 % es `ReglasDePuntaje.PuntajeAprobacion` del simulador (`Simulador/Logica/ReglasDePuntaje.cs`). «Perfecta» se mide por errores y no por puntaje: el puntaje también premia la eficiencia (disparos y dosis frente a la referencia experta del caso), así que una partida sin errores puede quedar por debajo de 100. En la tabla de la sección 15.3.11, Control del Haz terminó con 97 y 0 errores.

### Reglas de Negocio en Servidor
1. **Techo Global:** máximo 500 Puntos de Reserva por estudiante (la partida suma solo hasta el techo).
2. **Una sola partida con puntos por fase (decisión del 2026-12-02):** cada minijuego (fase del simulador) se juega con puntos una sola vez: la primera partida. Así los Puntos de Reserva, que pagan el comodín del examen, no son ilimitados. Al terminarla, el paso queda completado solo (ya no hay botón «Finalizar Práctica») y se habilita el video siguiente; reprobar también completa la fase, con 0 puntos.
   * **Antes de empezarla**, la página muestra un aviso: si se cierra la pestaña, se recarga o se corta la conexión, la partida cuenta como jugada con 0 puntos; conviene hacerla con tiempo libre y buena conexión.
   * **Abandono:** una partida con puntos que queda abierta se cierra como `abandoned` (0 puntos, nivel `failed`) cuando el estudiante vuelve a la página o intenta empezar otra, y el paso queda completado. Ante una falla técnica, el admin puede reabrir la fase (sección 10.14): anula la partida y devuelve la única partida con puntos.
   * **Después**, la práctica libre es ilimitada y nunca suma.
   * El tope de 50 puntos por minijuego (`MAX_POINTS_PER_PRACTICE_STEP`) sigue en el código, pero con una sola partida por fase el máximo real es 10.
3. **Duración mínima de partida (producción):** un resultado solo se acepta si desde que la API creó el intento pasaron al menos `minSeconds` del catálogo (30 s; incluye la carga de Unity). Uno más rápido solo puede venir de un envío automatizado y responde `422`. En desarrollo no se aplica, para que la simulación y los tests sean inmediatos.
4. **Idempotencia:** reenviar el resultado de una partida devuelve el mismo registro con `duplicate: true` y no suma puntos.
5. **Correlación:** la fase reportada debe coincidir con la del intento (422) y el intento debe pertenecer al estudiante (404).
6. **Plausibilidad de tiempo:** el tiempo de juego reportado no puede superar el tiempo real transcurrido desde que el servidor creó el intento (+5 s de margen; 422).
7. **Sin puntos tras jugar la fase:** con la fase jugada no se crean partidas con puntos (409).
   **Práctica libre** (Fase 6): con la fase jugada, la página ofrece **🔁 Practicar sin puntos**, sin límite. Esas partidas (`practice: true`, migración 11) se juegan igual en Unity y se registran con su nivel, pero no suman Puntos de Reserva. Tampoco cuentan para finalizar, para el mejor nivel, para las alertas ni para el seguimiento, y van a `exam_logs` como `SIM_PRACTICE`. La ficha del admin las lista con la marca «Práctica libre» y «Mi progreso» las cuenta aparte. Al reabrir el minijuego se anulan junto con las demás.
   Las partidas **anuladas** al reabrir un minijuego (sección 10.14) no cuentan para finalizarlo, para el tope por minijuego ni para las estadísticas. Un resultado para una partida anulada responde 409.
8. **`/api/add-points` es solo de desarrollo y pruebas:** en producción responde 404. Exige `source` válido (paso práctico de la malla) y no completado.
9. **Comunicación WebGL segura:** el build se sirve desde el mismo origen (`client/public/webgl`), Unity publica con `targetOrigin` = su propio origen y `SimulatorView` descarta mensajes que no vengan de su iframe. No hacen falta variables `NEXT_PUBLIC_SIMULATOR_*`.

### Casos Clínicos de los Minijuegos ([`server/services/simulatorCases.js`](server/services/simulatorCases.js))
Decisión del 2026-12-02: como cada fase se juega una sola vez con puntos, compañeros de una misma promoción podían pasarse las respuestas. Ahora cada fase tiene un **banco de 6 casos** y la API **sortea 3 por partida** (también en práctica libre). En cada caso cambian los datos que deciden la respuesta (lado, contextura, espesor, posición de inicio, qué elemento está dañado, qué muestran las proyecciones); la técnica que se enseña no cambia.

**Flujo:**
1. `POST /api/simulator/attempts` sortea los casos con `crypto.randomInt`, guarda sus ids en `simulator_attempts.case_ids` (migración 24) y los devuelve en `cases`.
2. La página de práctica se los entrega a Unity (`{ type: 'attempt-cases', attemptId, casesJson }`) cuando el build avisa `ready`, o cuando Unity los pide con `request-cases` (`PuentePlataforma.RequestCases`, `WebGL_NotifyHost` en el jslib).
3. Unity no arranca la partida sin casos: `Cascaron` los pide con `CaseSession.Require` (`Web/CaseSession.cs`) y muestra «Preparando los casos…» hasta recibirlos.
4. Cada minijuego los lee en `CargarCasos` con su propio tipo, derivado de `CasoBase` (`Nucleo/JuegoBase.cs`: `id`, `title`, `context` y `referencia`, leídos con `JsonUtility`), y los juega en orden. Cada error que anota lleva el id del caso (`ErrorEntry.caseId`). La API lo guarda en el detalle de errores, y la ficha del admin muestra los `caseIds` de cada partida.

**El build no trae casos.** Abierto fuera de la plataforma (`/webgl/index.html?phase=3` a mano) muestra «Abre el simulador desde el curso» y no deja jugar. Así no se pueden ver las fases siguientes por adelantado. En el editor (QA), `CaseSession` lee el mismo banco del monorepo (`ArcoC/server/config/simulatorCases/<paso>.json`) y elige 3 casos al azar. Cada partida del menú de pruebas sortea los suyos. Hasta el 2026-12-11, la segunda partida después de «Volver» recibía los casos de la primera, que eran de otro banco.

**Bancos** ([`server/config/simulatorCases/`](server/config/simulatorCases)): un JSON por paso con `stepId`, `reviewStatus` y `cases` (cada caso con `id`, `title`, `context` y sus datos). Un banco inválido detiene el arranque del servidor con el motivo. Opcionales:
* `casesPerGame`: de 1 a 3 (por defecto 3). Hoy ningún banco lo usa: los 15 minijuegos juegan 3 casos. Hasta F2 lo usaba Protocolo Cero (1 caso por partida); su reemplazo, Sala Segura, juega 3.
* `group`: Comando Isocentro sortea **uno por grupo, en orden**: 1) centrado con traslación, 2) despeje con angulación, 3) oblicua con rotación orbital. Cada posición de la partida es un tipo de maniobra.

**Qué cambia entre casos:** lo describe la lista «Casos» de cada minijuego en [`docs/rediseno_minijuegos.md`](docs/rediseno_minijuegos.md). Los datos de cada caso están en su banco. Hasta F6 aquí había una tabla por fase que se quedó con los juegos anteriores.

**Puntaje:** los 15 minijuegos usan las mismas reglas (`ReglasDePuntaje`, sección 15.3.2): 25 puntos por caso resuelto, hasta 8 de bono por eficiencia, −10 por error y 1 más si no hubo errores (3 × 33 + 1 = 100). Se aprueba con 70.

**Revisión clínica pendiente:** los 90 casos los redactó Claude a partir del contenido del curso y criterios habituales (AO, distancia punta-ápex de Baumgaertner, Grashey, Judet, Shuler 2013, Vosbikian 2014, Lee 2012). Todos los bancos dicen `"reviewStatus": "pendiente_revision_clinica"` y la prueba unitaria lo exige hasta que un clínico los revise. Al aprobarlos se cambia el estado y la prueba.

**Pruebas:**
* [`tests/unit/casos-clinicos.test.js`](tests/unit/casos-clinicos.test.js) valida el formato de los bancos y el sorteo (distintos, uno por grupo en Comando Isocentro, sin casos que nunca salgan). También comprueba que la respuesta **cambie entre casos** (si todos tuvieran la misma, copiar volvería a funcionar), que cada valor se alcance con los controles del minijuego y que ninguna etiqueta delate la respuesta.
* La suite 19 verifica que la API sortea y guarda los casos, que la práctica libre también los recibe y que la página se los entrega al simulador.

### Análisis por Caso Clínico ([`server/services/caseAnalytics.js`](server/services/caseAnalytics.js))
`GET /api/admin/analytics/cases?cohort=` (solo admin) y la página **📊 Análisis por caso clínico** (`/admin/analisis-casos`, enlazada desde la pestaña de seguimiento con la promoción elegida). Por cada fase y cada caso del banco muestra:
* **Partidas:** las partidas con puntos que lo jugaron, y cuántas quedaron abandonadas.
* **Errores:** el total, los errores por partida y los 3 códigos más frecuentes, con su mensaje al pasar el cursor.

Solo cuentan las partidas con puntos de estudiantes reales: no entran la práctica libre, las partidas anuladas ni los estudiantes de prueba. Los errores sin `caseId` (builds anteriores) se informan aparte como «sin caso».

Un caso con al menos 3 partidas y el doble de errores por partida que el promedio de su fase se marca con ⚠️: es más difícil que los demás o está mal planteado, y es el primero que conviene que revise un clínico. Pruebas: [`tests/unit/analisis-casos.test.js`](tests/unit/analisis-casos.test.js), suite 27 (API y página) y suite 55 (axe).

### Catálogo del Simulador ([`server/config/simulatorCatalog.js`](server/config/simulatorCatalog.js))
Cada uno de los 15 minijuegos de la malla tiene su entrada `{ scene, phase, minSeconds, minigameId, title, ready }`. Desde la etapa F6 (2026-12-10) **todos usan `scene: 'Simulador'`**, la única escena del build, que arma el juego según el paso; la fase es el número del minijuego dentro del módulo (`mN_sK → K`). La suite 26 lo verifica. `scene` se mantiene en la URL y en `simulator_attempts` por compatibilidad: las partidas guardadas antes conservan `Modulo0N`.
* **`minigameId`:** estable aunque el juego se haya rediseñado (por ejemplo, `M04_MG2_KneeLaserAlignment` es hoy «Ortogonalidad y Láser»), para no partir la analítica por minijuego.
* **Los 15 con `ready: true`.**
* **`minSeconds`:** 30 en todos; se ajusta con datos reales de juego.

Cuando un minijuego tiene `ready: false`:
* **Práctica:** se muestra «Práctica en desarrollo» y nunca carga Unity.
* **En producción:** `POST /api/simulator/attempts` responde `409` y el paso no se puede finalizar.
* **En desarrollo y pruebas:** la API sí admite partidas, así que los botones de simulación (solo en desarrollo) permiten recorrer el curso completo.

La regla es una función pura, `attemptBlockReason(stepId, { production })`, que la suite 26 prueba en ambos entornos.

### Cómo incorporar el siguiente módulo (proceso repetible)
1. **Videos:** dejar los masters `M0N_V0k_<Tema>.mp4` (también sirve el nombre anterior, `M0N_V0k_Master_<Tema>.mp4`) en la subcarpeta del módulo (`<carpeta de masters>\M0N\`) y ejecutar `scripts/prepare-module-videos.ps1 -Module N -SourceDir <carpeta de masters>`. Al final imprime el `videoSrc` y la duración de cada video.
2. **Malla:** los pasos del módulo ya existen (6 por módulo). Reemplazar los `null` de `VIDEO_DURATION_SECONDS` en `server/config/curriculum.js` por las duraciones que imprimió el script, y en `client/src/lib/courseConfig.js` poner títulos, descripciones y `videoSrc: '/videos/moduloN/...'`. Si hay subtítulos, agrega también `captionsSrc` con su `.vtt`.
3. **Unity:** escribir el juego en `Assets/Simulador/Juegos/MN` (reglas en `Logica/` con pruebas de EditMode) y registrarlo en `Nucleo/RegistroDeJuegos.cs` con su paso. Si la plataforma pide un paso que no está registrado, el simulador muestra un aviso y no se juega.
4. **Catálogo:** en `simulatorCatalog.js`, ajustar `minigameId` y `title` de cada `mN_sK` y poner `ready: true` (`scene` es siempre `'Simulador'`).
5. **Build:** en Unity, menú **CArm → Build WebGL para ArcoC** (genera `client/public/webgl`).
6. **Pruebas y documentación:** ejecutar la suite y actualizar este documento. La tarjeta «Preparación del lanzamiento» del panel deja de listar el módulo.

### Interfaz del Simulador (uGUI) ([`Simulador/Kit/Ui.cs`](../Simulador_ArcoEnC_M01/Assets/Simulador/Kit/Ui.cs))
La interfaz se arma por código con uGUI y TextMeshPro: no hay HUD guardado en la escena. Al arrancar, el `Cascaron` crea un solo lienzo (`Canvas` *Screen Space - Overlay*, `CanvasScaler` *Scale With Screen Size* con referencia 1920×1080 y `match` 0,5) con la barra superior, la tarjeta de la Dra. Nova y el área del minijuego. La barra superior muestra el título, el caso, la dosis con los disparos («Tu dosis: 2,4 µSv · 3 disparos», en los 15 juegos desde el 2026-12-11), el tiempo y el puntaje, y a la derecha el botón «Sonido: sí / Sonido: no» (desde el 2026-12-12), que silencia todo el juego con `AudioListener.volume` y se recuerda en el navegador con `PlayerPrefs` (en WebGL, IndexedDB).
* **Kit (`Assets/Simulador/Kit`):** piezas que comparten los 15 minijuegos, colocadas por anclas y sin grupos de layout:
  * `Ui`: atajos de paneles, textos y botones.
  * `TarjetaNova`: misiones, consecuencias y tutor con lectura obligatoria.
  * Controles: `Perilla`, `PedalDeExposicion`, `MonitorFluoroscopico`, `Dosimetro`, `SalaVista`, `Arrastrar` (`PiezaArrastrable`, `ZonaDeSoltar`, `BotonSostenido`) y `DictadoOrdenes`.
  * `Pantalla` y `AreaDeToque`: el diseño compacto para teléfono (desde el 2026-12-13, secciones 15.3.25 y 15.3.26).
  * `Cierre`: resultado de la partida y estado del envío a la plataforma.
  * `AudioSimulador`: sonidos sintetizados en memoria, sin archivos de audio. Desde el 2026-12-12 mezcla al final del cuadro los efectos que llegan juntos, con las reglas de `Logica/MezclaDeEfectos.cs` (sección 15.3.19).
* **Paleta y fábrica (`Plataforma/UI/CyanNeonUiFactory.cs`):**
  * Contenido: los colores cian de los videos y la creación de paneles, textos anclados y botones.
  * Color de los botones: el fondo va solo en su `Image`, y el `ColorBlock` solo cambia el brillo. uGUI multiplica los dos, así que pintar ambos oscurecía los botones y escondía el resaltado.
  * Tamaños: el texto de los botones se escala ×1,2 (`WorkspaceTextScale`) y el ajuste automático no baja de 14 px (`MinReadableFontSize`).
* **Respuesta a cada acción (`Plataforma/UI/HudJuice.cs`, skill craft-game-floors):**
  * Acierto: el puntaje cuenta hacia el valor nuevo y salta, con un «+N» flotante y partículas verdes.
  * Error: «-10» rojo, destello del borde y sacudida corta.
  * Disparo: chispas cian sobre el monitor del juego (en los juegos de sala, sin monitor, no salen: la nube de dispersión ya responde al disparo) y la dosis de la barra superior, que rebota. El disparo de un toque suena con un pitido corto de exposición (`AudioSimulador.DisparoCorto`, desde el 2026-12-11); el pedal sostenido suena mientras dura.
  * Fin de partida: destello, cartel con rebote y confeti.
  * El sonido lo pone `AudioSimulador`.
* **Texto:** TextMeshPro con LiberationSans SDF, la fuente predeterminada de TMP Settings. Su atlas de respaldo, `LiberationSans SDF - Fallback`, es dinámico y tiene *Clear Dynamic Data On Build*: se versiona vacío y, si aparece modificado en `git status`, no es un cambio para subir.
* **Pantalla completa en la plataforma (`SimulatorView`):**
  * El botón «⛶ Pantalla completa» pone el marco entero en pantalla completa con la Fullscreen API y pide orientación horizontal donde el navegador lo permite.
  * Donde la API no existe para un iframe (Safari en iPhone), el mismo botón cubre la ventana con CSS (`.simulator-immersive`).
  * Se sale con «✕ Salir» o con Escape. Desde el 2026-12-13, «✕ Salir» va arriba en una franja de 52 px a la derecha del juego, de 44 px de ancho, y no encima del juego: tapaba los botones de su esquina de abajo a la derecha, donde el diseño compacto pone varios (sección 15.3.25). El juego ocupa el resto, 792×390 px en un teléfono de 844×390.
* **Aviso de pantalla chica (`SimulatorView`, desde el 2026-12-12):** si el lado corto de la pantalla mide menos de 500 px, como en un teléfono, el botón para empezar abre primero el diálogo «Mejor en una tableta o un computador» (`#small-screen-dialog`). Recomienda abrir el paso en un equipo más grande con la misma cuenta, recuerda que los videos y el examen sí se hacen en el teléfono y, para quien siga, pide el teléfono horizontal y la pantalla completa. No bloquea: «Seguir en este equipo» continúa con lo de siempre (el aviso de la partida con puntos o la práctica) y no vuelve a preguntar en esa página; «Ahora no» no abre nada. Quien sigue abre el simulador en su diseño compacto (abajo). Se mide la pantalla (`window.screen`) y no la ventana, para no avisar en un computador con la ventana angosta (sección 15.3.21).
* **Diseño compacto para teléfono (desde el 2026-12-13):** en un teléfono, la plataforma agrega `layout=compact` a la URL del simulador. La barra, la Dra. Nova, el cierre, las fichas de la sala y el dosímetro pasan a controles de al menos 44 px y letras más grandes en los 15 juegos. Los 15 juegos cambian además su disposición: lo que hay que mirar queda a la izquierda y los controles van en renglones de alto fijo; en los juegos por etapas, la columna derecha muestra solo los de la etapa en curso (secciones 15.3.25 y 15.3.26, etapas 1 y 2 del rediseño).
* **Historial:** hasta F6 esta sección describía el HUD de las escenas anteriores (`CArmUIController`, `ModuleSceneHudController`, `ResponsiveHUDLayout`, los *binders* de los módulos 2–5 y `MinigameBase`) y sus correcciones de diciembre de 2026. Esas escenas y clases se retiraron con el simulador nuevo (sección 15.3). El detalle queda en el historial de git.

### Atlas Radiológico Ilustrativo
> **Revisión legal (2026-12-01, L-11):** las imágenes del atlas se crearon con inteligencia artificial (HeyGen) para el curso. El panel ya no las presenta como «oficiales de la AO Foundation» ni como «Casos Reales AO Trauma», ni usa la marca AO en los títulos: dice que son ilustrativas, creadas con IA, y que no son casos clínicos reales ni material de la AO Foundation. Las lecturas pueden citar los principios de la AO como referencia bibliográfica.

[`SimulatorView.js`](client/src/components/SimulatorView.js) incorpora un componente de **Atlas Clínico Intraoperatorio** contextualizado para cada estación de práctica:
* **Módulo 1:** Espectro, 5 densidades radiológicas y signos de fracturas ocultas (lipohemartrosis en codo, escafoides carpiano, Lisfranc).
* **Módulo 2:** Física de dispersión Compton (regla 80-20-2%), distancia de seguridad 2m/3m, cuidado de blindajes plomados y daño en cristalino (ICRP 118).
* **Módulo 3:** Geometría isocéntrica, control 3D intraoperatorio vs 2D y supresión de sobrecarga del ABC ante implantes masivos de osteosíntesis.
* **Módulo 4 (Miembro Inferior):** Posicionamiento en mesa de tracción ortopédica, punto de entrada cefalomedular y mortaja de tobillo a 15°-20° con rotación interna.
* **Módulo 5 (Miembro Superior y Columna):** Posición en silla de playa para húmero, inclinación tangencial de radio distal (11°-15°), control de tornillos dorsales sobre el tendón extensor largo del pulgar (EPL) y penetración en C7-T1.
Los alumnos pueden inspeccionar cualquiera de las referencias en modal de alta resolución directamente antes o durante la simulación técnica.

---

## 7. Examen Final y Reglas de Negocio

El examen final evalúa la competencia global en radioprotección y manejo del equipo.

```mermaid
sequenceDiagram
    autonumber
    actor Estudiante as Estudiante (Browser)
    participant UI as Exam Page
    participant WS as Socket.IO Server
    participant API as Express API
    participant DB as Base de Datos

    Estudiante->>UI: Clic en "Empezar Examen"
    UI->>UI: Enciende la cámara (si falla: aviso y NO se consume intento)
    UI->>API: POST /api/start-exam
    API->>DB: Transacción: exam_attempts +1, exam_in_progress = 1, fija exam_question_ids (10 que no haya visto) y registra el intento en exam_attempts
    API-->>UI: { success, questionCount, attemptsUsed, maxAttempts, timeLimitMinutes, deadlineAt } (409 si ya aprobó · 403 sin intentos o curso incompleto en prod)
    UI->>WS: reenvía el último latido (confirmSupervision): la supervisión queda registrada desde el inicio del intento
    UI->>API: GET /api/questions
    API-->>UI: Preguntas del intento abierto (409 si no hay intento)

    loop Durante el Examen
        UI->>WS: emit('start_exam') con el primer latido real, luego emit('proctoring_heartbeat') cada 3 s
        Note over WS: Cada latido con rostro se registra en el intento (exam_attempts.proctoring_*).<br/>Monitor cada 10 s.<br/>Si >15 s sin señal: emit('proctoring_warning')<br/>Si >30 s o 3 ciclos sin rostro / identidad: emit('exam_suspended') y cierra el intento
        opt Comodín 50/50
            UI->>API: POST /api/use-wildcard { question_id }
            API->>DB: Debita 100 pts (solo dentro del intento y sobre sus preguntas)
            API-->>UI: { eliminate_options: ['a', 'c'], reservePoints: 50 }
        end
    end

    Estudiante->>UI: Clic en "Enviar Respuestas"
    UI->>WS: emit('end_exam') (fin de la supervisión)
    UI->>API: POST /api/submit-exam { answers }
    API->>DB: Exige el intento abierto y exactamente sus preguntas, dentro de su hora límite y con supervisión continua; califica contra BD
    Note over API: Fuera de tiempo → 409 EXAM_EXPIRED (intento 'expired')<br/>Sin supervisión continua → 409 PROCTORING_MISSING / PROCTORING_GAP (intento 'unsupervised')
    API->>DB: Transacción: exam_score = MAX(actual, previo) y cierra el intento
    alt Calificación >= 90%
        API->>DB: INSERT INTO course_progress (module_id = 'exam')
        API-->>UI: Aprobado (Habilita descarga de certificado)
    else Calificación < 90%
        API-->>UI: Reprobado (puede reintentar si attempts < 3)
    end
```

### Reglas Críticas Implementadas:
* **Reglas en un solo lugar:** viven en [`server/config/examRules.js`](server/config/examRules.js) y cambiar un valor ahí actualiza todos los textos.
  * Valores: preguntas por intento (10), nota mínima (90%), intentos (3), costo del comodín (100 puntos), tamaño del banco oficial (50), tiempo máximo por intento (30 min, `EXAM_TIME_LIMIT_MINUTES`, con 60 s de margen de red) y hueco máximo de supervisión (60 s, `PROCTORING_MAX_GAP_SECONDS`).
  * Los usan el API, el estándar IES, el certificado, el acta y los correos.
  * `/api/student/me` (y el login) los entrega al frontend en `exam: { questionCount, passScore, wildcardCost, maxAttempts, attemptsUsed, attemptsLeft, inProgress, timeLimitMinutes, deadlineAt, passed, history }` (`deadlineAt`: hora límite del intento abierto, o `null`).
  * `history` es el historial de intentos, sin las preguntas: `{ number, status, score, questionCount, startedAt, finishedAt }`.
* **Sin preguntas repetidas entre intentos ([`server/services/examQuestions.js`](server/services/examQuestions.js)):** cada intento toma primero preguntas que el estudiante no vio en sus intentos anteriores (`exam_attempts.question_ids`).
  * Con el banco oficial de 50, los 3 intentos de 10 (30 preguntas) nunca repiten una.
  * Si el banco no alcanza (un banco menor, o intentos extra que conceda el admin), completa con las vistas hace más intentos.
  * El orden final es aleatorio. La selección es una función pura que la suite 26 prueba con bancos de 5, 25 y 50 preguntas.
* **Intento abierto obligatorio:** `/api/start-exam` abre el intento y fija su set de preguntas. Sin intento abierto, `/api/questions`, `/api/submit-exam` y `/api/use-wildcard` responden `409`. Así no se pueden ver preguntas sin consumir un intento ni enviar exámenes sin pasar por el límite de 3.
* **Set de preguntas fijo por intento:** recargar la página devuelve las mismas preguntas. `/api/submit-exam` exige responder exactamente ese set (no se pueden elegir preguntas) con opciones `a`–`d`, y la respuesta no revela qué preguntas fueron correctas.
* **Costo Inmutable del Comodín 50/50:** Fijado rígidamente en el servidor en **100 Puntos de Reserva**. Cualquier parámetro de costo enviado desde el navegador es descartado. Solo se puede usar dentro del intento y sobre una de sus preguntas.
* **Comodín idempotente y saldo atómico (auditoría 2026-11-30):**
  * Cada comodín usado queda en el intento (`exam_attempts.wildcards_used`, migración 16). Repetirlo sobre la misma pregunta (doble clic, reintento de red) devuelve las mismas opciones con `alreadyUsed: true` y no vuelve a cobrar, aunque ya no queden puntos.
  * `/api/questions` devuelve `eliminated_options` en las preguntas donde ya se usó, así que se restauran al recargar o en otro dispositivo.
  * Reiniciar el intento conserva lo ya pagado.
  * El cobro bloquea la fila del estudiante (PostgreSQL) y descuenta solo si el saldo alcanza (`reserve_points >= 100` en la misma sentencia): varios comodines simultáneos nunca dejan el saldo en negativo.
* **Límite de Intentos:** Máximo **3 intentos**, más los adicionales que conceda el admin tras una revisión (`maxAttemptsFor`, sección 10.14); cada clic en "Empezar Examen" consume uno. Si había uno abierto, el nuevo conserva sus preguntas y el anterior queda como `abandoned` en el historial. Antes de empezar, la página muestra los intentos usados y restantes; sin intentos lo explica y deshabilita el botón, y si se llama a la API igualmente, `/api/start-exam` responde `403`. El inicio corre en una transacción que bloquea la fila del estudiante (PostgreSQL): dos inicios simultáneos no consumen el mismo intento ni superan el límite. Al calificar, el intento queda `submitted` con su nota; si lo cierra el proctoring, `suspended`.
* **Tiempo máximo por intento (auditoría 2026-11-30):** `/api/start-exam` fija la hora límite (`exam_attempts.deadline_at`, 30 min desde el inicio) y la devuelve en `deadlineAt`. La página muestra la cuenta regresiva (en rojo los últimos 5 min). Al llegar a cero envía sola el examen si todo está respondido; si no, avisa que el intento quedó cerrado. Pasada la hora límite más 60 s de margen, `/api/questions`, `/api/use-wildcard` y `/api/submit-exam` responden `409 EXAM_EXPIRED` y el intento queda `expired` (evento `EXAM_EXPIRED`). Reiniciar un intento abierto **no da más tiempo**: el nuevo hereda la hora de inicio, la hora límite y la supervisión del anterior. Un intento abierto que ya venció se cierra al reiniciar y el nuevo recibe otro set y otra hora límite.
* **Supervisión continua obligatoria para calificar (auditoría 2026-11-30):** antes el examen se podía enviar por la API sin abrir el socket de supervisión. Ahora cada latido con rostro y sin discrepancia de identidad se registra en el intento (`proctoring_first_ms`, `proctoring_last_ms`, `proctoring_max_gap_ms`; [`server/services/proctoring.js`](server/services/proctoring.js)), como máximo uno cada 5 s por socket. `/api/submit-exam` exige latidos desde el inicio del intento hasta el envío sin huecos de más de 60 s (recarga de la página y carga de los modelos incluidas). Si no los hay, responde `409 PROCTORING_MISSING` o `409 PROCTORING_GAP`, el intento queda `unsupervised`, suma una incidencia de supervisión y se registra `PROCTORING_UNSUPERVISED`. Límite conocido: la detección del rostro y la comparación con el descriptor siguen ocurriendo en el navegador (sección 8).
* **Envío atómico:** la calificación revisa el intento dentro de una transacción que bloquea la fila del estudiante (PostgreSQL): dos envíos simultáneos no califican dos veces.
* **Perfil al día:** al iniciar y al enviar el examen, la página vuelve a pedir `/api/student/me`, así que al volver al curso la nota, el estado de aprobación y los intentos restantes son los reales sin recargar.
* **Bloqueo de Reenvío Aprobado:** Si el estudiante ya aprobó, `/api/start-exam` y `/api/submit-exam` responden `409 Conflict`.
* **Malla completa en producción:** `/api/start-exam`, `/api/questions` y `/api/submit-exam` exigen los 30 pasos completados cuando `NODE_ENV=production`.
* **Calificación Atómica:** La evaluación se calcula únicamente en el servidor comparando las respuestas enviadas contra la base de datos. Se emplea `withTransaction` para garantizar que la nota máxima registrada sea `MAX(puntaje_actual, puntaje_previo)`.
* **Errores visibles:** si la API rechaza las preguntas o el inicio (curso incompleto, intentos agotados, sesión vencida, límite de peticiones), la página muestra el mensaje del servidor con opciones para reintentar o volver al curso.
* **Persistencia de Sesión Local:** La UI guarda las respuestas seleccionadas y opciones eliminadas en `sessionStorage` para resistir recargas; al cargar las preguntas del intento descarta las que no le pertenecen.

---

## 8. Sistema de Proctoring Biométrico (WebRTC + WebSockets)

La supervisión remota en tiempo real se orquesta entre [`useProctoring.js`](client/src/hooks/useProctoring.js) y el monitor de latidos en [`server/services/proctoringSocket.js`](server/services/proctoringSocket.js), que `server.js` conecta con `attachProctoringSocket` (antes vivía en `server.js`; `PLAN_DE_MEJORAS.md` A2).

### Arquitectura de Supervisión
1. **Onboarding:** En `/onboarding`, el alumno captura su rostro. face-api genera un descriptor facial (Float32Array de 128 elementos) que se almacena cifrado en base de datos.
2. **El descriptor registrado no sale del servidor (S-01, 2026-12-01):** antes el navegador lo pedía a `GET /api/student/descriptor` y decidía él mismo si había coincidencia, así que un cliente modificado podía declararla. Esa ruta ya no existe: al abrir la sesión de supervisión (`'start_exam'`) el servidor descifra el descriptor y lo guarda en la memoria de la sesión.
3. **Bucle Local de Detección:** Cada 3 segundos, el Web Worker [`public/workers/proctoringWorker.js`](client/public/workers/proctoringWorker.js) ejecuta `detectSingleFace().withFaceLandmarks().withFaceDescriptor()` sobre un fotograma de la cámara. Si el worker no está disponible, lo hace el hilo principal. Qué hace cada ciclo lo decide `frameRoute` ([`src/lib/proctoringFrames.js`](client/src/lib/proctoringFrames.js), función pura):
   * con el worker libre, se le envía el cuadro;
   * si sigue con el cuadro anterior, el ciclo se salta. Antes caía al hilo principal, cuyos modelos no estaban cargados, y salía un error en la consola;
   * si lleva 10 s sin responder, se da por caído y la supervisión sigue en el hilo principal. Sin esto no saldrían más latidos y el servidor suspendería el examen por pérdida de señal;
   * sin worker (no se pudo crear, falló al iniciar o el navegador no tiene `createImageBitmap`), la detección va al hilo principal, de a un cuadro a la vez y con sus propios modelos.

4. **Verificación de coincidencia en el servidor** (`evaluateHeartbeat` en [`server/services/proctoring.js`](server/services/proctoring.js)): distancia euclidiana entre el vector en vivo y el registrado, con `FACE_MATCH_MAX_DISTANCE = 0.6`:
   $$\text{Distancia} < 0.6 \implies \text{Identidad Confirmada}$$
   * Un latido con rostro y sin un vector válido (128 números finitos) **no coincide**, aunque el cliente declare `isMatch: true`. El vector en vivo no se guarda.
   * Si el estudiante no tiene descriptor registrado, la identidad queda «no evaluable» (`null`) y no se penaliza, como antes.
   * El *ack* del latido devuelve `{ recorded, match }`, y la página actualiza con `match` el aviso de identidad.
   * **Cámara simulada:** en desarrollo, `?skipCamera=true` o `NEXT_PUBLIC_ENABLE_MOCK_CAMERA=true` envían `{ faceDetected: true, isMatch: true }` sin vector. Solo el backend de la suite E2E (`ENABLE_TEST_ENDPOINTS=1`, nunca en producción) acepta ese `isMatch` declarado; con un vector real, manda la comparación.
   * Lo prueban `tests/unit/proctoring-identidad.test.js` y la suite 09.
   * **Límite que queda:** quien suplante al estudiante tendría que fabricar un vector parecido al suyo (por ejemplo, a partir de una foto suya) con un cliente modificado. Ya no basta con declarar «coincide».
5. **Heartbeat WebSocket:** Con el primer latido real (cámara y modelos ya listos) el cliente emite `'start_exam'`, que abre la sesión de supervisión en el servidor; después envía `'proctoring_heartbeat'` cada 3 segundos con `{ faceDetected, descriptor }`: el vector de 128 valores del cuadro actual, o `null` sin rostro. Tras una reconexión del socket se reabre la sesión.
6. **Fin de la supervisión:** al enviar el examen o salir de la página, el cliente emite `'end_exam'`; sin ello, el monitor interpretaría el fin de los latidos como pérdida de señal.
7. **Monitor en vivo** (`createProctoringMonitor`, ciclo cada 10 s): avisa con `proctoring_warning` pasados 15 s sin latido (una vez; se rearma cuando vuelve la señal), suspende pasados 30 s, y suspende tras 3 ciclos seguidos sin rostro o con otra identidad. La suspensión cierra el intento en la base y solo después emite `exam_suspended`. Corrección del 2026-12-01: sin latidos, el último estado seguía «válido» y rearmaba el aviso en cada ciclo, así que se enviaba dos veces entre los 15 y los 30 s. Lo prueba `tests/unit/supervision-socket.test.js` con reloj y socket simulados, junto con la autenticación del socket (token y sesión vigente).

### Librería de Reconocimiento Facial y Modelos
* **Librería:** [`@vladmandic/face-api`](https://github.com/vladmandic/face-api) **1.7.15** (MIT). Es un fork de `face-api.js` y sustituyó a `face-api.js` 0.22.2, sin mantenimiento desde 2020 y basada en TensorFlow.js 1.7. Trae TensorFlow.js 4.22 empaquetado y no tiene dependencias en tiempo de ejecución. Su repositorio está **archivado desde febrero de 2025** y 1.7.15 es la versión final. No hay un fork compatible con mantenimiento activo: el sucesor del mismo autor, `@vladmandic/human`, usa otros modelos y sus descriptores no son compatibles con los ya guardados.
* **Dónde se carga:**
  * **Hilo principal** (enrolamiento en `/onboarding` y respaldo de `useProctoring`): [`src/lib/faceApi.js`](client/src/lib/faceApi.js) importa la librería bajo demanda y solo en el navegador. Un import estático rompe el prerender de Next, porque el TensorFlow.js empaquetado no puede evaluarse en el servidor.
  * **Web Worker:** `proctoringWorker.js` carga con `importScripts` el archivo `public/workers/face-api.min.js`, que es una copia del build IIFE `node_modules/@vladmandic/face-api/dist/face-api.js`. Por eso la versión va fijada, sin `^`, en `client/package.json`. Si la cambias, actualiza la copia (sección 12.6).
* **Modelos** (`public/models/`): TinyFaceDetector, FaceLandmark68Net y FaceRecognitionNet, con los pesos originales de face-api.js. Son idénticos byte a byte a los que trae el paquete en `model/`; la única diferencia es que allí cada modelo va en un solo `.bin` y aquí en shards. El cargador acepta ambos formatos.
* **Backend de TensorFlow.js:** WebGL, el mismo que usaba la versión anterior.
* **Compatibilidad de descriptores:** el descriptor sigue siendo un vector de 128 floats calculado con el mismo modelo, así que los descriptores ya guardados (cifrados) siguen siendo comparables con el umbral de 0,6. En la migración se comparó la versión anterior con la nueva sobre 11 imágenes, en el hilo principal y en el worker real:
  * La distancia entre el descriptor antiguo y el nuevo de una misma imagen fue de 0,067 como máximo, y las distancias entre pares de imágenes cambiaron 0,027 como máximo.
  * Ninguna decisión `< 0,6` cambió en los 90 pares.
  * Con un descriptor registrado por la versión anterior, el worker devolvió los mismos `hasFace` y `match`.
  * En la app real, el enrolamiento por la interfaz produjo un descriptor a 0,001 del que calcula la versión anterior sobre el mismo fotograma.
  * Como referencia, variantes de una misma foto (espejo, más oscura, fotograma de webcam) llegan a 0,26 entre sí.

### Supervisión registrada en el intento (auditoría 2026-11-30)
El monitor en vivo solo vigila los sockets que abre el navegador: antes, quien enviaba el examen por la API sin abrir el socket (o tras emitir `'end_exam'`) no tenía supervisión. Ahora:
* Cada `'proctoring_heartbeat'` con `faceDetected: true` e `isMatch` distinto de `false`, dentro de una sesión abierta con `'start_exam'`, se guarda en el intento abierto (`exam_attempts.proctoring_first_ms`, `proctoring_last_ms`, `proctoring_max_gap_ms`), como máximo uno cada 5 s por socket. El evento admite un *ack* `{ recorded }`.
* Los latidos previos a `/api/start-exam` no se guardan (todavía no hay intento). Por eso la página llama a `confirmSupervision()` justo después de abrir el intento, que reenvía el último latido.
* `/api/submit-exam` exige supervisión desde el inicio del intento hasta el envío sin huecos mayores que `PROCTORING_MAX_GAP_SECONDS` (60 s). Si no la hay, el intento queda `unsupervised` sin calificar (sección 7).
* **Identidad:** desde el 2026-12-01 la decide el servidor (paso 4 de la arquitectura). Un cliente modificado aún podría enviar un vector fabricado a partir de una foto del estudiante; cerrar eso del todo exigiría instantáneas revisables por una persona, que guardarían fotos y cambiarían la política de datos.

### Tolerancia y Estados del Monitor en Servidor (Cada 10 segundos)
* **Una sola instancia:** el monitor vive en la memoria del proceso del backend. Por eso el backend no se escala a varias réplicas (sección 12).
* **Advertencia Temprana (15 segundos):** Si transcurren más de 15 segundos sin recibir un latido (pero menos de 30s), el servidor emite `'proctoring_warning'`. La interfaz del estudiante despliega un banner de aviso preventivo en la barra lateral para corregir su conexión o postura.
* **Pérdida Crítica de Señal (30 segundos):** Si la desconexión supera los 30 segundos, se suspende el examen de forma permanente emitiendo `'exam_suspended'`, incrementando `proctoring_incidents`, registrando el evento `PROCTORING_EXPIRED` y **cerrando el intento en el servidor** (ya no se puede enviar por la API). El intento se cierra y la incidencia se registra en la base **antes** de avisar al cliente: con PostgreSQL, que escribe de forma asíncrona, el aviso salía primero y el cliente alcanzaba a enviar el examen con el intento abierto.
* **Infracción de Identidad o Ausencia Facial:** Si se detecta ausencia de rostro o discrepancia biométrica, se incrementa un contador de violación (`violationCount`). Se requiere confirmar la infracción durante **3 ciclos continuos (30 segundos)** para suspender el examen definitivamente, previniendo falsos positivos por parpadeos o movimientos rápidos.
* **Detección de Cámaras Virtuales:** El hook inspecciona la etiqueta del dispositivo (`videoTrack.label`). Nombres asociados a OBS, Snap Camera, vCam o software emulador son bloqueados inmediatamente antes de permitir el inicio de la evaluación.

---

## 9. Certificación Digital y Verificación Pública

Al superar la evaluación final con la nota mínima (`EXAM_PASS_SCORE_PERCENT` en `examRules.js`, hoy **90%**) **y tener aprobada la práctica presencial en el simulador de VR** (sección 10.17), el estudiante se hace acreedor a la constancia académica oficial.

### Generación Dinámica en PDF ([`server/utils/certificate.js`](server/utils/certificate.js))
* Construido con **PDFKit** en orientación horizontal (*landscape*), tamaño carta.
* Incluye marcos estilizados en colores institucionales, datos de identificación del estudiante, institución de procedencia (IES u hospital), puntaje final obtenido y fecha formal de emisión en español.
* **Constancia, no certificado de aptitud (revisión legal 2026-12-01, L-03):** el título es «CONSTANCIA DE APROBACIÓN» y el texto dice que el responsable «hace constar que» el estudiante «cursó y aprobó el curso de formación». Ya no afirma «suficiencia teórica y práctica». Lleva:
  * la **intensidad horaria**, `COURSE_HOURS` en [`server/config/curriculum.js`](server/config/curriculum.js): 8 horas, 6 en línea y 2 de práctica presencial en el simulador de VR, con la fecha de la práctica aprobada. El cálculo de las 6 horas está en el comentario de `COURSE_HOURS`;
  * **quién la expide**: `LEGAL_ENTITY_NAME` y `LEGAL_ENTITY_ID`;
  * una **nota de alcance** (`CERTIFICATE_SCOPE_NOTE`): no es un título ni un curso de protección radiológica y no reemplaza la formación, la habilitación ni las licencias que exige la Resolución 1811 de 2025 del Ministerio de Salud.
  * El archivo se descarga como `Constancia_CArmMaster_<nombre>.pdf`, con el nombre sin tildes (`filenamePart` en [`server/utils/filenames.js`](server/utils/filenames.js): «José Peña» → `Jose_Pena`). La de un estudiante de prueba dice «CONSTANCIA DE PRUEBA — SIN VALIDEZ».
  * El cliente usa el nombre que manda el servidor (sección 2.2). Hasta el 2026-12-11 lo cambiaba: el curso y el examen la bajaban como «Certificado_CArmMaster_…» y el panel del admin como «certificado_…». La suite 17 descarga la constancia desde el panel y comprueba el nombre.
* **La interfaz también dice «constancia» (2026-12-12):** hasta entonces solo el PDF, el nombre del archivo, la página de verificación y los documentos legales lo decían. Cambió en:
  * los botones y avisos del curso, del examen y del panel del admin («Descargar constancia (PDF)»);
  * la FAQ, que además dice que hace falta la práctica presencial;
  * el seguimiento y el detalle del estudiante («🎓 Constancia emitida»);
  * los mensajes de error del servidor y el acta de la promoción;
  * el encabezado del panel («Auditoría y Constancias IES»), el veredicto del estándar IES y dos columnas del CSV (sección 10.7);
  * los correos de bienvenida y de recordatorio. Ya no hablan de un «programa de certificación» ni de «radioprotección quirúrgica»: dicen «curso de formación en el manejo y la operación del Arco en C», como la página de verificación y la nota de alcance.
  * No cambian el código ni la API: rutas como `/api/certificate`, campos como `certificate_code` y los `id` de las secciones legales y de la FAQ siguen igual.
  * Las suites 07 y 17 leen los textos nuevos. Con el cambio pasan `npm run lint`, las 78 pruebas unitarias y las 239 E2E en un SQLite temporal.
* Se transmite vía *streaming* directo al navegador sin almacenar archivos temporales en el disco duro del servidor.

### Hash Criptográfico y Código de Verificación
Cada certificado cuenta con una firma única, calculada con una clave del servidor ([`server/utils/integrity.js`](server/utils/integrity.js)):
$$\text{hashInput} = \text{studentId} + \text{"-"} + \text{email} + \text{"-"} + \text{exam\_score} + \text{"-"} + \text{completed\_at}$$
$$\text{VerificationCode} = \text{"CARM-"} + \text{HMAC\_SHA256}(K, \text{hashInput})[0..12].\text{toUpperCase}()$$

`K` sale de `INTEGRITY_SIGNING_KEY` o, si no está definida, se deriva de `JWT_SECRET`. Desde la auditoría del 2026-11-30 es un HMAC: antes era un SHA-256 sin clave, que cualquiera con los datos podía recalcular. Los códigos ya emitidos siguen valiendo, porque `/api/verify` los busca en la base. Se retiró el respaldo que recalculaba en cada consulta pública los códigos de todos los certificados sin código guardado.

El código se calcula **una sola vez, al aprobar** (`/api/submit-exam`), y se guarda en `course_progress.certificate_code`. El PDF imprime y lleva en el QR **ese código guardado**, sin recalcularlo, así que siempre coincide con lo que valida `/api/verify`. Antes se recalculaba con `completed_at`, que en PostgreSQL vuelve como fecha y no como texto: el PDF mostraba otro código y su QR no validaba. La respuesta del PDF incluye el código en la cabecera `X-Verification-Code`; un registro antiguo sin código lo calcula y lo guarda en su primera descarga.

### Endpoint Público de Verificación
Terceros, empleadores o instituciones auditoras pueden validar la autenticidad de cualquier constancia a través de:
```http
GET /api/verify/CARM-XXXXXXXXXXXX
```
* **Respuesta Exitosa (200 OK):** Retorna validez, nombre del estudiante, institución, programa, fecha de emisión y documento de identidad enmascarado por privacidad (`••• 1234`). **No incluye la nota** desde la revisión legal del 2026-12-01 (L-12): no hace falta para comprobar la autenticidad.
* Solo valida si el estudiante tiene la práctica presencial aprobada (sección 10.17).

### Página Pública de Verificación ([`client/src/app/verificar`](client/src/app/verificar))
El **QR de la constancia abre `/verificar/CARM-…`**, una página del frontend que cualquiera puede abrir sin sesión (antes abría `/api/verify`, que devuelve JSON). `/verificar` sin código muestra el formulario para escribirlo.
* **Constancia válida:** titular, documento enmascarado, institución, curso, fecha de emisión y código, con la nota de alcance (no es un título ni reemplaza lo que exige la Resolución 1811 de 2025). No muestra la nota.
* **Código mal formado** (no es `CARM-` + 12 caracteres) o **inexistente, anulado o vencido:** lo explica sin dar más detalles.
* Acepta el código en minúsculas.
* **Dirección del QR:** `verificationPageUrl` en `server/utils/certificate.js`. Usa `PUBLIC_VERIFY_BASE_URL`, `APP_PUBLIC_URL` o el primer origen de `ALLOWED_ORIGINS`, en ese orden. En producción basta `APP_PUBLIC_URL`, que el compose ya define. Las constancias descargadas antes de este cambio llevan el QR anterior (`/api/verify/…`), que sigue funcionando.
* **Respuesta de Código Inválido (404 Not Found):** Informa que el código no corresponde a ningún certificado legítimo emitido por la plataforma.
* **Cuentas de prueba:** el certificado de un estudiante de prueba lleva la marca «CERTIFICADO DE PRUEBA — SIN VALIDEZ» y su código responde `404`, igual que uno inexistente (sección 10.12).

---

## 10. Panel de Auditoría Administrativa (IES) y Gestión de Promociones

El panel administrativo ([`client/src/app/admin/page.js`](client/src/app/admin/page.js)) proporciona a los directores de programa, comités curriculares e interventores del Ministerio de Educación y de Instituciones de Educación Superior (IES) una suite integral de supervisión, matriculación y trazabilidad legal:

```mermaid
graph TD
    ADMIN["👤 Administrador / Auditor IES"] -->|POST /api/admin/students<br/>o importación CSV| REGISTER["Matriculación por Promoción<br/>(cuenta pendiente de activación)"]
    REGISTER -->|Enlace de un solo uso| EMAIL_SVC["Cola de correo<br/>(mailer.js + emailService.js)"]
    EMAIL_SVC -->|SMTP| EMAIL_STUDENT["📧 Correo al Estudiante<br/>• Enlace para crear su contraseña<br/>• Fecha de acceso y guía del curso"]
    EMAIL_SVC -->|Estado real y reintentos| EMAIL_LOGS["🗄️ Tabla email_logs<br/>queued · sent · simulated · failed"]
    ADMIN -->|Toda modificación| ACTIONS["🧾 Tabla admin_actions<br/>quién, qué, sobre quién, cuándo y por qué"]

    ADMIN -->|Filtro Reactivo| COHORTS_VIEW["Segmentación de Promociones<br/>(Pestañas + KPIs específicos)"]
    ADMIN -->|GET /api/admin/compliance/:id| AUDIT_MODAL["🔍 Modal de Estándar Institucional IES<br/>Evaluación de 6 Criterios Obligatorios"]
    AUDIT_MODAL --> VERDICT{"¿Cumple los 6 Criterios?"}
    VERDICT -->|Sí| VERDICT_PASS["🟢 CUMPLE EL ESTÁNDAR<br/>Aval IES Listo · Certificado QR Habilitado"]
    VERDICT -->|No| VERDICT_FAIL["🔴 NO CUMPLE EL ESTÁNDAR<br/>Desglose explícito de faltantes"]

    ADMIN -->|GET /api/admin/export-audit| CSV_EXPORT["📊 Exportación CSV Oficial<br/>UTF-8 BOM para Excel · 16 columnas reglamentarias"]
```

### 10.1 Promociones (Cohortes) con Fechas de Acceso
* **Entidad propia (tabla `cohorts`):** nombre único, fecha de inicio (`starts_on`), fecha de cierre (`ends_on`) y descripción. `students.cohort` guarda el nombre, así que renombrar una promoción mueve a sus estudiantes con ella. Gestión en **🗂️ Promociones** del panel (`GET/POST /api/admin/cohorts`, `PATCH /api/admin/cohorts/:id`); cada cambio queda en la bitácora.
* **Ventana de acceso ([`server/services/access.js`](server/services/access.js)):**
  * *Por iniciar*: antes de la fecha de inicio el estudiante no puede iniciar sesión y se le dice desde cuándo.
  * *Abierta*: entre inicio y cierre (ambos días incluidos), o siempre si la promoción no tiene fechas.
  * *Cerrada*: después del cierre entra en **modo consulta**: ve su avance y descarga su certificado, pero el API rechaza con `403 COHORT_CLOSED` el registro de videos, partidas del simulador e intentos de examen. El curso muestra un aviso.
  * Las fechas son de calendario en `APP_TIMEZONE` (por defecto `America/Bogota`). `students.start_date` (opcional) reemplaza el inicio de la promoción para un estudiante concreto; vacía, rige la promoción.
* **Selladas:** una promoción cerrada y sellada (10.8) ya no se edita, no admite matrículas y nadie entra ni sale de ella.
* **Promoción por defecto ([`server/config/cohorts.js`](server/config/cohorts.js)):** «Promoción 1». La tienen las cuentas anteriores a las promociones y la recibe una matrícula sin promoción. Las consultas filtran con `cohortSql(alias)` y las filas y los correos usan `cohortOf(cohort)`. Antes el texto estaba copiado en 22 lugares del servidor (deuda técnica, 2026-12-11). Las migraciones conservan su propio texto. El cliente tiene la suya en [`client/src/lib/cohorts.js`](client/src/lib/cohorts.js) (`DEFAULT_COHORT`, `cohortOf`); la prueba unitaria `tests/unit/cliente-servidor.test.js` exige que las dos digan lo mismo.
* **Métricas y KPIs Dinámicos:** por promoción, total de matriculados, pendientes de activación, desactivados, estudiantes con Aval IES aprobado ($\ge 90\%$), en instrucción, promedio de calificación e incidentes de integridad. Las promociones sin estudiantes también aparecen.
* **Filtrado Reactivo y Búsqueda:** por promoción, por estado de la cuenta (activas, pendientes de activación, desactivadas: `?status=`) y búsqueda en tiempo real por nombre, correo o documento.

### 10.2 Matrícula (Individual o por CSV) y Correo de Bienvenida
Al registrar a un estudiante (`POST /api/admin/students`, formulario **➕ Registrar Estudiante**):
1. Valida el correo (formato y no duplicado), el tipo de documento y la fecha individual opcional. Si la promoción no existe la crea sin fechas (y lo registra en la bitácora); en una promoción sellada responde `409`.
2. Crea la cuenta **pendiente de activación**: no se define ni se envía ninguna contraseña.
3. Emite un enlace de activación de un solo uso (7 días) y encola el **correo de bienvenida**: enlace para crear la contraseña, usuario, fecha de acceso y la guía del curso (módulos, pasos, minijuegos y Puntos de Reserva, reglas del examen y certificado, todo tomado de `curriculum.js` y `examRules.js`).
4. La respuesta incluye el enlace (`activationUrl`) para el admin: el panel lo muestra en un aviso con **Copiar enlace**, por si el correo no llega o el envío está en modo simulado.

**Importación masiva (📥 Importar CSV, `POST /api/admin/students/import`):** columnas `nombre` y `correo` (obligatorias), `tipo_documento`, `numero_documento`, `institucion`, `promocion` y `fecha_inicio`; separador `;` o `,`, comillas, BOM y cabeceras sin importar tildes ni mayúsculas ([`server/utils/csv.js`](server/utils/csv.js)). Primero valida (`dryRun`, por defecto) y muestra una vista previa con los errores de cada fila: correo inválido, repetido en el archivo, ya registrado, promoción inexistente o sellada. Luego matricula **solo las filas válidas**, en una transacción, y envía a cada una su enlace de activación. Máximo 500 filas por archivo (la ruta acepta cuerpos de hasta 2 MB; el resto del API, 10 kB). Plantilla en `GET /api/admin/students/import/template`.

### 10.3 Gestión de Estudiantes (⚙️ Gestionar)
Cada fila del listado muestra el estado de la cuenta (*Pendiente de activación*, *Desactivada*) y abre una ficha (`GET /api/admin/students/:id`) para:
* **Editar datos y cambiar de promoción** (`PATCH /api/admin/students/:id`): nombre, correo (único), documento, institución, promoción y fecha individual de acceso, con un motivo opcional. No se puede mover a nadie desde o hacia una promoción sellada.
* **Enviar enlace de acceso** (`POST /api/admin/students/:id/access-link`): si la cuenta no está activada, un enlace de activación nuevo; si lo está, uno para restablecer la contraseña. Invalida el anterior, lo envía por correo (`sendEmail: false` para no enviarlo) y se lo muestra al admin para copiarlo.
* **Desactivar** (`POST …/deactivate`, motivo obligatorio): corta el acceso de inmediato, incluidas las sesiones abiertas; no borra nada (avance, intentos e historial se conservan) y deja de recibir recordatorios. **Reactivar** (`POST …/reactivate`) lo devuelve.
* **Historial**: las acciones de los administradores sobre el estudiante y sus correos con el estado de cada uno.

### 10.4 Bitácora de Acciones del Administrador (`admin_actions`)
Toda modificación hecha desde el panel queda registrada con el administrador, la acción, el objetivo (estudiante, promoción o correo), el motivo y el detalle antes → después: crear y editar promociones, matricular (individual o CSV), editar datos, cambiar de promoción, desactivar, reactivar, generar enlaces de acceso, reenviar la guía, enviar recordatorios, reintentar correos y sellar promociones. Se consulta en **🧾 Bitácora de Acciones** (`GET /api/admin/actions`, filtrable por `targetType`/`targetId`) y en la ficha de cada estudiante. Nunca guarda enlaces ni contraseñas.

### 10.5 Correo: Cola, Estados Reales y SMTP ([`server/services/mailer.js`](server/services/mailer.js))
* **Cola persistente en `email_logs`:** cada correo se encola (`queued`) y un proceso del backend lo envía en segundos; si falla, lo reintenta con espera creciente (1, 5, 15 y 60 min) y tras 5 intentos queda `failed`, con el error visible en la bitácora y un botón **Reintentar** (`POST /api/admin/email-logs/:id/retry`).
* **Estados reales:** `sent` (entregado al servidor SMTP), `simulated` (modo sin SMTP: no salió), `queued` y `failed`. La migración 2 marcó como `simulated` los registros anteriores, que decían `sent` aunque ningún correo salía del servidor.
* **Sin secretos en la bitácora:** `body_content` guarda el HTML con los enlaces privados ocultos. El contenido real va cifrado (AES-256-GCM) en `payload_encrypted` y se borra al enviarse. La migración 2 ocultó también las contraseñas temporales que las inducciones anteriores habían guardado en texto plano.
* **Transporte:** `MAIL_TRANSPORT=smtp` con `SMTP_HOST`, `SMTP_PORT` (465 = TLS directo; 587 = STARTTLS), `SMTP_USER`, `SMTP_PASS` y `MAIL_FROM`. Sirve para cualquier proveedor (Amazon SES, Brevo, Postmark, Microsoft 365, Google Workspace…). Sin `SMTP_HOST` el modo es `log` (simulado). En producción el arranque avisa si no hay SMTP, y `/health` (interno) informa `mail: smtp | log`.
* **Plantillas ([`server/services/emailService.js`](server/services/emailService.js)):** bienvenida con enlace de activación (`induction_activation`), guía para cuentas ya activadas (`induction`), restablecimiento de contraseña (`password_reset`), recordatorio de avance (`progress_reminder`) respuesta a un reporte del estudiante (`case_answered`, sección 10.13) aviso de un paso reabierto o un intento adicional (`step_reopened`, sección 10.14) y correos de refuerzo de la bandeja de alertas (`reinforcement_<alerta>`, sección 10.16). Los enlaces usan `APP_PUBLIC_URL`.

### 10.6 Evaluación del Estándar Institucional IES (6 Criterios Obligatorios)
Al seleccionar a cualquier estudiante y pulsar **"🔍 Ver Estándar IES"**, la plataforma evalúa en servidor (`GET /api/admin/compliance/:studentId`) el cumplimiento riguroso de los **6 limitantes del estándar de acreditación**:

| Criterio | Código | Condición Reglamentaria | Estado Evaluado |
| :--- | :--- | :--- | :--- |
| **1. Identificación y Biometría** | `STD_BIO_ID` | Documento legal institucional y vector facial de 128 puntos registrado. | `is_onboarded == 1` && `id_number` válido && `face_descriptor` presente. |
| **2. Completitud Curricular** | `STD_CURRICULUM` | Aprobación del 100% de la malla (30 de 30 pasos obligatorios sin saltos). | Pasos completados de `COURSE_STEPS` ≥ `TOTAL_COURSE_STEPS` en `course_progress`. |
| **3. Calificación en Examen** | `STD_EXAM_SCORE` | Nota mínima del 90% en intentos de 10 preguntas (`examRules.js`). | `exam_score >= EXAM_PASS_SCORE_PERCENT`. |
| **4. Límite de Intentos** | `STD_MAX_ATTEMPTS` | Máximo 3 intentos de examen permitidos según reglamento IES, más los adicionales autorizados por el admin (sección 10.14). | `exam_attempts <= 3 + exam_bonus_attempts`. |
| **5. Integridad de Supervisión** | `STD_PROCTORING_INTEGRITY` | Tolerancia máxima de 5 incidencias acumuladas de cámara o foco. | `(proctoring_incidents + focus_violations) <= 5`. |
| **6. Emisión Criptográfica QR** | `STD_CRYPTO_CERT` | Código HMAC-SHA256 generado y trazable en base de datos. | Registro `'exam'` con `certificate_code` presente. |

* **Veredicto Institucional Categórico:**
  * 🟢 **CUMPLE EL ESTÁNDAR (Aval IES / Constancia Aprobada):** Habilita la expedición de actas formales y la descarga de la constancia en PDF con QR.
  * 🔴 **NO CUMPLE EL ESTÁNDAR:** Despliega una alerta forense con el listado explícito de los requisitos pendientes que el estudiante debe solventar antes de aspirar al aval institucional.

### 10.7 Exportación Oficial para Auditoría Ministerial (CSV)
El endpoint `GET /api/admin/export-audit?cohort=...` genera un archivo descargable con formato estandarizado que incluye:
* Codificación con **UTF-8 BOM (`\uFEFF`)** y delimitador de punto y coma (`;`), asegurando que Microsoft Excel en entornos hispanohablantes abra de forma nativa sin distorsión de tildes o caracteres especiales.
* **17 Columnas Oficiales de Auditoría:** `ID Estudiante`, `Nombre Completo`, `Correo Electrónico`, `Tipo Documento`, `Número Documento`, `Institución Hospitalaria`, `Promoción (Cohorte)`, `Fecha Habilitada Acceso`, `Pasos Curriculares (de 30)`, `Nota Examen (%)`, `Intentos Examen`, `Incidentes de Supervisión`, `Enrolamiento Biométrico`, `Práctica Presencial VR`, `Cumple Estándar IES`, `Código Constancia QR` y `Fecha de Constancia`. Hasta el 2026-12-12 las dos últimas se llamaban `Código Certificado QR` y `Fecha de Certificación`.

### 10.8 Herramientas de Calidad de Vida (QoL) y Auditoría Ministerial / IES
Para satisfacer los más altos estándares de gobernanza académica y simplificar la gestión de directores de programa, se integran cuatro capacidades avanzadas:

#### 1. Acta Colectiva / Libro Oficial de Calificaciones IES (PDF)
* **Endpoint:** `GET /api/admin/cohort-acta/:cohort`
* **Generación Dinámica:** Desarrollado con `PDFKit` y `QRCode`, compila un documento institucional formal de múltiples páginas que incluye:
  * Membrete oficial de la Institución de Educación Superior y Ministerio de Salud/Educación.
  * Resumen estadístico de la cohorte: total de matriculados, número de graduados con aval, tasa de cumplimiento institucional, puntaje promedio y fecha de emisión.
  * Tabla exhaustiva de estudiantes: nombre, documento legal, estado de aprobación/rezago, nota porcentual obtenida, intentos y código criptográfico de certificación.
  * Código QR público escaneable que redirige a la URL de validación institucional. La dirección sale de `appUrl()` (`APP_PUBLIC_URL`); hasta el 2026-12-17 usaba `CLIENT_URL`, que producción no define, y el QR apuntaba a `http://localhost:3000`.
  * Espacio formal para firmas y sellos del Director Académico, Comité de Radioprotección y Revisoría IES.

#### 2. Cierre y Sellado Criptográfico Inmutable de Promoción
* **Endpoint:** `POST /api/admin/cohorts/:cohort/close`
* **Garantía Forense Anti-Alteración:** al cerrar una cohorte, el servidor calcula un **sello HMAC-SHA256** (con la clave de [`integrity.js`](server/utils/integrity.js)) sobre el contenido canónico de la promoción y lo guarda en `cohort_closures` junto con la fecha de cierre. El contenido canónico es un JSON con la promoción, la fecha de cierre y, por cada estudiante (sin admins ni cuentas de prueba, en orden de id): id, nombre, tipo y número de documento, nota, registro biométrico y código del certificado.
* **Verificable (auditoría 2026-11-30):** `GET /api/admin/cohorts/:cohort/seal/verify` recalcula el sello con los datos actuales y la fecha guardada. Responde `valid: false` si algo cambió desde el cierre. Antes el sello incluía un `Date.now()` que no se guardaba y nadie podía recalcularlo. Los sellos emitidos antes de este cambio responden `valid: false`, porque usaban el formato anterior. Cambiar la clave también invalida la verificación de los sellos ya emitidos.
* **Bloqueo de Modificaciones:** Cualquier intento de cerrar nuevamente responde con `409 Conflict`. El panel administrativo exhibe un candado dorado con el sello HMAC-SHA256 y la fecha de sellado, y el acta lo imprime.

#### 3. Reenvío Inmediato de la Guía de Inducción
* **Endpoint:** `POST /api/admin/resend-email/:studentId`
* **Solución de Soporte Inmediata:** Botón directo en la tabla de estudiantes (**"✉️ Reenviar Guía"**) que reenvía el correo de bienvenida con la fecha de acceso y la guía del curso. Si la cuenta aún no se activó, incluye un enlace de activación nuevo (el anterior deja de servir); si ya se activó, recuerda cómo ingresar y cómo recuperar la contraseña. Nunca incluye contraseñas. Queda en `email_logs` y en la bitácora de acciones; no se envía a cuentas desactivadas.

#### 4. Semáforo de Rezago Académico (+7 Días) y Recordatorio Automatizado
* **Endpoint:** `POST /api/admin/send-reminder/:studentId`
* **Detección Preventiva de Deserción:** El sistema analiza en tiempo real la fecha de habilitación (`start_date`) y la última actividad del alumno. Si han transcurrido más de 7 días sin completar la malla curricular ni aprobar el examen, se asigna automáticamente una insignia de alerta visual: **"⚠️ Rezago (+7d)"**.
* **Acción en 1 Clic:** El administrador dispone del botón **"🔔 Recordatorio"** para despachar un correo institucional motivacional que resume los pasos pendientes para alcanzar el estándar IES y evitar la caducidad de su cupo. Cada envío queda en la bitácora de acciones con el avance del estudiante en ese momento; no se envía a cuentas desactivadas. Respeta el límite de los correos de refuerzo (uno cada 24 horas y dos por semana por estudiante, sección 10.16): si se superaría, responde `429` con el motivo.

### 10.9 Preparación del Lanzamiento ([`server/services/launchReadiness.js`](server/services/launchReadiness.js))
La plataforma sale con los 5 módulos completos, el banco oficial de preguntas, los documentos legales revisados y el servidor configurado para producción. `GET /api/admin/launch-readiness` (solo admin) devuelve `{ ready, checks }`, y cada verificación trae `id`, `label`, `ok`, `detail` y `pending`. Son cinco:

| Verificación | Lista para el lanzamiento cuando… | Pendientes |
| :--- | :--- | :--- |
| `videos` | Los 15 videos tienen duración en `VIDEO_DURATION_SECONDS` | Los pasos con `null` |
| `minigames` | Los 15 minijuegos tienen `ready: true` en el catálogo | Los pasos aún no incluidos en el build |
| `question_bank` | El banco tiene al menos 50 preguntas (`count`, `target`) | Avisa si no alcanza para 3 intentos sin repetir |
| `legal` | Los documentos ya no son borrador (`LEGAL_DRAFT = false`) y el entorno tiene los datos del responsable y `EXAM_LOG_RETENTION_DAYS` | Las variables que faltan (`missing`) |
| `server_config` | Producción con PostgreSQL, secretos largos y separados, URLs `https://`, correo real y `TRUST_PROXY` (sección 12.9) | Las variables que fallan (`missing`), nunca sus valores |

* **En el panel:** la tarjeta **🚀 Preparación del lanzamiento** (`#launch-readiness`) muestra cada verificación y, con **Ver pendientes**, los pasos que faltan agrupados por módulo. Con todo listo queda en una línea.
* **Al arrancar en producción:** el servidor registra un aviso (`⚠️ Preparación del lanzamiento incompleta → …`) si algo falta.
* **Hoy faltan:** ningún video (el `m4_v3` y los 3 del módulo 5 son provisionales, sin presentadora), la revisión legal de los documentos (borrador) y, en desarrollo, la configuración de producción. La base de desarrollo tiene las 5 preguntas iniciales; `npm run seed:questions` carga el banco oficial.

### 10.10 Seguimiento del Avance y Ficha del Estudiante ([`server/services/progressTracking.js`](server/services/progressTracking.js))
El servidor calcula el seguimiento con lo que ya guarda la base: `course_progress`, `simulator_attempts`, `video_views` y `exam_attempts`. Antes el panel calculaba el avance en el navegador y solo con los primeros 100 estudiantes.

**Pestaña «📈 Seguimiento del avance»** (`GET /api/admin/progress?cohort=&search=&status=&alerts=1&page=&limit=`, hasta 200 por página). Usa los mismos filtros del panel y muestra por estudiante:
* **Avance:** pasos completados (de 30), porcentaje y paso actual. Si completó la malla, «Examen final»; si aprobó, «Certificado».
* **Alertas:** ver la tabla de abajo.
* **Una columna por minijuego** (15, agrupadas por módulo):
  * El mejor nivel obtenido: 10 perfecta, 5 intermedia, 0 no aprobada, «—» sin partidas.
  * ✓ si ya lo finalizó.
  * Al pasar el cursor, el detalle: mejor porcentaje, partidas y puntos.
  * El mejor resultado se elige por nivel y luego por porcentaje.
* **Puntos de Reserva.**
* **Última actividad:** la más reciente entre pasos completados, partidas, videos empezados, intentos del examen e ingreso a la plataforma.

El resumen (estudiantes, avance promedio, certificados y cuántos tienen alertas) cubre todo el filtro. «Solo con alertas» acota la lista, no los totales.

**Alertas.** Son avisos para el admin y no le envían nada al estudiante por sí solas: llegan a la bandeja de alertas (sección 10.15), donde el admin decide qué hacer con cada una. Solo aplican a cuentas activas, no certificadas y con la promoción abierta:

| Alerta | Cuándo |
| :--- | :--- |
| 🔑 Sin activar | La cuenta lleva 7 días o más sin activarse |
| 💤 Inactivo | 7 días o más sin actividad; si nunca empezó, se cuenta desde el inicio de su acceso |
| 🐢 Atrasado | Con fechas de promoción, su avance está más de 20 puntos por debajo del esperado según el tiempo transcurrido |
| ⏰ Cierre cercano | La promoción cierra en 7 días o menos |
| 🎮 Minijuego no aprobado | La única partida con puntos de la fase no se aprobó o quedó sin terminar («Partida con puntos sin terminar (0 puntos)»). Antes eran 3 partidas sin aprobar; desde que cada fase se juega una sola vez con puntos, basta con esa. Se resuelve sola si el admin reabre la fase. El código sigue siendo `minigame_struggling`; su correo de refuerzo («Repaso del minijuego…») invita a practicar sin puntos |
| 📝 Sin intentos de examen | Usó los 3 intentos sin aprobar |
| 📹 Videollamada por programar | Presenta el examen por videollamada (sección 10.18) y no tiene una programada ni presentada: avisa desde 7 días antes de que venza el plazo de 20 días hábiles y, si ya venció, dice cuántos días lleva. Se resuelve sola al programarla. Su correo de refuerzo («Programemos tu examen por videollamada») le pide al estudiante fechas y horarios |

Los umbrales están en `ALERT_RULES` (`progressTracking.js`).

**Ficha del estudiante** (`/admin/estudiantes/:id`, con datos de `GET /api/admin/students/:id/detail`). Se abre desde el nombre en el seguimiento o con **📋 Ficha** en la auditoría. Contiene:
* **Encabezado:** promoción, estado de la cuenta y de la promoción, documento, institución y fechas (matrícula, activación, último ingreso y ventana de acceso).
* **Resumen:** avance, paso actual, puntos, examen y última actividad, más las alertas.
* **Avance por módulo:**
  * Cada video: si lo vio o lo empezó, con fecha.
  * Cada minijuego: si lo finalizó, su mejor nivel, partidas y puntos.
  * **Ver partidas** muestra de cada partida el inicio, el estado, el puntaje, los errores, la dosis, el tiempo, el nivel y los puntos. Debajo de cada partida lista el detalle de errores que envió Unity: segundo, código y mensaje (sección 6). Las de práctica libre llevan su marca y no entran en el resumen del minijuego.
* **Examen:** historial de intentos (`exam_attempts`) con estado, nota y respuestas correctas, y el certificado si aprobó.
* **Incidencias de supervisión** (`exam_logs`), **correos** (`email_logs`) y **acciones del admin** sobre el estudiante.
* **Línea de tiempo:** todo lo anterior junto, de lo más reciente a lo más antiguo (hasta 300 eventos).


### 10.11 Modo Revisión del Administrador ([`server/services/preview.js`](server/services/preview.js))
El admin puede recorrer el curso como lo ve un estudiante, para reproducir lo que le reportan. Se entra con **👁️ Ver el curso (revisión)** en el panel o abriendo `/course` con la sesión de admin. Antes, el admin era redirigido al panel.

**En el curso:**
* Todos los pasos y el examen están desbloqueados y marcados «👁️ Revisión».
* Los videos se pueden adelantar, no tienen tope de velocidad y no registran inicio ni visto.
* No hay recorrido guiado ni barra de avance; en su lugar aparece un aviso con **← Volver al panel**.
* El encabezado cambia a **⚙️ Panel admin**.
* `ProtectedRoute` lo permite con `allowAdminPreview`, sin exigir el onboarding al admin.

**En las prácticas:**
* El admin juega cualquier minijuego, sin orden.
* Las partidas quedan registradas con su nivel (útil para reproducir un error), pero no suman Puntos de Reserva.
* No hay botón **Finalizar Práctica**.

**En el examen:** la página muestra las reglas vigentes y explica que no se presenta en este modo. Para probarlo de punta a punta hay que usar un estudiante de prueba.

**En la API**, cuando la petición es del admin:
* `POST /api/progress/:id` y `/start` responden `{ preview: true }` sin escribir nada.
* `POST /api/simulator/attempts` omite las verificaciones de secuencia y de minijuego finalizado. En producción, un minijuego que aún no está en el build sigue sin admitir partidas.
* El resultado de la partida se guarda con 0 puntos, sin entrada en `exam_logs`, y responde `preview: true`.
* `/api/start-exam`, `/api/questions`, `/api/submit-exam` y `/api/use-wildcard` responden `403` con `code: 'PREVIEW_MODE'`. Antes nada impedía que el admin presentara el examen.


### 10.12 Estudiantes de Prueba ([`server/services/testStudents.js`](server/services/testStudents.js))
Son cuentas para que el admin reproduzca lo que reporta un estudiante, por ejemplo para presentar el examen de punta a punta, cosa que el modo revisión no permite.

**Cómo se crean:**
* Al matricular, marcando **🧪 Estudiante de prueba** (`POST /api/admin/students` con `isTest: true`).
* Marcando una cuenta existente en **⚙️ Gestionar** (`PATCH /api/admin/students/:id` con `isTest`). El cambio queda en la bitácora.
* La cuenta se activa con su enlace, igual que cualquier otra. Se guarda en `students.is_test` (migración 4).

**Qué no cuentan:**
* Los indicadores del panel. La tabla los muestra con la marca **🧪 Prueba** y el total aclara «+N de prueba».
* El resumen del seguimiento (`summary.testStudents` dice cuántos se dejaron fuera).
* Las métricas de las promociones.
* El acta colectiva, el CSV de auditoría y el sello de la promoción.
* El análisis por caso clínico, el resumen diario del admin y la verificación pública del certificado.

Todas esas consultas usan la misma condición, `realStudentsOnly(alias)` de `testStudents.js`. Antes cada consulta la escribía a mano (deuda técnica, 2026-12-11). El texto SQL no cambió, así que los sellos ya emitidos siguen verificando.

**Certificados:** su certificado lleva la marca «CERTIFICADO DE PRUEBA — SIN VALIDEZ» y su código no se valida en `/api/verify/:code`.

**Herramientas de prueba** (en **⚙️ Gestionar**, solo para estas cuentas). Con un estudiante real responden `409 NOT_A_TEST_STUDENT`. Cada uso queda en la bitácora con su motivo:

| Herramienta | Endpoint | Efecto |
| :--- | :--- | :--- |
| ↺ Reiniciar | `POST /api/admin/students/:id/test-tools/reset` | Queda como recién matriculado: sin avance, partidas, videos, intentos del examen, registros de examen ni puntos |
| ⤳ Llevar a un paso | `.../test-tools/jump` `{ stepId }` | Reinicia y marca como completados los pasos anteriores a `stepId`. Con `'exam'`, la malla completa. Los minijuegos quedan finalizados sin partidas |
| ⎘ Copiar su estado | `.../test-tools/copy-from` `{ sourceStudentId \| sourceEmail }` | Reinicia y copia de otro estudiante sus pasos, partidas, videos empezados, intentos del examen, puntos y contadores de supervisión |

Al copiar el estado de otro estudiante:
* No se copia el código del certificado. Si el origen aprobó, la cuenta de prueba queda aprobada, pero sin un código verificable.
* Un intento del examen que estaba abierto se copia como abandonado.
* El estudiante de origen no cambia.


### 10.13 Reportes de Problemas («Reportar un problema») ([`server/services/supportCases.js`](server/services/supportCases.js))
El estudiante avisa de un problema desde el paso donde le ocurre. El admin lo atiende desde una bandeja y su respuesta le llega por correo.

**Estudiante:**
* Cada tarjeta del curso tiene un enlace discreto **🛟 Reportar un problema**; también la práctica y la pantalla inicial del examen.
* El reporte (`POST /api/support-cases`) lleva:
  * la categoría (video, minijuego, examen, cuenta u otro), preseleccionada según el paso;
  * una descripción de 10 a 2000 caracteres;
  * contexto técnico: URL, navegador y tamaño de ventana. Solo se guardan esas claves.
* **🛟 Mis reportes**, en la barra lateral del curso (`GET /api/support-cases/mine`), muestra el estado y la respuesta de cada uno.
* Puede tener hasta 5 casos abiertos (`429` al pasar el límite).
* No hace falta que la promoción esté abierta: también se reporta, por ejemplo, un problema con el certificado.
* El admin no abre casos (`403`); para probar el flujo usa un estudiante de prueba.

**Admin:**
* **📨 Casos reportados** en el panel muestra cuántos hay abiertos (`GET /api/admin/support-cases?status=open|resolved|rejected|all`).
* Cada caso trae el estudiante (con enlace a su ficha y la marca de prueba), el paso, la descripción y el contexto técnico.
* Para cerrarlo (`POST /api/admin/support-cases/:id/resolve` con `{ status: 'resolved' | 'rejected', resolution }`) la respuesta es obligatoria:
  * va a la bitácora sobre el estudiante (`case.resolve` o `case.reject`);
  * se le envía por correo (plantilla `case_answered`);
  * un caso cerrado no se vuelve a cerrar (`409`).
* La ficha del estudiante lista sus reportes, y la línea de tiempo muestra cuándo los abrió y cuándo se cerraron.

Los modales del estudiante se dibujan en `document.body` (portal). Dentro de una tarjeta con `transform` (`.card:hover`), un elemento `position: fixed` queda atado a la tarjeta y se mueve con ella.


### 10.14 Reintentos Auditados ([`server/services/reopen.js`](server/services/reopen.js))
Cuando una revisión individual lo justifica (por ejemplo, tras un reporte), el admin reabre un paso desde la ficha del estudiante. La decisión siempre lleva motivo: queda en la bitácora con lo que cambió (`student.reopen`) y se le envía al estudiante por correo (plantilla `step_reopened`).

El endpoint es `POST /api/admin/students/:id/reopen` con `{ stepId, reason, caseId? }`. Cada tipo de paso se reabre así:

| Paso | Botón en la ficha | Efecto |
| :--- | :--- | :--- |
| Video | **↺ Reabrir** | Se borra el registro de visto y el inicio de reproducción: debe volver a verlo |
| Minijuego | **↺ Reabrir** | Sus partidas se **anulan** (`voided_at`, `voided_by_admin_id`, `void_reason`), sin borrarse. Se descuentan los puntos que dieron (el saldo no baja de 0) y el paso deja de estar finalizado. Es la única forma de volver a tener la partida con puntos de la fase (por ejemplo, tras una falla técnica que el estudiante reportó) |
| Examen (`exam`) | **＋ Conceder un intento extra** | Suma un intento (`students.exam_bonus_attempts`). El historial de intentos se conserva |

**Qué se mantiene:**
* Los pasos posteriores que ya había completado siguen completados.
* Las partidas anuladas siguen en la ficha, tachadas y con su motivo, como evidencia.

**Las partidas anuladas no cuentan en ningún lado:**
* ni para finalizar el minijuego;
* ni en el estado del paso, el seguimiento o el resumen de la ficha.

Un resultado que llega para una partida anulada mientras se jugaba responde `409`.

**Cuándo no se puede reabrir (`409`):** un video que no empezó, un minijuego sin partidas o el examen de quien ya aprobó. El motivo es obligatorio (`400`).

**Límite de intentos del examen:** es `maxAttemptsFor(bonus)`, los 3 del reglamento más los concedidos. Lo usan `/api/start-exam`, `/api/student/me` (`exam.maxAttempts`, `exam.bonusAttempts`, `exam.attemptsLeft`), el seguimiento, la alerta de intentos agotados y el criterio 4 del estándar IES. En el criterio, los intentos concedidos cuentan como autorizados y se indica cuántos fueron. Es una decisión reversible, tomada el 2026-11-24.

### 10.15 Bandeja de Alertas ([`server/services/alertInbox.js`](server/services/alertInbox.js))
Las alertas del seguimiento (sección 10.10) llegan a una bandeja donde el admin decide qué hacer con cada una. Se abre con la pestaña **🔔 Alertas** del panel, que muestra cuántas hay pendientes. Usa los filtros del panel (promoción y búsqueda) y tiene un filtro por tipo de alerta.

**Revisión.** Cada vez que el admin abre el panel o la bandeja, el servidor calcula las alertas vigentes de todos los estudiantes y actualiza la bandeja:
* una alerta nueva entra como pendiente;
* una que ya estaba abierta actualiza su detalle (por ejemplo, los días sin actividad);
* una pospuesta cuya fecha llegó vuelve a pendientes;
* una que deja de cumplirse antes de que se decida (el estudiante retomó, aprobó el minijuego…) se cierra sola y pasa al historial.

Los estudiantes de prueba no entran. Hay una sola entrada abierta por estudiante y alerta, también si dos revisiones corren a la vez: la inserción comprueba en la misma sentencia y un índice único parcial lo garantiza.

| Estado | Significado |
| :--- | :--- |
| Pendiente (`pending`) | Detectada; espera una decisión |
| Pospuesta (`postponed`) | El admin la pospuso 1, 3, 7, 14 o 30 días; ese día vuelve a pendientes si sigue cumpliéndose |
| Descartada (`dismissed`) | El admin decidió no actuar |
| Correo enviado (`sent`) | El admin envió el correo de refuerzo (sección 10.16); el historial muestra el estado del correo |
| Se cerró sola (`resolved`) | Dejó de cumplirse antes de que se decidiera |

**Período de espera:** una alerta descartada (o con correo enviado) no vuelve a la bandeja durante 7 días aunque siga cumpliéndose. Pasado ese plazo, si sigue vigente, vuelve como pendiente para revisarla otra vez (`INBOX_RULES.COOLDOWN_DAYS`).

**Decidir.** Cada fila tiene **✉️ Enviar** (abre la vista previa del correo, sección 10.16), **⏸ Posponer** y **✖ Descartar**; con las casillas se deciden varias a la vez (hasta 200). La nota es opcional (hasta 500 caracteres) y no va en el correo. Cada decisión guarda quién la tomó, cuándo y la nota, y va a la bitácora del estudiante (`alert.send`, `alert.postpone`, `alert.dismiss`). Si alguna de las elegidas ya no estaba abierta (otro admin la decidió o se cerró sola), se informa y las demás se deciden igual.

**Historial:** las alertas decididas y las que se cerraron solas, de la más reciente a la más antigua, con el resultado, cuándo, quién y la nota.

| Endpoint | Descripción |
| :--- | :--- |
| `GET /api/admin/alerts?view=&cohort=&code=&search=&page=&limit=` | Revisa y lista una página (hasta 200). `view` es `pending` (por defecto), `postponed` o `history`. Trae el avance de cada estudiante, los totales por estado con el mismo filtro y el resumen general |
| `GET /api/admin/alerts/summary` | Revisa y devuelve las pendientes (también por tipo) y las pospuestas, para el contador de la pestaña |
| `GET /api/admin/alerts/:id/preview` | El correo de refuerzo de esa alerta tal como lo recibiría el estudiante, y su límite de refuerzos |
| `POST /api/admin/alerts/decide` | `{ ids, action, days?, note? }`, con `action` `send`, `postpone` o `dismiss`. Responde el resultado de cada alerta; si ninguna se pudo decidir: `404` si ninguna existe, `429` si todas chocaron con el límite de refuerzos y `409` en los demás casos |

### 10.16 Correos de Refuerzo ([`server/services/reinforcement.js`](server/services/reinforcement.js))
El refuerzo es un correo para que el estudiante retome; solo sale cuando el admin lo envía desde la bandeja de alertas.
* **Vista previa:** **✉️ Enviar** abre el correo tal como lo recibirá el estudiante (destinatario, asunto y cuerpo), con cuántos refuerzos recibió en los últimos 7 días. Se confirma con **✉️ Enviar** y una nota interna opcional.
* **En grupo:** con las casillas y **✉️ Enviar refuerzo**, cada estudiante recibe el correo de su tipo de alerta.
* **Límite por estudiante:** uno cada 24 horas y dos por semana (`REINFORCEMENT_RULES`). Cuentan los refuerzos de la bandeja y el «🔔 Recordatorio» de la auditoría; los correos fallidos no cuentan. Una alerta que choca con el límite sigue pendiente y se informa el motivo (en grupo, el resto se envía igual). Así, si un estudiante tiene dos alertas, recibe un solo correo ese día.
* **Envío seguro:** cada alerta se reserva en una transacción antes de encolar el correo (con bloqueo de fila en PostgreSQL), así dos admins no envían el mismo. Si el correo no se pudo encolar, la alerta vuelve a como estaba. No se envía a cuentas desactivadas.
* **Registro:** el correo queda en `email_logs` (plantilla `reinforcement_<alerta>`, con el admin que lo envió) y enlazado a la alerta (`email_log_id`). En la bitácora, como `alert.send`. La ficha del estudiante lo muestra entre sus correos.

**Plantillas.** Hay un texto por tipo de alerta: inactivo, atrasado, cierre cercano, minijuego difícil, sin intentos de examen y videollamada por programar. Se editan con **✏️ Plantillas de correo** en la bandeja:
* asunto (una línea, hasta 150 caracteres) y texto (hasta 4000), con los párrafos separados por una línea en blanco;
* variables entre llaves dobles, que se insertan con un clic: `{{nombre}}`, `{{promocion}}`, `{{avance}}`, `{{pasos_completados}}`, `{{pasos_totales}}`, `{{paso_actual}}`, `{{dias_sin_actividad}}`, `{{avance_esperado}}`, `{{fecha_cierre}}`, `{{dias_para_cierre}}`, `{{minijuego}}`, `{{partidas}}` y `{{enlace_curso}}`. Una variable desconocida se rechaza (`400`), y una sin valor para ese estudiante se muestra como «—»;
* vista previa con datos de muestra, sin guardar;
* **↺ Restaurar el texto original** borra la edición.

Guardar y restaurar quedan en la bitácora (`template.update`, `template.restore`). El correo lleva el diseño institucional, el texto escapado y el botón «Ir a mi curso».

**«Sin activar»** no tiene plantilla: su refuerzo reenvía la invitación con un enlace de activación nuevo (el anterior deja de servir). En la vista previa el enlace es de muestra, y solo se emite uno real al enviar.

| Endpoint | Descripción |
| :--- | :--- |
| `GET /api/admin/reinforcement-templates` | Las plantillas vigentes (texto editado u original, quién y cuándo la editó), las variables y los límites |
| `PUT /api/admin/reinforcement-templates/:code` | `{ subject, body }`. `400` si no es válida, `404` si ese tipo de alerta no tiene plantilla |
| `DELETE /api/admin/reinforcement-templates/:code` | Vuelve al texto original |
| `POST /api/admin/reinforcement-templates/:code/preview` | `{ subject, body }` sin guardar, con valores de muestra |

### 10.17 Práctica Presencial en el Simulador de VR ([`server/services/practicalAssessment.js`](server/services/practicalAssessment.js))
El curso tiene una parte práctica que hoy se presenta **en persona**, con el visor de realidad virtual y un auditor; todavía no está integrada en la plataforma (la idea es integrarla más adelante y pasar a un modelo completamente virtual). El coordinador registra aquí su resultado.

* **Requisito del certificado:** sin una práctica **aprobada**, `GET /api/certificate` y `GET /api/admin/certificate/:id` responden `409 PRACTICAL_PENDING` y `/api/verify/:code` no valida el código, aunque el examen esté aprobado. El código se genera igual al aprobar el examen; empieza a validar cuando se registra la práctica aprobada.
* **En la ficha:** sección **Práctica presencial (simulador VR)** con el estado, el historial (fecha, resultado, auditor, observaciones y quién lo registró) y **＋ Registrar resultado de la práctica**. Cada registro queda en la bitácora (`student.practical_recorded`) y en la línea de tiempo. El último registro manda: una práctica no aprobada se puede repetir y registrar otra vez.
* **Para el estudiante:** `GET /api/student/me` trae `practical: { status, assessedOn, hours }` (`pending` | `approved` | `not_approved`; `hours` = 2, la duración de la práctica). Con el examen aprobado y la práctica pendiente, el curso muestra «falta la práctica presencial» en lugar del botón del certificado. Al registrar un resultado recibe un aviso (`practical_recorded`); si no aprobó, con las observaciones. **«Mi progreso»** (`GET /api/student/progress`, campo `practical`: `status`, `assessedOn`, `hours` y `notes` solo si no quedó aprobada) muestra la práctica y, con el examen aprobado y la práctica pendiente, «Examen aprobado» sin el botón de la constancia.
* **CSV de auditoría:** columna **Práctica Presencial VR** («Aprobada (fecha)», «No aprobada (fecha)» o «Pendiente»), y «Cumple Estándar IES» exige la práctica aprobada.
* **Estudiantes de prueba:** «Copiar estado» copia también el historial de la práctica, y reiniciarlos lo borra.
* **Validación:** resultado `approved` o `not_approved`, fecha real y no futura, auditor de 3 a 120 caracteres y observaciones de hasta 1000.

| Endpoint | Descripción |
| :--- | :--- |
| `GET /api/admin/students/:id/practical` | `{ status, latest, history }` |
| `POST /api/admin/students/:id/practical` | `{ result, assessedOn, auditor, notes? }` → `201`. `400` si no es válido, `404` si no es un estudiante |

### 10.18 Examen por Videollamada: Modalidad sin Dato Biométrico ([`server/services/videoCallExam.js`](server/services/videoCallExam.js))
La Ley 1581 de 2012 y el Decreto 1377 de 2013 (art. 6) no permiten condicionar una actividad a que el titular entregue un dato sensible. Por eso el vector facial es **opcional**: quien no lo autoriza presenta el examen por **videollamada con un auditor**, programada en un plazo máximo de **20 días hábiles** desde su solicitud (lunes a viernes, hora de Colombia; `VIDEO_CALL_DEADLINE_BUSINESS_DAYS` en `services/videoCallExam.js`, decisión de SKILLSUP del 2026-12-15). La solicitud llega al registrarse (eligiendo la videollamada), por correo a SKILLSUP o al retirar la autorización biométrica desde «Mi progreso». Si el estudiante no puede asistir, queda para la siguiente fecha que se programe. El resto del curso es igual.

* **Registro:** el onboarding ofrece dos opciones (radios): autorizar el dato biométrico y registrar el rostro, o no autorizarlo y presentar el examen por videollamada. Con la segunda, el registro termina sin cámara: `POST /api/student/onboarding` con `exam_modality: 'video_call'` y `accept_biometric: false` (enviar `true` con esa modalidad responde `400`). No se guarda vector y la autorización queda con `biometric = 0`.
* **Renovación:** a un estudiante por videollamada el aviso de la versión nueva solo le pide los términos y la política (`POST /api/student/consent` con `accept_biometric: false`).
* **Programar:** en la ficha, sección **Examen por videollamada**: fecha de la solicitud y plazo (solicitud + 20 días hábiles; en rojo si venció sin programarla), **📅 Programar videollamada** (fecha y hora, auditor) y el historial. Reprogramar reemplaza la pendiente. El estudiante recibe un aviso con la fecha y el auditor, y el curso y la página del examen se lo muestran.
* **Durante la llamada:** **▶ Abrir el examen ahora** deja el examen abierto 2 horas (`VIDEO_CALL_OPEN_MINUTES`). `POST /api/start-exam` de un estudiante por videollamada responde `403 VIDEO_CALL_NOT_OPEN` sin una videollamada abierta; con ella crea el intento con `supervision = 'video_call'` y `proctoring_required = 0` (la supervisión la hace el auditor; la página no enciende la cámara) y la marca como usada. Otro intento necesita otra videollamada. Recargar el intento abierto lo conserva.
* **Retiro por el estudiante (auditoría legal L-22):** en «Mi progreso», **Retirar mi autorización** (con confirmación) llama a `POST /api/student/biometric-withdrawal`: borra el vector, revoca la autorización vigente y registra otra de la misma versión con `biometric = 0` y `source = 'biometric_withdrawal'` (los términos siguen aceptados), pasa a `exam_modality = 'video_call'` con `video_call_requested_at` = ahora y deja `student.biometric_withdrawn` en la bitácora. `409` si ya es por videollamada o con un intento en curso; `403` para el personal.
* **«Mi progreso»** muestra la modalidad del examen y, por videollamada, su estado: por programar (con el plazo), programada (fecha y auditor), abierta (hasta qué hora) o ya presentada (`GET /api/student/progress`, campos `examModality` y `videoCall`).
* **Igual que el resto:** reglas del examen, intentos, tiempo límite, comodín, práctica presencial (sección 10.17) y certificado.
* Cada programación y apertura queda en la bitácora (`student.video_call_scheduled`, `student.video_call_opened`).
* **Alerta del plazo:** la bandeja de alertas avisa con **📹 Videollamada por programar** desde 7 días antes de que venza el plazo de 20 días hábiles (`ALERT_RULES.VIDEO_CALL_WARNING_DAYS`), y sigue avisando si venció, hasta que se programe (sección 10.10).

| Endpoint | Descripción |
| :--- | :--- |
| `GET /api/admin/students/:id/video-call` | `{ requestedAt, deadline, overdue, current, open, sessions }`. `409` si el estudiante usa la verificación facial |
| `POST /api/admin/students/:id/video-call/schedule` | `{ scheduledFor (ISO), auditor }` → `201`. `400` sin auditor, fecha inválida o pasada |
| `POST /api/admin/students/:id/video-call/open` | Abre el examen 2 horas. `409` si no hay una videollamada programada |

### 10.19 Resumen Diario para el Admin ([`server/services/adminDigest.js`](server/services/adminDigest.js))

Cada mañana sale un correo a la administración con lo que necesita atención ese día, en orden de urgencia:

1. Las videollamadas del examen programadas para hoy (hora, estudiante y auditor).
2. Las videollamadas con el plazo de 20 días hábiles vencido sin programar (sección 10.18).
3. Las alertas pendientes de la bandeja, por tipo, y cuántas aparecieron desde ayer (sección 10.15).
4. Los casos reportados abiertos, cuántos son nuevos y la fecha del más antiguo (sección 10.13).
5. Los estudiantes que aprobaron el examen y esperan el registro de la práctica presencial para su constancia (sección 10.17).
6. Los correos que no salieron y se pueden reintentar desde la bitácora (sección 10.5).

Cierra con la actividad de las últimas 24 horas (exámenes aprobados y prácticas registradas) y un botón al panel. Solo resume: no decide nada ni escribe a los estudiantes. Los estudiantes de prueba y los anonimizados no cuentan.

* **Cuándo:** el backend revisa cada 15 minutos; desde `ADMIN_DIGEST_HOUR` (hora local de `APP_TIMEZONE`, por defecto las 7) prepara el resumen del día si no se ha preparado. Antes revisa la bandeja de alertas, para que los números coincidan con el panel.
* **Una vez por día:** reserva el día en `admin_digests` (migración 21) antes de encolar los correos. Si un intento falla, libera la reserva; si el proceso se corta, la reserva vence a los 30 minutos. En ambos casos la siguiente revisión lo retoma, y no vuelve a encolar a quien ya lo recibió (`queued_to`, migración 22).
* **Días sin pendientes:** no se envía (queda registrado como «Sin pendientes»).
* **Destinatarios:** `ADMIN_DIGEST_EMAILS` (separados por comas) o, sin ella, el correo de cada cuenta de admin activa. Sin destinatarios queda como `no_recipients` y el log lo advierte.
* **Apagarlo:** `ADMIN_DIGEST_ENABLED=0`.
* **En el panel:** el botón **📬 Resumen diario** muestra el resumen de hoy tal como saldría en ese momento, a quién llega, desde qué hora y los últimos siete días. No envía nada.
* El correo queda en la bitácora de correos con la plantilla `admin_digest`.

| Endpoint | Descripción |
| :--- | :--- |
| `GET /api/admin/digest/preview` | `{ config: { enabled, hour, fromEnv }, recipients, attention, lines, data, subject, html, recent }` (solo admin) |
| `POST /api/test-digest` | Solo con `ENABLE_TEST_ENDPOINTS=1`: `{ day: 'AAAA-MM-DD', emails?, failAfterQueued?, staleClaim? }` prepara el resumen de ese día; `failAfterQueued` simula un fallo tras encolar n correos y `staleClaim` deja antes la reserva de un proceso cortado. La suite E2E apaga el envío automático (`ADMIN_DIGEST_ENABLED=0` en `playwright.config.js`) |

### 10.20 Rol Coordinador ([`server/services/staffScope.js`](server/services/staffScope.js))

El coordinador es personal de la institución que acompaña solo a **las promociones que le asigna el administrador**. Usa el mismo panel (`/admin`), con sus datos limitados a esas promociones y sin las funciones de administración. Es la persona a la que se refieren los textos del curso con «tu coordinador».

* **Cuenta:** el administrador la crea en **👥 Coordinadores** con nombre, correo y promociones. Como con los estudiantes, nunca se envía una contraseña: le llega un enlace de activación (plantilla `coordinator_invite`) y entra por `/login`, que lo lleva al panel. El administrador puede editar sus datos y promociones, reenviar el enlace o restablecer la contraseña, y desactivarla (cierra sus sesiones). Todo queda en la bitácora con `target_type = 'coordinator'`.
* **Datos:** `students.role = 'coordinator'` y la tabla `coordinator_cohorts` (migración 25), que guarda la promoción por id: renombrarla no rompe la asignación. Cambiar las promociones rige desde la siguiente petición, sin volver a iniciar sesión.
* **Puede**, en sus promociones: ver la lista, el seguimiento, la ficha y el análisis por caso; matricular (individual o CSV) y editar estudiantes; desactivar, reactivar y enviar enlaces de acceso; decidir las alertas y enviar correos de refuerzo (las plantillas solo las consulta); responder reportes; reabrir pasos; registrar la práctica presencial; programar y abrir el examen por videollamada; descargar la constancia, el acta y el CSV de auditoría, y verificar el sello. Recorre el curso en **modo revisión** (sección 10.11), sin registrar avance, sin examen y sin abrir reportes.
* **No puede:** crear, editar, cerrar ni sellar promociones; matricular en una promoción ajena o nueva, ni mover a un estudiante a una ajena; crear o marcar estudiantes de prueba ni usar sus herramientas; ver la bitácora general de acciones o de correos, la preparación del lanzamiento, el resumen diario, las versiones de los documentos legales ni gestionar coordinadores o administradores; editar plantillas.
* **Cómo se aplica:** `requireAdmin` ([`server/middleware/auth.js`](server/middleware/auth.js)) deja pasar siempre al administrador. Al coordinador solo lo deja pasar por las rutas de la lista `COORDINATOR_ROUTES`: una ruta nueva del panel queda solo para el administrador hasta que se agregue ahí. Si la ruta apunta a un estudiante, una promoción, una alerta o un caso fuera de sus promociones, responde `404`, como si no existiera; una ruta que no es suya responde `403` con `code: 'ADMIN_ONLY'`. Los listados (estudiantes, seguimiento, promociones, alertas, reportes, análisis y CSV) se filtran con `scopeFilter()`. Un coordinador sin promociones no ve a nadie.
* **Listas del personal:** el listado, el seguimiento, el acta, el sello, el CSV y el resumen diario cuentan solo cuentas con `role = 'student'`, así que ni el administrador ni los coordinadores aparecen como estudiantes.
* **Resumen diario (10.19):** sigue llegando solo a las cuentas de administrador.

| Endpoint (solo admin) | Descripción |
| :--- | :--- |
| `GET /api/admin/coordinators` | Coordinadores con sus promociones, estado de la cuenta y último ingreso |
| `POST /api/admin/coordinators` | `{ name, email, cohortIds }`: crea la cuenta, asigna promociones y envía la invitación; devuelve `activationUrl` por si el correo no llega |
| `PATCH /api/admin/coordinators/:id` | `{ name?, email?, cohortIds?, reason? }` |
| `POST /api/admin/coordinators/:id/deactivate` | `{ reason }` (obligatorio) |
| `POST /api/admin/coordinators/:id/reactivate` | `{ reason? }` |
| `POST /api/admin/coordinators/:id/access-link` | Nuevo enlace de activación o de restablecimiento; `{ sendEmail? = true }` |

La sesión del coordinador (`/api/student/me` y el login) incluye `cohorts`: los nombres de sus promociones, que el panel muestra bajo el título.

### 10.21 Administradores desde el panel ([`server/routes/adminAdministrators.js`](server/routes/adminAdministrators.js))
Hasta el 2026-12-14 la única forma de tener otro administrador era el seed del servidor (`npm run seed`). Si quien administraba dejaba el proyecto, nadie podía entregar el panel sin acceso técnico. Ahora el administrador lo hace en **🛡️ Administradores** ([`AdministratorsModal.js`](client/src/app/admin/_components/AdministratorsModal.js)), con el mismo esquema que los coordinadores: nunca se envía una contraseña, al nuevo le llega un enlace de activación (plantilla `admin_invite`) y todo queda en la bitácora con `target_type = 'administrator'`.

Salvaguardas:
* **Crear un administrador pide la contraseña de quien lo crea** (`currentPassword`; si falta o no coincide, `403 PASSWORD_CONFIRMATION`). Es la acción con más privilegio del sistema, y una sesión abierta olvidada no debe bastar.
* **Nadie se desactiva a sí mismo** (`409 SELF_DEACTIVATION`) ni se pide un enlace para su propia cuenta (`409 SELF_ACCESS_LINK`; para eso está «¿Olvidaste tu contraseña?»). Así siempre queda al menos un administrador activo: el que hace el cambio.
* **Desactivar** pide motivo y deja de valer la sesión de inmediato (`403 ACCOUNT_DISABLED`).
* El coordinador no ve esta sección: las rutas no están en `COORDINATOR_ROUTES` y responden `403 ADMIN_ONLY`.
* La cuenta creada por el seed no tiene `password_set_at`; el panel la muestra activada si ya inició sesión.

| Endpoint (solo admin) | Descripción |
| :--- | :--- |
| `GET /api/admin/administrators` | Administradores con el estado de la cuenta, el último ingreso e `isSelf` |
| `POST /api/admin/administrators` | `{ name, email, currentPassword }`: crea la cuenta y envía la invitación; devuelve `activationUrl` por si el correo no llega |
| `PATCH /api/admin/administrators/:id` | `{ name?, email?, reason? }` |
| `POST /api/admin/administrators/:id/deactivate` | `{ reason }` (obligatorio; no la propia) |
| `POST /api/admin/administrators/:id/reactivate` | `{ reason? }` |
| `POST /api/admin/administrators/:id/access-link` | Nuevo enlace de activación o de restablecimiento; `{ sendEmail? = true }` (no para la propia) |

La bitácora de acciones muestra ahora con su nombre las acciones `coordinator.*` y `administrator.*` ([`adminLabels.js`](client/src/app/admin/_components/adminLabels.js)).

---

## 11. Seguridad, Criptografía y Anti-Fraude

### Capas de Blindaje Técnico

| Vector de Ataque | Mitigación Implementada |
| :--- | :--- |
| **Robo de Sesión (XSS / Token Theft)** | El JWT vive solo en la cookie `HttpOnly` (no se devuelve en el cuerpo del login ni de la activación) y no es accesible mediante `document.cookie`. Cerrar sesión lo revoca (`token_version`), también para los medios (sección 4). |
| **Fuerza Bruta en Autenticación** | `rateLimiter` en `/api/login` restringido a 10 intentos fallidos por ventana de 15 minutos por dirección IP. |
| **Ataque de Denegación de Servicio (DoS)** | Limitador global de 300 peticiones cada 15 min **por estudiante autenticado** (el guardado de la posición de los videos va aparte: 360 cada 15 min) (sin sesión, por IP; `TRUST_PROXY` detrás de un proxy) y límite de tamaño en bodies JSON fijado en `10kb`. |
| **Descarga de Contenido sin Sesión** | [`client/src/proxy.js`](client/src/proxy.js) exige la sesión también para `/videos`, `/webgl`, `/documents` e `/images` de `client/public`: un recurso cargado por la página recibe `401` y abrir un archivo en la pestaña lleva a `/login`. `next.config.mjs` los marca `Cache-Control: private` para que ninguna caché compartida los entregue. El backend ya no publica `ArcoC/public` (allí están las fuentes Markdown de las lecturas): es solo API. En producción, Caddy sirve los videos y el build WebGL y antes de cada archivo consulta la sesión en el backend (`/internal/media-access`, sección 12.8). |
| **Sesión con Secreto Desconocido** | El proxy valida la cookie con el `JWT_SECRET` del backend; si falta en el entorno del frontend rechaza todo (antes usaba un secreto de respaldo conocido que permitía falsificar el acceso a las páginas). |
| **Avance sin Ver los Videos** | Además del bloqueo de adelanto en el navegador, en producción la API exige que desde el primer *play* haya pasado el tiempo mínimo de visualización (ver sección 5). |
| **Resultados Falsos del Simulador** | Puntos decididos en el servidor, tope de 50 por minijuego, duración mínima real de 30 s por partida en producción, coherencia de fase y tiempo, e idempotencia (ver sección 6). |
| **Inyección de Cabeceras / Clickjacking** | Configuración estricta de `Helmet` con políticas CSP, `X-Frame-Options: SAMEORIGIN` y `X-Content-Type-Options: nosniff`. |
| **Copia de Contenido a Modelos de IA** | Trampa de *Prompt Poisoning* mediante `poison_text` inyectado con atributos `aria-hidden` que desorienta a LLMs en caso de copia directa. |
| **Fuga de Foco en Examen** | Monitoreo en cliente de eventos `visibilitychange` y `window.blur`. Si el usuario abandona la pestaña, se superpone un telón de advertencia y se registra un incidente `FOCUS_LOSS`. |
| **Filtración de Datos Biométricos** | Módulo [`crypto.js`](server/utils/crypto.js) cifra el vector facial con **AES-256-GCM** (clave derivada de 256 bits y vector de inicialización de 96 bits). La clave sale de `BIOMETRIC_ENCRYPTION_KEY`, obligatoria en producción; en desarrollo, si falta, se deriva de `JWT_SECRET`. No hay clave de respaldo fija. |
| **Datos Personales en los Registros** | Los registros de login fallido y de correo simulado guardan el correo enmascarado (`maskEmail` en [`logger.js`](server/services/logger.js)). |
| **Uso del Dato Biométrico sin Autorización** | `POST /api/start-exam` responde `403 CONSENT_REQUIRED` si el estudiante no aceptó la versión vigente de la autorización. Al revocarla, el admin elimina el vector facial (ver «Documentos legales y autorización del tratamiento de datos»). |
| **Ejecución de Reset en Ambientes No-Test** | `/api/test-reset` y `/api/add-points` solo existen con `ENABLE_TEST_ENDPOINTS=1`, `NODE_ENV` distinto de `production` y un `TEST_RESET_SECRET` de 16+ caracteres; cada solicitud a test-reset debe traer ese secreto en `x-test-secret` (comparación de tiempo constante) y solo con él se saltan los límites de solicitudes ([`server/config/testEndpoints.js`](server/config/testEndpoints.js)). El servidor **no arranca** con `ENABLE_TEST_ENDPOINTS=1` en producción, sin secreto suficiente, ni con un `APP_PUBLIC_URL` `https://` sin `NODE_ENV=production` (despliegue real en modo desarrollo). |
| **Entradas Malformadas** | Los cuerpos de login, recuperación de acceso, matrícula, examen (respuestas, comodín, incidentes) y resultado del simulador se validan con esquemas de `zod` ([`server/validation/schemas.js`](server/validation/schemas.js), `PLAN_DE_MEJORAS.md` A4). Cada regla trae su mensaje en español y la ruta responde `400 { error }` con el de la primera que falla, igual que las validaciones a mano de antes; los valores salen ya limpios (texto recortado, correo en minúsculas, valores por defecto). Lo prueban `tests/unit/validacion-esquemas.test.js` y las suites E2E 09, 20 y 23. Las demás rutas siguen con validación a mano y se pasan a esquemas cuando se tocan. |
| **Examen sin Supervisión** | `/api/submit-exam` solo califica intentos con latidos de la cámara registrados en el servidor desde el inicio hasta el envío (sección 7). |
| **Inyección de Fórmulas en el CSV** | El CSV de auditoría pasa cada celda por `csvCell` ([`server/utils/csv.js`](server/utils/csv.js)): entre comillas y con un apóstrofo delante de lo que empiece por `=`, `+`, `-`, `@` o tabulador. El onboarding, la matrícula, la edición del estudiante y las promociones rechazan esos textos, y el número de documento solo admite letras, números, espacios, puntos y guiones. |

### Documentos legales y autorización del tratamiento de datos ([`server/config/legalDocuments.js`](server/config/legalDocuments.js))
Los textos de la **Política de tratamiento de datos personales**, los **Términos de uso** y la **autorización** que acepta el estudiante viven en un solo archivo, con su versión (`LEGAL_VERSION`). **Hoy son un borrador** (`LEGAL_DRAFT = true`): un abogado debe revisarlos antes del lanzamiento. Las páginas y el onboarding los toman de la API, así lo que se muestra coincide con la versión que se registra.

| Dónde | Qué |
| :--- | :--- |
| `/privacidad` y `/terminos` | Páginas públicas con índice, versión y, mientras sean borrador, el aviso «Borrador pendiente de revisión legal». Las enlaza el pie de página de todas las páginas ([`SiteFooter.js`](client/src/components/SiteFooter.js)); en el curso, «Soporte» lleva a la ayuda. |
| Onboarding | La casilla de términos y política de datos es obligatoria. Para el examen se elige una de dos opciones: autorizar el dato biométrico (con la nota de que es un dato sensible y no está obligado a autorizarlo) o no autorizarlo y presentar el examen por videollamada (sección 10.18). |
| Curso | Si el estudiante no aceptó la versión vigente (cambió la versión o se registró antes de la Fase 7), un aviso bloquea el curso hasta que la acepte o cierre sesión ([`ConsentRenewalModal.js`](client/src/components/ConsentRenewalModal.js)). El recorrido guiado espera a que acepte. |
| Ficha del estudiante | Sección «Autorización de datos»: estado, historial de aceptaciones, si tiene dato biométrico y el botón **🗑️ Eliminar dato biométrico**. La línea de tiempo muestra cada aceptación y revocación. |
| Preparación del lanzamiento | Verificación `legal` (sección 10.9). |

**Datos del responsable del tratamiento.** Vienen del entorno del backend: `LEGAL_ENTITY_NAME`, `LEGAL_ENTITY_ID` (NIT o documento), `LEGAL_ENTITY_ADDRESS`, `LEGAL_CONTACT_EMAIL` y `LEGAL_CONTACT_PHONE`. Los encargados que tratan datos por su cuenta (proveedor y país, p. ej. «DigitalOcean (Estados Unidos)») salen de `LEGAL_HOSTING_PROVIDER`, `LEGAL_EMAIL_PROVIDER` y `LEGAL_VIDEOCALL_PROVIDER`: se conocen el día del montaje, al contratar el servidor, el correo y la videollamada, y por eso no están escritos en el texto. El plazo de conservación de los registros de supervisión sale de `EXAM_LOG_RETENTION_DAYS`. Lo que falte aparece en el texto como «[pendiente: …]». `LEGAL_CONTACT_EMAIL` es también el correo de contacto de la página de inicio; sin configurar, no se muestra.

**Prueba de la autorización (Ley 1581 de 2012).** Cada aceptación queda en `data_consents` con la versión, el origen (`onboarding` o `renewal`) y la fecha. No se guardan la IP ni el navegador: basta la sesión autenticada (minimización de datos). A los estudiantes registrados antes de la migración 13 no se les inventa un registro; se les pide aceptar en su próximo ingreso.

**Dónde se exige.** Sin la autorización vigente:
* `POST /api/student/onboarding` responde `400 CONSENT_REQUIRED` (falta una casilla) o `409 LEGAL_VERSION_OUTDATED` (la versión cambió mientras se registraba; la página vuelve a cargar los textos).
* `POST /api/start-exam` responde `403 CONSENT_REQUIRED`: el examen supervisado no empieza y el vector facial no se usa (desde el 2026-12-01 el vector registrado no sale del servidor, sección 8).

| Endpoint | Descripción |
| :--- | :--- |
| `GET /api/legal` | Público: versión, si es borrador, correo de contacto, textos de la autorización y los dos documentos con los datos del entorno |
| `POST /api/student/consent` | `{ accept_terms: true, accept_biometric: true, legal_version }`: el estudiante acepta la versión vigente. Solo estudiantes ya registrados (`409 NOT_ONBOARDED` si no); aceptar dos veces la misma versión no deja otro registro |
| `POST /api/admin/students/:id/biometric-revocation` | `{ reason }`: elimina el vector facial, marca revocadas las autorizaciones y devuelve al estudiante al registro (`is_onboarded = 0`). Motivo obligatorio (bitácora `student.biometric_revoked`); `409` si tiene un intento del examen en curso o no hay nada que revocar |

**Publicar una versión nueva** (por ejemplo, la revisada por el abogado): editar los textos, cambiar `LEGAL_VERSION` y `LEGAL_UPDATED_ON` y, con la revisión hecha, poner `LEGAL_DRAFT = false`. Cada estudiante verá el aviso de renovación en su próximo ingreso.

> **Versión 2026-12-15 (correcciones de la auditoría legal):** administradores y coordinadores definidos en la política, sección «Personal que administra el curso», videollamada en 20 días hábiles sin «sujeta a disponibilidad», retiro de la autorización biométrica desde «Mi progreso», transmisión a encargados (no transferencia), proveedor de videollamada entre los encargados, aviso de no incluir datos sensibles en los reportes y leyenda de educación informal (Decreto 1075 de 2015) en la portada, los términos y la constancia. Cada correo lleva el aviso de privacidad con el enlace a `/privacidad`, los videos llevan el rótulo «Video generado con inteligencia artificial» y `deploy/backup.sh` no corre sin `BACKUP_PASSPHRASE_FILE` (`BACKUP_ALLOW_PLAIN=1` solo en pruebas locales).

> **Borradores para el abogado (2026-12-15):** [`docs/legal/EIPD_RECONOCIMIENTO_FACIAL.md`](docs/legal/EIPD_RECONOCIMIENTO_FACIAL.md) (evaluación de impacto del reconocimiento facial, Circular SIC 002 de 2024) y [`docs/legal/MANUAL_INTERNO_DATOS.md`](docs/legal/MANUAL_INTERNO_DATOS.md) (manual interno de políticas y procedimientos, Ley 1581 art. 17 lit. k). Si cambia el modelo facial, el umbral, un proveedor o un plazo de conservación, actualízalos también.

> **Auditoría legal del 2026-12-15:** [`docs/AUDITORIA_LEGAL.md`](docs/AUDITORIA_LEGAL.md) vuelve a verificar L-01 a L-17 y agrega L-18 a L-37 (portada y educación informal, roles en los textos, revocación biométrica, EIPD, videollamada, HeyGen, licencias). Lo que sigue abierto está en su sección 6.

**Versión 2026-12-01 (revisión legal L-01 a L-17, ver `AUDITORIA.md` §6).** Sigue siendo borrador hasta que la revise el abogado. Cambios principales:
* el dato biométrico es opcional y existe la modalidad por videollamada (sección 10.18);
* la identidad se compara en el servidor;
* la constancia y su alcance (Resolución 1811 de 2025);
* plazos de conservación concretos;
* procedimiento ante suspensiones del examen y sanciones (debido proceso);
* aviso de incidentes de seguridad a la SIC;
* accesibilidad (ajustes razonables);
* relación B2B con la institución, que no puede exigir el dato biométrico a sus empleados;
* la verificación pública sin la nota.

**Plazos de conservación** ([`server/config/retention.js`](server/config/retention.js), citados por la política):

| Dato | Plazo |
| :--- | :--- |
| Vector facial | 30 días después de aprobar el examen o del cierre de la promoción (lo primero), o antes si se revoca |
| Cuentas del personal (administradores y coordinadores) | 2 años después de desactivadas: se anonimizan el nombre y el correo (paso D de `services/retention.js`, `RETENTION.staffYearsAfterDeactivation`); la bitácora queda con el identificador |
| Datos de la cuenta y del curso | 2 años después del cierre de la promoción; después se anonimizan |
| Registro de la constancia (nombre, documento, curso, fecha, código) | 10 años (Código de Comercio, art. 60; Ley 962 de 2005, art. 28) |
| Registros de supervisión (`exam_logs`) | `EXAM_LOG_RETENTION_DAYS` (la plantilla de producción trae 365) |
| Registros técnicos con IP (accesos de Caddy) | 30 días (`roll_keep_for 720h` en `deploy/Caddyfile`) |
| Copias de seguridad | `BACKUP_KEEP_DAYS` (14) |

**Cómo se aplican** ([`server/services/retention.js`](server/services/retention.js), migración 20): el backend corre la retención al arrancar y una vez al día. Es idempotente (`students.retention_purged_at` y `anonymized_at` marcan lo hecho). Si hizo algo, lo registra en el log (`🗑️ Retención de datos: {...}`).
* **Vector facial:** se borra 30 días después de aprobar el examen o del cierre de la promoción (`cohorts.ends_on`). Si el estudiante no aprobó, también vuelve al registro (`is_onboarded = 0`): si la promoción se reabre, debe registrar su rostro otra vez o elegir la videollamada. No se toca a quien tiene un intento abierto.
* **Dos años después del cierre de la promoción:** se borran las partidas, los videos vistos, los intentos y registros del examen, los avisos, los correos, los reportes, las alertas, las videollamadas y los enlaces de acceso, y los pasos completados salvo el del examen. Sin constancia, la identidad se anonimiza: nombre «Estudiante anonimizado», correo `anonimizado-<id>@retencion.invalid`, sin documento ni institución, cuenta desactivada y sesiones invalidadas. Con constancia se conserva lo mínimo para verificarla (identidad, el paso del examen con su código y la práctica).
* **Diez años después de emitida la constancia:** se borra su registro y la identidad se anonimiza.
* Las promociones sin fecha de cierre no cuentan los plazos de la promoción: el vector se borra igual a los 30 días de aprobar.
* **Pruebas:** con `ENABLE_TEST_ENDPOINTS=1`, `POST /api/test-retention { now, studentIds }` la aplica con un «ahora» simulado y solo sobre esos estudiantes (suite 51).

**Archivo de los textos aceptados (L-13):** al arrancar, el backend guarda en `legal_document_versions` (migración 19) el texto completo de la versión vigente, con los datos del responsable tal como se ven, y su SHA-256 ([`server/services/legalArchive.js`](server/services/legalArchive.js)). Si cambian los datos del responsable en el entorno, la misma versión queda con otra fila y otro hash. `GET /api/admin/legal/versions` lista lo archivado y `GET /api/admin/legal/versions/:version` devuelve el texto (solo admin).

**Revocación o supresión.** El estudiante la pide al correo de contacto (la política explica los plazos: consultas en 10 días hábiles, reclamos en 15). El admin la atiende desde la ficha con **Eliminar dato biométrico**. La supresión del resto de los datos no procede mientras exista un deber de conservarlos (por ejemplo, el registro de un certificado emitido).

**Pendiente de decisión** (marcado en los textos como «[pendiente: …]»): plazo de conservación de los datos del curso y del vector facial, proveedores de hospedaje y de correo (y su país), copias de seguridad y período de vigencia de la base de datos.

---

## 12. Infraestructura, Docker y Despliegue

La solución se despliega en contenedores Docker, en **un solo servidor** (§12.8).

> **El backend debe correr en una sola instancia (auditoría 2026-11-30, A-01).** Tres piezas viven en la memoria del proceso:
> * el monitor de supervisión del examen (`activeExams` en `server/services/proctoringSocket.js`), que asocia cada socket con su estudiante y suspende el examen si se pierden los latidos;
> * los límites de solicitudes (`express-rate-limit` con su almacén en memoria);
> * la caché de sesiones de los medios (`/internal/media-access`).
>
> Con dos o más réplicas detrás de un balanceador, un socket y su monitor podrían quedar en procesos distintos y cada réplica llevaría su propia cuenta de solicitudes. No escales el servicio `backend` (`docker compose … --scale backend=2`, réplicas en Kubernetes) sin antes mover ese estado a un almacén compartido: el adaptador de Redis de Socket.IO y un almacén Redis para los límites.
>
> **Qué pasa al reiniciar el backend** (despliegue, caída o `uncaughtException`): el monitor en vivo arranca vacío y los exámenes abiertos dejan de vigilarse en vivo. Los navegadores reconectan el socket y reabren la supervisión con `start_exam`, y la supervisión registrada en el intento (sección 8) sigue exigiendo latidos continuos para calificar. Un reinicio de más de 60 s deja esos intentos sin poder calificarse (`PROCTORING_GAP`): reinicia el backend cuando no haya exámenes en curso. La migración 15 cubre el caso del despliegue que agrega la supervisión registrada.

### 1. Variables de Entorno del Backend (`.env`)
```bash
PORT=5000
NODE_ENV=development # 'production' al publicar
JWT_SECRET=supersecret1234567890supersecret_dev_only # Mínimo 32 caracteres
ALLOWED_ORIGINS=http://localhost:3000
ENABLE_TEST_ENDPOINTS=0 # La suite E2E lo activa sola en su backend; con 1 y NODE_ENV=production el servidor no arranca
TEST_RESET_SECRET=test-reset-secret-local
# Opcional para nube:
# DATABASE_URL=postgresql://usuario:pass@host:5432/carm_master?sslmode=require
# DATABASE_SSL=require            # SSL hacia PostgreSQL si la URL no trae sslmode: disable | require | no-verify (por defecto)
# BIOMETRIC_ENCRYPTION_KEY=clave_de_32_bytes_para_aes_256_gcm
# Detrás de un proxy inverso (nginx, balanceador, gateway de Docker): número de saltos de confianza
# TRUST_PROXY=1
# Otro archivo SQLite (p. ej. una base desechable para pruebas); por defecto ./database.sqlite
# SQLITE_PATH=./database.sqlite
# Retención de exam_logs en días; sin definir o 0 se conservan siempre (evidencia de auditoría)
# EXAM_LOG_RETENTION_DAYS=0
# Registro: json | text (por defecto json en producción) y umbral de solicitud lenta (sección 12.9)
# LOG_FORMAT=json
# SLOW_REQUEST_MS=1500

# URL pública del frontend para los enlaces de los correos (activación, restablecimiento, ingreso)
APP_PUBLIC_URL=http://localhost:3000
# Zona horaria de las fechas de acceso de las promociones
# APP_TIMEZONE=America/Bogota

# Correo (sección 10.5). Sin SMTP_HOST los correos quedan "simulated" (no salen).
# SMTP_HOST=smtp.proveedor.com
# SMTP_PORT=587                   # 465 = TLS directo; 587 = STARTTLS
# SMTP_SECURE=                    # true/false; por defecto true solo con el puerto 465
# SMTP_USER=usuario
# SMTP_PASS=contraseña
# MAIL_FROM="C-Arm Master <no-reply@midominio.com>"
# MAIL_TRANSPORT=smtp             # smtp | log (fuerza el modo)
# MAIL_QUEUE_INTERVAL_MS=10000    # cada cuánto revisa la cola
# Resumen diario para el admin (sección 10.19)
# ADMIN_DIGEST_ENABLED=1          # 0 lo apaga
# ADMIN_DIGEST_HOUR=7             # hora local (APP_TIMEZONE) desde la que se envía
# ADMIN_DIGEST_EMAILS=coordinacion@midominio.com,admin@midominio.com   # por defecto, las cuentas de admin activas

# Responsable del tratamiento de datos (sección 11): aparecen en /privacidad y /terminos.
# Lo que falte se muestra como «[pendiente: …]» y lo advierte la preparación del lanzamiento.
# LEGAL_ENTITY_NAME="Razón social"
# LEGAL_ENTITY_ID="NIT 900.000.000-0"
# LEGAL_ENTITY_ADDRESS="Dirección, ciudad"
# LEGAL_CONTACT_EMAIL=datos@midominio.com   # también es el contacto de la página de inicio
# LEGAL_CONTACT_PHONE="+57 ..."
# LEGAL_HOSTING_PROVIDER="Proveedor (País)"      # encargados: hospedaje, correo y videollamada
# LEGAL_EMAIL_PROVIDER="Proveedor (País)"
# LEGAL_VIDEOCALL_PROVIDER="Proveedor (País)"
```
El límite global de la API (en producción, 300 solicitudes cada 15 min por estudiante con sesión y 1000 por IP sin sesión) se cuenta **por estudiante autenticado** y, sin sesión, por IP. Así los estudiantes que comparten la red de un hospital no agotan un cupo común. Detrás de un proxy define `TRUST_PROXY` para que la IP sea la del cliente.

### 2. Variables de Entorno del Frontend (`client/.env.local`)
```bash
NEXT_PUBLIC_API_URL=http://localhost:5000/api
NEXT_PUBLIC_SOCKET_URL=http://localhost:5000
NEXT_PUBLIC_ENABLE_MOCK_CAMERA=false # Estrictamente false en producción
JWT_SECRET=<el mismo valor que el backend> # Obligatorio: src/proxy.js valida la sesión de las páginas del curso y del contenido protegido
```
Sin el mismo `JWT_SECRET`, el proxy de Next rechaza la cookie: toda ruta protegida redirige a `/login` y el contenido del curso (videos, build WebGL, PDF, imágenes) responde `401`, aunque el login responda 200. Si la variable falta, el proxy registra un error y rechaza todo; ya no usa un secreto de respaldo. En Docker, `docker-compose.yml` se lo pasa al servicio `frontend` en tiempo de ejecución.

### 3. Docker Compose
El archivo [`docker-compose.yml`](docker-compose.yml) compila e interconecta, con `ArcoC/` como contexto de build:
* **carm-db:** PostgreSQL 16. El backend se conecta por la red interna **sin SSL** (`DATABASE_SSL=disable`, valor por defecto en el compose). Antes intentaba SSL y no podía arrancar contra este contenedor («The server does not support SSL connections»). Con una base externa define `DATABASE_SSL=require` o `sslmode` en `DATABASE_URL`.
* **carm-backend:** basado en `Dockerfile.backend` (Node.js Alpine). Instala solo las dependencias de producción del backend con `npm ci --omit=dev --workspaces=false`: el workspace `client` queda fuera aunque `client/` llegue al contexto. No copia `public/`: el backend no lee nada de esa carpeta (2026-12-11).
* **carm-frontend:** basado en `Dockerfile.frontend`, un build multi-etapa de Next.js. Instala el workspace con `npm ci --workspace=client` desde el `package-lock.json` de `ArcoC/`, el mismo que usan el desarrollo y las pruebas E2E. La salida `standalone` conserva la estructura del workspace (raíz en `/app`, la app en `client/`), así que la imagen arranca con `node client/server.js`.
* **`.dockerignore`:** deja fuera del contexto los `node_modules` y el `.next` del host, los `.env*`, las bases SQLite y los medios (`client/public/videos/modulo*` y `client/public/webgl`, unos 730 MB) y las carpetas `media/` y `backups/` del servidor. Las dependencias se instalan dentro de la imagen y los secretos llegan en tiempo de ejecución.
* **Medios:** el frontend los monta como volumen de solo lectura desde `client/public`. Next.js lee esa carpeta al arrancar: después de agregar videos o un build nuevo, `docker compose restart frontend`.
* **Node 26** en las dos imágenes: la versión del desarrollo y de las pruebas (Node 20 dejó de recibir parches en abril de 2026). El backend corre con el usuario `node`, sin privilegios de root.
* Este compose publica los puertos 5432, 5000 y 3000 para probar en local. **Para producción se usa [`docker-compose.prod.yml`](docker-compose.prod.yml)** (sección 12.8).

### 4. Healthchecks y Graceful Shutdown
* Rutas `/health` y `/api/health` para balanceadores de carga y sondas de liveness/readiness. `/api/health` es pública (Caddy publica `/api`) y solo responde `{ status, timestamp }`. `/health` queda fuera de `/api`, Caddy no la publica, y además informa `uptime`, `environment`, `database` (`sqlite` | `postgresql`), `schemaVersion` (última migración aplicada) y `mail` (auditoría 2026-11-30: el detalle interno ya no es público).
* **Arranque en producción ([`server/config/productionConfig.js`](server/config/productionConfig.js)):** con `NODE_ENV=production` el servidor no arranca sin PostgreSQL (`DATABASE_URL`) ni con una `BIOMETRIC_ENCRYPTION_KEY` de menos de 32 caracteres o igual a `JWT_SECRET`. El `docker-compose.yml` local también la exige.
* El proceso captura señales `SIGTERM` y `SIGINT`, cierra las conexiones HTTP y los sockets activos de proctoring, y con `closeDb()` escribe SQLite en disco de inmediato (o cierra el pool de PostgreSQL) antes de finalizar. Los scripts de `server/scripts/` también terminan con `closeDb()`: antes, el guardado diferido de SQLite (500 ms) podía perderse al salir y el pool de PostgreSQL dejaba el proceso abierto.
* El apagado corre una sola vez: una señal repetida o una excepción durante el apagado no lo empiezan de nuevo, y `closeDb()` suelta el pool antes de cerrarlo, así que una segunda llamada no lo cierra otra vez. Antes, cada conexión cortada por PostgreSQL al detenerse Docker lanzaba otro apagado y el registro mostraba «Called end on pool more than once».

### 5. Contenido Multimedia y Build WebGL del Simulador
Los videos definitivos y el build de Unity son artefactos pesados: **no se versionan en git** (ver `.gitignore`) y se generan localmente. Tampoco van en las imágenes de Docker (`.dockerignore` los excluye): en desarrollo Next.js los sirve desde `client/public`, y en producción Caddy los sirve desde `MEDIA_DIR` (sección 12.8). En los dos casos salen del mismo origen que la plataforma, solo a estudiantes con sesión y con caché privada (ver sección 11).

* **Videos** (`client/public/videos/moduloN/`): requieren `ffmpeg` (`winget install Gyan.FFmpeg`).
  ```powershell
  .\scripts\prepare-module-videos.ps1 -Module 2 -SourceDir "C:\Oscar\Src_arcoenc\Video\Master"
  ```
  * **Masters:** se aceptan `M0N_V0k_<Tema>.mp4` y el nombre anterior `M0N_V0k_Master_<Tema>.mp4`. Si `-SourceDir` tiene la subcarpeta del módulo (`M01`, `M02`…), se buscan ahí. Si hay dos masters para el mismo video, el script se detiene sin generar nada.
  * **Salida:** H.264 1080p (~4 Mbps, CRF limitado) + AAC 160 kbps con *faststart* (el índice va al inicio y la reproducción arranca sin descargar el final). Tamaños de los videos web frente a sus masters:
    * módulo 1: 86,7 / 103,4 / 90,2 MB frente a 234 / 283 / 244 MB;
    * módulo 2: 63,0 / 67,9 / 73,3 MB frente a 189 / 172 / 199 MB;
    * módulo 3: 46,9 / 48,7 / 30,0 MB frente a 115 / 114 / 73 MB;
    * módulo 4: 29,0 / 41,9 MB frente a 76 / 58 MB.
  * **Al final** imprime el `videoSrc` de cada video (para `client/src/lib/courseConfig.js`) y su duración (para `VIDEO_DURATION_SECONDS` en `server/config/curriculum.js`).
  * **Encoding del script:** se guarda en UTF-8 **con BOM**. Sin él, Windows PowerShell 5.1 lo lee como ANSI: los acentos salen mal y el script falla al final.
  * **En producción:** los videos se copian a `MEDIA_DIR/videos/moduloN/` (sección 12.8); no van en la imagen ni en git.
* **Build WebGL** (`client/public/webgl/`): abrir `Simulador_ArcoEnC_M01` (carpeta del monorepo) con **Unity 6000.6.10f1** (versión estándar del proyecto, con el módulo Web) y usar el menú **CArm → Build WebGL para ArcoC**, o por línea de comandos:
  ```powershell
  & "C:\Program Files\Unity\Hub\Editor\6000.6.10f1\Editor\Unity.exe" -batchmode -nographics -quit `
    -projectPath .\Simulador_ArcoEnC_M01 -buildTarget WebGL `
    -executeMethod CArmSimulator.EditorTools.ArcoCWebGLBuilder.BuildBatch -logFile build.log
  ```
  * **Ajustes del build de producción (diciembre de 2026, `PLAN_DE_MEJORAS.md` U4–U7):**
    * `Debug.Log` y `Debug.LogWarning` salen sin pila de llamadas (el builder lo fija durante el build y lo restaura; el Editor y el build de desarrollo la conservan). Error, Assert y Exception la mantienen.
    * **Ajustes temporales:** pila de llamadas, compresión, generación de código IL2CPP, variante del código administrado y, desde el 2026-12-11, la configuración del compilador de C++ y la optimización de Emscripten (§15.3.14). `BuildPlayer` guarda `ProjectSettings.asset` con ellos. Desde el 2026-12-11 el builder los restaura y guarda (`AssetDatabase.SaveAssets`); antes el archivo quedaba con los valores del build hasta el siguiente guardado del editor.
    * **Cada build conserva el otro:** Unity borra los archivos de `Build/` del build WebGL anterior aunque esté en otra carpeta. Compilar el de desarrollo dejaba `client/public/webgl` solo con `index.html`, y compilar el de producción vaciaba `Builds/WebGL-Dev`. Desde el 2026-12-11 el builder copia el otro build a `Temp/` antes de compilar y, al terminar, repone los archivos que falten. Comprobado en las dos direcciones: Unity borró los 4 archivos del otro build y el builder los repuso («Repuestos 4 archivo(s) del otro build»).
    * Recorte de código *Medium* para WebGL. [`Assets/link.xml`](../Simulador_ArcoEnC_M01/Assets/link.xml) conserva entero `Assembly-CSharp`, que se usa por reflexión (`JsonUtility`, `SendMessage` de la plantilla): solo se recortan el motor y las bibliotecas.
    * Fuera los paquetes y módulos sin uso: Cinemachine, glTFast, UniTask, Cloth, Terrain, Vehicles, Wind, XR, AndroidJNI, Tilemap, Analytics, Adaptive Performance y Vector Graphics. Ninguno aparecía en escenas, *prefabs* ni código, y ningún otro paquete depende de ellos.
    * Nombres de archivo con el *hash* de su contenido (`Build/3036b1….wasm`). Caddy sirve `/webgl/Build/*` con `Cache-Control: private, max-age=31536000, immutable` y el resto de `/webgl` se revalida: tras un build nuevo, `index.html` apunta a los archivos nuevos y el navegador no vuelve a preguntar por los que ya tiene. La suite 42 comprueba la regla de Caddy y el ajuste de Unity.
    * **Resultado medido** con las 5 escenas, frente al mismo proyecto sin estos ajustes: `.wasm` 40,4 → 33,1 MB (gzip 11,0 → 9,2 MB), `.data` 12,0 → 9,0 MB (gzip 4,6 → 3,5 MB); en total 52,8 → 42,5 MB (−20 %), unos 3 MB menos por transferir. Los módulos 1 y 2 cargan y responden en el navegador sin errores en la consola.
  * **Brotli, tamaño y mensajes de diagnóstico (2026-12-02):**
    * **Brotli precomprimido.** `ArcoCWebGLBuilder` compila con `WebGLCompressionFormat.Brotli` y descompresión de respaldo, y con IL2CPP *Optimize Size* en producción (fija los valores durante el build y los restaura). Antes el build salía sin comprimir y Caddy lo volvía a comprimir con gzip en cada descarga. Lo que descarga el navegador pasó de **40,6 a 8,3 MB**: `.wasm` 33,2 → 5,9 MB, `.data` 9,1 → 2,4 MB.
    * **Cómo se sirve.** Los archivos quedan como `Build/<hash>.wasm.unityweb`, `.data.unityweb` y `.framework.js.unityweb`. En producción Caddy los entrega con `Content-Encoding: br` y su tipo real (`application/wasm` permite compilar en streaming), y el navegador los descomprime de forma nativa. `encode` no los vuelve a comprimir. Donde nadie envía la cabecera (el servidor de desarrollo de Next), el loader los descomprime en JavaScript: funciona igual, solo carga más lento. Se verificaron los dos caminos: suite 19 con el build real, y un servidor con las cabeceras de Caddy. La suite 42 exige las reglas del Caddyfile.
    * **Mensajes de diagnóstico.** Los mensajes del juego pasan por `CArmSimulator.Core.Log` (`Log.Info`, `Log.Warn`), que lleva `[Conditional("UNITY_EDITOR"), Conditional("UNITY_INCLUDE_INSTRUMENTATION")]`: en el build de producción el compilador quita la llamada completa, incluido el armado del texto. Unity 6.6 dejó obsoleto `DEVELOPMENT_BUILD` (aviso UAC0009) y ahora decide la variante del código administrado: `ArcoCWebGLBuilder` compila producción en Release, sin el símbolo, y desarrollo en Instrumented, con él (2026-12-11). Queda una sola llamada, un `Log.Warn` del `Cascaron`. Comprobado en el build: su texto no está y el de `[WebLaunch]` sí. Se mantienen con `Debug.Log` los mensajes del contrato con la plataforma (`[WebLaunch]`, `[SCORM]`, `[WebBridge]`, `[CaseSession]`), que ocurren una vez por partida y que lee la prueba del build real. `Debug.LogError` también se mantiene.
  * **Perfil de rendimiento en el navegador (2026-12-02):** [`scripts/profile-webgl.mjs`](scripts/profile-webgl.mjs) (`npm run profile:webgl`) abre la fase 1 de cada módulo como práctica libre, dentro de la plataforma y con el build real. Mide la carga (del clic en «Iniciar» al mensaje `ready`), la duración de los cuadros durante 15 s (promedio, p95, % sobre 33 ms), las tareas largas y la memoria de JavaScript y de WebAssembly. Necesita el backend con `ENABLE_TEST_ENDPOINTS=1` (crea un estudiante de perfil) y corre con el navegador visible, porque en modo headless Chromium dibuja WebGL por software. Perfiles: `pc` (1366×768), `pc-fhd`, `tableta` (1024×768 táctil, DPR 2, CPU ×4) y `celular` (844×390 horizontal táctil, DPR 3, CPU ×6). Los dos móviles se miden con red 4G emulada (9 Mbit/s, 60 ms) y sin caché. Desde el 2026-12-11 acepta `--start-servers` y `--webgl <carpeta>`, igual que `npm run play:webgl` (§15.3.11): para comparar dos builds se corre una vez con cada carpeta y `--out`. El JSON guarda los archivos del build con su tamaño (`build`, `buildBytes`) y las mediciones (`rows`). Con `--shots <carpeta>` guarda dos capturas del simulador por fase, al llegar `ready` y un segundo después: muestran lo que ve el estudiante al cargar. En el perfil `celular`, la plataforma muestra antes el aviso de pantalla chica (§15.3.21): el script toca «Seguir en este equipo».
  * **Partida en curso y CPU de Unity (desde el 2026-12-12):** sin más opciones, el perfil mide la pantalla de inicio de cada fase, que casi no trabaja. Con `--jugar` mide una partida: pide jugar al `PuenteDePruebas` (sección 15.3.11) y empieza a medir cuando llega el primer caso. Por eso necesita el build de desarrollo (`--webgl ../Simulador_ArcoEnC_M01/Builds/WebGL-Dev`); con el de producción se detiene y lo explica. El de desarrollo es más lento, así que `--jugar` sirve para comparar dos builds de desarrollo entre sí, no para dar la cifra que verá el estudiante.
    * **Columna «CPU Unity»:** cada fila suma el promedio, el p95 y el máximo del trabajo de Unity por cuadro. Es el tiempo de la función que Unity le pasa a `requestAnimationFrame` dentro del iframe: un cuadro completo del motor, sin la espera del navegador. La duración del cuadro, en cambio, queda fija en el ritmo de la pantalla mientras el motor no se pase de ese tiempo, así que solo la CPU muestra cuánto margen queda.
    * **Columna «Dibujos por cuadro»:** promedio y máximo de las llamadas de dibujo de WebGL (`drawElements`, `drawArrays` y sus variantes) dentro de ese mismo cuadro. En WebGL cada llamada pasa por JavaScript y cuesta CPU: un cambio que le ahorra trabajo al motor pero suma dibujos puede salir más caro.
    * **Perfil de CPU (`--cpuprofile <carpeta>`, desde el 2026-12-12):** graba un perfil de CPU del navegador mientras mide cada fase (DevTools, dominio `Profiler`, una muestra cada 0,25 ms). Lo guarda como `<perfil>-<fase>.cpuprofile`, que se abre en DevTools → Performance, e imprime un resumen con [`scripts/lib/perfil-cpu.mjs`](scripts/lib/perfil-cpu.mjs). Ese script también se corre solo sobre un archivo guardado: `node scripts/lib/perfil-cpu.mjs <archivo> [filas] [cuadros largos]`. El resumen trae:
      * el tiempo de cada sistema del PlayerLoop de Unity;
      * las funciones con más tiempo propio;
      * los cuadros más largos, cada uno con su tiempo por sistema, por método de C# y por función. Un cuadro es un tramo de muestras dentro de `MainLoop_runner`, la función de Unity que corre en `requestAnimationFrame`.
      * Necesita el build de desarrollo, que conserva los nombres de las funciones del motor y de los métodos de C#. El muestreo también cuesta CPU: las cifras de una corrida con `--cpuprofile` no se comparan con las de una sin la opción.
      * **El Profiler de Unity pesa en el build de desarrollo:** ese build se conecta al Profiler del editor (`ConnectWithProfiler`) y le manda los datos de cada cuadro por un socket. En `m2_s1`, en el celular emulado, se llevó el 23 % del tiempo de los cuadros de Unity. De eso, un 12,5 % fueron los sistemas que arrancan el cuadro del Profiler, envían los datos y revisan la conexión (`InitializationProfilerStartFrame`, `EarlyUpdatePollPlayerConnection`, `PostLateUpdateProfilerEndFrame`). El otro 10,4 % fue la toma de tiempo de los marcadores (`_emscripten_get_now`), repartida entre todos los sistemas. El build de producción no tiene nada de eso: por eso las cifras de `--jugar` sirven para comparar dos builds de desarrollo y no dicen lo que verá el estudiante.
    * **Entre corridas varía:** con el mismo build, la CPU promedio de una fase cambió de una corrida a otra hasta 0,7 ms en PC y 1,2 ms en el celular emulado (otro momento, otra carga del equipo). Para comparar dos builds conviene alternarlos, A, B, A, B, y mirar el rango además del promedio.
    * **Resultados con el build de 8,4 MB (servidor de desarrollo, descompresión de Brotli en JavaScript):**

      | Perfil | Carga | FPS | p95 | Cuadros > 33 ms | Memoria WASM |
      |---|---|---|---|---|---|
      | PC 1366×768 y 1920×1080 | 1,3–1,8 s | 60 | 16,8 ms | 0 % | 96 MB (módulo 1), 115 MB (2–5) |
      | Tableta emulada | 11–12,5 s | 52–54 | 33,4 ms | 4–8 % | igual |
      | Celular emulado | 13–14 s | 28–39 | 33–67 ms | 22–45 % | igual |

      El heap de JavaScript ronda 52–61 MB. En PC no hubo tareas largas. En el celular emulado hubo de 12 a 73 tareas largas por medición, de 83 a 111 ms cada una.
    * **Densidad de píxeles limitada a 1,5** (plantilla `CArmEmbed`, `devicePixelRatio` del loader): con DPR 3 el celular dibujaba 1446×879 píxeles para un iframe de 482×293; ahora 723×440. En la emulación casi no cambia los FPS, porque el cuello es la CPU frenada y la GPU sigue siendo la del PC. En un teléfono real reduce el relleno a la cuarta parte. En PC (DPR 1) no cambia nada.
    * **Qué no cubre:** la emulación usa la GPU, la memoria y el navegador del PC. El punto del perfil en celulares y tabletas **sigue abierto hasta medir en equipos reales**: abrir la plataforma en el equipo, depurar por USB (`chrome://inspect` en Android, Safari → Desarrollo en iPad/iPhone) y correr el mismo recorrido. Lo que conviene anotar: FPS en la fase 1 de cada módulo, temperatura tras 10 minutos y si el navegador recarga la pestaña por falta de memoria (115 MB de WASM más ~55 MB de JavaScript). Con esos datos se decide si hace falta bajar a 30 cuadros por segundo en móviles.
  * **Build de desarrollo para el Profiler:** menú **CArm → Build WebGL de desarrollo (Profiler)** o `-executeMethod CArmSimulator.EditorTools.ArcoCWebGLBuilder.BuildDevelopmentBatch`. Va a `Simulador_ArcoEnC_M01/Builds/WebGL-Dev` (fuera de git) con *Development Build* y *Autoconnect Profiler*, sin tocar el build de la plataforma.
  Usa la plantilla `Assets/WebGLTemplates/CArmEmbed` (canvas a pantalla completa y puente de mensajes con la plataforma). El build va comprimido con Brotli (ver «Brotli, tamaño y mensajes de diagnóstico»); con la descompresión de respaldo no requiere cabeceras `Content-Encoding` especiales.
  * La compilación por línea de comandos necesita una licencia de Unity activada en el equipo (Unity Hub → Preferencias → Licencias). Sin ella, Unity termina con «No valid Unity Editor license found» y no toca el build existente.
  * Se compila la carpeta `Simulador_ArcoEnC_M01` del monorepo, que tiene la integración con la plataforma (`WebLaunchContext`, `PuentePlataforma`, detalle de errores). Una copia del proyecto fuera del monorepo no la tiene: si se trabaja en otra copia, hay que traer los cambios a esta carpeta antes de compilar.
  * Tras cambiar scripts del simulador, regenera el build. El que está en `client/public/webgl` sigue funcionando, pero no incluye lo nuevo (por ejemplo, el detalle de errores de la sección 6).
* **Sin Git LFS (decisión del 2026-12-01, Q-01):** el repositorio pesa unos 23 MB y ningún archivo versionado supera los 5 MB, así que LFS no aporta y gastaría la cuota de GitHub en cada checkout del CI. Los videos y el build WebGL no se versionan: sus originales se conservan fuera de git (masters en el equipo de producción y una copia de `MEDIA_DIR`, ver [`docs/GUIA_DE_MONTAJE.md`](docs/GUIA_DE_MONTAJE.md), paso 10). GitHub rechaza archivos de más de 100 MB.
* **Banco oficial de preguntas:** una base nueva arranca con 5 preguntas de muestra. En producción hay que cargar las 50 oficiales una vez con `npm run seed:questions`; el script reemplaza el banco, así que no debe correrse con exámenes en curso. La tarjeta de preparación del lanzamiento (sección 10.9) y el aviso al arrancar lo verifican.
* El lint del backend (`npm run lint:server`, [`eslint.config.mjs`](eslint.config.mjs)) usa las reglas recomendadas de ESLint más `eqeqeq`, `no-var` y `prefer-const`, con los globales de Node (y los del navegador en `tests/`, por `page.evaluate`). Un parámetro sin usar que empieza con `_` es intencional: el manejador de errores de Express necesita sus 4 parámetros (`_next`) para que Express lo reconozca. Al activarlo (diciembre de 2026) se quitaron 17 importaciones y variables sin usar, y el BOM literal de `server/utils/csv.js` pasó a escribirse `﻿`.
* El lint del cliente (`npm --workspace=client run lint`) no analiza el build WebGL (`client/public/webgl/**`) ni los bundles minificados de terceros (`client/public/**/*.min.js`, como `workers/face-api.min.js`): no son código del proyecto. Ver `globalIgnores` en `client/eslint.config.mjs`.

### 6. Dependencias npm y Alertas de Seguridad (Dependabot)
Versiones clave: **Next.js 16.4.6** (con `eslint-config-next` 16.4.6), **React 19.2.8** y **@vladmandic/face-api 1.7.15**. En Next 16, la versión 16.4.1 corrige las alertas críticas y altas, y la 16.4.5 las moderadas. La serie 16.3 no recibió esos parches: su última versión, la 16.3.8, sigue afectada.

GitHub (Dependabot) revisa **tres** lockfiles en `ArcoC/`, y cada uno se instala por separado:

| Lockfile | Lo usa | Contenido |
| :--- | :--- | :--- |
| `package-lock.json` | `npm install` en `ArcoC/` (desarrollo y pruebas E2E), `Dockerfile.backend` y `Dockerfile.frontend` | Backend Express y el workspace `client` (frontend Next.js) |
| `public/documents/package-lock.json` | `convert.js` (compilación de las lecturas a PDF) | `md-to-pdf` y `puppeteer` |
| `scripts/pg-test/package-lock.json` | `npm run test:pg` (la suite E2E sobre un PostgreSQL 16 desechable; lo instala solo la primera vez) | `embedded-postgres` |

* **El frontend no tiene lockfile propio.** `client/` es un workspace: sus dependencias se instalan y actualizan desde `ArcoC/` (por ejemplo, `npm install <paquete> --workspace=client`), y `Dockerfile.frontend` las instala del mismo lockfile con `npm ci --workspace=client`. Dentro de `client/`, npm también trabaja sobre el workspace raíz (`npm prefix` devuelve `ArcoC/`).
* **Reconocimiento facial: `@vladmandic/face-api` 1.7.15, con la versión fijada.** No tiene dependencias en tiempo de ejecución, así que ya no arrastra `node-fetch` ni necesita `overrides`. Sustituyó a `face-api.js` 0.22.2, cuyo `@tensorflow/tfjs-core` 1.7.0 fijaba `node-fetch ~2.1.2`, una versión vulnerable (ver sección 8). Ten en cuenta dos cosas:
  * `npm audit` no ve el TensorFlow.js 4.22 que va empaquetado. En la revisión periódica, consulta a mano los avisos de `@tensorflow/tfjs-core`.
  * El worker usa una copia del build en `client/public/workers/face-api.min.js`. Si cambias la versión (`npm install @vladmandic/face-api@<versión> --save-exact --workspace=client`), actualiza también la copia (desde `ArcoC/`):
    ```powershell
    Copy-Item node_modules\@vladmandic\face-api\dist\face-api.js client\public\workers\face-api.min.js
    ```
  El repositorio del fork está archivado y 1.7.15 es su versión final. Si aparece un fork mantenido que conserve los mismos modelos y el descriptor de 128 valores, conviene migrar a él.
* **Alertas corregidas el 2026-12-01 (las 3 lockfiles quedan con `npm audit` en 0):**
  * `cross-spawn` 7.0.6 → 7.1.2 (crítica, inyección de comandos en Windows al lanzar `.bat`). Llega por ESLint: solo afecta a las herramientas de desarrollo.
  * `engine.io` 6.6.10 → 6.6.13 y `socket.io-adapter` 2.5.8 → 2.5.9 (alta, denegación de servicio por un *upgrade* fallido). Son del servidor de supervisión del examen (Socket.IO).
  * `ws` 8.21.3 → 8.23.1 (alta, memoria agotada con respuestas *pong* sin límite). `engine.io-client` 6.6.8, la última versión de `socket.io-client` 4.8.4, todavía fija `ws ~8.21.0`, así que `npm audit fix` no podía corregirlo (proponía bajar a `socket.io-client` 4.2.0). Por eso `package.json` lleva `"overrides": { "ws": "^8.23.1" }`, que mantiene la serie 8.x. En el navegador `socket.io-client` usa el WebSocket nativo; `ws` solo corre en Node. **Quitar el override** cuando `engine.io-client` acepte `ws >= 8.23.1` (comprobar con `npm view engine.io-client dependencies.ws`). Revisado el 2026-12-02: la última versión (6.6.8) sigue fijando `ws ~8.21.0`, así que el override se mantiene.
* **Revisión del 2026-12-11 (deuda técnica):**
  * `npm audit fix` corrigió el único aviso: `minimatch` 11.0.6–11.0.9, de severidad baja, que pasó a 11.0.12. Llegaba por ESLint, solo en las herramientas de desarrollo. Dependabot abrió el mismo cambio como PR #35; se mergeó el 2026-12-13 y no cambió ningún archivo, porque `main` ya lo tenía.
  * `npm update` subió dentro de sus rangos `driver.js` 1.8 → 1.14 y `jose` 6.2.12 → 6.3.1, y refrescó dependencias transitivas.
  * Las 3 lockfiles quedan con `npm audit` en 0.
  * **Quedan para una rama propia, con sus notas leídas:** Next 16.5 y React 19.3 (están fijados con la versión exacta) y ESLint 10 (salto mayor). `embedded-postgres` 19 (`scripts/pg-test/`) cambiaría la versión de PostgreSQL de las pruebas. `puppeteer` 26 (`public/documents/`) también queda pendiente.
  * El *override* de `ws` sigue: `engine.io-client` 6.6.8 aún es la última versión.
  * `express-rate-limit` 8.7.6 marca como obsoleto su export por defecto (`WRN_ERL_DEPRECATED_DEFAULT_EXPORT`). Lo quitará en la próxima versión mayor. [`server/middleware/rateLimiter.js`](server/middleware/rateLimiter.js) ya importa `{ rateLimit }` con nombre.
  * Playwright se quedó en 1.63.0, ahora con la versión exacta (sección 13: cada versión pide su propio Chromium).
* **Revisión periódica:** `npm audit` en `ArcoC/`, y en `public/documents/` y `scripts/pg-test/` (`npm audit --package-lock-only`). Prefiere `npm audit fix` y versiones menores o de parche. Antes de un salto mayor, lee sus notas; para Next, la guía de `node_modules/next/dist/docs/` (ver `client/AGENTS.md`).

### 7. Requisitos de Infraestructura: Servidor, Dominio y Correo
Guía para elegir proveedores con la arquitectura actual: un solo servidor con Docker (PostgreSQL, API Express y Next.js detrás de un proxy inverso con HTTPS), contenido del curso servido solo con sesión, proctoring por WebSocket y correo por SMTP. Precios y condiciones se verifican al contratar.

**Bases del dimensionamiento (medidas en el proyecto):**
* **Videos:** el módulo 1 (3 videos, unos 9,5 min, H.264 a ~4 Mbps) ocupa unos 280 MB. Con los 5 módulos de 3 videos y duraciones parecidas: unos **1,4 GB**.
* **Simulador:** build WebGL de **51 MB** sin comprimir; con Brotli en el proxy baja mucho. Modelos de reconocimiento facial: 7 MB. Imágenes y PDF: 13 MB.
* **Tráfico por estudiante que completa el curso:**
  * Entre **1,5 GB** (cada video visto una vez) y **3 GB** (visto dos veces), simulador incluido.
  * 100 estudiantes al mes ≈ 150–300 GB; 500 ≈ 0,75–1,5 TB.
* **Ancho de banda:** cada persona viendo video usa ~4 Mbps. 50 a la vez ≈ 200 Mbps; 200 a la vez ≈ 800 Mbps.
* **Correo:** de 5 a 10 por estudiante en todo el curso (bienvenida, recuperación, recordatorios). Son menos de 1.000 al mes aun con varias promociones.
* **Carga del servidor:**
  * Lo pesado es servir video.
  * El examen envía un latido por WebSocket cada 3 s por estudiante.
  * La detección facial corre en el navegador, no en el servidor.
* **Datos sensibles:** la base guarda el descriptor facial de cada estudiante (`students.face_descriptor`). Es un dato biométrico, sensible según la Ley 1581 de 2012. El disco y los respaldos deben ir cifrados y el acceso al servidor debe ser restringido.

#### Servidor
| | Mínimo (piloto, ~50 usuarios simultáneos) | Recomendado (producción, ~200 simultáneos y varias promociones) |
| :--- | :--- | :--- |
| **Tipo** | VPS o máquina en la nube con Linux (Ubuntu LTS 24.04 o 26.04), acceso root y Docker | Igual, con snapshots automáticos y opción de crecer sin migrar |
| **CPU / RAM** | 2 vCPU / 4 GB | 4 vCPU / 8 GB |
| **Disco** | 60 GB SSD, cifrado | 160 GB NVMe, cifrado (imágenes Docker, registros, respaldos locales y contenido nuevo) |
| **Tráfico mensual incluido** | 1 TB | 3–5 TB, o videos en un CDN (ver nota) |
| **Red** | IPv4 fija, puerto de 1 Gbps | Igual |
| **Base de datos** | PostgreSQL 16 en el mismo servidor (contenedor), con codificación **UTF8** | PostgreSQL 16 administrado (respaldos automáticos y restauración a un punto en el tiempo), o en el servidor con respaldos verificados |
| **Respaldos** | Base de datos fuera del servidor cada día, cifrada, con 7 días de retención. Contenido (videos, WebGL) al publicarlo | Diarios (30 días) más semanales; prueba de restauración cada trimestre |
| **Ubicación** | Latencia baja desde Colombia (menos de 100 ms): EE. UU. Este/Sur o una región en Sudamérica | Igual, en un país con protección de datos adecuada según la SIC (consultar su lista vigente) o con autorización expresa de los estudiantes. Acuerdo de tratamiento de datos (DPA) firmado |
| **Disponibilidad** | — | SLA de 99,9 % o más y un monitor de disponibilidad con alertas |
| **Entornos** | Solo producción | Producción y *staging*: otro servidor de 2 vCPU / 4 GB, o el mismo con un subdominio y una base aparte |

**Nota sobre el CDN:** hoy los videos los sirve la aplicación tras comprobar la sesión. Para servirlos desde un CDN hacen falta URLs firmadas, lo que requiere cambios en el código. Conviene planearlo si se esperan más de ~100 personas viendo video a la vez.

**Requisitos excluyentes del proveedor (si no los cumple, no sirve):**
1. **Procesos Node.js permanentes y WebSockets** (Socket.io del proctoring). Esto descarta el *hosting compartido* (cPanel/PHP) y las plataformas solo de archivos estáticos.
2. **Docker y disco persistente** para la base de datos y el contenido.
3. **Dominio propio con HTTPS:** los navegadores solo permiten usar la cámara (registro biométrico y proctoring) en sitios seguros.
4. **Salida a los puertos SMTP 587/465** hacia el proveedor de correo. Algunos proveedores la bloquean en cuentas nuevas: hay que confirmarla o pedir el desbloqueo.

**Configuración del servidor (no depende del proveedor):**
* Proxy inverso (Caddy o Nginx) con:
  * certificado automático;
  * WebSockets habilitados en `/socket.io`;
  * paso de las cabeceras `Range` para adelantar y retomar videos;
  * compresión (Brotli o gzip);
  * tipo MIME `application/wasm` para el simulador.
* Cortafuegos que solo deje abiertos los puertos 80, 443 y SSH (SSH con llave, sin contraseña).
* Actualizaciones automáticas de seguridad del sistema.
* Reloj sincronizado (NTP): las sesiones vencen y las promociones abren y cierran por fecha.

**Versión de Node:** las imágenes usan `node:26-alpine`, la misma versión del desarrollo y del CI (`lts/*`).

**Preguntas para el proveedor de servidor:**
* ¿Permite Docker y procesos Node.js permanentes con WebSockets?
* ¿Cuánto tráfico mensual incluye y cuánto cuesta el excedente? ¿Qué velocidad tiene el puerto?
* ¿Permite conexiones salientes a los puertos 587 y 465?
* ¿Ofrece snapshots o respaldos automáticos? ¿En qué región se guardan?
* ¿En qué país están los centros de datos? ¿Firma un acuerdo de tratamiento de datos?
* ¿Qué SLA ofrece y cómo es el soporte (idioma, horario, canales)?

**Tipos de proveedor que suelen cumplirlo:** VPS en la nube (por ejemplo DigitalOcean, Akamai/Linode, Vultr, Hetzner o AWS Lightsail) o máquinas de nube pública (AWS, Azure, Google Cloud). El hosting compartido tradicional no sirve.

#### Dominio y DNS
| | Mínimo | Recomendado |
| :--- | :--- | :--- |
| **Dominio** | Uno propio (`.co`, `.com`) o un subdominio institucional (p. ej. `cursos.institucion.edu.co`) | Igual, con renovación automática, bloqueo de transferencia y 2FA en el registrador |
| **DNS** | Registros A/AAAA, CNAME y TXT editables | Además DNSSEC, registro CAA (que solo Let's Encrypt emita certificados) y TTL configurable |
| **Subdominios** | `cursos.` para la plataforma | Además `staging.` para pruebas y uno dedicado al envío de correo (p. ej. `notificaciones.`) |
| **Certificado** | Let's Encrypt automático (Caddy o Nginx) | Igual, con aviso si falla la renovación |

La plataforma y el API deben quedar en el **mismo dominio**, con `/api` y `/socket.io` detrás del proxy inverso: la sesión es una cookie que también valida el frontend. Si el dominio es institucional, el área de TI debe poder crear los registros SPF, DKIM y DMARC que pida el proveedor de correo.

#### Correo transaccional
| | Mínimo | Recomendado |
| :--- | :--- | :--- |
| **Envío** | Relevo SMTP con usuario y contraseña (STARTTLS 587 o TLS 465), que es lo que la plataforma ya usa | Además API HTTPS y *webhooks* de entrega, rebote y queja. Así la bitácora podría mostrar «entregado» o «rebotado»; hoy solo muestra «enviado» |
| **Autenticación del dominio** | SPF y DKIM del dominio remitente, y DMARC en `p=none` | DMARC alineado, que pasa a `quarantine` o `reject` tras un tiempo de monitoreo, y dominio de rebote (*return-path*) propio |
| **Remitente** | `no-reply@` de un dominio propio verificado | Subdominio dedicado al envío, que separa su reputación del correo de las personas |
| **Volumen** | Menos de 1.000 correos al mes: los planes gratuitos o de entrada suelen alcanzar | Margen para picos de matrícula masiva (p. ej. 500 en un día) y límites por minuto conocidos |
| **Entregabilidad** | IP compartida con buena reputación | Reputación comprobada hacia Microsoft 365/Exchange y Google Workspace (hospitales y universidades), lista de supresión y métricas por mensaje |
| **Registros** | Historial de envíos de 7 días o más | 30 días o más, con búsqueda por destinatario |
| **Cumplimiento** | Política de privacidad pública | Acuerdo de tratamiento de datos, certificaciones (ISO 27001 o SOC 2) y ubicación de los datos conocida |
| **Operación** | 2FA en la cuenta | Credenciales separadas para *staging* y producción, modo de prueba (*sandbox*) y soporte en español |

**Proveedores transaccionales que suelen cumplir el mínimo:** Amazon SES, Brevo, Postmark, Mailgun, SendGrid o Resend.

Microsoft 365 y Google Workspace restringen el SMTP con usuario y contraseña (exigen OAuth2 o contraseñas de aplicación) y tienen límites diarios bajos. Sirven, a lo sumo, para un piloto pequeño; para producción conviene un proveedor transaccional.

**Qué entregar para activar el correo en la plataforma:** `SMTP_HOST`, `SMTP_PORT`, `SMTP_USER`, `SMTP_PASS`, `MAIL_FROM` y la URL pública (`APP_PUBLIC_URL`). Ver la sección 10.5.

### 8. Producción en un Solo Servidor ([`docker-compose.prod.yml`](docker-compose.prod.yml) y [`deploy/`](deploy/))
> **Paso a paso:** [`docs/GUIA_DE_MONTAJE.md`](docs/GUIA_DE_MONTAJE.md) lleva un servidor nuevo hasta recibir estudiantes, sin depender de este documento. Después, [`GUIA_DEL_SERVIDOR.md`](GUIA_DEL_SERVIDOR.md) cubre la operación: actualizar, publicar contenido, registros y el día del despliegue.

> **Ensayado en un Ubuntu limpio.** El equipo de desarrollo no tiene Docker, así que el montaje se ensaya en GitHub (ver «Ensayo del montaje» más abajo): construye las imágenes, arranca los cuatro servicios y recorre la plataforma por HTTPS con los mismos comandos de la guía. Lo único que no se puede ensayar ahí es el certificado de Let's Encrypt, que necesita el dominio real, y la entrega de un proveedor de correo real.

**Arquitectura.** Un servidor Linux con Docker. Solo **Caddy** publica puertos (80 y 443) y obtiene y renueva el certificado HTTPS del dominio:

| Ruta | Va a |
| :--- | :--- |
| `/api/*` y `/socket.io/*` | `backend:5000` (API y proctoring) |
| `/videos/modulo*` y `/webgl/*` | Los archivos de `MEDIA_DIR`, servidos por Caddy, **solo con sesión**: antes de cada archivo, `forward_auth` consulta `GET /internal/media-access` en el backend (verifica el JWT de la cookie, como `client/src/proxy.js`, y que la sesión siga vigente: cuenta activa y sin cerrar sesión; esa consulta a la base se recuerda 30 s por sesión y cerrar sesión la olvida al instante). Sin sesión responde 401, o lleva a `/login` si el archivo se abrió en la pestaña. Esa ruta está fuera de `/api`: no es pública y no consume el límite de solicitudes (un video pide muchos rangos) |
| Todo lo demás | `frontend:3000` (Next.js, que protege `/documents`, `/images` y las páginas del curso) |

PostgreSQL, backend y frontend quedan en la red interna de Docker. Los videos (unos 730 MB con los 5 módulos) y el build WebGL no van en las imágenes: se copian a `MEDIA_DIR` y quedan disponibles al instante, sin reconstruir ni reiniciar.

**Primer despliegue:**
1. **Servidor y dominio:** Linux con Docker Engine y el plugin Compose, el registro DNS del dominio apuntando al servidor y solo los puertos 22, 80 y 443 abiertos en el firewall (requisitos en la sección 12.7).
2. **Código:** clonar el repositorio en el servidor y entrar a `ArcoC/`.
3. **Variables:** `cp .env.production.example .env.production` y completarlo. Los secretos se generan con `openssl rand -hex 32` y se guardan también fuera del servidor. Hexadecimales a propósito: `POSTGRES_PASSWORD` va dentro de `DATABASE_URL`, y una `/` de base64 la rompe («Invalid URL» al arrancar). `BIOMETRIC_ENCRYPTION_KEY` es obligatoria y **no se puede cambiar después**: sin ella no se leen los vectores faciales guardados (antes se derivaba del `JWT_SECRET`, así que rotar ese secreto los habría perdido). `INTEGRITY_SIGNING_KEY` es opcional pero recomendada: firma los códigos de los certificados y los sellos de las promociones (sección 9). Sin ella se usa `JWT_SECRET`, y rotarlo invalidaría los sellos ya emitidos; tampoco se cambia después.
4. **Medios:** copiar a `MEDIA_DIR` (por defecto `./media`) los videos en `videos/moduloN/` (con sus `.vtt`, si los hay) y el build WebGL en `webgl/` (el contenido de `client/public/webgl` que genera Unity).
5. **Arrancar:** `docker compose -f docker-compose.prod.yml --env-file .env.production up -d --build`. Las migraciones se aplican solas al arrancar el backend.
6. **Datos iniciales:** `docker compose -f docker-compose.prod.yml --env-file .env.production exec backend node server/scripts/seed.js` (cuenta del administrador, con `ADMIN_EMAIL` y `ADMIN_PASSWORD`; en producción exige los dos, y antes del 2026-12-17 usaba `admin@admin.com` si faltaba el correo) y `... exec backend node server/scripts/seed_50_questions.js` (banco oficial de preguntas).
7. **Comprobar:** `docker compose -f docker-compose.prod.yml exec backend wget -qO- localhost:5000/health` responde `database: postgresql`, la `schemaVersion` más reciente y `mail: smtp` (desde internet, `https://<dominio>/api/health` solo confirma que responde). Entrar como administrador y revisar la tarjeta **🚀 Preparación del lanzamiento**.

**Actualizar:** `git pull` y el mismo `up -d --build`. Conviene un respaldo justo antes (`deploy/backup.sh`). La lista completa del día (ventana sin exámenes, respaldo, comprobaciones y cómo volver a la versión anterior) está en [`GUIA_DEL_SERVIDOR.md`](GUIA_DEL_SERVIDOR.md), sección 6, «El día del despliegue».

**Revisión del servidor** ([`deploy/revisar-servidor.sh`](deploy/revisar-servidor.sh)), en el servidor. Solo lee; cada línea sale con ✅, ⚠️ (aviso) o ❌ (falla, con cómo corregirla) y termina con código 1 si hay alguna falla:
* `./deploy/revisar-servidor.sh` (antes de arrancar): Docker y Compose, memoria más swap (aviso con menos de 3,5 GB: compilar el frontend necesita unos 3), disco libre (falla con menos de 10 GB), reloj sincronizado y zona `America/Bogota`, puertos 80 y 443 libres. En `.env.production`: que exista, sin CRLF, con permisos 600, sin los valores de ejemplo (`midominio.com`), con todas las variables obligatorias, sin `$` fuera de comillas simples, `APP_DOMAIN` sin `https://`, los tres secretos de 32 caracteres o más y distintos, `POSTGRES_PASSWORD` sin caracteres que rompan la URL, el formato de `ADMIN_EMAIL` y el archivo de la clave de los respaldos. El DNS: que el dominio apunte al servidor, que no haya un AAAA ajeno y que el CAA permita Let's Encrypt. Los medios: los 15 videos de `courseConfig.js` (1 MB o más cada uno) y el build WebGL de producción completo (falla con el de desarrollo, que trae `window.__carmUnity`).
* `./deploy/revisar-servidor.sh despues`: los cuatro servicios en marcha, `/health` con PostgreSQL, la última migración del código y correo SMTP, las 50 preguntas y un administrador activo (por `psql` en el contenedor), el certificado del dominio en Caddy, la carpeta de medios vista por Caddy, `https://<dominio>/api/health` desde el propio servidor, los respaldos, la línea del cron y que `ADMIN_PASSWORD` ya no esté en el archivo.
* La prueba la suite 42 con comandos simulados (`docker`, `curl`, `crontab`, `df`, `timedatectl`, `ss`): un caso bueno y cada falla del primer día.

**Ensayo del montaje** ([`.github/workflows/ensayo-montaje.yml`](../.github/workflows/ensayo-montaje.yml) y [`scripts/ensayo-montaje/`](scripts/ensayo-montaje/)). En dos Ubuntu 24.04 limpios de GitHub a la vez, uno x86_64 (Intel/AMD) y otro ARM64 (como Hetzner CAX, Oracle Ampere o AWS Graviton), como root y en `/opt/carm`, sigue la guía de montaje con sus mismos comandos: `.env.production` desde la plantilla con secretos `openssl rand -hex 32`, medios de prueba con los nombres reales y el build WebGL comprimido con Brotli (`preparar-medios.mjs`), `revisar-servidor.sh`, `up -d --build`, los dos seeds, `revisar-servidor.sh despues` y `verify:deploy` validando el certificado con la autoridad local de Caddy. Después, `recorrido.mjs` hace lo que haría una persona: el administrador entra (cookie `Secure`, `HttpOnly`, `SameSite=Lax`), revisa la preparación del lanzamiento y matricula un estudiante de prueba; el correo de bienvenida llega por SMTP a Mailpit con el remitente, el aviso de privacidad y el enlace de la dirección pública; el estudiante activa su cuenta, pide un video por rangos (206), carga el simulador (`Content-Encoding: br`, `application/wasm`, el `.wasm` descomprimido empieza con `\0asm`), abre un PDF y el curso, y el socket de la supervisión responde; sin sesión todo eso se cierra, y al cerrar sesión los videos dejan de servirse. Siguen el respaldo, la restauración (50 preguntas), la línea del cron ejecutada con el entorno mínimo del cron, que el registro del backend esté en JSON y sin errores, el cierre (`ADMIN_PASSWORD` fuera del archivo y del contenedor, `git status` limpio), un reinicio de Docker con conexiones abiertas en el pool (todo vuelve solo, los datos siguen y el backend se apaga en orden: falla si se cae con una excepción o cierra la base dos veces), una actualización (`git pull` y `up -d --build`) y los comandos de operación de `GUIA_DEL_SERVIDOR.md`. Lo único distinto de un montaje real: el dominio es `localhost` (Caddy firma su propio certificado), el correo va a Mailpit y los medios son de prueba. Corre con cada cambio de `ArcoC/` en `main` y en las ramas `deploy/**` (sin los `.md` ni `tests/`), cada lunes (las imágenes base cambian aunque el código no) y a mano; tarda unos 5 minutos. El primer ensayo (2026-12-17) pasó completo después de corregir: los scripts de respaldo sin el bit de ejecución en git (el cron fallaba en silencio) y sin leer valores entre comillas simples; «[pendiente: proveedor y país]» escrito en la política de datos (ahora `LEGAL_*_PROVIDER`); `ADMIN_DIGEST_*` y `BACKUP_KEEP_DAYS` que el compose no pasaba al backend; el QR del acta de la promoción apuntando a `localhost:3000`; `seed.js` con `admin@admin.com` por defecto; `media/` y `backups/` fuera de `.gitignore` y `.dockerignore`; los comandos de la guía que filtraban el registro con `grep '^{'` sin `--no-log-prefix` (no encontraban nada), y los secretos en base64. La primera corrida en ARM64 encontró además que el backend se caía cuando PostgreSQL cortaba sus conexiones al detenerse Docker (ver «Conexiones cortadas», sección 3).

**Verificación desde afuera** ([`scripts/verificar-despliegue.mjs`](scripts/verificar-despliegue.mjs), `npm run verify:deploy -- --url https://<dominio>`), después de cada despliegue. Solo lee (unas 15 solicitudes, sin sesión) y revisa:
* el certificado (falla si venció; aviso si le quedan menos de `--min-cert-days`, 14) y que `http://` lleve a `https://`;
* `/api/health` sano, y que `/health` (con la base y la migración) no se vea desde internet;
* en la portada, HSTS y `nosniff`, y que no anuncie `X-Powered-By` ni el servidor. Next.js lo enviaba: ahora `poweredByHeader: false` en `client/next.config.mjs`, y Caddy además lo quita;
* `robots.txt`; `/api/auth/session` sin sesión; el panel (`/api/admin/…`) responde 401;
* el curso, los videos y el simulador sin sesión: al abrirlos llevan al inicio de sesión, y pedidos como archivo responden 401;
* los documentos legales sin «[pendiente: …]» (en borrador es un aviso).

Cada revisión sale en ok, aviso o falla; con alguna falla termina con código 1 (`--json` para guardarlo). En desarrollo, `--url http://localhost:3000 --api http://localhost:5000`: las revisiones de HTTPS quedan como aviso. Lo prueba [`tests/unit/verificar-despliegue.test.js`](tests/unit/verificar-despliegue.test.js) con un servidor simulado, sin red.

**Respaldos** ([`deploy/backup.sh`](deploy/backup.sh)): `pg_dump` en formato custom, con fecha en el nombre, en `BACKUP_DIR` (por defecto `./backups`, con permisos solo para el dueño). Borra los de más de `BACKUP_KEEP_DAYS` días (14). Con `BACKUP_PASSPHRASE_FILE` (un archivo con la clave) los cifra con AES-256 y quedan como `.dump.enc`. Las variables se leen del entorno o de `.env.production`. Programarlo con cron, por ejemplo cada día a las 2:30:
```bash
30 2 * * * /ruta/ArcoC/deploy/backup.sh >> /ruta/ArcoC/backups/backup.log 2>&1
```
Los respaldos deben copiarse también fuera del servidor (*pendiente: el destino*, que depende del proveedor elegido).

**Probar la restauración** ([`deploy/restore-test.sh`](deploy/restore-test.sh)), cada mes y después de cambiar algo en los respaldos: carga el más reciente (o el que se indique) en una base temporal del mismo contenedor, muestra la migración aplicada y cuántos estudiantes, preguntas y certificados tiene, y la borra. No toca la base de producción.

**Restaurar de verdad** (pierde lo que se haya registrado después del respaldo):
```bash
C="docker compose -f docker-compose.prod.yml --env-file .env.production"
$C stop backend
$C exec -T postgres sh -c 'dropdb -U "$POSTGRES_USER" "$POSTGRES_DB" && createdb -U "$POSTGRES_USER" "$POSTGRES_DB"'
cat backups/carm-AAAAMMDD-HHMMSS.dump | $C exec -T postgres sh -c 'pg_restore --no-owner -U "$POSTGRES_USER" -d "$POSTGRES_DB"'
$C start backend
```
Con un `.dump.enc`, en lugar de `cat`: `openssl enc -d -aes-256-cbc -pbkdf2 -iter 200000 -pass file:<archivo de la clave> -in <respaldo>`.

**Registros:** `docker compose -f docker-compose.prod.yml --env-file .env.production logs -f backend` (o `caddy`, `frontend`, `postgres`). El backend escribe en JSON (sección 12.9). Los registros de Docker de cada servicio están acotados a 5 archivos de 10 MB (`x-logging` en el compose).
* **Accesos con la IP del cliente:** Caddy los escribe en `/data/logs/access.log` (volumen `caddy_data`), en JSON, y los rota: se conservan 30 días, como promete la política de datos (revisión legal L-07). Para verlos: `docker compose -f docker-compose.prod.yml exec caddy tail -f /data/logs/access.log`.

### 9. Operación: Registros, Configuración y Prueba de Carga
**Registros estructurados** ([`server/services/logger.js`](server/services/logger.js)):
* En producción cada línea que escribe el backend es un objeto JSON: `{ time, level, msg, requestId, … }`. Si la línea trae un error, incluye `error.message` y `error.stack`. En desarrollo sigue siendo texto. `LOG_FORMAT=json|text` fuerza uno u otro. Los mensajes existentes (`console.log/warn/error`) no cambiaron: se formatean al escribirse.
* **Identificador de solicitud:** cada respuesta lleva `X-Request-Id`. Si el proxy manda uno válido (8–64 caracteres `A-Z a-z 0-9 . _ -`), se respeta; si no, se genera un UUID. Todo lo que se registre mientras se atiende esa solicitud lleva su `requestId`.
* **Qué se registra solo:** las respuestas 5xx (`level: error`) y las solicitudes más lentas que `SLOW_REQUEST_MS` (1500 ms por defecto, `level: warn`), con método, ruta sin parámetros, estado y `durationMs`. El acceso normal lo registra Caddy (sección 12.8).
* **Errores 500:** la respuesta trae `{ error, requestId }`. Quien reporta el problema puede dar ese código, y soporte lo busca en el registro. Un cuerpo JSON mal formado o demasiado grande ahora responde 400/413 (antes caía en 500).
* **Errores que nadie capturó:** una promesa rechazada sin manejar se registra. Una excepción no capturada se registra y el proceso se cierra ordenadamente con código 1; Docker lo reinicia (`restart: unless-stopped`).
* **Buscar en producción:**
```bash
C="docker compose -f docker-compose.prod.yml --env-file .env.production"
$C logs --no-log-prefix --since 1h backend | grep '^{' | jq -c 'select(.level == "error")'          # errores de la última hora
$C logs --no-log-prefix backend | grep '^{' | jq -c 'select(.requestId == "<código del reporte>")'   # todo lo de una solicitud
$C logs --no-log-prefix --since 24h backend | grep '^{' | jq -c 'select(.msg == "Solicitud lenta") | {path, durationMs}'
# Sin --no-log-prefix cada línea empieza con «backend-1  | » y grep '^{' no encuentra nada
```

**Configuración del servidor** (verificación `server_config` de la preparación del lanzamiento, sección 10.9). Revisa, sin mostrar valores:
* `NODE_ENV=production` y PostgreSQL en `DATABASE_URL`;
* `JWT_SECRET` de 32 caracteres o más, y `BIOMETRIC_ENCRYPTION_KEY` propia (32 o más, distinta de `JWT_SECRET`);
* `APP_PUBLIC_URL` y todos los `ALLOWED_ORIGINS` con `https://`;
* correo real (`SMTP_HOST`, sin `MAIL_TRANSPORT=log`);
* `TRUST_PROXY` definido (detrás de Caddy).

En desarrollo no se cumple, y es lo esperado. Con `docker-compose.prod.yml` y la plantilla `.env.production.example` completa, todo queda en verde salvo el correo si aún no hay proveedor.

**Prueba de carga** ([`scripts/load-test.mjs`](scripts/load-test.mjs), `npm run load-test`, sin dependencias):
```bash
npm run load-test                                               # /health en localhost:5000, 10 s, 10 clientes
npm run load-test -- --path /health --path /api/legal --concurrency 25 --duration 30
npm run load-test -- --path /api/student/progress --cookie "token=<cookie de una sesión de prueba>"
npm run load-test -- --json --max-p95 500                       # JSON; sale con 1 si p95 > 500 ms
```
* Informa solicitudes por segundo, latencias p50/p95/p99/máx y los códigos de respuesta.
* Falla (código 1) si los errores superan `--max-error-rate` (1 % por defecto) o si p95 supera `--max-p95`. Los 429 del límite de solicitudes se cuentan aparte: `/api` admite en producción 300 solicitudes cada 15 minutos por estudiante y 1000 por IP sin sesión, y 5000 en desarrollo.
* **Solo apunta a localhost**, salvo con `--allow-remote`. Probar el servidor real carga a sus usuarios: hazlo en el servidor de prueba (sección 12.8) o en una ventana sin clases.
* **Prueba sugerida antes del lanzamiento:** en el servidor de prueba, `/health` y `/api/legal` con 50 clientes durante 60 s, más una ruta con sesión de un estudiante de prueba. Anota p95 y solicitudes por segundo como referencia para comparar después de cada actualización.

**Ensayo de producción (2026-12-14).** Sin Docker en la máquina de desarrollo, se armó lo mismo a mano: PostgreSQL 16 desechable (`embedded-postgres`), el backend con `NODE_ENV=production`, secretos generados en el momento y el correo en modo `log`. Un grupo de 50 estudiantes matriculados desde el panel entra **a la vez y desde una sola IP**, como detrás del NAT de un hospital: ve su enlace, activa la cuenta, inicia sesión (10 se equivocan antes una vez) y abre el curso.

| | Antes | Con los límites por persona | Y con el hash en hilos |
| :--- | :--- | :--- | :--- |
| Cuentas activadas | **0 de 50** (30 ni siquiera ven su enlace) | 50 | 50 |
| `token-info`, p50 | — (429) | 923 ms | 84 ms |
| Inicio de sesión, p50 | — (429) | 4,3 s | 0,54 s |
| El grupo completo adentro | bloqueado | 9,5 s | 2,8 s |

Después, los 50 con sesión durante 60 s, una acción por segundo cada uno (avance, posición del video, avisos, perfil): unas 3000 solicitudes, todas `200`, p95 por debajo de 90 ms y ningún error en el log. La tarjeta de preparación da en verde videos, minijuegos y banco de preguntas; `legal` (borrador) y `server_config` (sin HTTPS ni correo real en el ensayo) quedan pendientes, como se espera. La suite E2E completa pasa en PostgreSQL (248/248). Lo que se corrigió: los límites de frecuencia por persona y el hash de contraseñas en hilos de trabajo (sección 4).

**Rendimiento web (Lighthouse 12 en modo móvil, 2026-12-14).** Con el build de producción (`next build` y `next start`) y un estudiante de prueba con sesión para las páginas del curso, Lighthouse simula un teléfono de gama media con 4G lenta:

| Página | Antes | Después | Qué se corrigió |
| :--- | :--- | :--- | :--- |
| Portada | 58 (8,5 s de hilo bloqueado) | 88 (0,33 s) | El arco en C 3D ([`CArmScene.js`](client/src/components/CArmScene.js)) hacía unos 600 `stroke()` por cuadro durante el barrido inicial; ahora agrupa los segmentos en 8 niveles de profundidad, uno por nivel |
| `/privacidad` y `/terminos` | 72 (CLS 0,48) | 94 (CLS 0) | El pie de página saltaba al llegar el texto de la API: el contenido tiene una pantalla de alto mínimo (`.legal-main`) |
| Todas las públicas | buenas prácticas 96 | 100 | Sin el `401` de `/student/me` en la consola (`/api/auth/session`) |
| Portada | SEO 91 | 100 | [`client/src/app/robots.txt`](client/src/app/robots.txt): se indexa lo público; el curso, el panel, las páginas de los enlaces personales y cada constancia (`/verificar/…`) no |
| `/course` | accesibilidad 98 | 100 | Los títulos de las tarjetas y del menú lateral pasan de `h3` a `h2` (orden de los encabezados), con el mismo estilo (`.card-heading`) |

`/login`, `/verificar`, `/course`, `/course/progreso`, `/course/ayuda` y `/course/exam` ya estaban entre 90 y 95. El LCP que estima Lighthouse (unos 3 s) es el modelo de la red lenta: medido, el texto principal aparece con el primer pintado (0,6-0,7 s), y lo único que propone (el CSS que bloquea el pintado) ahorraría 150 ms. En un teléfono (375 px) ninguna página del curso desborda a lo ancho, y los videos solo descargan sus metadatos (`preload="metadata"`) hasta que el estudiante los reproduce. En SEO `/course` da 63 a propósito: `robots.txt` pide no indexarlo.


---

## 13. Suite de Pruebas Automatizadas (Playwright)

**Pruebas unitarias (`npm run test:unit`, [`tests/unit/`](tests/unit)):** la lógica pura del servidor se prueba con `node --test` en segundos, sin levantar el backend ni Next.js. Cubre los niveles y topes de los Puntos de Reserva, la selección de preguntas sin repetir, las reglas y la hora límite del examen, la malla, la ventana de acceso de las promociones, la posición de los videos, el detalle de errores del simulador, el CSV (importación y exportación sin fórmulas) y la traducción de SQL a PostgreSQL, las transacciones en fila de SQLite, la comparación de identidad del proctoring, el monitor de supervisión por socket (avisos, suspensiones y autenticación), la dirección del QR de la constancia, el índice de las búsquedas por correo (plan de consulta), los esquemas de validación de las solicitudes, la lógica que salió de las rutas grandes (calificación y comodines del examen, filtros y forma del listado del admin, fechas de las promociones) y el resumen diario del admin (configuración, zona horaria, orden de las líneas, escape del correo y vencimiento de la reserva), además de los identificadores de la URL (`idParam`) y la detección de claves únicas duplicadas (`isUniqueViolation`) y el alcance del coordinador (filtro por promociones y lista cerrada de rutas, `alcance-coordinador.test.js`) y las claves de los límites de frecuencia (por persona y no por IP sola, `limites-por-aula.test.js`) y el hash de contraseñas en hilos de trabajo (`hash-contrasenas.test.js`) y la verificación tras un despliegue (`verificar-despliegue.test.js`) y el plazo de la videollamada en días hábiles (`plazo-videollamada.test.js`). También comprueba lo que dos partes del proyecto deben decir igual: la promoción por defecto del cliente y del servidor, el nombre de los archivos descargados (`filenamePart`) y los 68 códigos de error del simulador contra `docs/rediseno_minijuegos.md` (`codigos-de-error.test.js`, que lee el C# de Unity). El CI las corre en el trabajo «Lint del cliente», antes de la suite E2E.

El proyecto cuenta con un conjunto integral de **258 pruebas E2E automatizadas** organizadas en **62 suites especializadas** ejecutadas con Playwright, sobre SQLite y sobre PostgreSQL. Cubre tanto los flujos nominales de certificación como pruebas de caos, penetración, fuzzing de payloads, condiciones de carrera, resiliencia extrema, los dos grandes recorridos completos de usuario (estudiante en una sola sentada y aprendizaje espaciado en múltiples sesiones), la supervisión administrativa por promociones con evaluación del estándar institucional y el conjunto de herramientas de calidad de vida (QoL) y gobernanza ministerial:

```bash
# Ejecutar todas las 62 suites E2E (258 pruebas) sobre la base de desarrollo (SQLite)
npx playwright test

# La misma suite sobre un PostgreSQL 16 desechable (sin Docker; detén antes los servidores de desarrollo)
npm run test:pg
npm run test:pg -- tests/e2e/22-base-platform-and-postgres-parity.test.js

# Ejecutar la integración del módulo 1 (malla, videos y contrato con el simulador)
npx playwright test tests/e2e/19-module1-simulator-integration.test.js

# Ejecutar las herramientas de auditoría QoL y sellado criptográfico
npx playwright test tests/e2e/18-admin-qol-and-audit-tools.test.js

# Ejecutar la suite de administración por promociones y estándar IES
npx playwright test tests/e2e/17-admin-cohorts-and-compliance.test.js

# Ejecutar el recorrido completo de estudiante en una sola sentada
npx playwright test tests/e2e/15-student-single-sitting-flow.test.js

# Ejecutar el recorrido de aprendizaje espaciado (intervalos de 3 días)
npx playwright test tests/e2e/16-student-spaced-interaction-flow.test.js
```

**Versión de Playwright fijada (`1.63.0`, sin `^`):** `@playwright/test` y `playwright` llevan la versión exacta en `package.json`.
* Cada versión de Playwright usa su propio build de Chromium. Con 1.63 es `chromium_headless_shell-1243`, que está en `%LOCALAPPDATA%\ms-playwright` de esta máquina.
* El 2026-12-11, `npm update` subió Playwright a 1.66, dentro de `^1.40.0`. La suite se quedó sin navegador: «Executable doesn't exist … chromium_headless_shell-1259». Solo corrieron las pruebas de API.
* Para subir de versión, cambia las dos entradas a la vez. Luego corre `npx playwright install chromium` en cada máquina, una descarga de unos 150 MB. El CI ya lo hace en cada corrida (`npx playwright install --with-deps chromium`).
* `@axe-core/playwright` usa la misma copia de `playwright-core` (dependencia *peer*). `npm ls playwright-core` debe mostrar una sola versión.

**Base de datos para la suite:** basta con una BD recién creada con `npm run seed`, que crea al administrador. Los estudiantes de prueba los crea `POST /api/test-reset` cuando se necesitan (`server.js`, solo con `ENABLE_TEST_ENDPOINTS=1` fuera de producción y con el header `x-test-secret`). No hay que activarlo en el `.env`: `npm test` y `npm run test:pg` lo habilitan solos en el backend que levantan (`webServer.env` en [`playwright.config.js`](playwright.config.js)). Si Playwright reutiliza un backend de desarrollo que ya estaba corriendo sin los endpoints de prueba, [`tests/global-setup.js`](tests/global-setup.js) corta la suite al empezar y explica cómo seguir (detener ese servidor o arrancarlo con `ENABLE_TEST_ENDPOINTS=1`). Las pruebas que presentan el examen por la API abren una supervisión real por socket con `startProctoringSession` ([`tests/helpers/proctoringHelper.js`](tests/helpers/proctoringHelper.js)). Un estudiante recién creado queda en el mismo estado que uno existente reiniciado: onboarding completo, 150 Puntos de Reserva y sin progreso ni intentos de examen. Las pruebas que necesitan otro punto de partida lo piden explícitamente: los recorridos 15 y 16 empiezan con `is_onboarded: 0` y `reserve_points: 0`. Así, la primera pasada sobre una BD nueva da el mismo resultado que las siguientes. No hay un script para sembrar estudiantes: se retiraron `npm run seed:student` y `npm run clear`, que apuntaban a archivos inexistentes. La corrida sobre PostgreSQL y el CI agregan `npm run seed:questions` (banco oficial con ids 1–50). La base de desarrollo acumula estudiantes de cada corrida (las suites 23 y 24 crean los suyos con correos únicos) y el listado del admin trae los 100 más recientes: por eso las pruebas buscan a un estudiante por correo y no por su posición en la lista.

**Las pruebas no escriben en el archivo del backend:** las suites 15 y 16 leen las respuestas del banco con [`tests/helpers/questionBank.js`](tests/helpers/questionBank.js).
* Con SQLite, el helper carga en memoria una copia del mismo archivo y nunca la guarda.
* Con PostgreSQL usa la conexión del servidor (`initDb()`), porque esa base admite varios procesos a la vez.
* **Hasta el 2026-12-11:** las suites llamaban a `initDb()` en el proceso de Playwright, que corre las migraciones y la retención. Cada escritura programa un guardado, así que 500 ms después ese proceso volcaba su copia al archivo del backend.
  * Competía con el guardado del servidor por el mismo `.tmp`. En el registro del backend se veía como `Error saving DB: ENOENT … rename`.
  * Además podía dejar en disco una copia más vieja que la del servidor.

**Si la base de desarrollo está dañada:** el servidor no arranca y lo dice («La base SQLite … está dañada»). Para recuperarte:
1. Aparta el archivo sin borrarlo; por ejemplo, renómbralo a `database.danada-AAAA-MM-DD.sqlite`, que git ignora.
2. Crea una base nueva con `npm run seed` y `npm run seed:questions`.

Desde que el guardado es atómico (sección 3), detener el servidor ya no debería dañarla.

**Tamaño del banco de preguntas:** la prueba de intentos sin repetir de la suite 26 lee el tamaño del banco desde `/api/admin/launch-readiness` y espera solo las repeticiones inevitables. Con el banco oficial (CI y `npm run test:pg`), los 3 intentos no comparten ninguna pregunta. Con las 5 preguntas iniciales de una base local, cada intento repite todas, que es lo correcto.

**Capturas de los recorridos 15 y 16:** se guardan en `tests/screenshots/`, que git ignora. Hasta el 2026-12-11 también podían copiarse a `public/screenshots/student-journey/` (con `UPDATE_PUBLIC_SCREENSHOTS=1`). Esa carpeta se borró: era del recorrido anterior y nada la enlazaba.

### Suites de ataque (56–59): buscar el fallo, no confirmar el flujo

Las suites 01–55 nacieron con cada funcionalidad y prueban sobre todo que el camino previsto funciona. La auditoría de pruebas del 2026-12-02 agregó una capa con el enfoque contrario: **qué hace la API cuando alguien la usa mal a propósito**. Reglas de estas suites:

* **Recorren todas las rutas, no una lista escrita a mano.** [`tests/helpers/apiRoutes.js`](tests/helpers/apiRoutes.js) lee `server.js` y `server/routes/*.js` y clasifica cada ruta como pública, de estudiante o de admin. Una ruta nueva entra sola en las matrices. Si aparece una ruta sin `authenticateToken` ni `requireAdmin` que no esté en `INTENTIONALLY_PUBLIC`, la suite 56 falla.
* **Un código exacto, no «cualquiera de estos».** Sin sesión o con un token inválido se espera `401`; con sesión de estudiante en una ruta de admin, `403`. Aceptar `[401, 403]` escondía que un token vencido respondía `403`.
* **El estado, no solo la respuesta.** Después de cada intento de ataque se compara una huella del estudiante (puntos, intentos de examen, nota y pasos completados) o el resultado en la base (una sola cuenta, una sola promoción, un solo intento calificado).
* **Un `5xx` siempre es un hallazgo.** Un 500 es una excepción que nadie controló. Los errores deben salir en JSON con `error` y sin pilas de llamadas ni mensajes de SQLite o PostgreSQL.
* **Se corren también sobre PostgreSQL.** Tres de los cinco errores encontrados solo existían allí, porque SQLite tolera tipos y rangos que PostgreSQL rechaza.

**Lo que encontraron y se corrigió:**

| Hallazgo | Síntoma | Corrección |
| :--- | :--- | :--- |
| Token inválido o vencido respondía `403` | Un cliente que solo vuelve al login con `401` dejaba al estudiante en un error de «prohibido» | [`server/middleware/auth.js`](server/middleware/auth.js): `401` con `code: 'INVALID_TOKEN'`. El `403` queda para «sesión válida sin permiso» (cuenta desactivada, ruta de admin). |
| `?cohort[$ne]=x` en `/api/admin/export-audit` | `500`: el parámetro llegaba como objeto y `.trim()` lanzaba | Solo se acepta texto, como en las demás rutas con filtros. |
| Ids de la URL no numéricos o enormes (`/certificate/99999999999999999999`, `/resend-email/abc`) | `500` en PostgreSQL (fuera del rango de `INTEGER` o tipo inválido); en SQLite pasaba. Además `parseInt` aceptaba «1.5» y «1abc» como 1. | [`server/utils/ids.js`](server/utils/ids.js) `idParam`: solo dígitos, de 1 a 2 147 483 647; lo demás da NaN y la ruta responde `400`/`404`. Se usa en las 11 rutas con `:id` o `:studentId`. |
| Matricular el mismo correo 5 veces a la vez | `201` y cuatro `500` en PostgreSQL: las cinco pasaban el «¿ya existe?» antes de insertar | [`server/utils/dbErrors.js`](server/utils/dbErrors.js) `isUniqueViolation`: la clave única duplicada responde `409`, igual que una matrícula repetida. La promoción nueva que crea la matrícula se inserta con `ON CONFLICT (name) DO NOTHING`. |
| Crear la misma promoción a la vez | La misma carrera (pasaba por suerte de tiempos) | El mismo `409` por clave única. |

**Pruebas débiles que se endurecieron:** la 09 aceptaba `401` o `403` para un token falso (ahora `401` exacto). La 07 tenía una solicitud con el token `temp` que fallaba y cuyo error se tragaba (`.catch(() => {})`); no preparaba nada y se retiró. La 03 solo miraba la pantalla; ahora también comprueba en el servidor que sin cámara no se abrió ni se gastó un intento. La 26 tenía una prueba que se omitía siempre, porque los 15 minijuegos ya están publicados; la regla sigue probada con un catálogo inyectado en la misma suite. Las carreras de la suite 58 se corrieron 5 veces seguidas sobre PostgreSQL sin fallos.

### Pruebas sobre PostgreSQL (`npm run test:pg`)
[`scripts/pg-test/run-e2e.mjs`](scripts/pg-test/run-e2e.mjs) levanta un **PostgreSQL 16 desechable** con el paquete `embedded-postgres` (la primera vez lo instala en `scripts/pg-test/node_modules`; no requiere Docker ni instalar nada en el sistema). Luego crea una base vacía, aplica migraciones y seeds (administrador y banco de 50 preguntas), corre Playwright con `DATABASE_URL` apuntando a ella y al terminar lo borra todo. Con `TEST_DATABASE_URL` usa otra base en lugar de levantar una.
* Los servidores de desarrollo deben estar detenidos: con `DATABASE_URL` definida (y en CI), `playwright.config.js` nunca reutiliza servidores ya abiertos, que usarían la base SQLite de desarrollo.
* También corre en otros puertos: `E2E_API_PORT=5300 E2E_WEB_PORT=3300 npm run test:pg`. El script revisa que estén libres los mismos puertos que usará Playwright. Hasta el 2026-12-11 revisaba siempre 5000 y 3000. El PostgreSQL desechable usa el 54329, o `TEST_PG_PORT`.
* Va en una carpeta aparte, con su propio `package.json`, para no sumar los binarios de PostgreSQL a las dependencias de la aplicación ni a sus imágenes Docker.
* La base se crea en UTF8 (como en producción) y su contraseña se genera al azar en cada ejecución: no hay credenciales fijas en el repositorio (GitGuardian marcaba la anterior, `postgres/postgres`).
* Al terminar, el script deja el código de salida en `process.exitCode` y no llama a `process.exit()`. `embedded-postgres` registra un cierre asíncrono con `exit-hook`, que imprime «SYNCHRONOUS TERMINATION NOTICE» ante una salida explícita.
  * Ese aviso salía al final de cada corrida hasta el 2026-12-11, aunque PostgreSQL ya se había detenido y borrado en el `finally` de `main()`.
  * Si algo quedara abierto, un temporizador sin retener el proceso (`unref`) sale igual a los 10 s.

### Pruebas sobre un SQLite temporal (`npm run test:sqlite`, desde el 2026-12-12)
El mismo script, con `--sqlite`, corre la suite sobre un archivo SQLite temporal (`SQLITE_PATH`) y lo borra al terminar. Lo siembra igual que la base de PostgreSQL: el administrador `admin@admin.com` y el banco oficial de 50 preguntas. Acepta los mismos argumentos de Playwright.
* **Por qué existe:** `npx playwright test` usa `database.sqlite`, la base de desarrollo, aunque cambien los puertos: `playwright.config.js` no toca `SQLITE_PATH`. Dos corridas a la vez, o una corrida y el servidor de desarrollo, cargan el mismo archivo, y el último que guarda pisa lo del otro.
* **En paralelo con otra corrida:** `E2E_API_PORT=5300 E2E_WEB_PORT=3300 npm run test:sqlite`. Revisa que esos puertos estén libres, como `test:pg`.
* **Una base vacía no alcanza:** la primera corrida con un `SQLITE_PATH` nuevo y sin sembrar dio 68 fallas y 30 pruebas sin correr. Sin administrador, el login de admin devuelve 401, y sin el banco oficial fallan las pruebas del examen.
* `DATABASE_URL` va vacía y no ausente. `dotenv` no pisa una variable que ya existe, así que no toma la del `.env`, y con el valor vacío el backend usa SQLite (`server/config/db.js`).

### Integración Continua ([`.github/workflows/ci.yml`](../.github/workflows/ci.yml))
En cada push a `main` y en cada pull request:
* **Lint y pruebas unitarias:** `npm run lint` revisa el backend, las pruebas y los scripts ([`eslint.config.mjs`](eslint.config.mjs)) y luego el frontend (`client/eslint.config.mjs`); después corre `npm run test:unit`. Node sale de [`.nvmrc`](../.nvmrc), la misma versión mayor que las imágenes Docker (26).
* El token del workflow solo tiene permiso de lectura (`permissions: contents: read`).
* **E2E sobre SQLite** (base nueva en el runner, con seeds) y **E2E sobre PostgreSQL** (`npm run test:pg`), en paralelo. Si fallan, se suben los artefactos de `test-results` (trazas de los reintentos).
* Las variables del workflow son exclusivas de prueba, no secretos de producción. Las pruebas que necesitan los videos definitivos o el build WebGL se omiten solas porque esos archivos no están en git. La de conexiones cortadas de la suite 43 solo tiene sentido con PostgreSQL: corre en el trabajo de PostgreSQL y se omite en el de SQLite.
* **Ensayo del montaje** ([`.github/workflows/ensayo-montaje.yml`](../.github/workflows/ensayo-montaje.yml)): otro flujo, aparte, que monta la plataforma con `docker-compose.prod.yml` en un Ubuntu limpio (sección 12.8). Corre con los cambios de `ArcoC/` en `main` y en `deploy/**`, cada lunes y a mano.
* **Rojo desde el 2026-12-01 hasta el 2026-12-02 (corregido):** no era la cuenta (el bloqueo por facturación del 2026-11-24 ya estaba resuelto). La suite 55 (axe) trataba como error de la página el 404 del video del módulo 1, que en el runner no existe porque los videos no se versionan; ahora ignora solo los 404 de `/videos/*.mp4` y, en cualquier otro «Failed to load resource», muestra la URL del recurso. La suite 14 recargaba la página tras una pausa fija de 300 ms, que en el runner a veces no alcanzaba para guardar la respuesta; ahora espera a que esté guardada. Para reproducir el CI en local: apartar `client/public/videos` y `client/public/webgl` y correr la suite.

### Matriz de Cobertura de Pruebas (258 Tests / 62 Suites)

Las reglas que dependen del tiempo real (visualización mínima de videos y duración mínima de partidas) solo rigen con `NODE_ENV=production`, por eso no entran en esta suite, que corre en desarrollo. Se verifican arrancando la API en producción: un video sin inicio o completado de inmediato responde `403`, un resultado instantáneo `422`, y el uso legítimo se acepta (video a los 75 s, partida de 32 s).

| Suite | Archivo de Prueba | Escenarios Validados |
| :--- | :--- | :--- |
| **01** | **`01-course.test.js`** | Carga correcta del dashboard del curso tras login. Portada pública: el arco en C en 3D responde a los deslizadores de órbita y angulación (lo dice su `aria-label`), hay 6 pasos y 5 módulos desplegables con sus minijuegos, y el pie de página lleva a los documentos legales y al contacto. |
| **02** | **`02-simulator.test.js`** | Partida simulada en la página de práctica (resultado igual al que reporta Unity) y acreditación de 10 Puntos de Reserva decidida por la API. Las imágenes del atlas (`next/image` sin optimizar, con la sesión) cargan y se amplían, y se presentan como ilustrativas creadas con IA, no como casos reales de la AO Foundation. |
| **03** | **`03-exam-locked.test.js`** | Bloqueo estricto del examen si el navegador no cuenta con acceso a una cámara web funcional. |
| **04** | **`04-exam-flow.test.js`** | Flujo completo de evaluación: inicio, carga de banco de preguntas, respuesta secuencial y calificación. |
| **05** | **`05-proctoring-block.test.js`** | Suspensión automática del examen ante eventos simulados de violación biométrica. |
| **06** | **`06-focus-loss.test.js`** | Despliegue del overlay protector y registro de telemetría forense cuando la ventana pierde el foco. |
| **07** | **`07-admin-dashboard.test.js`** | Rutas administrativas: bloqueo de estudiantes en `/admin`, el admin entra a `/course` solo en modo revisión, renderizado de registros IES y descarga de constancias. |
| **08** | **`08-security-and-verify.test.js`** | Inmutabilidad del costo de comodines en servidor, secuencialidad estricta de pasos de curso y validación pública en `/api/verify/:code`. |
| **09** | **`09-auth-and-payload-chaos.test.js`** | **Caos de Autenticación y Payloads:** Inyecciones SQL (`' OR 1=1 --`), tipos malformados (objetos/arrays en login), tiempo constante anti-timing para correos inexistentes, tokens JWT truncados/falsificados/basura en cookies y headers, logout con expiración de cookies, validación estricta de descriptores biométricos (longitud != 128, NaN, IDs inexistentes), cifrado AES-256-GCM en reposo y **comparación de identidad en el servidor** (S-01): `GET /api/student/descriptor` ya no existe y el latido con el vector en vivo coincide con el mismo rostro, no con otro aunque el cliente declare `isMatch: true`, ni con un vector mal formado. |
| **10** | **`10-simulator-and-points-chaos.test.js`** | **Integridad Financiera y Simulador:** Rechazo de puntos negativos, nulos, NaN o flotantes (`-50`, `0`, `999999`); bloqueo de path traversal en `source` (`../../etc/passwd`); bloqueo de doble otorgamiento por re-envío en módulos ya aprobados; tope global inviolable de 500 Puntos de Reserva; y descarte de mensajes `postMessage` con el formato real de Unity que no provienen del iframe del simulador (origen falso o la propia ventana), sin llamadas a la API. |
| **11** | **`11-exam-resilience-and-edge-cases.test.js`** | **Resiliencia de Examen y Límites:** Rechazo de respuestas vacías, arrays malformados, preguntas duplicadas o IDs inexistentes; cumplimiento estricto del límite fatal de 3 intentos descalificando reintentos con HTTP 403 Forbidden; bloqueo de re-evaluación para exámenes ya aprobados con HTTP 409 Conflict; y validación atómica en servidor para uso de comodines (rechazo con puntos insuficientes o IDs de pregunta no válidos). |
| **12** | **`12-proctoring-and-camera-edge-cases.test.js`** | **Anti-Cheat y Cámaras Virtuales:** Detección y bloqueo inmediato de streams de video falsificados (OBS Virtual Camera, ManyCam, vCam, Snap Camera) con despliegue de alerta en pantalla; rechazo y cierre de conexiones WebSocket de proctoring sin cookie JWT válida o con tokens corruptos; y escalamiento progresivo de advertencias visuales en el visor de examen antes del baneo definitivo. |
| **13** | **`13-verification-and-admin-chaos.test.js`** | **Fuzzing de Verificación y Paginación Admin:** Resistencia de la ruta pública de verificación ante payloads XSS (`<script>alert(1)</script>`), strings de 5000+ caracteres y secuencias SQLi; respuesta estructurada de certificados emitidos verificando firma y prefijo binario `%PDF-`; denegación estricta (`403 Forbidden`) para generación de certificados de alumnos sin curso o examen completado; y sanitización de parámetros de paginación admin (`page=-5`, `limit=99999999`, strings) con clampeo automático seguro. |
| **14** | **`14-frontend-resilience-and-video-scrubbing.test.js`** | **Resiliencia de UI y Anti-Adelanto de Video:** Interceptación y reversión automática de saltos temporales no autorizados en el reproductor de video educativo (`currentTime` scrub revertido al progreso real visto); preservación y restauración de respuestas marcadas en el examen tras recargas accidentales (`F5` o caída de pestaña) vía `sessionStorage`; y redirección forzada a `/login` al intentar navegar a rutas protegidas (`/course`, `/exam`, `/admin`) sin credenciales válidas. |
| **15** | **`15-student-single-sitting-flow.test.js`** | **Recorrido Integral en una Sola Sentada (UI/UX):** Flujo completo continuo de estudiante nuevo desde el registro inicial y primer login, redirección automática a Onboarding, diligenciamiento de datos de filiación y aceptación de Habeas Data, enrolamiento biométrico facial (128 flotantes cifrados AES-256-GCM), bienvenida al Quirófano Virtual (0%), interacción y ganancia de Puntos de Reserva en simulador en vivo, avance secuencial por los 30 pasos del curso (jugando una partida en cada minijuego), desbloqueo reactivo del examen final, uso de comodín 50/50 consumiendo puntos, aprobación con 100%, renderizado del banner de graduado y validación de descarga de certificado oficial con cabecera binaria `%PDF-`. Exige que aparezca el recorrido guiado de bienvenida y lo cierra con Escape. Incluye 12 capturas de pantalla de la UI/UX. |
| **16** | **`16-student-spaced-interaction-flow.test.js`** | **Aprendizaje Espaciado Multisesión (UI/UX):** Simulación de un estudiante real a lo largo de un período de 27 días con intervalos de 3 días por sesión, avanzando a un ritmo del ~10% por sesión (3 pasos por interacción desde la tercera sesión). En cada sesión se valida el cierre de sesión (`/api/logout`), la persistencia inmutable del progreso, los módulos aprobados y los puntos de reserva al reingresar por `/login`, la secuencialidad estricta (pasos posteriores bloqueados con candado), la finalización gradual de los módulos 1 al 5 (cada uno con sus 3 videos y una partida en cada uno de sus 3 minijuegos) y la graduación exitosa en la sesión 10 con examen aprobado y certificado generado. Incluye 7 capturas de pantalla de la experiencia visual. |
| **17** | **`17-admin-cohorts-and-compliance.test.js`** | **Gestión de Promociones, Correo de Inducción y Estándar IES:** Matriculación de estudiantes en promociones segregadas (*Promoción 1*, *Promoción 2*, creada antes por API) sin contraseña, verificación del correo de bienvenida con enlace de activación en `email_logs` (plantilla `induction_activation`, estado `simulated` o `sent`) y del aviso con el enlace para el admin; filtrado dinámico en tiempo real por cohorte en el panel administrativo; evaluación interactiva del Modal de Estándar IES demostrando rechazo fundamentado en estudiantes en curso y otorgamiento del veredicto *"CUMPLE EL ESTÁNDAR (Aval IES)"* para estudiantes graduados (6 criterios con check verde y código SHA-256); y exportación legal en archivo CSV para auditoría ministerial e IES con UTF-8 BOM. |
| **18** | **`18-admin-qol-and-audit-tools.test.js`** | **Herramientas de Calidad de Vida (QoL) y Auditoría Ministerial:** Descarga y validación binaria (`%PDF-`) del Acta Colectiva / Libro de Calificaciones IES con membrete formal y códigos QR; sellado y cierre criptográfico inmutable de promociones mediante hash SHA-256 (con bloqueo `409 Conflict` ante intentos de re-cierre); reenvío instantáneo de correos de inducción y guía operativa con trazabilidad forense; y detección de rezago académico (+7 días) con cálculo automático en UI y despacho de recordatorios personalizados. |
| **19** | **`19-module1-simulator-integration.test.js`** | **Módulo 1 de punta a punta:** la malla del cliente coincide con `COURSE_STEPS` del servidor (30 pasos: 5 módulos de 3 videos + 3 minijuegos), los videos del módulo 1 tienen su duración registrada, cada video publicado (con duración) apunta a su archivo en `/videos/moduloN/` y cada pendiente al placeholder, y cada minijuego tiene escena y fase en el catálogo; un minijuego pendiente responde «en desarrollo» con `canSimulate`; todos los videos publicados se sirven (con sesión) con soporte de rangos y *faststart* (se omite si no hay ninguno generado, como en el CI, y falla si falta alguno); un minijuego aporta como máximo 50 puntos; API del simulador (secuencia, escena/fase decididas por la API, niveles 10/5/0, idempotencia, fase y tiempo incoherentes rechazados, techo de 500, finalizar exige una partida, 409 tras finalizar, un estudiante no puede usar la partida de otro); contrato del iframe con un build simulado que habla el mismo protocolo que Unity (URL de lanzamiento, mensajes de otro intento ignorados, resultado registrado y acuse `phase-ack` devuelto al simulador); y, si existe `client/public/webgl`, el build real: Unity carga en el iframe, lee el lanzamiento y procesa el acuse en C#. **Partida única (2026-12-02):** la partida con puntos completa la fase (también si se reprueba, con 0); una segunda responde 409 `SCORED_ATTEMPT_USED`; una abierta que se deja (recarga, otra pestaña) queda abandonada con 0 y su resultado tardío responde 409; la práctica libre nunca suma; cinco clics a la vez abren una sola; el aviso antes de empezar («Ahora no» no abre nada) y, al recargar a mitad de partida, la página la cierra y lo explica. **Pantalla chica (2026-12-12):** en 844×390, el botón para empezar abre primero el aviso «Mejor en una tableta o un computador»; «Ahora no» no abre nada y «Seguir en este equipo» lleva al aviso de la partida con puntos, sin volver a preguntar en la misma página. |
| **20** | **`20-exam-integrity-and-proctoring.test.js`** | **Integridad del examen y proctoring en servidor:** sin intento abierto no hay preguntas, envío ni comodín (409); el set de preguntas es fijo por intento; se rechazan respuestas fuera de `a`–`d` o de otras preguntas; la calificación no revela qué respuestas fueron correctas y cierra el intento; quien ya aprobó no puede abrir otro; la página muestra el motivo real cuando la API rechaza las preguntas (curso incompleto) en lugar de caerse; con los 3 intentos agotados la página lo explica y deshabilita el botón antes de empezar, y la API responde `403` si se la llama igualmente; y, por WebSocket, la supervisión suspende sin rostro, cierra el intento en el servidor y no castiga a quien terminó con `end_exam`. |
| **21** | **`21-content-protection-and-video-watch.test.js`** | **Contenido protegido y visualización de videos:** sin sesión, videos, build WebGL, PDF e imágenes del curso responden `401` y abrir un PDF lleva al login; con sesión se sirven con `Cache-Control: private`; el backend ya no publica las fuentes Markdown de `ArcoC/public`; el inicio de reproducción se registra una sola vez, solo para videos y respetando la secuencia (tiempo mínimo de 100 s para el video 1 del módulo 1, a 1.5x); la página lo registra al reproducir; y el reproductor no pasa de 1.5x: al pedir 2x vuelve a 1.5x y avisa. |
| **22** | **`22-base-platform-and-postgres-parity.test.js`** | **Bases de la plataforma y paridad PostgreSQL** (corre igual en ambos motores): `/api/health` informa motor y `schemaVersion`; el código del certificado (cabecera `X-Verification-Code`) es el que valida `/api/verify` y no cambia al volver a descargarlo; `/api/admin/cohorts` responde con totales numéricos; el estándar IES y el CSV usan las reglas vigentes (`examRules.js`, 30 pasos) y no textos fijos («45/50», «de 25»); `/api/student/me` entrega las reglas del examen y los intentos restantes sin campos sensibles; en el curso, quien reprobó ve «❌ No aprobado» con su nota y puede reintentar con los intentos restantes, quien agotó los intentos ve el examen deshabilitado, quien aprobó ve «✅ Aprobado» con su nota; y «Continuar donde quedé» abre el módulo y resalta el paso pendiente. |
| **23** | **`23-enrollment-activation-and-access.test.js`** | **Matrícula, activación y acceso (API):** la matrícula no lleva contraseña y la cuenta pendiente no entra; el enlace de activación se valida (`token-info` con nombre sin títulos y correo enmascarado), rechaza contraseñas débiles, abre la sesión y no sirve dos veces; desactivar exige motivo, corta la sesión abierta y el login, bloquea enlaces y recordatorios, y reactivar lo devuelve, todo en la bitácora; las fechas de la promoción impiden entrar antes del inicio (la fecha individual lo reemplaza) y dejan el curso en modo consulta tras el cierre (progreso, partidas y examen → `403 COHORT_CLOSED`); «olvidé mi contraseña» responde igual exista o no el correo, envía activación o restablecimiento según el caso, y restablecer cierra las demás sesiones; la importación CSV valida fila por fila (repetidos, inválidos, existentes, promoción inexistente; comillas y `;`) y matricula solo las válidas; promociones con fechas validadas, nombre único, renombrado que arrastra a sus estudiantes y sellado que bloquea cambios y matrículas. |
| **24** | **`24-admin-management-and-account-pages.test.js`** | **Páginas de acceso y gestión del admin (interfaz):** activación desde `/activar` hasta el registro biométrico; enlaces inválidos o incompletos con indicaciones; «¿Olvidaste tu contraseña?» y `/restablecer` de punta a punta hasta iniciar sesión; cuenta desactivada que ve el motivo al entrar; aviso de modo consulta con la promoción cerrada; crear y editar promociones desde el panel; ficha **⚙️ Gestionar** (editar, cambiar de promoción con motivo, enlace de acceso, desactivar y reactivar, historial) y su reflejo en la bitácora general; importación CSV con vista previa y matrícula de las filas válidas; y filtro por estado de la cuenta. |
| **25** | **`25-smtp-delivery.test.js`** | **Entrega por SMTP real:** un servidor SMTP local (`smtp-server`) recibe lo que envía el transporte de la API con la configuración `SMTP_*`; comprueba la elección del modo (`smtp`/`log`) y del TLS según el puerto, la autenticación, remitente y destinatario, el asunto y que el enlace de activación llegue completo en HTML y texto, sin contraseñas; y que unas credenciales SMTP incorrectas hagan fallar el envío. |
| **26** | **`26-course-structure-and-exam-rotation.test.js`** | **Malla de lanzamiento y examen sin preguntas repetidas:** el banco oficial (50 preguntas, 10 por categoría, sin repetidas; la correcta repartida 13/13/12/12 entre A–D y reproducible; un 50/50 que no delata a la correcta; la trampa anti-IA apunta a una incorrecta); el estándar del simulador (una sola escena `Simulador` y la fase es el número del minijuego en el módulo); reglas puras (selección de preguntas con bancos de 50, 25 y 5: sin repetir mientras queden sin ver y completando con las del intento más antiguo; un minijuego pendiente no admite partidas en producción y sí fuera de ella; la lista de contenido pendiente coincide con la configuración); todo minijuego exige una partida terminada, también los pendientes; 3 intentos del examen sin preguntas repetidas (solo las inevitables si el banco es menor), el 4.º rechazado y el historial `exam.history` con sus notas; reiniciar un intento abierto conserva sus preguntas y deja el anterior como `abandoned`; `/api/admin/launch-readiness` (solo admin, con la verificación de los documentos legales) y la tarjeta del panel. La práctica «en desarrollo» de un minijuego pendiente ya no tiene ningún paso real (los 15 están publicados): su regla se prueba con un catálogo inyectado. |
| **27** | **`27-progress-tracking-and-student-detail.test.js`** | **Seguimiento del avance y ficha del estudiante:** reglas puras (fechas de ambos motores a ISO, mejor partida por nivel y luego por porcentaje, paso actual y cada alerta con sus excepciones: certificados, cuentas desactivadas y promociones que no están abiertas); `/api/admin/progress` con un estado conocido (avance 3/30, paso actual, mejor nivel y puntos por minijuego, alertas de minijuego difícil y de intentos agotados, «solo con alertas» sin cambiar los totales, paginación); `/api/admin/students/:id/detail` (30 pasos, partidas con su nivel, historial del examen, línea de tiempo ordenada, 404/400 y 403 para estudiantes); y en el panel, la pestaña de seguimiento y la ficha con sus partidas y su línea de tiempo. |
| **28** | **`28-admin-course-preview.test.js`** | **Modo revisión del administrador:** por API, el admin marca un paso fuera de orden y recibe `{ preview: true }` sin que cambie su avance; juega un minijuego fuera de orden, la partida se registra como perfecta con 0 puntos; y el examen (`/start-exam`, `/questions`, `/submit-exam`, `/use-wildcard`) responde 403 `PREVIEW_MODE`. En el navegador: entra al curso desde el panel, ve el aviso de revisión, los pasos y el examen desbloqueados, juega una partida simulada sin botón de finalizar y ve el aviso del examen en lugar del botón para empezar. |
| **29** | **`29-test-students.test.js`** | **Estudiantes de prueba:** se matriculan con `isTest` y se listan marcados, pero no cuentan en las métricas de la promoción, el resumen del seguimiento, el CSV ni el sello. Su certificado (con el estado copiado de un estudiante aprobado) no se valida en `/api/verify`, y el del estudiante real sí. Herramientas: con un estudiante real responden 409; llevar a `m2_v1` deja 6 pasos; copiar el estado de un estudiante con un video y una partida perfecta trae 2 pasos, la partida y sus puntos sin cambiar al origen; reiniciar vuelve a cero; todo queda en la bitácora con su motivo; se puede desmarcar la cuenta. En el panel: la marca y el indicador «+1 de prueba», y «Llevar a un paso» desde **⚙️ Gestionar**. |
| **30** | **`30-support-cases.test.js`** | **Reportar un problema:** validaciones puras del reporte (categoría, paso, longitud, solo las claves conocidas del contexto) y de la respuesta. El estudiante reporta un minijuego; el admin no puede abrir casos ni el estudiante ver la bandeja (403); la bandeja trae el caso con su contexto; cerrarlo exige respuesta, un caso cerrado no se cierra de nuevo (409) y uno inexistente da 404; el estudiante ve la respuesta; quedan la bitácora (`case.resolve`), el correo `case_answered`, los reportes de la ficha y su línea de tiempo; con 5 casos abiertos el siguiente da 429. En el navegador: el estudiante reporta desde la tarjeta de un video (categoría preseleccionada) y lo ve en «Mis reportes»; el admin lo encuentra en la bandeja, lo resuelve y pasa a «Resueltos». |
| **31** | **`31-audited-retries.test.js`** | **Reintentos auditados:** qué pasos se pueden reabrir (función pura). Al reabrir un minijuego finalizado con dos partidas (15 pts), ambas quedan anuladas y se descuentan sus puntos; el paso queda pendiente y el siguiente sigue completado; sin una partida nueva no se finaliza, y la nueva vuelve a sumar 10. La ficha conserva las anuladas con su motivo, y quedan la bitácora y el correo. También se verifica que el motivo sea obligatorio (400), que un paso inválido dé 400, que un minijuego sin partidas dé 409 y que un estudiante no pueda reabrir (403). Un video reabierto deja de estar visto. Con 3 intentos usados, un intento concedido permite empezar otro (`maxAttempts` 4) y el criterio 4 del estándar IES lo da por autorizado; a quien aprobó no se le concede (409). En la ficha: «↺ Reabrir» con motivo deja el minijuego «Reabierto» y muestra sus partidas anuladas. |
| **32** | **`32-simulator-error-detail.test.js`** | **Detalle de errores de las partidas:** validación pura (hasta 50 elementos, código normalizado, mensaje recortado a 200 caracteres, segundo redondeado a una décima; rechaza lo que no es lista, elementos que no son objetos y códigos con espacios) y lectura segura de lo guardado. Por la API: un detalle inválido responde 400, uno válido se guarda y la ficha lo devuelve, y una partida sin detalle (build anterior) se registra igual. En la página de práctica, con una página que sustituye a Unity, `SimulatorView` reenvía el detalle a la API, la partida suma +5 y la ficha del admin lista cada error con su segundo, código y mensaje. |
| **33** | **`33-sqlite-safe-save.test.js`** | **Guardado seguro de la base SQLite** (sobre archivos temporales, nunca sobre `database.sqlite`). El guardado atómico escribe completo, reemplaza la versión anterior y no deja temporales. Cinco guardados simultáneos van en fila y gana el último, y uno que falla no bloquea a los siguientes. Un proceso que escribe 8 MiB sin parar se termina de golpe en tres momentos distintos, y el archivo queda siempre entero, con la versión anterior o la nueva; con la escritura directa de antes quedaba truncado. Una base truncada o un archivo que no es una base se detectan: `node server.js` termina con código 1, explica cómo recuperarse y no modifica el archivo. Un guardado que llega durante una transacción abierta espera a que termine y no la deshace. |
| **34** | **`34-alert-inbox.test.js`** | **Bandeja de alertas.** Reglas puras: la clave por alerta y paso; el plan de la revisión (alertas nuevas, cambio de detalle, pospuestas que vuelven, alertas que se cierran solas y período de espera); la validación de las decisiones. Por la API: la revisión llena la bandeja sin el estudiante de prueba y sin duplicar entradas con dos revisiones a la vez. Posponer guarda fecha, quién y nota; descartar va a la bitácora. Decidir dos veces da 409, una alerta inexistente 404, una acción inválida 400, y un estudiante no puede decidir (403). La alerta descartada no vuelve durante la espera, y la pospuesta se cierra sola cuando el admin reabre la fase (la partida no aprobada queda anulada). En grupo, las que ya no estaban abiertas se informan sin frenar el resto. En el panel: el contador de la pestaña, posponer con plazo y nota, descartar en grupo y el historial. |
| **35** | **`35-reinforcement-emails.test.js`** | **Correos de refuerzo.** Reglas puras: las plantillas originales son válidas; validación del asunto, el texto y las variables; variables sin valor como «—»; valores tomados del estudiante y su alerta; la invitación de «Sin activar» sin emitir enlace en la vista previa. Por la API: la vista previa usa la plantilla y los datos del estudiante. Al enviar dos alertas del mismo estudiante, sale una y la otra queda pendiente por el límite de 24 horas (sola responde 429), y el «Recordatorio» de la auditoría también da 429. Quedan el historial con el estado del correo, la ficha y la bitácora, y una alerta enviada no se reenvía (409). A una cuenta desactivada no se le envía, y su alerta se cierra sola. Plantillas: inválidas dan 400, un código sin plantilla 404 y un estudiante 403; la editada se usa en la vista previa con datos de muestra y en el correo real, y se restaura el original con su bitácora. En el panel: vista previa y envío, el historial y el editor (vista previa, guardar y restaurar). |
| **36** | **`36-student-fixes.test.js`** | **Correcciones del perfil del estudiante (Fase 6).** La ruta de cada cuadro de la supervisión (worker libre, worker ocupado, worker caído, sin worker y detección en curso). Toda clase del marcado tiene estilos, salvo los ganchos del recorrido guiado. En la práctica, el subtítulo queda alineado con el título. A 390 px, el encabezado del estudiante y del admin no se desborda y la página no se desplaza a lo ancho. Y un examen con la cámara simulada del navegador (sin `skipCamera`): la supervisión analiza cuadros («Rostro no detectado») sin errores del hilo principal en la consola. |
| **37** | **`37-my-progress.test.js`** | **Mi progreso y preguntas frecuentes.** Reglas puras: el costo de cada comodín y el resumen del historial de puntos, ordenado y con el ajuste después de la partida dentro del mismo segundo. Por la API: avance (3/30), paso actual, mejor nivel, partidas y puntos de cada minijuego, historial de puntos y datos de la cuenta, sin lo que es solo del admin. Al reabrir el minijuego se descuentan sus puntos con el motivo y sus partidas quedan anuladas. Un comodín del examen aparece como gasto y los puntos iniciales como ajuste. El admin recibe 403 y sin sesión, 401. En el curso: la página muestra el resumen, los pasos, los movimientos de puntos, las reglas del examen y los datos, y «Solicitar una corrección» abre un reporte de cuenta. Las preguntas frecuentes usan las reglas vigentes del examen. |
| **38** | **`38-video-resume.test.js`** | **Retomar videos.** Validación pura de la posición: redondeo, la posición cuenta como mínimo de lo visto y valores inválidos. Por la API: guarda la posición; hasta dónde llegó nunca baja al volver atrás; responde 400 para valores inválidos y pasos que no son videos, 403 para un video bloqueado, y el admin en revisión no guarda nada. En el curso: el video ofrece retomar en la posición guardada; moverse por lo ya visto se permite y más allá se bloquea; «Ver desde el inicio» quita el aviso. Abrir el curso sin reproducir no marca el video como empezado. |
| **39** | **`39-free-practice.test.js`** | **Práctica libre.** Por la API: con el minijuego finalizado, una partida normal da 409 y la de práctica se crea. En un minijuego sin finalizar, la de práctica da 409. El resultado de práctica tiene nivel, pero 0 puntos y no toca el saldo; el estado del paso la informa aparte (`practiceAttempts`). El seguimiento y el resumen de la ficha no la cuentan, la ficha la lista con su marca, y «Mi progreso» la cuenta aparte, fuera del historial de puntos. En la práctica: «Practicar sin puntos» aparece con el minijuego finalizado, la partida se juega con la página que sustituye a Unity y el aviso dice que no suma. Desde 2026-12-02 la práctica libre existe en cuanto se juega la única partida con puntos de la fase. |
| **40** | **`40-student-notifications.test.js`** | **Avisos del estudiante.** Textos y enlaces de cada aviso. Por la API: responder un reporte, reabrir un minijuego y conceder un intento del examen dejan tres avisos sin leer, en orden y con su enlace y su motivo. Se marcan uno o todos (ids inválidos dan 400) sin tocar los de otro estudiante. Enviar un refuerzo desde la bandeja deja el mensaje del coordinador. El admin recibe 403. En el curso: la campana muestra el número sin leer, el aviso con su motivo, y «Marcar todos como leídos» quita el contador. |
| **41** | **`41-legal-and-consent.test.js`** | **Documentos legales y autorización de datos.** Los documentos tienen las secciones de ley y los cambios de la revisión legal (videollamada, aviso a la SIC, verificación sin nota, Resolución 1811, debido proceso); el texto vigente queda archivado con su SHA-256 y solo el admin lo consulta; sin entorno muestran «[pendiente: …]» y con él los datos del responsable y el plazo de los registros de supervisión; un marcador desconocido es un error. `GET /api/legal` es público. El onboarding exige las dos casillas (400) y la versión vigente (409); la renovación registra la versión una sola vez y el admin no puede darla (403). Sin la autorización vigente, el descriptor facial y el inicio del examen dan 403. Desde la ficha, el admin elimina el dato biométrico con motivo: la autorización queda revocada, en la bitácora y en la línea de tiempo, y el estudiante vuelve al registro. El pie de página lleva a `/privacidad` y `/terminos` (con el aviso de borrador) y en el curso el aviso de renovación bloquea hasta aceptar las dos casillas. Las suites 09, 15 y 16 registran al estudiante con las dos casillas y la versión vigente. El estudiante retira su autorización biométrica desde «Mi progreso»: vector borrado, términos vigentes sin dato biométrico, pasa a videollamada con el plazo desde hoy, bitácora, `409` al repetir y `403` para el personal (L-22). |
| **42** | **`42-production-infrastructure.test.js`** | **Producción en un solo servidor.** `/internal/media-access` (la consulta de Caddy antes de servir videos y WebGL): 204 con sesión, 401 sin ella o con un token vencido o de otro secreto, 302 a `/login` si el archivo se abrió en la pestaña, y no existe bajo `/api`. Configuración: en `docker-compose.prod.yml` solo Caddy publica puertos, `JWT_SECRET`, `BIOMETRIC_ENCRYPTION_KEY` y `POSTGRES_PASSWORD` son obligatorias y la plantilla `.env.production.example` las trae; `INTEGRITY_SIGNING_KEY` llega al backend y está en la plantilla; el Caddyfile envía `/api` y `/socket.io` al backend y sirve los medios con `forward_auth`; los videos publicados están bajo `/videos/moduloN`; las imágenes usan Node 26, el backend no corre como root y los medios quedan fuera del contexto de build. Respaldos: `backup.sh` y `restore-test.sh` con un `docker` simulado (lee `.env.production`, borra los viejos, cifra con openssl, la prueba de restauración descifra, crea y borra la base temporal sin tocar la de producción, y sin la clave no sigue). `backup.sh` no corre sin `BACKUP_PASSPHRASE_FILE` (salvo `BACKUP_ALLOW_PLAIN=1`) y lee la ruta también entre comillas simples. Desde el ensayo del montaje (2026-12-17): el compose pasa `ADMIN_DIGEST_*`, `BACKUP_KEEP_DAYS` y `LEGAL_*_PROVIDER` al backend, la plantilla pide secretos `openssl rand -hex 32`, `media/` y `backups/` están en `.gitignore` y `.dockerignore`, el compose y las plantillas van con LF y los `.sh` de `deploy/` y del ensayo son ejecutables en git. `revisar-servidor.sh` con comandos simulados: un servidor bien configurado pasa antes y después de arrancar, y falla con una contraseña de la base con `/`, CRLF, valores de ejemplo, un proveedor sin definir, secretos repetidos, `$` sin comillas simples, `APP_DOMAIN` con `https://`, un video que falta, el build de desarrollo del simulador o uno incompleto, una migración atrasada, el correo simulado y un banco de preguntas incompleto. |
| **43** | **`43-operations.test.js`** | **Operación en producción.** Registro: JSON en producción y texto en desarrollo (`LOG_FORMAT`), `X-Request-Id` respetado si es válido o generado, línea con nivel, mensaje y pila del error, y `console.*` en JSON en un proceso aparte. Backend: `/health` y un 404 devuelven `X-Request-Id`, el del proxy vuelve igual, y un JSON mal formado responde 400 (antes 500). Configuración del servidor: lista con el entorno de producción completo, cada regla falla sola con su variable, `MAIL_TRANSPORT=log` cuenta como sin correo, y el panel la incluye sin exponer valores. Prueba de carga: opciones, rechazo de un servidor remoto sin `--allow-remote`, percentiles, 429 aparte, y una corrida de 2 s contra `/health`. Con PostgreSQL (`npm run test:pg`, el CI): se cortan con `pg_terminate_backend` las conexiones inactivas del pool `carm-backend` y el mismo proceso sigue respondiendo y consultando la base (sin el manejador de `error` del pool, el backend se caía). |
| **44** | **`44-audit-launch-fixes.test.js`** | **Correcciones previas al lanzamiento (auditoría 2026-11-30).** Sin supervisión registrada el intento no se califica (`PROCTORING_MISSING`) y queda `unsupervised`; con latidos continuos se califica y un hueco largo lo invalida (`PROCTORING_GAP`); un latido sin rostro no cuenta. Hora límite del intento (`EXAM_EXPIRED`, reiniciar no da más tiempo; se admite 1 s de diferencia entre el reloj de la base y el de la prueba). `test-reset` exige el secreto y las reglas de configuración insegura. CSV de auditoría sin fórmulas y formularios que las rechazan. |
| **45** | **`45-session-revocation.test.js`** | **Sesión (auditoría 2026-11-30).** El login no devuelve el token y la cookie es `HttpOnly`; tras `POST /api/logout` el mismo token responde `401 SESSION_REVOKED` en la API y `401` en `/internal/media-access`; cerrar sesión sin sesión no falla y volver a entrar abre una sesión válida. |
| **46** | **`46-hardening-config-and-logs.test.js`** | **Endurecimiento (auditoría 2026-11-30).** `/api/health` sin detalles internos y `/health` con ellos; producción exige PostgreSQL y una `BIOMETRIC_ENCRYPTION_KEY` propia; sin clave no hay cifrado (ya no existe una de respaldo); correos enmascarados en los registros; el guardado de la posición de los videos va con su propio límite. |
| **47** | **`47-integrity-seal-and-certificate.test.js`** | **Integridad (auditoría 2026-11-30).** El código del certificado es un HMAC que depende de la clave del servidor; el sello de la promoción se verifica, es reproducible y detecta un cambio posterior al cierre. El código se calcula en el proceso de Playwright: si no tiene `JWT_SECRET` (en local no lee el `.env`), la prueba usa una clave propia. |
| **48** | **`48-wildcard-idempotent.test.js`** | **Comodín 50/50 (auditoría 2026-11-30).** Repetirlo sobre la misma pregunta no vuelve a cobrar (aun sin saldo) y devuelve las mismas opciones; una pregunta nueva sin saldo se rechaza; al recargar y al reiniciar el intento, `/api/questions` trae los comodines ya usados; 4 usos simultáneos con saldo para 2 cobran solo 2 y el saldo no queda negativo. |
| **49** | **`49-practical-vr-assessment.test.js`** | **Práctica presencial en el simulador de VR** (sección 10.17): con el examen aprobado y sin práctica, el certificado responde `409 PRACTICAL_PENDING` (estudiante y admin) y el código no se verifica; validación del registro (resultado, auditor, fecha futura o inexistente, estudiante inexistente, solo admin); una práctica no aprobada mantiene el bloqueo y avisa al estudiante con las observaciones; la aprobada habilita el PDF y la verificación; historial, línea de tiempo, bitácora, columna del CSV y «Mi progreso» (observaciones y constancia en espera, sin botón de descarga). Las suites 15 y 16 registran la práctica antes de descargar el certificado. |
| **50** | **`50-video-call-exam.test.js`** | **Examen por videollamada sin dato biométrico** (sección 10.18): registro sin vector ni autorización biométrica (y `400` si se pide videollamada autorizando el dato, o verificación facial sin autorizarlo), plazo de 20 días hábiles (28 días calendario); `start-exam` responde `403 VIDEO_CALL_NOT_OPEN` sin videollamada abierta; validación de la programación (auditor, fecha inválida o pasada, estudiante con verificación facial `409`, abrir sin programar `409`); aviso al estudiante; con la videollamada abierta el intento se califica sin latidos de la cámara y la videollamada queda usada; bitácora; renovación de la autorización sin el dato biométrico; la bandeja avisa cuando faltan 4 días para el plazo (no con una solicitud reciente), la alerta tiene su correo de refuerzo y se resuelve al programar la videollamada. |
| **51** | **`51-data-retention.test.js`** | **Plazos de conservación** (sección 11): con un «ahora» simulado, el vector facial sigue a los 29 días y se borra a los 31 (el que aprobó conserva su registro; el que no, vuelve al registro), de forma idempotente y solo sobre los estudiantes indicados; a los 2 años del cierre se borra la actividad, la constancia se sigue verificando y la identidad sin constancia se anonimiza; a los 10 años la constancia deja de verificarse. Personal: una cuenta activa no se toca; desactivada, se anonimizan nombre y correo a los 2 años (no a los 700 días) y una sola vez. |
| **52** | **`52-public-verification-page.test.js`** | **Página pública de verificación** (sección 9): sin sesión, `/verificar/CARM-…` muestra la constancia válida (titular, documento enmascarado, código, nota de alcance) sin la nota del examen, y acepta el código en minúsculas; un código mal formado o inexistente se explica; el formulario de `/verificar` lleva a la página del código. |
| **53** | **`53-admin-daily-digest.test.js`** | **Resumen diario para el admin** (sección 10.19): con un estudiante que espera la práctica presencial, el resumen de un día sale a los destinatarios indicados, no se repite ese día y queda en la bitácora de correos; un intento que falla tras encolar a un destinatario, o la reserva vieja de un proceso cortado, se retoma sin repetirle el correo a nadie; un día mal escrito da `400`; la vista previa es solo para el admin (`401` sin sesión, `403` para un estudiante) y el panel muestra el resumen, los destinatarios y que el envío está apagado en el servidor de pruebas. Cada corrida usa días al azar entre 2100 y 9999: la base de desarrollo guarda los de corridas anteriores, y un día repetido responde `already_done` (antes el rango era de 3000 días y chocaba, 2026-12-11). |
| **54** | **`54-accessibility-ux.test.js`** | **Accesibilidad y experiencia** (sección 2.1): la página permite ampliar (sin `maximum-scale`), el primer Tab enfoca «Saltar al contenido» y lleva el foco a `main#contenido`; en el login, «Mostrar» cambia la contraseña a texto sin perder lo escrito (`aria-pressed`); en el curso, la barra lateral dice cuántos pasos lleva cada módulo (nombre accesible «Módulo 1 1/6 pasos completados»), hay un solo `<main>` y los pasos bloqueados no ofrecen «Reportar un problema»; los modales son diálogos con nombre, el foco entra al primer campo, 40 Tab y 40 Shift+Tab no lo sacan, Escape cierra y el foco vuelve al botón (también en un modal sin campos); con más de 10 promociones aparece el buscador, filtra, dice cuando nada coincide y mantiene visible la seleccionada (`aria-pressed`). |
| **55** | **`55-accessibility-axe.test.js`** | **Revisión automática con axe-core** (WCAG 2.0/2.1/2.2 A y AA, sección 2.1): 40 pantallas y modales en escritorio y móvil. Visitante: portada, login (también con error), recuperar, activar y restablecer sin enlace, verificar (vacío y código inexistente), privacidad, términos y 404. Estudiante: onboarding, curso, módulo bloqueado, avisos, «Reportar un problema», «Mis reportes», «Mi progreso», preguntas frecuentes, práctica sin build WebGL y examen antes de empezar (cámara apagada y sin recuadro vacío). Recorrido guiado: aparece, sus 4 pasos señalan elementos reales, al terminar queda visto y no vuelve al recargar. Admin: panel, seguimiento, alertas, buscador de promociones, plantillas de refuerzo, matrícula, promociones, importar CSV, bitácoras de acciones y de correos, reportes, resumen diario, gestionar estudiante, ficha y curso en modo revisión. Falla con cualquier violación o error de consola (salvo los esperados, documentados en la prueba). |
| **56** | **`56-attack-authorization-matrix.test.js`** | **Ataque: matriz de autorización** sobre todas las rutas leídas del código: ninguna ruta es pública sin estar declarada; sin sesión toda ruta protegida responde `401`; con sesión de estudiante toda ruta de admin responde `403`; la cookie de una sesión cerrada con logout no sirve en ninguna ruta; tokens manipulados (firma alterada, rol admin con la firma original, algoritmo `none`, vacío, basura) por cookie y por header responden `401`; los endpoints de prueba no responden sin el secreto. |
| **57** | **`57-attack-hostile-inputs.test.js`** | **Ataque: entradas hostiles** en todas las rutas, cada una con la sesión que le corresponde: 13 cuerpos hostiles (arreglos, tipos cruzados, operadores tipo NoSQL, contaminación de prototipo, inyección SQL, fórmulas y HTML, textos de 9000 caracteres, números extremos, JSON anidado 200 niveles), JSON malformado, parámetros de ruta hostiles (recorrido de directorios, nulos, SQL, números enormes) y consultas hostiles en los listados. Nunca `5xx`; los errores salen en JSON con `error` y sin detalles internos. La contaminación de prototipo no da privilegios de admin. |
| **58** | **`58-attack-idor-and-races.test.js`** | **Ataque: datos ajenos y carreras.** Un estudiante no puede enviar el resultado de la partida de otro (y la partida sigue sirviéndole a su dueño); los casos de soporte no se ven desde otra cuenta. Solicitudes simultáneas: el mismo resultado 6 veces suma puntos una vez; el mismo paso 8 veces no duplica el avance; el mismo correo 5 veces crea una cuenta (un `201`); la misma promoción 5 veces deja una; un enlace de activación usado 5 veces activa una vez; el examen enviado 5 veces se califica una vez. |
| **59** | **`59-attack-rule-bypass.test.js`** | **Ataque: saltarse las reglas por la API.** Pasos fuera de orden o sin jugar, ids de paso inventados; partidas de un paso no alcanzado, con otra fase, puntaje mayor al máximo o negativo, «aprobado» con 0, tiempo o errores negativos, y el reenvío de un intento con otro puntaje; examen enviado sin empezar, con preguntas ajenas, la mitad, repetidas, fuera de a–d o una de más, y comodín sobre una pregunta ajena; posiciones de video imposibles. Tras cada intento se compara la huella del estudiante: nada cambia. |
| **60** | **`60-coordinator-role.test.js`** | **Rol coordinador.** El admin crea un coordinador con una promoción y este activa su cuenta. Solo ve a los estudiantes, el seguimiento, las promociones y el CSV de la suya; un estudiante de otra promoción le responde 404 (ficha, detalle, práctica, cumplimiento, acta, editar, desactivar). Las funciones de administración le responden 403 `ADMIN_ONLY`. Matricula solo en su promoción, sin estudiantes de prueba, sin mover a nadie a una promoción ajena, y la importación marca como error las filas ajenas. Recorre el curso en modo revisión y no abre reportes. El admin no lo ve como estudiante, lo reasigna (rige de inmediato) y lo desactiva (cierra su sesión). |
| **61** | **`61-session-check.test.js`** | **Comprobación de sesión (pulido de producción).** `GET /api/auth/session` responde 200 sin sesión (`loggedIn: false`), devuelve con sesión el mismo estudiante que `/student/me` y, con la cuenta desactivada, `loggedIn: false` y `ACCOUNT_DISABLED`. La portada, el inicio de sesión y la política de privacidad cargan sin errores en la consola. |
| **62** | **`62-administrators.test.js`** | **Administradores desde el panel.** Crear uno pide la contraseña de quien lo crea (sin ella o equivocada, `403 PASSWORD_CONFIRMATION`); el correo repetido da 409; la invitación sale con la plantilla `admin_invite`. El nuevo activa su cuenta y tiene el panel completo. Nadie se desactiva a sí mismo ni se pide un enlace; otro administrador lo desactiva con motivo (su sesión deja de valer), lo reactiva, le envía un enlace de restablecimiento y lo edita, y todo queda en la bitácora. Un coordinador recibe `403 ADMIN_ONLY`. El panel muestra la sección con «(tú)» y el campo de contraseña. |

---

## 14. Estándares Clínicos y Normativos 2026 (ACHS, ICRP 118, AO Trauma)

Esta sección consolida las directrices operativas, radiológicas y médico-legales actualizadas que rigen los contenidos teóricos, minijuegos prácticos y preguntas del examen final de la plataforma, fusionando los manuales de la Asociación Chilena de Seguridad (ACHS), los informes del Organismo Internacional de Energía Atómica (OIEA), las recomendaciones ICRP 118 y las directrices quirúrgicas de la AO Foundation.

> **Jerarquía de las referencias (revisión legal 2026-12-01, L-04).** En Colombia la norma aplicable es la **Resolución 1811 de 2025** del Ministerio de Salud y Protección Social, que reemplazó a la Resolución 482 de 2018. El Manual de Seguridad Radiológica de la **ACHS** (Chile) es una **guía de referencia** de buenas prácticas, no una norma obligatoria en Colombia: el contenido la cita así («guía de referencia ACHS») y no la presenta como ley. El curso no es un curso de protección radiológica: la trata porque es necesaria para usar el equipo de forma segura y evitar daños prevenibles al personal. Cuando el curso se internacionalice, las referencias pasarán a las normas internacionales (OIEA, ICRP) y a las de cada país.
>
> **Pendiente de revisión experta:** que un experto en protección radiológica confirme que las cifras que el contenido atribuye a la Resolución 1811 de 2025 (límites de dosis, equivalentes de plomo, conservación del historial dosimétrico) coinciden con su texto vigente.

### 14.1 Guía ACHS (referencia) y Seguridad Operacional en Pabellón
* **Distancia Foco-Piel (SSD - Source-to-Skin Distance):**
  * Para **arcos en C móviles estándar**, la distancia foco-piel mínima permitida es de **$\text{SSD} \ge 30\text{ cm}$** (espaciador físico cónico obligatorio instalado en el colimador).
  * Para **mini arcos en C** destinados exclusivamente a extremidades distales, la distancia mínima permitida es de **$\text{SSD} \ge 20\text{ cm}$**.
  * Incumplir la SSD incrementa la dosis en la piel del paciente de forma exponencial según la ley del inverso del cuadrado de la distancia ($I \propto 1/d^2$).
* **Zona Controlada de Quirófano (Perímetro de 2 Metros):**
  * Toda área ubicada dentro de un radio de **2 metros** alrededor del tubo de rayos X y del paciente se trata como **Zona Controlada** según la guía ACHS (referencia; en Colombia rige la Resolución 1811 de 2025 y el programa de protección radiológica de la institución).
  * Queda estrictamente prohibida la permanencia de personal dentro de este radio sin blindaje plomado completo (delantal $\ge 0.5\text{ mm Pb}$, collar tiroideo $\ge 0.5\text{ mm Pb}$ y gafas con protección lateral).
  * En procedimientos prolongados se exige el uso de biombos móviles plomados ($\ge 1.0\text{ mm Pb}$) y la retirada del personal asistencial a $\ge 3\text{ metros}$ cuando no estén asistiendo activamente el campo estéril.

### 14.2 Consolas Específicas por Fabricante y Control de Adquisición
La formación de la plataforma capacita al personal en la nomenclatura y paneles físicos de las cuatro marcas principales del mercado hospitalario:

| Fabricante / Modelo | Controles Físicos Específicos | Modo Predeterminado Recomendado | Advertencias Operativas |
| :--- | :--- | :--- | :--- |
| **GE OEC 9800 / 9900 / Elite** | Botones de pulso en consola: `1 pps`, `2 pps`, `4 pps`, `8 pps`. Botón `Low Dose`. Pedal izquierdo fluoroscopia, pedal derecho Cine. | `4 pps` o `8 pps` con modo `Low Dose` activado. | Prohibido pisar pedal derecho (Cine) en traumatología rutinaria. |
| **Philips BV Endura / Pulsera / Zenition** | Botones táctiles `1/2 Dose` y `1/4 Dose`. Selector de fluoroscopia continua vs pulsada (`Pulse Rate`). | Pulsado `4 pps` o `8 pps` con `1/2 Dose` activado. | No utilizar modo sustracción vascular (DSA) en enclavados óseos. |
| **Siemens Cios Select / Alpha / Spin** | Paquete **CARE** (*Combined Applications to Reduce Exposure*) y filtración de cobre **CAREFilter** (0.1 a 0.3 mm Cu). | Modo CARE a `7.5 pps` o `3.75 pps`. | Monitorear el producto dosis-área (DAP) acumulado en pantalla. |
| **Ziehm Vision / Solo / FD** | Tecla **SmartDose** con modulación adaptativa **SmartPulse** (frecuencias escalonadas automáticas). | Modo ortopedia predeterminado con SmartPulse activo. | Evitar forzar kilovoltios manuales sin verificar colimación previa. |

> [!CAUTION]
> **Prohibición Taxativa del Modo Cine en Trauma Convencional:**
> El modo Cine / Fluorografía emite entre **10 y 20 veces más radiación por segundo** que la fluoroscopia pulsada estándar. Su utilización en reducciones de fracturas o enclavados intramedulares constituye mala práctica radiológica. Solo se justifica en angiografía con medio de contraste o embolizaciones vasculares críticas.

### 14.3 Actualización Tecnológica 2026 e ICRP 118
* **Publicación ICRP 118 — Radioprotección Ocular:**
  * La Comisión Internacional de Protección Radiológica redujo el umbral para opacidades del cristalino y cataratas radioinducidas de **2.0 Gy a 0.5 Gy**.
  * El límite ocupacional de dosis equivalente para el cristalino se redujo de 150 mSv/año a **20 mSv/año** (promediado en 5 años, sin superar 50 mSv en un solo año).
  * Exige la obligatoriedad de gafas plomadas ergonómicas de **0.5 mm Pb equivalente con protección lateral**, especialmente para el cirujano principal y el primer ayudante situados del lado del haz disperso.
* **Detectores de Panel Plano (FPD: a-Si / CMOS) vs Intensificadores de Imagen (II):**
  * **Distorsión Geométrica:** Los FPD poseen **0% distorsión geométrica**, eliminando el efecto cojín (*pincushion*) y la aberración de curvatura en los bordes.
  * **Eficiencia Cuántica de Detección (DQE):** DQE > 70-80% en FPD frente a 50-60% en intensificadores analógicos, permitiendo igual nitidez con 30-40% menos de dosis fotónica.
  * **Inmunidad Electromagnética:** Los FPD son inmunes a distorsiones en "S" causadas por campos magnéticos ambientales o motores de quirófano.
  * **Rango Dinámico:** Superior a 16 bits en FPD frente a 8-10 bits ópticos en tubos intensificadores, permitiendo visualizar simultáneamente tejidos blandos periarticulares y trabeculado óseo denso sin saturación.
* **Procesamiento de Imagen con IA en Tiempo Real (Deep Learning Denoising):**
  * Las plataformas quirúrgicas modernas (2026) incorporan redes convolucionales en GPU embebida que filtran el ruido cuántico en tiempo real.
  * Permiten operar rutinariamente a **4 - 8 pulsos por segundo (pps)** con una relación señal-ruido (SNR) y nitidez de bordes idéntica a adquisiciones continuas de 30 imágenes/segundo, reduciendo la dosis acumulada para el equipo quirúrgico en más de un **70%**.
* **Dosimetría Activa en Tiempo Real:**
  * Uso de monitores visuales en sala (ej. sistema RaySafe i3) con códigos de color (verde, amarillo, rojo) que alertan al cirujano y al instrumentador cuando entran en la pluma de dispersión secundaria.
  * Complementa legalmente al dosímetro personal pasivo termoluminiscente (TLD / OSLD) de lectura mensual.
* **Reconstrucción 3D Intraoperatoria (Cone-Beam CT):**
  * Adquisición rotacional de 180°-200° para generar volúmenes multiplanares intraoperatorios en fracturas intraarticulares complejas (meseta tibial, calcáneo, pelvis).
  * Reduce la tasa de reintervenciones posoperatorias por tornillos intraarticulares inadvertidos en fluoroscopia 2D de un 15-20% a menos del 2%.

### 14.4 Protocolos Quirúrgicos Especiales
* **1. Protocolo de Protección Gestacional en Quirófano:**
  * **Límite Fetal Estricto:** La dosis equivalente en la superficie abdominal de la profesional gestante no debe superar **1 mSv** durante todo el periodo de embarazo restante tras la declaración (ICRP 84 / OIEA).
  * **Blindaje Reforzado:** Uso de delantal plomado envolvente o doble capa frontal que garantice **1.0 mm Pb equivalente** sobre la pelvis y el abdomen.
  * **Dosimetría Dual:** Dosímetro habitual en tórax/cuello por fuera del delantal + **dosímetro abdominal adicional colocado bajo el delantal plomado** para monitoreo mensual del feto.
  * **Configuración Geométrica:** Tubo estrictamente ubicado bajo la mesa quirúrgica (el detector absorbe la radiación transmitida); la profesional debe ubicarse del lado del detector o a más de 2 metros del haz primario.
* **2. Protección Radiológica Pediátrica (*Image Gently*):**
  * **Extracción Obligatoria de la Rejilla Antidifusora (*Anti-Scatter Grid*):** En pacientes pediátricos (menores de 8 años o peso menor a 20 kg), la masa corporal reducida no genera volumen crítico de dispersión Compton. Retirar manualmente la rejilla reduce la dosis requerida entre un **50% y 60%** sin pérdida apreciable de contraste.
  * **Parámetros Específicos:** Ajuste de kVp bajo (50-65 kVp) y tasas ultra-bajas de pulso (1-4 pps).
* **3. Trampa del Control Automático de Brillo (ABC / AERC) y "Modo Metal":**
  * **El Fenómeno:** Al introducir placas masivas de titanio, clavos intramedulares de cobalto-cromo o prótesis articulares en el centro del campo de visión, el sensor del ABC detecta una caída abrupta de fotones e incrementa automáticamente el kilovoltaje y miliamperaje al máximo (80-110 kV, >4 mA), sobre-irradiando innecesariamente la piel y el tejido periférico circundante (*metal blinding*).
  * **Corrección Técnica:**
    1. Activar el botón **Metal Mode / Algoritmo de Supresión Metálica** en la consola del arco, el cual enmascara los píxeles de densidad metálica en el cálculo de brillo.
    2. Si el equipo no cuenta con este modo, **colimar estrechamente** hacia el hueso de interés sin centrar el sensor de brillo en la masa del implante metálico.

### 14.5 Checklist Pre-Exposición de 5 Puntos ("5-P")
Antes de cualquier disparo fluoroscópico en quirófano, el operador del arco debe verbalizar y verificar mentalmente la regla de las 5-P:

```mermaid
graph LR
    P1["1. Posición<br/>Tubo bajo mesa / Detector pegado"] --> P2["2. Proximidad<br/>SSD ≥ 30 cm"]
    P2 --> P3["3. Protección<br/>Plomados 0.5 mm / Gafas / Zona 2 m"]
    P3 --> P4["4. Pulsada<br/>4-8 pps / Modo Low Dose"]
    P4 --> P5["5. Pre-aviso<br/>¡Rayos! (2s antes del pedal)"]
```

1. **Posición:** Tubo emisor estrictamente bajo la mesa quirúrgica; detector plano o intensificador lo más próximo posible a la piel del paciente.
2. **Proximidad:** Distancia Foco-Piel mínima verificada ($\text{SSD} \ge 30\text{ cm}$ en arcos móviles).
3. **Protección:** Todo el personal dentro de la zona de 2 metros cuenta con delantal, protector tiroideo y gafas plomadas; biombos móviles desplegados.
4. **Pulsada:** Consola configurada en fluoroscopia pulsada baja (4 a 8 pps) con colimación colimada a la articulación objetivo.
5. **Pre-aviso:** Alerta verbal obligatoria (*"¡Rayos!"*) con 2 segundos de anticipación antes de presionar el pedal, permitiendo que el personal no esencial dé un paso hacia atrás o salga del perímetro.

---

## 15. Material Académico, Guiones Audiovisuales y Guía de Bolsillo

Para garantizar la formación integral de tecnólogos médicos, instrumentadores quirúrgicos, médicos residentes y cirujanos ortopedistas, el repositorio integra un ecosistema de material documental y audiovisual estandarizado:

### 15.1 Lecturas Maestras y Compilación a PDF Oficial
Las lecturas académicas residen en formato Markdown estructurado en `public/documents/` y se compilan automáticamente a formato PDF institucional de alta fidelidad tipográfica mediante el motor [`convert.js`](public/documents/convert.js) (basado en `md-to-pdf` y Chromium sin cabeza). Las imágenes de las lecturas se toman de `client/public/images/` (`../../client/public/images/…`), la misma copia que sirve el curso: antes había una copia idéntica en `ArcoC/public/images/` (12 MB), retirada en la auditoría del 2026-11-30.

| Documento Fuente | PDF de Distribución | Módulo Académico y Temática Central |
| :--- | :--- | :--- |
| `lectura_parte1.md` | `lectura_parte1.pdf` | **Módulo 1:** Física de la radiación ionizante, espectro electromagnético, interacción con la materia y densidades tisulares. |
| `lectura_parte2.md` | `lectura_parte2.pdf` | **Módulo 2:** Radioprotección en pabellón, ICRP 118, blindaje, dosimetría activa y la guía de referencia ACHS. |
| `lectura_parte3.md` | `lectura_parte3.pdf` | **Módulo 3:** Anatomía del arco en C, FPD vs II, IA Denoising, consolas de fabricante, trampa del ABC y pediatría. |
| `lectura_parte4.md` | `lectura_parte4.pdf` | **Módulo 4:** Proyecciones en miembro inferior, mesa de tracción, enclavado femoral, fracturas de tobillo y escaneo 3D. |
| `lectura_parte5.md` | `lectura_parte5.pdf` | **Módulo 5:** Proyecciones en miembro superior (húmero, radio distal), columna vertebral, paralelaje y alerta Mini C-arm. |
| `guia_rapida_bolsillo.md` | `guia_rapida_bolsillo.pdf` | **Guía Rápida de Bolsillo:** Tarjeta de referencia clínica condensada para uso intraoperatorio inmediato. |

### 15.2 Guía Rápida de Bolsillo (`guia_rapida_bolsillo.pdf`)
* Diseñada para impresión a doble cara y plastificado en tamaño bolsillo (A5 / media carta).
* Integra las tablas de angulaciones anatómicas esenciales, factores de técnica radiológica (kV/mA por región), checklist 5-P, atajos de consolas (GE, Philips, Siemens, Ziehm), y los protocolos de emergencia radiológica.
* **Acceso Directo en Plataforma:** Enlazada de forma prominente en la barra lateral del dashboard del curso ([`client/src/app/course/page.js`](client/src/app/course/page.js)), permitiendo su descarga instantánea con un solo clic.

### 15.3 Guiones Técnicos para Producción Audiovisual con HeyGen (`docs/guiones/`)
El directorio `docs/guiones/` contiene los libretos de producción técnica:
* **Módulo 1 (`guion_modulo_1.md`):** Guion histórico de referencia (el módulo 1 ya cuenta con sus 3 videos definitivos publicados en `client/public/videos/modulo1/`).
* **Módulos 2–5 (`guion_modulo_2.md`–`guion_modulo_5.md`):** Rebalanceados en **3 videos por módulo** (~3:05 a 3:25 min cada uno, sin video recopilatorio) y redactados como **prompts maestros listos para copiar y pegar en HeyGen Video Agent** (`16:9`, presentadora única *Custom Avatar* **Dra. Nova**, recursos de archivo sin copyright y *motion graphics* limpios, dirigidos a todo el equipo de quirófano y explicando cada sigla en inglés primero en inglés y luego en español), junto con la especificación mecánica y de códigos de error de los 12 minijuegos (`m2_s1`–`m5_s3`).
* **Provisionales (`provisionales/`, desde el 2026-12-13):** guiones de videos hechos **sin HeyGen** para demostraciones (inversores) mientras se consigue el financiamiento. No reemplazan a los de producción: el prompt de HeyGen sigue en su `guion_modulo_N.md`, que remite al provisional. Hoy: `guion_m4_v3_provisional.md` (Tobillo, mortaja y control 3D) y, desde el 2026-12-14, `guion_m5_v1_provisional.md` (Hombro y codo), `guion_m5_v2_provisional.md` (Radio distal, escafoides y mini arco) y `guion_m5_v3_provisional.md` (Columna y cierre del curso). Cada uno lista sus diferencias con el de HeyGen y sus fuentes. Al adaptar el `m4_v3` se revisaron las cifras: se quitaron «−38 % de desviación», «uno de cada cinco tornillos invisibles en 2D» y «reoperaciones de 15–20 % a menos de 2 %», sin fuente, y se usaron Shuler 2013 (láser: −19 % total, −29 % tobillo) y Keil 2023 (corrección en el mismo acto tras el 3D: 22,3 % tobillo, 36,0 % calcáneo; 4721 pacientes). La rotación de 15–20° y los valores del espacio claro (Harper y Keller 1989) siguen por confirmar con el equipo clínico. **Al adaptar los del módulo 5 apareció un error de fondo:** el material decía que el mini arco «emite mucha menos radiación por caso»; en Vosbikian 2014 la salida por caso fue **mayor** en el mini arco (mediana 10 frente a 0,7 mGy) y las manos del cirujano recibieron cerca del doble. Se corrigió en el guion de HeyGen, en la lectura 5 (y su PDF), en `rediseno_minijuegos.md`, en `justificacion_comercial_y_cientifica.md` y en la pregunta del examen sobre Vosbikian, que daba por correcto un «table effect» ×10 que el estudio no menciona (hay que volver a ejecutar `npm run seed:questions` en cada base). También se corrigieron las descripciones de los pasos del módulo 5 en `courseConfig.js` («oblicuas a 20°–30°», «efecto mesa x10», «giro cefálico 90°»).
* **Cómo se generan (`scripts/provisional-videos/`):** `node scripts/provisional-videos/build.mjs m4_v3 --out <carpeta de masters>\M04` arma el master 1920×1080 a 30 fps:
  * **Voz:** [Piper](https://github.com/rhasspy/piper) (gratuito y local), voz `es_MX-claude-high`. Se instala fuera del repositorio; la carpeta se indica con `PIPER_DIR` (por defecto `C:\Oscar\Aplicativo\tools\piper_dl`) y la voz con `PIPER_VOICE`. Cada frase se sintetiza por separado y se guarda en caché.
  * **Narración y subtítulos:** `<id>.narration.json`, frase por frase: `caption` es el subtítulo y `say`, si existe, lo que se lee (números en letras y siglas en inglés escritas como se pronuncian).
  * **Imagen:** `player.html` (fondo, encabezado, rótulo «Versión preliminar», subtítulos y fundidos), `lib.js` (piezas comunes: monitor, paneles, marcas, barras, portada y cierre; las usan los del módulo 5) y `<id>.scenes.js` (esquemas animados de cada escena), dibujados cuadro a cuadro en el Chromium de Playwright. Las animaciones se sincronizan con el inicio de cada frase.
  * **Montaje:** FFmpeg, con la voz llevada a −17,5 LUFS, la sonoridad de los videos de HeyGen. Después, `prepare-module-videos.ps1 -Module N -SourceDir <carpeta>` hace la versión web como con cualquier master.
  * `--stills 12,40,95` dibuja solo esos segundos, para revisar el diseño sin generar el video. Los temporales quedan en `scripts/provisional-videos/.work/` (ignorado por git).

### 15.3.1 Auditoría y rediseño de los minijuegos (2026-12-02)
* **[`docs/auditoria_game_feel_minijuegos.md`](docs/auditoria_game_feel_minijuegos.md):** auditoría de game feel y juice de los 15 minijuegos frente a los guiones y videos. Hallazgos principales: 12 de 15 son formularios, el monitor no responde a las decisiones, las metas están impresas en los controles y hay errores concretos (textos del tutor de Beam Master fijos por posición, anatomía equivocada en el monitor, 5-P distinto al del video). Sus enlaces al código apuntan al commit `644546f`, el último con `Assets/Legado/` (borrado en F5). El estado de cada punto está en la sección 10.2 de `docs/rediseno_minijuegos.md`.
* **[`docs/rediseno_minijuegos.md`](docs/rediseno_minijuegos.md):** rediseño desde cero en una sola escena 2D, con 8 pilares, un kit común (monitor fluoroscópico procedimental, dosis como recurso, sala vista desde arriba, dictado de órdenes, tutor y cierre), una ficha por minijuego y un plan por etapas (F0–F5). **Sección 2: datos del material verificados en internet**; varias cifras de los guiones y lecturas están mal (mini arco "10x" en manos, ángulos de radio distal, colores de palancas "universales", porcentajes de rejilla y de pulsado, ubicación de la tela DRF). Conviene corregirlas también en los PDF y en los guiones de los videos pendientes. Estado: **migración técnica cerrada (F0–F5), migración de diseño pendiente.** Los 15 pasos se juegan en la escena `Simulador` y el legado 3D se borró. **Auditoría del 2026-12-10 (sección 9 del documento):** 6 juegos cumplen su ficha; los 9 de lectura de imagen (F4) la cumplen en parte y conservan rasgos de formulario (botones que nombran la respuesta, marcas ● que delatan la opción correcta, misiones que dictan la solución). La sección 1 agrega reglas para comprobar el pilar «recuperar, no reconocer», y la 9.4 define la etapa **F6**. Sigue pendiente la validación clínica.

### 15.3.2 Simulador nuevo: núcleo (etapa F0)
Código en [`Simulador_ArcoEnC_M01/Assets/Simulador/`](../Simulador_ArcoEnC_M01/Assets/Simulador/). Hasta F5 convivió con los minijuegos antiguos: **el contrato con la plataforma no cambió** (parámetros `attempt`/`step`/`scene`/`phase`, mensajes `ready`, `request-cases`, `phase-result`, `attempt-cases`, `phase-ack`).

* **Escena única `Simulador`** (`Assets/Simulador/Simulador.unity`), primera en Build Settings. Su `Cascaron` decide al arrancar:
  * lanzado por la plataforma y el paso (`m1_s2`…) está en `RegistroDeJuegos` → juega el minijuego nuevo aquí;
  * lanzado por la plataforma y el paso no está registrado → aviso, no se juega (hasta F5 abría la escena antigua `ModuloNN`; ese respaldo se quitó en F6);
  * abierto sin plataforma → menú de desarrollo (los juegos registrados, en dos columnas) en el editor o en builds de desarrollo; aviso en producción.
  * (`WebSceneRouter`, que abría las escenas antiguas, se eliminó en F5).
* **Carpetas:**
  * `Logica/` — ensamblado `ArcoC.Simulador.Logica`, C# puro sin referencias a Unity: `SesionDeJuego` (casos, intentos, errores, tutor, tiempo, dosis), `ReglasDePuntaje`, `FisicaDeDosis` (inverso del cuadrado, ritmo de clics del dosímetro).
  * `Pruebas/` — ensamblado de pruebas EditMode (14 pruebas de la lógica en F0; 59 el 2026-12-11; 61 el 2026-12-12, con `FuenteTests`, sección 15.3.15).
  * `Kit/` — piezas comunes: `Ui` (UI anclada y paleta), `AudioSimulador` (sonidos sintetizados), `PedalDeExposicion` (mantener para disparar, puntero o barra espaciadora), `Dosimetro` (K2: barras por persona, estados ● BAJO / ▲ ALERTA / ■ ALTO y clics tipo Geiger), `TarjetaNova` (K5: tarjeta de consecuencia no modal, modal y tutor con cuenta atrás), `Cierre` (K6: tabla por caso frente a la referencia experta y conceptos «para repasar»).
  * `Nucleo/` — `JuegoBase` (clase base de cada minijuego), `Cascaron` (barra superior, flujo misión → caso → juego → cierre, informe a la plataforma), `RegistroDeJuegos` (paso → juego), `ReportePlataforma`.
  * `Juegos/Dev/JuegoPruebaNucleo` — juego técnico «Prueba del núcleo» de F0. **Se borró el 2026-12-11** (sección 15.3.13): el menú de desarrollo lista solo los 15 pasos.
  * `Editor/ConstructorEscenaSimulador` — menú **ArcoC → Simulador → Construir escena única** (o batch `-executeMethod ArcoC.Simulador.EditorTools.ConstructorEscenaSimulador.Construir`): crea la escena y la pone primera en Build Settings.
* **Reglas de puntaje** (`ReglasDePuntaje`, iguales para todos los minijuegos nuevos):
  * 25 puntos por caso resuelto + bono de eficiencia de 0 a 8 frente a la referencia experta del caso (lineal hasta 0 al doble de la referencia; se toma la peor medida entre disparos y dosis).
  * −10 por intento fallido. Un intento puede tener varios errores: todos se anotan, el descuento es uno solo.
  * Tutor una vez por caso, al tercer intento fallido; el tiempo se congela mientras se lee.
  * +1 si se resuelven todos los casos sin errores (3 casos perfectos = 100).
  * Aprueba con 70 o más **y** todos los casos resueltos. El puntaje mostrado e informado se acota a 0–100, pero los descuentos se acumulan como deuda: un error al principio, con 0 puntos, sí cuesta. Máximo 50 errores anotados por fase.
  * `doseMsv` del `phase-result` es la dosis del operador.
* **Cómo agregar un minijuego nuevo:** heredar de `JuegoBase` (casos en JSON con `id`, `title`, `context` y `referencia {disparos, dosisMsv}`), llamar `Sesion.IniciarCaso` en `EmpezarCaso` y `Ctx.ResolverCaso()` al acertar, y registrarlo en `RegistroDeJuegos` con su paso. Desde ese momento la plataforma abre ese paso en el simulador nuevo.
* **Probar sin Unity:** la lógica y sus pruebas compilan con el Roslyn incluido en el editor (`Editor/Data/DotNetSdk/.../csc.dll`) y las pruebas corren sobre su `NetCoreRuntime`. En Unity: Window → General → Test Runner → EditMode.
* **Probar con el editor abierto (Unity CLI, `unity` en `%LOCALAPPDATA%\Unity\bin`):** el paquete `com.unity.pipeline` deja manejar el editor abierto: `unity command run_tests --mode editor --filter ArcoC.Simulador.Pruebas --filter_type assembly` (pruebas), `unity command editor_play` / `capture_game_view` / `console` (jugar y revisar), `unity command menu --path "CArm/Build WebGL de desarrollo (Profiler)" --timeout 2400` (build). Con el editor abierto no se puede usar `-batchmode` sobre el mismo proyecto. En el editor, la entrada simulada (`simulate_key`) no llega si la vista Game no tiene el foco.
* **Tarjeta de consecuencia (K5):** abajo a la derecha, para no tapar el pedal (abajo a la izquierda) ni el dosímetro (arriba a la derecha). El dosímetro muestra en µSv las dosis del operador menores de 0,1 mSv.

### 15.3.3 Etapa F1: monitor fluoroscópico (K1) y «Control del Haz» (paso m1_s2)
**El paso `m1_s2` ya se juega en el simulador nuevo** (reemplaza a Beam Master; la escena Modulo01 conserva Beam Master solo como respaldo local).
* **K1, monitor fluoroscópico:** `Logica/ImagenFluoroscopica` dibuja en el procesador, una vez por disparo, una imagen de 256×256 con plantillas de hombro, fémur, pelvis y muñeca (cortical, trabecular y partes blandas según el grosor). La física del disparo cambia la imagen: kVp bajo = hueso blanco sin detalle; kVp alto = imagen gris y lavada; mA bajo = granulado; campo abierto = velo de dispersión; los obturadores recortan el campo. `Kit/MonitorFluoroscopico` la muestra, la "revela" mientras dura el haz y la retiene (LIH). Muestra el marco de colimación (la luz del colimador), no la meta. **Las imágenes son esquemáticas y quedan pendientes de revisión clínica.**
* **Kit/Perilla:** control de consola (barra deslizable con − y + de 46 px). Muestra el valor, nunca la meta; la franja verde solo aparece con el tutor.
* **Juego (`Juegos/M1/JuegoControlDelHaz`, reglas en `Logica/ControlDelHaz`, con pruebas):** el estudiante ajusta kVp, mA y campo, decide si da el paso atrás y sostiene el pedal. La imagen se forma con 0,4 s de haz; soltar antes gasta dosis sin imagen (no es error, pero cuenta como disparo). Un disparo correcto resuelve el caso. Errores por disparo (varios a la vez, un solo descuento):

  | Código | Cuándo |
  | :--- | :--- |
  | `CH_UNDERPENETRATED` | kVp por debajo de la ventana del caso |
  | `CH_WASHED_OUT` | kVp por encima de la ventana |
  | `CH_NOISY` | mA por debajo de la ventana |
  | `CH_EXCESS_DOSE` | mA por encima de la ventana, o pedal sostenido más de 1,5 s |
  | `CH_NO_COLLIMATION` | campo abierto por encima de `colimacionMaxima` |
  | `CH_NO_STEP_BACK` | disparo a 1 m (sin el paso atrás) |
  | `CH_ANODE_BLOCKED` | el ánodo llegó al 100 % durante el disparo: el equipo corta el haz y el pedal se bloquea hasta bajar al 60 % (calor 0,035 %/kVp·mA·s, enfría 3 %/s) |
* **Dosis (didáctica, mantiene las proporciones):** paciente 0,12 × mA × (kVp/70)² mGy/s; operador proporcional a la del paciente, al área irradiada y al grosor, y con 1/d² (2 m = ¼). Referencia experta de cada caso: 1 disparo de 0,6 s con la técnica central, colimado y desde 2 m (se calcula en el juego, no viene del banco).
* **Banco `server/config/simulatorCases/m1_s2.json`:** los casos conservan los campos de Beam Master y suman `plantilla` (hombro, femur, pelvis o muneca), `grosorCm` (se muestra al estudiante) y `colimacionMaxima` (0,6). La ventana correcta es `minKvpForPenetration`–`maxKvp` y `minmA`–`maxSafemA`. El catálogo (`simulatorCatalog.js`), la página del curso (`courseConfig.js`) y el ejemplo del correo de refuerzo usan el nombre nuevo, «Control del Haz».
* **Cascarón:** cada juego puede fijar cuánto se ve el acierto antes de la tarjeta de caso resuelto (`SegundosParaVerResultado`; Control del Haz deja 2,6 s para mirar la imagen diagnóstica).

### 15.3.4 Organización de carpetas del proyecto Unity (`Simulador_ArcoEnC_M01/Assets/`)
Reorganizado el 2026-12-02 con `AssetDatabase.MoveAsset` (se conservan los GUID, así que escenas y prefabs no pierden referencias).

| Carpeta | Qué contiene | Futuro |
| :--- | :--- | :--- |
| `Simulador/` | Simulador nuevo: escena única `Simulador.unity`, `Nucleo/`, `Kit/`, `Logica/` (C# puro), `Juegos/M#/`, `Pruebas/`, `Editor/` | Crece en cada etapa F2–F5 |
| `Plataforma/` | Contrato con la plataforma y piezas compartidas: `Web/` (PuentePlataforma, CaseSession, WebLaunchContext), `Comun/` (Log, ErrorEntry), `UI/` (CyanNeonUiFactory, HudJuice), `Editor/` (ArcoCWebGLBuilder, menú *CArm/Build WebGL…*). Hasta el 2026-12-11 también tenía `Scorm/` (ScormBridge, con un camino SCORM 2004 que nunca se usó) y `Audio/` (AudioSFXManager, que no se instanciaba) | Se queda |
| ~~`Legado/`~~ | Escenas `Modulo01–05` y sus scripts 3D | **Borrado en F5** |
| `Plugins/WebGL/`, `WebGLTemplates/`, `Settings/` (ajustes de URP), `TextMesh Pro/`, `link.xml` | Infraestructura de Unity. `Settings/InputSystem_Actions` se borró el 2026-12-11: la escena usa las acciones por defecto del paquete | Se queda |

* **Por qué ya no hay escenas `ModuloNN`:** los 15 pasos (`m1_s1`–`m5_s3`) corren íntegramente en `Assets/Simulador/Simulador.unity` mediante `RegistroDeJuegos`; `Assets/Legado/` y `WebSceneRouter.cs` fueron eliminados en F5.
* **Escena en el build (EditorBuildSettings):** únicamente `Assets/Simulador/Simulador.unity`.
* **Fuera de `Assets/`:** [`Herramientas/medir-memoria/`](../Simulador_ArcoEnC_M01/Herramientas/medir-memoria/) mide la memoria que pide cada minijuego mientras se juega (§15.3.14), y `Builds/WebGL-Dev` es el build de desarrollo (fuera de git).

### 15.3.5 Etapa F2: sala vista desde arriba (K3) y los tres juegos de dispersión (`m1_s1`, `m2_s1` y `m2_s3`)
**Los pasos `m1_s1`, `m2_s1` y `m2_s3` ya se juegan en el simulador nuevo** (reemplazan a Protocolo Cero, Dose Sentinel y Scatter Zone 5-P).
* **K3, sala vista desde arriba (`Logica/Sala` + `Kit/SalaVista`):** plano 2D de 6 × 4 m con mesa, paciente, arco orientable (AP tubo abajo/arriba y lateral con lado del tubo), círculo de 2 m, mapa de dispersión (1/d², 4× del lado del tubo en lateral, 5× a ojos/tiroides con tubo arriba, haz directo ≥ 20×, reducción por colimación y pulsado, detector cercano ≤ 10 cm), partículas al disparar y fichas tocables/arrastrables.
* **M1 MG1 «Sala Segura» (`m1_s1`, `Juegos/M1/JuegoSalaSegura` + `Logica/SalaSegura`):** el estudiante señala y corrige los peligros de la sala (tubo arriba, pedal en continuo, EPP propio, personal sin delantal dentro de 2 m, manos en el haz) evitando distractores válidos fuera de 2 m, avisa «¡Rayos!» y hace un disparo sostenido limpio. Juega 3 casos sorteados de 6 (`m1_s1.json`). Desde F7, el equipo propio se toca sobre la silueta del operador (sección 15.3.24). Códigos: `SS_HAZARD_MISSED`, `SS_FALSE_ALARM`, `SS_SILENT_SHOT`.
* **M2 MG1 «Centinela Dosimétrico» (`m2_s1`, `Juegos/M2/JuegoCentinelaDosimetrico` + `Logica/CentinelaDosimetrico`):** la cirugía corre en vivo con ráfagas del cirujano virtual; el estudiante alterna pulsado/continuo y arrastra al equipo mientras el ayudante entra al círculo de alcance (0,8 m) solo durante sus tareas. Códigos: `DS_CONTINUOUS_EXPOSURE`, `DS_TOO_CLOSE`, `DS_TASK_ABANDONED`, `DS_LENS_THRESHOLD`.
* **M2 MG3 «Zona Segura 5-P» (`m2_s3`, `Juegos/M2/JuegoZonaSegura` + `Logica/ZonaSegura`):** las 5-P (Posición, Proximidad, Precisión, Pulsado y Proclamación) se cumplen actuando sobre la sala y la consola sin orden fijo salvo el aviso «¡Disparo!» antes del pedal. Códigos: `SZ_TUBE_SIDE_EXPOSURE`, `SZ_TUBE_ABOVE`, `SZ_DETECTOR_FAR`, `SZ_PERIMETER_BREACH`, `SZ_SILENT_SHOT`, `SZ_NO_COLLIMATION`, `SZ_CONTINUOUS_MODE`.
* **Bancos y catálogo:** `m1_s1.json`, `m2_s1.json` y `m2_s3.json` actualizados al esquema de sala (`personas`, `rafagas`, `tareas`, `tuboArriba`, `ladoTubo`, `detectorCm`), junto con `simulatorCatalog.js`, `courseConfig.js` y las pruebas unitarias/E2E.

### 15.3.6 Etapa F3: dictado en bucle cerrado (K4), «Comando Isocentro» (`m1_s3`) y «Navegador del Arco» (`m3_s3`)
**Los pasos `m1_s3` y `m3_s3` ya se juegan en el simulador nuevo.**
* **K4, dictado de órdenes en bucle cerrado (`Logica/Dictado` + `Kit/DictadoOrdenes`):** selector de tres columnas (movimiento, dirección anatómica y magnitud) con opciones reales y trampas coloquiales («moverlo un poco», «hacia mí», «un pelo»). El tecnólogo repite la orden para cerrar el bucle; una orden vaga mueve el arco poco y en dirección impredecible.
* **M1 MG3 «Comando Isocentro» (`m1_s3`, `Juegos/M1/JuegoComandoIsocentro` + `Logica/ComandoIsocentro`):** el estudiante dicta órdenes exactas para centrar la fractura o lograr la proyección pedida en el monitor (K1) dentro del presupuesto de disparos (Yeo 2014). Códigos: `IC_AMBIGUOUS_ORDER`, `IC_WRONG_DIRECTION`, `IC_SHOT_BUDGET`.
* **M3 MG3 «Navegador del Arco» (`m3_s3`, `Juegos/M3/JuegoNavegadorDelArco` + `Logica/NavegadorDelArco`):** 4 etapas: (1) liberar el freno correcto leyendo la leyenda propia del fabricante del caso (`leyendaFrenos`, sin código de colores universal), (2) rodear la mesa auxiliar estéril en la vista superior (K3) sin chocar, (3) angular el haz para sacar las manos del cono primario (K1), y (4) dictar la orden final en bucle cerrado (K4). Desde F7, en la etapa 1 se ve el eje que mueve cada freno, y la leyenda y los botones se barajan en cada caso (sección 15.3.24). Códigos: `KN_WRONG_BRAKE`, `KN_STERILE_COLLISION`, `KN_HANDS_IN_PRIMARY_BEAM`, `KN_AMBIGUOUS_COMMAND`.
* **Bancos y catálogo:** `m1_s3.json` suma `pacienteCabezaDerecha` y `presupuestoDisparos`; `m3_s3.json` suma `fabricante`, `leyendaFrenos`, `finalMovement`, `finalDirection` y `finalMagnitude` (y retira el modelo 8-DoF del título en `simulatorCatalog.js` y `courseConfig.js`).

### 15.3.7 Etapa F4: los 9 juegos de lectura de imagen (`m2_s2`, `m3_s1`, `m3_s2`, `m4_s1`–`m4_s3`, `m5_s1`–`m5_s3`)
* **K1 interactivo (`Kit/MonitorFluoroscopico` + `Juegos/MonitorComun`):** el monitor ahora emite `AlTocar(Vector2)` en coordenadas normalizadas `[-1, 1]` para señalar grietas, tornillos o reparos sobre la imagen fluoroscópica.
* **Lógica pura con pruebas (`Logica/LogicaM2M3.cs`, `Logica/LogicaM4.cs`, `Logica/LogicaM5.cs`, `Pruebas/LecturaImagenTests.cs`):**
  * `m2_s2` **«Escáner de Blindaje»** (`JuegoEscannerBlindaje`): control de calidad de 4 delantales, protocolo de gestante (desinfección de collar, doble delantal, 2.º dosímetro en abdomen bajo el delantal) y tela DRF (Cha 2020).
  * `m3_s1` **«Arquitecto del Haz»** (`JuegoArquitectoDelHaz`): 4 bloques funcionales, II vs. FPD, colimación y altura sobre LIH sin fluoro innecesaria.
  * `m3_s2` **«Maestro de Consola»** (`JuegoMaestroDeConsola`): consola genérica (pps, SSD ≥ 30/20 cm, Metal Mode/retiro de separador, rejilla pediátrica, sin Cine ni Zoom).
  * `m4_s1` **«Estación Cadera»** (`JuegoEstacionCadera`): entrada en mesa de tracción sin chocar con postes, lado del detector en translateral y medición de TAD (< 25 mm).
  * `m4_s2` **«Ortogonalidad y Láser»** (`JuegoOrtogonalidadLaser`): láser en rodilla/reparos en cadera, rotación de pierna para superponer cóndilos y vista lateral ortogonal.
  * `m4_s3` **«Mortaja y Barrido 3D»** (`JuegoMortajaBarrido3D`): mortaja por rotación interna, despeje de radio 3D y lectura de cortes MPR.
  * `m5_s1` **«Hombro y Codo»** (`JuegoHombroYCodo`): Grashey, rotación dinámica para tornillo calcar y lateral de codo sin colisión. Desde F7, la lateral tiene tres opciones: flexionar el codo, rotar el arco o retirar la mesa y rotar el arco (sección 15.3.24). Tocar la imagen donde no asoma ningún tornillo es una falsa alarma (`SE_FALSE_ALARM`, desde el 2026-12-12, sección 15.3.20).
  * `m5_s2` **«Muñeca y Manos Fuera del Haz»** (`JuegoMunecaMiniArco`): tangencial dorsal (EPL), oblicua 45° (DRUJ), escafoides y mini arco vertical con pinza > 15 cm sin guante plomado en el haz. Desde F7, el armado del mini arco se ve desde arriba (sección 15.3.24).
  * `m5_s3` **«Desafío Espinal»** (`JuegoDesafioEspinal`): paralelaje de platillos, giro de cabeza sostenido + tracción C7–T1 y CBCT axial para invasión medial.

### 15.3.8 Etapa F5: retiro del legado y cierre de la migración
* Eliminados `Assets/Legado/`, `WebSceneRouter.cs` y las 5 escenas `Modulo01`–`Modulo05` de `EditorBuildSettings.asset`.
* **47/47** pruebas EditMode en Unity (`ArcoC.Simulador.Pruebas`), **74/74** pruebas unitarias en Node y **14/14** pruebas E2E de integración del simulador en verde.

### 15.3.9 Balance de la migración: de dónde venimos y cómo terminamos
* **Antes (legado 3D):** 5 escenas 3D (`Modulo01`–`Modulo05`) enrutadas por `WebSceneRouter`, con `CArmUIController` (2.255 líneas), `ModuleSceneHudController` y 4 binders; 12 de los 15 juegos funcionaban como formularios con metas visibles, sin pruebas unitarias en C# y con cifras sin respaldo (p. ej. `25x`, `8-DoF`, código universal de colores de frenos).
* **Después (Simulador 2D único):** una sola escena (`Assets/Simulador/Simulador.unity`) que despacha los 15 pasos (`m1_s1`–`m5_s3`) desde `RegistroDeJuegos`, con los 6 kits reutilizables (`K1`–`K6`), lógica pura separada en `Assets/Simulador/Logica/` y validada por **47/47** pruebas EditMode, bancos de 6 casos por fase actualizados en `server/config/simulatorCases/`, catálogo/curso alineados y build WebGL verificado con **14/14** pruebas E2E en navegador.

### 15.3.10 Etapa F6: los juegos de lectura de imagen sin respuestas en la interfaz (2026-12-10)
La auditoría del 2026-12-10 (`docs/rediseno_minijuegos.md`, sección 9) encontró que los 9 juegos de F4 habían vuelto al formato de formulario. F6 los rehízo con las reglas del pilar 4 (sección 1 del documento: botones con el gesto y no con el veredicto, marcas ● solo como estado, monitor con rótulo neutro, misiones con el objetivo y no con la solución) y cerró los pendientes de F5.
* **Kit nuevo (`Kit/Arrastrar.cs`):** `PiezaArrastrable` y `ZonaDeSoltar` (arrastrar prendas, telas, piezas u obstáculos a zonas con nombre que no juzgan) y `BotonSostenido` (gestos que se mantienen: frotar el collar, girar la cabeza).
* **Ortogonalidad y Láser (`m4_s2`):** centrar rodilla y cadera eligiendo láser o reparos (el costo se ve en disparos o en una cadera descentrada), rotar la pierna o el arco (error), disparar AP o lateral y decidir con la última imagen. Corrige el botón «Cadera: reparos», que hacía lo mismo que «Rodilla con láser». Código nuevo `KL_NEEDLESS_CORRECTION`.
* **Muñeca y Manos Fuera del Haz (`m5_s2`):** cada pregunta del cirujano se responde disparando una proyección y tocando el tornillo (o «nada que señalar»); responder con una vista que no lo muestra es `WM_WRONG_VIEW`. Escafoides con dos perillas. Mini arco cuya imagen muestra los dedos o el guante y suma dosis en un dosímetro de anillo.
* **Escáner de Blindaje (`m2_s2`):** para retirar un delantal hay que tocar la grieta; su posición y si es sutil vienen del banco (`crackX`, `crackY`, `crackAngle`, `subtle`). Vestir a la persona del caso arrastrando prendas, frotar el collar sosteniendo y colocar la tela DRF arrastrando piezas. Código nuevo `SI_PREGNANT_APRON_MISSING`.
* **Arquitecto del Haz (`m3_s1`):** piezas arrastradas al camino del haz (sobra el monitor), tocar la imagen del intensificador entre dos, colimar y medir el trazo sobre la LIH. Se quitó la compensación de altura (la ficha la dejaba fuera) y la descripción del receptor que el caso mostraba; el banco ya no trae `heightOffsetCm` ni `receptorImage`.
* **Maestro de Consola, Estación Cadera, Mortaja, Hombro y Codo, Desafío Espinal:** la imagen solo cambia al disparar (cada disparo cuesta dosis), los rótulos del monitor son neutros, el TAD se mide tocando punta y ápex, los obstáculos del barrido se arrastran, el corte MPR del tornillo cambia con el caso, el calcar y el tornillo del CBCT se señalan tocando, y la lateral de columna es un gesto doble (cabeza sostenida + pedal o barra espaciadora).
* **Pendientes de F5 cerrados:** `Cascaron` ya no intenta abrir escenas antiguas (un paso no registrado muestra un aviso); el menú de desarrollo muestra los 16 juegos en dos columnas; `simulatorCatalog.js` usa `scene: 'Simulador'` en los 15 pasos (suites 19 y 26 actualizadas).
* **Movimiento reducido (pilar 7):** si el navegador del estudiante tiene `prefers-reduced-motion`, `SimulatorView` agrega `motion=reduce` a la URL; `WebLaunchContext.ReducedMotion` apaga partículas, sacudidas, destellos, el rebote del cartel de cierre y el parpadeo del pedal. Hasta el 2026-12-11 se escapaban el destello del borde, el de pantalla completa y el rebote del cartel. La información sigue en texto, color fijo y sonido.
* **Pruebas:** 59/59 EditMode (nuevas: `OrtogonalidadTests`, `MunecaTests`, `EscannerTests` —incluye una que lee el banco real `m2_s2.json`— y `F6LecturaTests`), 74/74 unitarias de Node.
* **CI:** el cambio de título de `m1_s1` en F2 («Protocolo Cero» → «Sala Segura: S.E.R., ALARA y Dispersión») había dejado en rojo las suites 35 (correos de refuerzo) y 40 (avisos), que esperaban el nombre viejo; se actualizaron el 2026-12-10.
* **E2E y rendimiento:** suites 02, 19, 26, 32 y 39 (26 pruebas) en verde contra el build de producción. `npm run profile:webgl` en m1_s1, m4_s2, m5_s2 y m2_s2: ~57 fps y p95 de 18 ms en PC y en el celular emulado (CPU ×6, 4G; el 3D daba 28–39 fps), carga de 1,2–2 s en PC y 11–12,5 s por 4G. Falta medir en teléfonos reales.

### 15.3.11 Las 15 partidas en el navegador con la plataforma (2026-12-11)
Hasta F6, las 15 partidas completas se habían jugado en el editor de Unity; en el navegador solo `m1_s1`, dentro de las suites E2E. Ahora un estudiante nuevo recorre el curso en Chromium con la plataforma real y juega las 15 partidas con puntos dentro del iframe.
* **Script:** [`scripts/jugar-minijuegos.mjs`](scripts/jugar-minijuegos.mjs) (`npm run play:webgl`). Crea un estudiante con `/api/test-reset` (ya con el onboarding hecho) y recorre los 30 pasos en orden:
  * **Videos:** los marca con `POST /api/progress/:step`.
  * **Prácticas:** abre `/course/practice/<paso>`, pulsa «Empezar» (y la confirmación si aparece) y espera la instancia de Unity del iframe. Luego le pide jugar con `SendMessage('PuenteDePruebas', 'Jugar', '')`.
  * **Comprobación:** espera `[Puente] fin` en la consola, toma una captura y lee la respuesta de `POST /api/simulator/attempts/:id/result` (nivel y puntos). Después finaliza el paso.
  * **Salida:** `test-results/jugar-minijuegos/` (`resultado.json` y una captura por paso) y una tabla en Markdown en la consola. Sale con código 1 si alguna partida falla.
  * **Avisos y errores de Unity (desde el 2026-12-12):** junta lo que el build imprime con `console.warn` y `console.error` desde `/webgl/`. Una excepción, un shader que no carga o un carácter que falta en la fuente no cortan la partida, y antes nadie los leía. De cada uno guarda la primera línea, sin la pila de llamadas. La tabla suma la columna «Avisos de Unity» y, al final, lista cada aviso distinto con los pasos donde salió.
    * **La corrida falla** si aparece uno que no esté en `AVISOS_CONOCIDOS`, al principio del script. Cada aviso conocido lleva su motivo.
    * **Único aviso conocido:** «GPU stall due to ReadPixels» (y su repetición «this message will no longer repeat»). Lo escribe Chromium sin pantalla (*headless*), no el juego: sale también con el build de producción, que no llama a `readPixels`; se comprobó envolviendo las funciones de WebGL de la página.
    * Hasta el 2026-12-12 también lo era el de URP que pedía el atlas de *cookies* de luces en `GrayscaleHigh`. Dejó de salir al apagar las *cookies* en el nivel de calidad «Mobile» (sección 15.3.17).
    * **Tope de 256 mensajes:** Chromium escribe como máximo 256 avisos de WebGL por contexto. Después escribe «WebGL: too many errors, no more errors will be reported to the console for this context.» y calla el resto, también los errores reales. Un aviso que se repite en cada cuadro no se suma a la lista: se quita en el origen. Así se hizo con las capturas del Profiler (sección 15.3.15).
* **Requisitos:** un build de **desarrollo** (menú **CArm → Build WebGL de desarrollo (Profiler)**, que sale en `Simulador_ArcoEnC_M01/Builds/WebGL-Dev`): solo ese build trae el puente y expone `window.__carmUnity`. El de producción no se puede automatizar.
* **Todo en un comando (desde el 2026-12-11):**

  ```powershell
  npm run play:webgl -- --start-servers --webgl ../Simulador_ArcoEnC_M01/Builds/WebGL-Dev
  ```

  * `--webgl <carpeta>`: copia el build a `client/public/webgl` y, al terminar, deja el que había. Mientras tanto, el build anterior queda en una carpeta temporal del sistema (el script dice cuál).
  * `--start-servers`: levanta el backend y el frontend de Next en los puertos 5100 y 3100 (`--api-port`, `--web-port`). El backend usa una base SQLite vacía y temporal (`SQLITE_PATH`), así que el estudiante de prueba no queda en la base de desarrollo. Si un puerto está ocupado, se detiene antes de empezar.
  * Al terminar, o con un error o Ctrl+C, cierra los servidores, borra la base temporal y repone el build.
* **Con servidores propios:** sin `--start-servers`, usa un backend con `ENABLE_TEST_ENDPOINTS=1` y un frontend ya corriendo, en `E2E_API_ORIGIN` / `E2E_WEB_ORIGIN` (por defecto 5000 y 3000). El build de desarrollo tiene que estar en `client/public/webgl`, o se pasa con `--webgl`.
* **Otras opciones:** `--steps m1_s1,m4_s2` (los pasos anteriores se cierran con una partida abandonada), `--out <carpeta>` y `--headed`. Secreto en `TEST_RESET_SECRET`.
* **En un teléfono (`--celular`, desde el 2026-12-13):** juega en un teléfono horizontal de 844×390 con pantalla táctil, el perfil `celular` de `npm run profile:webgl` (sin la CPU lenta ni la red 4G). Toca «Seguir en este equipo» en el aviso de pantalla chica y falla si Unity no recibe `layout=compact`: lo comprueba en la línea `[WebLaunch]` de la consola. Juega en «Pantalla completa», como la plataforma le pide a quien usa un celular, y anota en cada paso el tamaño del iframe en la página y en pantalla completa: es el del lienzo de Unity, y de él depende cuántos px mide cada control. Guarda en `test-results/jugar-minijuegos-celular/` (sección 15.3.25).
* **El puente (`Assets/Simulador/Nucleo/PuenteDePruebas.cs`):**
  * **Solo en desarrollo:** `Cascaron` lo crea únicamente en el editor o en un *Development Build* (`Debug.isDebugBuild`). El build de producción compila la clase, pero nunca la crea. La plantilla `CArmEmbed` expone `window.__carmUnity` solo con `DEVELOPMENT_PLAYER`.
  * **Qué hace:** pulsa los modales de la Dra. Nova. En cada caso sin resolver llama a `IJugableEnPruebas.JugarCaso` del juego, que juega como un experto con los controles del propio juego: perillas, pedal, toques en el monitor, fichas, piezas arrastradas, botones sostenidos y dictado. Son los mismos eventos que dispara un jugador, sin atajos al puntaje.
  * **Límites:** hasta 3 intentos por caso y 600 s por partida. Escribe `[Puente] …` en la consola.
  * **Simulación de gestos en el Kit:** `Perilla.SimularValor`, `PedalDeExposicion.SimularPresionar/SimularSoltar`, `MonitorFluoroscopico.SimularToque`, `Ficha.SimularArrastre`, `TarjetaNova.SimularBotonModal` y `DictadoOrdenes.SimularDictado`.
* **Resultado (2026-12-11):** las 15 partidas llegaron a la API con nivel *perfect* (+10 Puntos de Reserva cada una) y los 15 pasos quedaron finalizados. Las 15 duraron 475 s en total, con la carga del build incluida. El estudiante terminó con 300 puntos (150 iniciales de `/api/test-reset` + 15 × 10).

| Paso | Juego | Casos sorteados | Puntaje | Errores | Disparos | Nivel |
| :--- | :--- | :--- | ---: | ---: | ---: | :--- |
| `m1_s1` | Sala Segura | c1, c5, c2 | 100 | 0 | 3 | perfect |
| `m1_s2` | Control del Haz | c5, c3, c4 | 97 | 0 | 3 | perfect |
| `m1_s3` | Comando Isocentro | iso_b, ang_b, obl_a | 100 | 0 | 3 | perfect |
| `m2_s1` | Centinela Dosimétrico | c2, c6, c1 | 100 | 0 | 17 | perfect |
| `m2_s2` | Escáner de Blindaje | c3, c5, c1 | 100 | 0 | 12 | perfect |
| `m2_s3` | Zona Segura 5-P | c6, c3, c5 | 86 | 0 | 3 | perfect |
| `m3_s1` | Arquitecto del Haz | c1, c3, c6 | 100 | 0 | 3 | perfect |
| `m3_s2` | Maestro de Consola | c4, c2, c1 | 100 | 0 | 3 | perfect |
| `m3_s3` | Navegador del Arco | c5, c3, c4 | 100 | 0 | 6 | perfect |
| `m4_s1` | Estación Cadera | c3, c6, c4 | 100 | 0 | 3 | perfect |
| `m4_s2` | Ortogonalidad y Láser | c4, c2, c1 | 100 | 0 | 12 | perfect |
| `m4_s3` | Mortaja y Barrido 3D | c1, c6, c4 | 100 | 0 | 6 | perfect |
| `m5_s1` | Hombro y Codo | c2, c5, c1 | 100 | 0 | 9 | perfect |
| `m5_s2` | Muñeca y Manos Fuera del Haz | c4, c2, c6 | 100 | 0 | 12 | perfect |
| `m5_s3` | Desafío Espinal | c5, c4, c2 | 100 | 0 | 6 | perfect |

* **Segunda corrida (2026-12-11, después de la segunda auditoría, ya con `--start-servers` y `--webgl`):** otra vez las 15 *perfect*, +10 cada una y los 15 pasos finalizados, en 488 s. Al terminar, `client/public/webgl` volvió a tener el build de producción y los puertos 5100 y 3100 quedaron libres.
* **Lo que no cubre:**
  * **Un jugador experto, no uno real:** comprueba que cada juego se puede ganar con sus controles y que el resultado viaja hasta la API. Los errores, el tutor al tercer error y las partidas abandonadas los cubren las pruebas de EditMode y las suites E2E.
  * **No reemplaza la medición en teléfonos reales.**

### 15.3.12 Deuda técnica del simulador (2026-12-11)
Revisión del proyecto Unity después de F6: código que nada usaba y un puente que todavía hablaba SCORM.
* **Puente con la plataforma:** `ScormBridge` pasa a ser `PuentePlataforma` (`Plataforma/Web/PuentePlataforma.cs`) y el jslib, `ArcoEnC_Plataforma.jslib`.
  * **SCORM retirado:** el camino SCORM 2004 solo se inicializaba (`SCORM_Initialize`) y nunca reportó puntaje ni interacciones a un LMS. Con él se fueron `IScormService`, `SessionData` y `MinigameResult`.
  * **`ErrorEntry`,** que sí viaja en `phase-result`, quedó solo en `Plataforma/Comun/ErrorEntry.cs`.
  * **El contrato no cambia:** son los mismos mensajes y campos. Solo cambia el nombre del objeto que recibe `SendMessage` dentro del build: `HOST_OBJECT` de la plantilla `CArmEmbed` es ahora `"PuentePlataforma"`. La plantilla y el C# salen en el mismo build, así que un build nuevo trae los dos.
* **Código sin uso, borrado:**
  * `AudioSFXManager` (395 líneas): ninguna escena lo creaba, así que sus dos llamadas en `HudJuice` nunca sonaban. El sonido es de `Kit/AudioSimulador`.
  * En `CyanNeonUiFactory`, los ayudantes del HUD 3D: deslizadores, casillas, filas, desplazamiento, `CreateText` y tres colores.
  * Siete miembros sueltos del Kit y de la lógica: `Cierre.Ocultar`, `SalaVista.OcultarDispersion`, `TarjetaNova.CerrarModal`, `CentinelaDosimetrico.SegundosDeHaz`, `FisicaDeDosis.DosisDeExposicion`, `MaestroDeConsola.BajaDosis` y `NavegadorDelArco.AnguloSeguroObjetivo`.
* **Paquete:** se quitó `com.unity.collab-proxy` (Unity Version Control; el repositorio usa git).
* **Pantalla de cierre (`Kit/Cierre`):**
  * **Problema:** en el iframe de la plataforma, el encabezado «INTENTOS FALLIDOS» se partía en dos líneas y la dosis con su referencia pisaba la última columna.
  * **Arreglo:** las columnas van en 0, 44, 58 y 90 %, con el encabezado «FALLOS». La marca de tutor va junto al nombre del caso, que se recorta a 38 caracteres sin dejar una coma antes de «…».
* **Suite 19:**
  * La prueba del build real esperaba el mensaje `[SCORM] Sin LMS SCORM`, que ya no existe. Ahora espera `[CaseSession] Casos recibidos para el intento …`, que prueba el camino página → plantilla → `PuentePlataforma` → `CaseSession`.
  * Solo se salta si falta el build entero (`Build/*.loader.js`). Antes bastaba `index.html`, y un `index.html` suelto de un build anterior la hacía fallar.
* **Documentación:** las secciones de la parte 6 («Detalle de Errores», «Casos Clínicos», «Interfaz del Simulador») describían el HUD y los minijuegos anteriores; ahora describen el simulador nuevo. La tabla de códigos de error se cambió por un enlace a `docs/rediseno_minijuegos.md`, y la prueba unitaria `tests/unit/codigos-de-error.test.js` exige que los 68 códigos de Unity y los del documento coincidan.
* **Verificación:**
  * Compila sin errores ni avisos y pasan las 59 pruebas de EditMode.
  * **En el editor:** el jugador experto jugó enteros Maestro de Consola, Centinela Dosimétrico y Estación Cadera. El puente responde al acuse (`phase-ack`) e ignora los mensajes de otro origen.
  * **En el navegador, con un build de desarrollo:** las 15 partidas otra vez (`npm run play:webgl`), todas *perfect*, con +10 y el paso finalizado. La pantalla de cierre muestra «Resultado registrado (partida perfecta)», un texto que solo llega a través de `PuentePlataforma`. Esa corrida fue antes del arreglo de la pantalla de cierre, que se verificó en el editor.
  * **Suite 19 con el build presente:** 11/11.

### 15.3.13 Segunda auditoría de los minijuegos y limpieza (2026-12-11)
Se compararon los 15 juegos con los dos documentos que iniciaron el rediseño: [`docs/auditoria_game_feel_minijuegos.md`](docs/auditoria_game_feel_minijuegos.md) y las fichas de [`docs/rediseno_minijuegos.md`](docs/rediseno_minijuegos.md). El detalle punto por punto está en la sección 10 de este último.
* **Corregido en los juegos:**
  * **Pistas que delataban la respuesta (pilar 4):**
    * La lista 5-P de Zona Segura se marcaba sola.
    * En Sala Segura, la prenda que faltaba salía en ámbar.
    * Maestro de Consola decía «RETIRAR SEPARADOR».
    * En Navegador, los botones de freno traían el eje que liberan.
    * El monitor de Comando decía «CENTRADA» o «DESCENTRADA».
    * Los avisos de toque de Hombro y Muñeca delataban el hallazgo.
  * **Arquitecto del Haz:** el trazo de la etapa 3 cambia con el caso y se ve como un hueco entre fragmentos. Hay que tocar sus dos bordes.
  * **Dosis a la vista y al oído:** la barra superior de los 15 muestra «Tu dosis: 2,4 µSv · 3 disparos», y los disparos de un toque suenan con un pitido corto.
  * **Movimiento reducido:** el destello del borde, el de pantalla completa y el rebote del cartel de cierre ahora lo respetan.
  * **Dictado:** sin el código interno «(K4)» en el título. Las flechas son ◄ ►, porque ◀ ▶ no están en LiberationSans y salían como cuadros.
  * **Maestro de Consola:** la marca del equipo sale como «GE OEC», no como la clave del banco («GE_OEC»).
* **Borrado:**
  * **Unity:** el juego de prueba `Juegos/Dev`, las acciones de entrada sin uso (`InputSystem_Actions`), dos entradas colgantes de `EditorBuildSettings`, la configuración del AI Assistant (sin el paquete) y el paquete `com.unity.2d.sprite`.
  * **ArcoC:** 4 scripts de Python de un solo uso y 3 imágenes del módulo 3 que solo usaba uno de ellos. También `server/scripts/check_db.js`, `reset_onboarding.js`, `public/styles/main.css`, las 18 capturas de `public/screenshots/` y la copia de `public/` en `Dockerfile.backend`.
  * Los scripts de Python tenían rutas de otra máquina y el contenido anterior a las cifras corregidas: ejecutarlos habría revertido las lecturas.
* **Unity 6.6:** `Log.Info` y `Log.Warn` usan `UNITY_INCLUDE_INSTRUMENTATION` en lugar de `DEVELOPMENT_BUILD`, que está obsoleto. El builder guarda los ajustes que restaura («Contenido Multimedia y Build WebGL del Simulador»: «Mensajes de diagnóstico» y «Ajustes temporales»).
* **Verificación:**
  * Compila sin errores ni avisos y pasan las 59 pruebas de EditMode.
  * **En el editor, con la CLI de Unity:**
    * El jugador experto jugó enteros Arquitecto, Navegador, Muñeca y Comando: 100 puntos cada uno.
    * Zona Segura con el tutor provocado: la lista va sin marcas y las muestra desde el tercer error.
    * La medición del trazo rechaza el toque al centro y el borde repetido.
  * **Build WebGL de desarrollo:** trae el texto del `Log.Warn`; el de producción, no. Así se comprobó la variante Instrumented.
  * **Build WebGL de producción:** 8,1 MB en `Build/`, ya con el arreglo de Maestro. A mitad del build `ProjectSettings.asset` cambia; al terminar queda igual que en git, porque el builder restaura y guarda sus ajustes.
  * `npm run lint` sin errores y 78/78 pruebas unitarias.
  * **E2E con el build de producción:** 238 de 239. La que falló era de la suite 53 (resumen diario), no del simulador. Eligió al azar un día ya usado: la base de desarrollo guarda los días de las corridas anteriores (54) y el rango era de 3000 días. Ahora va de 2100 a 9999 (unos 2,8 millones de días), y la suite 53 pasó 4/4.
* **Pendiente:** son decisiones de diseño o de contenido; ver la sección 10.5 de `docs/rediseno_minijuegos.md`. La etapa F7, en la sección 11 de ese documento (2026-12-12), las ordena: qué hay que decidir antes, con opciones y una recomendación, qué se puede hacer sin esperar y qué depende de personas de fuera del desarrollo.

### 15.3.14 Memoria por cuadro y build de producción optimizado (2026-12-11)
Cada asignación de memoria administrada acerca la próxima recolección de basura, que en el navegador detiene el juego unos milisegundos. Se midió qué pide cada juego mientras se juega, y se ajustó el build de producción.
* **Cómo se mide:** [`Simulador_ArcoEnC_M01/Herramientas/medir-memoria/medir-memoria.sh`](../Simulador_ArcoEnC_M01/Herramientas/medir-memoria/medir-memoria.sh) `<carpeta> [pasos]`, en Git Bash y con el editor abierto (unos 15 minutos para los 15 juegos).
  * **Qué hace:** entra a Play, lanza cada paso desde el menú de pruebas y lo hace jugar por `PuenteDePruebas`. Mientras tanto, el Profiler graba cada `GC.Alloc` del hilo principal con su pila de llamadas (`ProfilerDriver.memoryRecordMode = GCAlloc`).
  * **Qué escribe:** `<carpeta>/<paso>.txt`. Agrupa por el método que pide la memoria y los dos primeros métodos del juego que lo llaman, e ignora lo que pide el propio puente. Una pila que aparece en casi todos los cuadros es código que asigna en cada cuadro.
  * **Alcance:** es el editor (Mono, unos 200 fps), no el teléfono. Dice dónde asigna el código, no cuánto tarda la recolección en un equipo concreto.
* **Línea base:** 14 de los 15 juegos pedían memoria solo en eventos: al armar la interfaz, al cambiar de caso, en el puntaje animado y en el reloj (una vez por segundo). Centinela Dosimétrico (`m2_s1`) la pedía en el 84 % de los cuadros, 14,3 MB por partida:
  * Unos 530 bytes por cuadro en su `Update`.
  * Unos 1,75 MB en partículas: hasta 70 objetos nuevos con `Image` en cada ráfaga, destruidos al apagarse.
* **Arreglos:**
  * **Dosímetro (`Kit/Dosimetro.cs`):** con el haz abierto, cada fila rehacía dos textos en cada cuadro. Ahora la barra sigue cada cuadro, y el número se rehace solo si cambia lo que se lee y a lo sumo cada 0,1 s. El último valor se escribe en el cuadro siguiente.
  * **Centinela (`Pintar`, en cada cuadro):** el modo, el reloj (una vez por segundo) y la tarea del ayudante se reescriben solo cuando cambian, y el texto del botón de modo ya no se busca con `GetComponentInChildren`. La lambda del mapa salió a `PintarMapa()`: C# creaba su captura al entrar a `Pintar()` aunque el mapa no cambiara, 24 bytes por cuadro (lo mostró la pila de llamadas). Un caso nuevo invalida el texto de la tarea, porque trae otras tareas con los mismos índices.
  * **Sala vista desde arriba (`Kit/SalaVista.cs`):**
    * El arco y el círculo de alcance se repintan solo si cambian, sin crear un arreglo para el orden de dibujo y sin `GetComponent`.
    * Las partículas se apagan y se reutilizan. A lo sumo hay unas 280 a la vez.
  * **Sala Segura, Control del Haz y Zona Segura:** la cuenta del aviso y el calor del ánodo se reescriben cuando cambia el número. Zona Segura repintaba toda la sala en cada cuadro del último 5 % de cada segundo de la cuenta. Ahora lo hace una vez por segundo; en el editor la cuenta pasó de 6 a 5 s en exactamente 1,00 s.
  * **`SalaComun.TasaCaliente`:** creaba un `ArcoEnSala` en cada lectura (cada repintado del mapa y cada ráfaga) para un valor constante. Ahora se calcula una vez.
* **Resultado (editor, partidas completas jugadas por el puente):**

  | Juego | Antes | Después |
  | :--- | :--- | :--- |
  | Centinela Dosimétrico (`m2_s1`) | 14,3 MB por partida, con el motor; asignaciones en el 84 % de los cuadros | 2,4 MB con el motor. Las del juego, en el 3,7 % de los cuadros: unos 310 KB en 100 s de partida |
  | Sala Segura (`m1_s1`) | textos del aviso en cada cuadro de la cuenta | 3,6 % de los cuadros, todos de eventos |
  | Control del Haz (`m1_s2`) | texto del ánodo en cada cuadro con el pedal | 4,1 %; el ánodo solo cuando cambia el porcentaje |
  | Zona Segura (`m2_s3`) | sala completa varias veces por segundo durante la cuenta | 3,1 %; una vez por segundo |

  * **Lo que queda es a propósito y tiene tope** (en Centinela, por cuadros con asignación):
    * El número del dosímetro: hasta 10 veces por segundo por fila (432 cuadros).
    * La dosis de la barra superior: hasta 4 veces por segundo (183).
    * El reloj: una vez por segundo (122).
    * El puntaje animado: cuando cambia el número.
  * **Los otros 11 juegos** no cambiaron: solo asignaban en eventos.
  * **Pruebas:** compila sin errores ni avisos y pasan las 59 pruebas de EditMode.
* **Build de producción más chico:**
  * **Optimización del código:** `ArcoCWebGLBuilder` compila producción con el compilador de C++ en *Master* y Emscripten en *Disk Size with LTO*, que es lo que la documentación de Unity recomienda para publicar. Antes salía con *Release* y *Build Times*. *Build Times* es el valor por máquina guardado en `Library/`: compila rápido pero deja más código. Al terminar, los dos ajustes vuelven a su valor. El build de desarrollo sigue con los de la máquina, para compilar rápido. Si una versión de Unity no tiene ese ajuste o ese valor, el builder avisa y sigue con el que haya. El primer build de producción con estos ajustes tardó 6,8 minutos; los siguientes, entre 0,7 y 4, porque reutilizan lo ya compilado.
  * **Sin el splash de Unity** (`PlayerSettings.SplashScreen.show` y `showUnityLogo` en falso): el logo era el recurso más grande del `.data`, 2,7 MB sin comprimir, y seguía empaquetado mientras `showUnityLogo` quedara activo. Desde Unity 6 el splash es opcional en todos los planes. Con la licencia Personal de este equipo, el editor mantiene los dos ajustes y el informe del build ya no trae el logo.
  * **Escena sin cielo:** la cámara borra con color sólido y todo se dibuja con uGUI, sin luces. Aun así, `Simulador.unity` tenía el skybox por defecto, tomaba de él los reflejos y usaba los datos de iluminación de fábrica de Unity. Eso metía en el build un cubemap de 512 KB, su material y su shader. Ahora la escena no tiene skybox ni datos de iluminación, y el reflejo por defecto es *Custom* sin textura.
  * **Cómo se vio qué pesa:** con el informe del último build (`Library/LastBuild.buildreport`), sumando el tamaño empaquetado por recurso de origen. Lo empaquetado en el `.data`, sin comprimir, bajó de unos 5,6 a 2,3 MB. Lo que queda es sobre todo la fuente: el atlas de LiberationSans SDF (1 MB, 1024×1024) y el TTF (344 KB). El TTF lo usa la fuente de respaldo dinámica para los caracteres que no están en el atlas, como «→», «≥», «−» o «●». También quedan los shaders y texturas que URP incluye siempre, unos 0,7 MB.
  * **Lo que descarga el navegador** (`Build/`, con Brotli):

    | Archivo | Antes | Master + LTO | Final |
    | :--- | ---: | ---: | ---: |
    | `.wasm.unityweb` | 5.793 KB | 5.246 KB | 5.244 KB |
    | `.data.unityweb` | 2.327 KB | 2.327 KB | 2.188 KB |
    | `.framework.js.unityweb` | 65 KB | 64 KB | 64 KB |
    | `.loader.js` | 116 KB | 116 KB | 116 KB |
    | **Total** | **8.301 KB** | **7.754 KB** | **7.613 KB (−8,3 %)** |

    El cielo restó 92 KB comprimidos y el logo 49 KB: los dos se comprimen muy bien. La mayor parte del ahorro vino del `.wasm` (−9,5 %). En memoria la diferencia es mayor: 3,3 MB menos de datos que el navegador descomprime y Unity carga al arrancar.
* **Perfil en el navegador** (`npm run profile:webgl -- --start-servers --webgl <build> --profiles pc,celular --steps m1_s1,m2_s1,m3_s1 --shots <carpeta>`), con los tres builds de la tabla anterior:

  | Build | Carga en PC | Carga en celular (CPU ×6, 4G) | FPS | p95 | Heap JS |
  | :--- | ---: | ---: | ---: | ---: | ---: |
  | Antes | 1,3–1,9 s | 10,7–11,5 s (11,1 de promedio) | 56,5–56,9 | 18,2–18,4 ms | 50–61 MB |
  | Master + LTO | 1,4–1,7 s | 10,7–11,8 s (11,1) | 56,5–56,8 | 18,3–18,5 ms | 45–59 MB |
  | Final | 1,3–1,8 s | 10,1–11,6 s (10,8) | 56,5–56,9 | 18,2–18,5 ms | 45–48 MB |

  * **El logo tapaba el juego:** «Carga» va del clic en «Iniciar» al mensaje `ready`. En el build anterior, el simulador siguió mostrando el logo de Unity unos 2 s después de `ready`: la plataforma ya decía «Simulador listo» y el estudiante seguía viendo el logo. Se midió en PC con capturas del simulador cada 0,1 s, buscando el color de fondo del splash: el último cuadro con el logo fue a +1,96 s, y a +2,32 s el juego aparecía, todavía atenuado. En el build final, el juego se ve desde `ready`.
  * **Carga en el celular:** bajó de 11,1 a 10,8 s de promedio. Los 688 KB menos son unos 0,6 s a 9 Mbit/s, pero entre una fase y otra la carga varía hasta 1 s, más que la diferencia. En PC no cambia.
  * **Cuadros:** iguales en los tres builds, al ritmo de la pantalla y sin tareas largas. El perfil mide la pantalla de inicio de cada juego, sin jugarlo: no ve la memoria que se dejó de pedir durante la partida (eso lo mide `medir-memoria`). Además, el freno de CPU ×6 no frena la GPU, así que el efecto en un teléfono real sigue sin medir.
  * **Heap de JavaScript:** bajó unos 5 MB con Master + LTO en `m1_s1` y `m2_s1` (de 50–52 a 45–47 MB). Es una lectura puntual: depende de cuándo recolecta el navegador.
* **Verificación final (2026-12-11 y 12):** con el código final, el build de desarrollo compiló en 3,2 minutos y `npm run play:webgl -- --start-servers --webgl ../Simulador_ArcoEnC_M01/Builds/WebGL-Dev` jugó las 15 fases, todas *perfect* con +10. Pasan `npm run lint`, las 78 pruebas unitarias, las 59 de EditMode y el E2E completo con el build de producción: 239/239 en PostgreSQL (`npm run test:pg`) y 239/239 en una base SQLite temporal, sembrada como la de PostgreSQL.

### 15.3.15 Más pruebas: caracteres sin glifo, avisos de Unity, SQLite temporal y CPU por cuadro (2026-12-12)
Cuatro fallas que ninguna prueba veía. Las tres últimas se explican donde se usan. La columna de avisos encontró enseguida una quinta, en el build de desarrollo: las capturas del Profiler (al final).
* **Caracteres sin glifo ([`Pruebas/FuenteTests.cs`](../Simulador_ArcoEnC_M01/Assets/Simulador/Pruebas/FuenteTests.cs), EditMode):** si la fuente no tiene un carácter, TextMeshPro dibuja un cuadro vacío y nada avisa. Ya pasó dos veces: ●, ✓ y ≥ en el build web (2026-12-02) y ◀ ▶ en el dictado (2026-12-11).
  * **Qué mira:** los caracteres no ASCII de las cadenas del código de los juegos (`Assets/Simulador` y `Assets/Plataforma`, sin `Editor/` ni `Pruebas/`) y de los bancos de casos del servidor (`ArcoC/server/config/simulatorCases/*.json`), que llegan al juego como texto. Los comentarios no cuentan. Las secuencias `\u` de C# y de JSON se convierten antes de mirar.
  * **Dónde los busca:** como TMP, en la fuente por defecto (`TMP_Settings.defaultFontAsset`): su atlas, el TTF de origen si la fuente es dinámica, sus respaldos y los respaldos globales.
  * **Si falla:** nombra cada carácter, con su código y el primer archivo donde aparece. También falla si junta menos de 20, porque entonces cambiaron las carpetas y la prueba ya no mira nada. En el proyecto de Unity suelto, sin el monorrepo, revisa solo el código.
  * **Comprobación negativa:** con un carácter que la fuente no tiene, puesto a propósito en una cadena, la prueba falló y lo nombró. Sin él, volvió a pasar.
  * Son 2 pruebas: la de los glifos y otra del lector de cadenas (comentarios, escapes, cadenas literales e interpolación). EditMode pasa de 59 a 61. El ensamblado de pruebas ahora referencia `Unity.TextMeshPro`.
* **Avisos y errores de Unity en `npm run play:webgl`:** sección 15.3.11.
* **`npm run test:sqlite`:** sección 13, «Pruebas sobre un SQLite temporal». Corrige lo que decía la sección 16.2: en otros puertos, la suite seguía usando la base de desarrollo.
* **Partida en curso y CPU de Unity en `npm run profile:webgl` (`--jugar`):** sección 12, «Perfil de rendimiento en el navegador».
* **Capturas del Profiler en el build de desarrollo:** la primera corrida con la columna de avisos falló en las 15 fases. Traía un aviso nuevo de WebGL, «READ-usage buffer was written, then fenced, but written again before being read back», hasta 257 veces por fase. En `m2_s1` llenó el tope de Chromium (sección 15.3.11) y desde ahí la consola quedó muda.
  * **De dónde salía:** se envolvieron las funciones de WebGL de la página para contar las lecturas y guardar su pila. Venían de `profiling::Profiler::RequestScreenshotAsync`. El build de desarrollo se compila con `BuildOptions.ConnectWithProfiler` y el reproductor captura la pantalla cada 15 cuadros aunque no haya un editor conectado. Cada captura lee el cuadro completo de la GPU (`readPixels` a un búfer, *fence* y lectura). El de producción no lee nada.
  * **Arreglo:** `PuenteDePruebas.SinCapturasDelProfiler` llama a `Profiler.SetScreenshotCaptureFrameInterval(int.MaxValue)` antes de cargar la escena (`RuntimeInitializeOnLoadMethod`, `BeforeSceneLoad`). Solo corre en el build de desarrollo; en el editor no hace nada. Con un Profiler conectado, el ajuste del editor «Override default screenshot frame interval» (Preferences → Analysis → Profiler) vuelve a fijar el intervalo: quien perfile sigue teniendo capturas si las pide.
  * **Comprobado:** en 20 s con el juego abierto en el navegador, el build anterior hizo 17 lecturas y el nuevo 1, la del primer cuadro, que el Profiler toma antes de que corra el código del juego. `npm run play:webgl` con el build nuevo: 15/15 *perfect* con +10, solo avisos conocidos y código de salida 0.
  * **Lo que costaban:** dos builds de desarrollo iguales salvo por este arreglo, medidos con `profile:webgl --jugar` alternados en dos rondas (`m1_s1`, `m2_s1` y `m2_s2`; PC y celular emulado). Con las capturas, la CPU de Unity por cuadro fue mayor en las 6 combinaciones: 0,8–1,3 ms más en el celular (7–10 %), con un p95 2,4–3,7 ms más alto; en PC, hasta 0,4 ms. Las cifras de `--jugar` tomadas antes de este arreglo salen infladas en esa medida; para comparar, hay que volver a medir los dos builds.
* **Verificación (2026-12-12):** pasan `npm run lint`, las 78 pruebas unitarias, las 61 de EditMode, `npm run play:webgl` con el build de desarrollo nuevo (15/15 *perfect*, código 0) y `npm run test:sqlite` completo, en los puertos 5300/3300 con el build de producción.

### 15.3.16 Lienzos propios para lo que cambia en cada cuadro (2026-12-12)
uGUI rehace la geometría de un lienzo (`Canvas`) completo cuando cambia cualquiera de sus elementos. El simulador dibujaba todo en un solo lienzo, «Lienzo», y varias piezas cambian en casi todos los cuadros. En `m2_s1` (Centinela, con su reloj en marcha), el editor rehízo el lienzo en 17 774 de 18 749 cuadros (95 %).
* **Cambio:** `Ui.LienzoPropio(elemento)` le pone a una pieza su propio lienzo, anidado en el principal, con su `GraphicRaycaster` si no lo tiene. Cuando la pieza cambia, uGUI rehace solo ese lienzo. Lo usan el reloj de Centinela, las filas del dosímetro, las partículas de la sala, el calor del ánodo de Control del Haz, el relleno del botón sostenido y la tarjeta de consecuencia de la Dra. Nova, que rebota al aparecer. `HudJuice` les pone un lienzo sin raycaster a sus partículas y a sus 4 textos flotantes, porque no reciben toques.
* **Toques:** un lienzo anidado con elementos que se tocan necesita su propio `GraphicRaycaster`. Hereda el orden del lienzo raíz y se ordena por su lugar en la jerarquía, así que lo que estaba encima sigue encima. Se comprobó en Play con una sonda que, cada 0,2 s, lanza un rayo al centro de cada elemento que recibe toques y anota qué lo tapa. El botón de cerrar de la tarjeta, dentro de su lienzo, recibió 260 de 260 rayos en 5 fases. Lo demás que quedó tapado lo tapaban el modal o la pantalla de cierre, como antes del cambio.
* **En el editor** (`m2_s1`, ms por cuadro, antes → después): `Canvas.PrepareBatches` 0,150 → 0,092, `Canvas.GeometryJob` 0,309 → 0,100 y `Canvas.SortJob` 0,204 → 0,077. A cambio, `UI.RenderOverlays` subió de 0,239 a 0,404, porque hay más lotes que dibujar. En el editor esos trabajos corren en otros hilos; en WebGL, que no tiene hilos, todo corre en el principal. Por eso la medida que decide es la del navegador.
* **En el navegador:** dos builds de desarrollo iguales salvo por este cambio, medidos con `profile:webgl --jugar` alternados en dos rondas (A, B, A, B). Promedio de las dos corridas:

  | Fase | Perfil | CPU de Unity, prom. (ms) | p95 (ms) | Dibujos por cuadro | Cuadros > 33 ms |
  |---|---|---|---|---|---|
  | `m2_s1` | Celular emulado | 14,0 → 13,3 | 37,6 → 38,6 | 7,9 → 12,3 | 61,7 → 52,0 % |
  | `m1_s1` | Celular emulado | 11,6 → 11,2 | 29,2 → 29,0 | 8,6 → 12,4 | 42,2 → 38,6 % |
  | `m2_s2` | Celular emulado | 9,0 → 8,9 | 21,8 → 21,5 | 2,9 → 4,7 | 20,2 → 19,5 % |
  | Las tres | PC | 1,5–2,0, entre 0,03 y 0,11 menos | sin cambio | +2 a +4 | 0 % |

  * La CPU promedio bajó en las 6 combinaciones. En `m2_s1` del celular, las dos corridas con el cambio quedaron por debajo de las dos sin él (13,2 y 13,4 frente a 13,5 y 14,6). El p95 no cambió.
  * **Lo que cuesta:** de 2 a 4 llamadas de dibujo más por cuadro (+45 a 55 %). Su costo en el hilo principal ya está en la CPU medida. No se midió en el proceso de GPU de un teléfono real: la emulación frena solo el hilo principal.
* **Cuenta atrás del tutor:** el modal del tutor, que aparece al tercer error, armaba en cada cuadro el texto «LEE CON CALMA · N s» durante sus 15 s de lectura: unas 900 cadenas por tutor, aunque el número cambia una vez por segundo. Ahora `TarjetaNova.CuentaAtras` solo arma el texto cuando cambia el número. `medir-memoria` no lo veía porque el `PuenteDePruebas` juega sin errores y nunca abre el tutor. Se comprobó en Play: se lanzó `m1_s1`, se abrió el tutor y se grabó cada `GC.Alloc` con su pila. El botón mostró 15, 14… 1, un número por segundo, y a los 15,07 s «ENTENDIDO, SEGUIR», ya activo. La cuenta atrás pidió memoria en 14 cuadros.
* **Verificación (2026-12-12):** pasan las 61 pruebas de EditMode y `npm run play:webgl` con el build de desarrollo (15/15 *perfect*, solo avisos conocidos, código 0). El build de producción (7,4 MB) pasa las 26 pruebas de las suites del simulador (02, 19, 26, 32 y 39) en un SQLite temporal.

### 15.3.17 URP sin textura intermedia en el nivel «Mobile» (2026-12-12)
WebGL usa el nivel de calidad «Mobile» (`Assets/Settings/Mobile_RPAsset.asset` y `Mobile_Renderer.asset`). La escena solo dibuja interfaz de uGUI en un lienzo *Screen Space - Overlay*: no tiene luces, objetos 3D ni volúmenes, y la cámara solo limpia la pantalla.
* **Qué hacía URP:** con HDR y una escala de render de 0,8, la cámara dibujaba en una textura intermedia HDR (R11G11B10, al 80 % de la resolución, con su búfer de profundidad). En cada cuadro la copiaba a la pantalla con un dibujo de pantalla completa. La interfaz se dibuja después, directo sobre la pantalla, así que esa copia no cambiaba nada de lo que se ve.
* **Cambios** (por la API del editor, con `SerializedObject`; el nivel «PC», que usan el editor y el escritorio, no cambia):
  * `Mobile_RPAsset`: sin HDR y con escala 1. Sin *cookies* de luces: su atlas en `GrayscaleHigh` no existe en WebGL y avisaba en cada carga. Sin *lens flare*, ni de datos ni de pantalla. Volúmenes actualizados solo por código (`VolumeFrameworkUpdateMode` = `ViaScripting`): antes se evaluaban en cada cuadro, y sin postproceso nadie los lee.
  * `Mobile_Renderer`: sin `postProcessData`, así que los shaders de postproceso salen del build. Al guardarlo, URP pasó el asset de la versión 2 a la 3. Eso quita `m_UseNativeRenderPass`, obsoleto desde 6000.5 porque Render Graph ya usa el pase nativo, y copia la máscara de capas opacas («todas») en `m_PrepassLayerMask`. Es lo mismo que URP hacía en memoria al cargarlo.
* **Lo que se dibuja:** se envolvieron las funciones de WebGL en Chromium sin pantalla, con la pantalla de inicio, durante 5 s. Desaparecen la textura de 1092×614 (color y profundidad) y el `drawArrays` de pantalla completa de cada cuadro, y queda un cambio de framebuffer menos por cuadro. Chromium sin pantalla dibuja WebGL por software, con la CPU: ahí el juego pasó de 68–70 a 76–77 cuadros cada 5 s, en tres rondas alternadas.
* **La imagen no cambia:** capturas del simulador al llegar `ready` y un segundo después, en `m1_s1`, `m2_s1` y `m3_s1`, en PC y en el celular emulado. Las 12 son iguales píxel a píxel en la zona del juego. En 4 del celular, la cabecera fija de la plataforma tapaba el borde superior del iframe en una corrida y no en la otra; esa franja quedó fuera de la comparación.
* **Aviso:** ya no sale el de las *cookies*, y se quitó de `AVISOS_CONOCIDOS` (sección 15.3.11).
* **Memoria:** en la plataforma, el canvas mide 738×461 píxeles en PC y 723×440 en el celular emulado (la plataforma limita la densidad de píxeles a 1,5), así que la textura intermedia ocupaba unos 2,3–2,5 MB de memoria de GPU, contando la profundidad.
* **CPU en el navegador:** dos builds de desarrollo iguales salvo por este cambio, medidos con `profile:webgl --jugar` en tres rondas alternadas, la tercera en orden inverso. Promedio de las tres corridas:

  | Fase | Perfil | CPU de Unity, prom. (ms) | p95 (ms) | Dibujos por cuadro | Cuadros > 33 ms |
  |---|---|---|---|---|---|
  | `m1_s1` | Celular emulado | 11,3 → 10,5 | 30,7 → 27,7 | 12,4 → 12,1 | 42,9 → 35,1 % |
  | `m2_s1` | Celular emulado | 14,0 → 13,4 | 39,9 → 39,5 | 12,4 → 11,8 | 67,2 → 57,0 % |
  | `m2_s2` | Celular emulado | 8,9 → 8,6 | 21,6 → 21,6 | 4,7 → 4,2 | 20,5 → 19,5 % |
  | Las tres | PC | 1,7–2,0, entre 0,04 y 0,09 menos | hasta 0,2 menos | 0,5 a 0,8 menos | 0–0,2 % |

  * La CPU promedio bajó en las 6 combinaciones: 3–7 % en el celular emulado, 2–5 % en PC.
  * El máximo por cuadro varía mucho entre corridas: en el celular fue de 69 a 264 ms en las corridas de esta sección y de la 15.3.16. Pero en `m2_s1` el build nuevo tuvo el peor máximo en las tres rondas (113–143 ms, contra 95–108 ms). El perfil de CPU mostró que ese cuadro es la creación de las partículas de la primera tanda, con el mismo código en los dos builds, y que la diferencia entre ellos era ruido (sección 15.3.18).
  * **No medido:** la GPU de un teléfono real, donde se ahorra la copia de cada cuadro. La emulación frena solo la CPU.
* **Build de producción:** 7 795 209 → 7 681 272 bytes (−111 KB, −1,5 %). Todo sale del `.data` (2 185 → 2 074 KB), sin los shaders de postproceso ni de *lens flare*. El `.wasm` queda idéntico, con el mismo hash.
* **Verificación (2026-12-12):** `npm run play:webgl` con el build de desarrollo: 15/15 *perfect* y código 0; 14 fases sin ningún aviso y `m1_s1` solo con el de Chromium sin pantalla. El build de producción pasa las 26 pruebas de las suites del simulador (02, 19, 26, 32 y 39) en un SQLite temporal. Pasan las 61 pruebas de EditMode.

### 15.3.18 Partículas de la sala creadas antes del primer disparo (2026-12-12)
La sección 15.3.17 dejó una duda abierta. En `m2_s1` (Centinela Dosimétrico), con el celular emulado, el build con el URP recortado tuvo el peor máximo por cuadro en las tres rondas. El perfil de CPU del navegador (`profile:webgl --cpuprofile`, sección 12) mostró de dónde salen esos cuadros.
* **El pico era real y no venía de URP.** El cuadro más largo, de 116 ms, era el de la primera tanda de partículas. `SalaVista.CrearParticula` tomó 42 ms de ese cuadro para crear unos 54 objetos con `new GameObject` y `AddComponent`. Las dos tandas siguientes dieron cuadros de 90 y 58 ms. Los dos builds de la sección 15.3.17 tienen este código igual.
* **La diferencia entre esos builds era ruido.** El mismo build con el URP recortado tuvo un máximo de 113–143 ms en las rondas de la sección 15.3.17 y de 94–95 ms en las de esta.
* **Qué pasaba:**
  * `SalaVista` ya reusaba las partículas, pero no tenía ninguna creada al empezar.
  * Centinela emite una tanda de unas 54 partículas cada 0,35 s mientras hay haz, y cada partícula vive hasta 1,3 s. Por eso cada una de las primeras tandas creaba todas sus partículas en un solo cuadro.
  * Sala Segura (`m1_s1`) y Zona Segura (`m2_s3`) creaban hasta 70 en el primer disparo.
  * El desvanecido cambiaba `Image.color` en cada cuadro, y eso rehace la malla de cada partícula viva.
  * Para ocultar o mostrar una partícula se apagaba o se prendía su `Image`, y eso obliga a reconstruir su diseño y su malla.
* **Cambio (`Kit/SalaVista.cs`):**
  * `PrepararParticulas(n)` deja n partículas creadas antes del primer disparo, 6 por cuadro.
    * Centinela pide 216: las de cuatro tandas de intensidad 0,7, que pueden estar vivas a la vez.
    * Sala Segura y Zona Segura piden 70, una tanda.
    * Navegador del Arco y Estación Cadera no emiten partículas y no piden ninguna.
    * Si un disparo necesita más de las que hay, crea las que faltan en ese momento, como antes.
    * Con movimiento reducido no se crea ninguna.
  * Una partícula oculta tiene `CanvasRenderer.cull` en `true` y la `Image` sigue prendida. Se desvanece con `CanvasRenderer.SetAlpha`, que no rehace la malla.
* **En el editor:** una sonda leyó el estado de las partículas cada 0,5 s mientras el puente de pruebas jugaba las tres fases.
  * Las partículas pedidas estaban listas a los 0,5 s en Centinela y a los 0,1 s en las otras dos.
  * El primer disparo llegó entre los 2,1 y los 3,5 s.
  * No hubo que crear ninguna durante el juego.
  * Ninguna partícula oculta quedó visible.
* **En el navegador:** dos builds de desarrollo, iguales salvo por este cambio, medidos con `profile:webgl --jugar` en el celular emulado, en dos rondas alternadas. Cada celda muestra las dos rondas, antes → después.

  | Fase | Máximo por cuadro (ms) | Tareas largas | CPU de Unity, prom. (ms) | p95 (ms) |
  |---|---|---|---|---|
  | `m2_s1` | 94 y 95 → 105 y 76 | 17 y 9 → 5 y 5 | 13,2 y 12,5 → 12,7 y 12,3 | 38,3 y 36,8 → 36,5 y 36,4 |
  | `m1_s1` | 147 y 148 → 115 y 117 | 13 y 15 → 15 y 11 | 11,0 y 10,4 → 10,5 y 10,4 | 27,1 y 25,9 → 26,3 y 26,3 |
  | `m2_s3` | 169 y 147 → 106 y 104 | 12 y 13 → 14 y 11 | 10,0 y 9,9 → 9,9 y 9,8 | 26,3 y 26,2 → 25,9 y 25,7 |

  * El máximo es un solo cuadro y varía entre corridas. En `m2_s1` subió en una ronda y bajó en la otra, pero las tareas largas bajaron en las dos.
  * La CPU promedio bajó en las 6 corridas, entre 0,4 y 4 %.
  * En una tercera corrida con el perfil de CPU, `m2_s1` ya no tuvo cuadros de más de 100 ms (antes tenía 1) y `CrearParticula` no aparece en los cuadros largos.
* **Lo que queda en los cuadros largos** (perfil del build nuevo, celular emulado):
  * Empezar un caso: `JuegoSalaSegura.EmpezarCaso` y `PresentarCaso` de Zona Segura toman 35–38 ms, en cuadros de 108–116 ms con la reconstrucción de la interfaz.
  * Soltar el pedal, que resuelve el disparo: `JuegoSalaSegura.Soltar` y `JuegoZonaSegura.Soltar` toman 23–43 ms, en cuadros de 78–130 ms con la reconstrucción de la interfaz. En el de 130 ms, de Sala Segura, además se compiló un shader que se usaba por primera vez: 25 ms en `getProgramParameter`, más el preprocesado de su código.
  * El fin de la partida: `Cascaron.Finalizar` y el texto de la tarjeta de cierre en TextMeshPro, en cuadros de 83–88 ms.
  * Son cuadros sueltos al cambiar de caso o de fase, no cuadros del juego continuo.
  * En Centinela, los cuadros de 50 a 76 ms suman el `Update` del juego (16–21 ms en esos cuadros), la reconstrucción de los lienzos (14–17 ms) y el dibujo (10–13 ms). En toda la corrida, el `Update` del juego es el 2 % del tiempo. Los lienzos son el 19 % y el dibujo el 30 %.
  * En el build de desarrollo, 10–19 ms de cada uno de esos cuadros son marcas del Profiler de Unity (`_emscripten_get_now` y `now`, sección 12). En producción no están.
* **Verificación (2026-12-12):** pasan las 61 pruebas de EditMode. `npm run play:webgl` con el build de desarrollo dio 15/15 *perfect* y código 0; 14 fases sin ningún aviso y `m1_s1` solo con el aviso conocido de Chromium sin pantalla. El build de producción mide 7 673 778 bytes y pasa las 26 pruebas de las suites del simulador (02, 19, 26, 32 y 39) en un SQLite temporal.


### 15.3.19 Sonido mezclado y chispas sobre el monitor (2026-12-12)
Revisión del sonido y las partículas de los 15 minijuegos, leyendo el código. El sonido se midió con una copia en Python de la síntesis de `AudioSimulador` (pico y RMS en ventanas de 50 ms) y la mezcla nueva con una prueba en Mono contra stubs de `UnityEngine`. **Esa primera parte no se compiló en Unity ni se jugó en el navegador; eso está en «Continuación», al final.**
* **Qué sonaba mal:**
  * **Error doble.** 10 de los 15 juegos llaman a `Ctx.Audio.Error()` y después a `Sesion.AnotarIntentoFallido`, que hace sonar `Error()` otra vez desde `Cascaron`. El mismo sonido dos veces en el mismo cuadro sube 6 dB: el error sonaba más fuerte que en los otros 5 juegos y era el sonido más fuerte del simulador (RMS −12,2 dBFS con el pitido del disparo, frente a −15,6 del acierto con disparo).
  * **Tres sonidos a la vez al resolver un caso.** Los 15 juegos llaman a `Acierto()` justo antes de `Ctx.ResolverCaso()`, que hace sonar `CasoResuelto()`; si el caso se resolvió con un disparo de un toque, también sonaba el pitido del disparo. El ascenso del acierto (880→1320 Hz) y la campana del caso (659 y 988 Hz) se tapaban.
  * **Perilla que zumbaba.** El `Slider` avisa en cada cuadro del arrastre aunque el valor redondeado al paso no cambie, y `Perilla` reenviaba cada aviso. En Control del Haz, que suena con cada cambio de kVp o mA, arrastrar daba un tic por cuadro: 60 por segundo.
  * **Error áspero.** Era una onda cuadrada perfecta (`Mathf.Sign`): saltos de 0,28 entre muestras, 280 veces por segundo.
  * **Pedal pulsado con chasquidos.** Cada pulso se cortaba en seco a los 60 ms: 8 chasquidos por segundo (saltos de 0,2 entre muestras).
* **Cambio (`Kit/AudioSimulador.cs`):** los efectos se piden y suenan al final del cuadro (`LateUpdate`), con estas reglas:
  * Un efecto repetido en menos de 0,12 s suena una vez (el toque, en menos de 45 ms: una perilla arrastrada suena como un trinquete). El disparo nunca se descarta: dos disparos seguidos suenan los dos. Solo lo que va a sonar tapa a otro: un veredicto repetido, que se descarta, no tapa el toque del mismo cuadro.
  * Con la campana del caso, el acierto no suena.
  * Un toque no suena en el mismo cuadro que un veredicto.
  * Un veredicto que llega con el pitido de un disparo suena 0,12 s después: primero el disparo, luego el resultado.
  * El error es una onda cuadrada con solo los armónicos 1, 3, 5 y 7, y cada pulso del pedal entra y sale en 2 ms. Los clics del dosímetro no pasan por la mezcla.
  * Los juegos no cambian: siguen pidiendo los mismos sonidos.
* **Cambio (`Kit/Perilla.cs`):** `AlCambiar` solo avisa cuando el valor redondeado al paso cambia. El primer movimiento después de `Fijar` avisa siempre, aunque caiga en el mismo paso, para que el juego reciba el valor como antes.
* **Cambio (`Plataforma/UI/HudJuice.cs` y `Nucleo/Cascaron.cs`):** `Cascaron` le pasaba a `HudJuice` el área de trabajo entera como monitor, así que las chispas del disparo salían en el centro de la pantalla. Ahora busca el `MonitorFluoroscopico` del juego y se lo pasa con `ApuntarDisparo`; en Sala Segura, Centinela y Zona Segura no hay monitor y no salen chispas. `HudJuice.Update` ya no recorre las 96 partículas cuando no hay ninguna encendida.
* **Medido (copia en Python de la síntesis):**

  | Momento | Antes | Después |
  |---|---|---|
  | Error tras un disparo | pico −4,6 dBFS, RMS −12,2 | pico −9,9, RMS −17,5 |
  | Acierto que resuelve el caso con disparo | pico −6,6, RMS −15,6 | pico −10,7, RMS −17,6 |
  | Error solo | RMS −19,0, salto máx. 0,28 | RMS −21,9, salto máx. 0,02 |
  | Pedal pulsado | salto máx. 0,20 | salto máx. 0,08 (el del propio tono) |

  El error y el acierto quedaron al mismo nivel (−17,5 frente a −17,6 dBFS).
* **Veredicto tras el disparo:** el retraso de 0,12 s se cuenta desde el pitido, no desde el pedido del veredicto: un error pedido 0,10 s después del disparo suena 0,02 s después, no 0,12 s.
* **Perilla en los extremos:** el valor redondeado al paso queda dentro del rango. En Hombro y Codo (10–50 en pasos de 3) y en Desafío Espinal (±0,7 en pasos de 0,08) el redondeo daba 9, 51 o ±0,72: la barra se quedaba en el extremo y el juego recibía el valor de afuera.
* **Silenciar:** botón «Sonido: sí / Sonido: no» a la derecha de la barra superior, porque se juega en clase o en el hospital. Apaga todo el sonido, también la exposición en curso, y se recuerda entre sesiones en el mismo navegador (`AudioSimulador.Silenciar`, clave `arcoc.sonido.silenciado` de `PlayerPrefs`). Para hacerle sitio, la barra se repartió de nuevo: título hasta 24 %, caso 24–57 %, dosis 57–74 %, tiempo 74–80 %, puntaje 80–90,5 %. Al pulsarlo suelta la selección, para que la barra espaciadora del pedal no lo vuelva a activar.
* **Continuación (2026-12-12):** lo de arriba se hizo en una sesión en la nube, sin Unity (PR #36). Al seguirlo con Unity:
  * **Reglas aparte y con pruebas.** La revisión de Graphify del PR encontró tres errores en la mezcla que solo se notaban oyendo: un disparo que se descartaba como repetido, un veredicto que esperaba contando desde ese disparo descartado y un toque que callaba por un veredicto que tampoco iba a sonar. Las reglas pasaron a `Logica/MezclaDeEfectos.cs`, sin Unity, y `AudioSimulador` solo le pasa los pedidos y hace sonar lo que devuelve. Las prueban 13 casos de EditMode con tiempos exactos (`MezclaDeEfectosTests`), entre ellos esos tres. El redondeo de la perilla también pasó a Logica (`PasoDePerilla.Ajustar`), con una prueba para Hombro y Codo y Desafío Espinal.
  * **Título de la barra en una línea.** Con el botón de sonido, el título tiene el 24 % del ancho. «MUÑECA Y MANOS FUERA DEL HAZ» necesita 495 unidades a 26 puntos y tenía 441, así que se partía en dos líneas pegadas al borde de arriba. Ahora va sin corte de línea y el tamaño automático lo baja a 23,2 puntos.
  * **El caso, también en una línea.** Con el botón, el texto del caso pasó del 37 % al 33 % del ancho: 645 unidades en el editor. Seis de los 90 títulos de caso no caben a 22 puntos (cinco de Hombro y Codo y uno de Desafío Espinal, de 54 a 66 caracteres) y se partían en dos líneas, como el título. Ahora van sin corte de línea y bajan a entre 18 y 21,5 puntos; el más largo, «Fractura de húmero proximal (Neer 4 partes) y codo luxado reducido», queda en 18. La tarjeta de Nova que abre cada caso sigue mostrando el título entero.
* **Verificación (2026-12-12):** pasan las 75 pruebas de EditMode (61 de antes, 13 de la mezcla y 1 de la perilla). En Play, en el editor: un disparo con dos errores y un acierto en el mismo cuadro suena una vez y deja dos veredictos diferidos (el error repetido se descarta), que suenan 0,122 s después del pitido; el botón de sonido pasa a «Sonido: no» con volumen 0, lo guarda y vuelve. Los 12 juegos con monitor lo crean en `Construir`, así que las chispas del disparo tienen dónde salir en todos; Sala Segura, Centinela y Zona Segura no tienen monitor. `npm run play:webgl` con un build de desarrollo nuevo: 15/15 *perfect* y código 0; 14 fases sin avisos y `m1_s1` solo con el aviso conocido de Chromium sin pantalla. La plataforma no cambió (solo esta documentación), así que sus pruebas son las de la CI del PR.

### 15.3.20 Etapa F7: decisiones y falsa alarma de Hombro y Codo (2026-12-12)
Las cuatro decisiones de la etapa F7 (`docs/rediseno_minijuegos.md`, sección 11.1) quedaron así:
* **D1: c).** El aviso de pantalla chica va ya, y el rediseño para teléfono va por etapas, empezando por los 5 juegos con los controles más chicos.
* **D2: a).** Falsa alarma en Hombro y Codo (abajo).
* **D3 y D4 quedan fuera por ahora:** la Dra. Nova sigue sin voz y el video M3 V3 queda como está.

**Falsa alarma de Hombro y Codo (`m5_s1`).** Antes, tocar la imagen donde no asomaba ningún tornillo solo daba el aviso «Nada señalado», sin descuento, así que se podía tocar por todas partes hasta acertar (sección 10.5 del rediseño). Ahora:
* `HombroYCodo.ClasificarToque(x, y)` (`Logica/LogicaM5.cs`) decide qué es un toque en la imagen de la rotación:
  * Fuera del campo circular de la imagen (el anillo negro): no cuenta.
  * A menos de 0,15 de la punta visible: la señala.
  * A menos de 0,30 de la punta visible, o a menos de 0,08 del tornillo que asoma (de la base a la punta): solo se pide precisión («Toque fuera de la punta»), porque el tornillo ya se ve.
  * En cualquier otro lugar: falsa alarma, `SE_FALSE_ALARM`. Descuenta como cualquier intento fallido y cuenta para el tutor.
* El mensaje dice lo que hay en ese lugar («Ahí no asoma ningún tornillo: los que quedan dentro del hueso están bien…») y no si el caso tiene un tornillo que asoma en otro ángulo: eso delataría el hallazgo.
* La misión y la ayuda de la etapa 2 avisan que tocar donde no asoma es una falsa alarma, y el tutor y el cierre tienen su texto.
* La punta y la base del tornillo salen de la lógica (`PosPuntaCalcar`, `PosBaseCalcar`): el dibujo y la regla usan las mismas coordenadas.
* **Pruebas:** 4 en `Pruebas/HombroYCodoTests.cs`. Un caso bien resuelto no tiene falsas alarmas. Tocar sin tornillo, con poca rotación o sobre un tornillo de la placa es falsa alarma. Cerca de la punta o sobre el tornillo visible solo se pide precisión, y el anillo no cuenta. Tres falsas alarmas llaman al tutor y descuentan.
* **Verificación (2026-12-12):** pasan las 79 pruebas de EditMode. En el editor, en `m5_s1`, tocar el centro de la imagen de un caso sin tornillo que asome anota `SE_FALSE_ALARM` y muestra la tarjeta roja «Falsa alarma». Con un build de desarrollo nuevo, `npm run play:webgl -- --steps m5_s1` dio *perfect* (casos c4, c2 y c6, sin errores, código 0): el juego automático toca la punta solo cuando asoma, así que el camino correcto no cambia.

### 15.3.21 Aviso de pantalla chica (F7, decisión D1, 2026-12-12)
En un teléfono horizontal de 844×390, al menos 45 de los 67 controles de los minijuegos miden menos de 44 px (`docs/rediseno_minijuegos.md`, sección 10.5). Mientras llega el rediseño para teléfono, la plataforma lo dice antes de abrir un minijuego (decisión D1 = c).
* **Dónde:** `client/src/components/SimulatorView.js`, en `requestStart`, antes del aviso de la partida con puntos. `isSmallScreen()` compara el lado corto de `window.screen` con 500 px. Se lee solo al tocar el botón, así que no cambia lo que se pinta en el servidor.
* **Qué dice y qué deja hacer:** ver «Aviso de pantalla chica» en la sección de la interfaz del simulador.
* **Prueba:** la E2E «Pantalla chica: antes de abrir un minijuego, la plataforma recomienda una tableta o un computador» (suite 19) abre `m1_s1` en 844×390: «Ahora no» no abre nada; «Seguir en este equipo» lleva al aviso de la partida con puntos; en la misma página no vuelve a preguntar, y no se crea ninguna partida. La prueba del contrato del iframe comprueba que en un computador el aviso no sale.
* **Verificación (2026-12-12):** pasa `npm run lint` y pasan las 38 pruebas de las suites 02, 19, 26, 32, 39, 36 (estudiante en teléfono) y 55 (accesibilidad en tamaños de teléfono) en un SQLite temporal, en los puertos 5300/3300, con la nueva.
* **Desde el 2026-12-13:** el aviso sigue, porque solo 5 de los 15 juegos tienen su diseño compacto. Ahora dice que en esa pantalla «la letra queda chica y, en varios minijuegos, también los botones y controles». Quien sigue abre el simulador con `layout=compact` (sección 15.3.25), y la prueba de la suite 19 lo comprueba en el `src` del iframe.
* **Con la etapa 2 (2026-12-13, sección 15.3.26):** los 15 tienen controles de 44 px o más en el teléfono. El aviso sigue por la letra y las imágenes, y ahora dice «En esta se pueden jugar, pero la letra y las imágenes quedan chicas». La prueba de la suite 19 comprueba el texto nuevo y que ya no hable de botones.

### 15.3.22 Medidor táctil: los controles en un teléfono (F7, 2026-12-12)
La sección 10.5 de `docs/rediseno_minijuegos.md` estimaba, con las anclas de cada control, que en un teléfono horizontal de 844×390 al menos 45 de 67 controles medían menos de 44 px. El medidor lo mide en la escena real.
* **Dónde:** `Simulador/Editor/MedidorTactil.cs`, solo para el editor. Menú «ArcoC/Simulador/Medidor táctil: pantalla de teléfono (844×390)» y «… restaurar la pantalla».
* **Cómo se usa desde la CLI de Unity:**
  1. `MedidorTactil.PonerPantalla(844, 390)` pone la vista del juego en ese tamaño y guarda el anterior.
  2. En Play, con un juego abierto, `MedidorTactil.Medir()` devuelve «pantalla 844×390 · N controles · K de menos de 44 px» y una línea por control chico: tipo, ancho×alto en px de la vista y ruta. `Medir(todos: true)` lista también los que pasan.
  3. `MedidorTactil.RestaurarPantalla()` vuelve al tamaño anterior.
  4. Desde el 2026-12-13, `MedidorTactil.Compacto(true)` pide el diseño compacto para teléfono desde la próxima vez que se entra en Play, y `Compacto(false)` lo quita. También están en el menú «ArcoC/Simulador/Diseño compacto de teléfono…» (sección 15.3.25).
* **Qué cuenta:** botones, perillas (la barra), interruptores y demás `Selectable` (menos las barras de desplazamiento), piezas que se arrastran, zonas donde se sueltan, botones que se mantienen, el pedal, las fichas de la sala y el monitor que se toca. Hasta el 2026-12-12, el tamaño salía de las esquinas del control en pantalla. Desde el 2026-12-13 es el de lo que se toca: la unión de los gráficos que reciben toques y los llevan al control, como el área de toque de una ficha en el teléfono. En una perilla, antes se medía la perilla entera, con su nombre y sus botones; ahora, la barra. Cuenta también los controles de las etapas que todavía no se ven y los marca «(oculto)».
* **Mínimo:** 44 px por lado, el del pilar 8 (44 pt en la guía de Apple; 44 px en el criterio 2.5.5 de WCAG).
* **No cuenta el menú de juegos:** solo existe en el editor y en el build de desarrollo; en la plataforma cada paso abre su juego.

**Resultado (2026-12-12, con el método de entonces; la medición con el de ahora, en los dos diseños, está en las secciones 15.3.25 y 15.3.26).** Caso 1 de cada juego, vista del juego en 844×390 (el lienzo queda a escala 0,398). De los 200 controles de los 15 juegos, **153 miden menos de 44 px**. La estimación (45 de 67) contaba cada tipo de control una vez; el medidor cuenta cada control, también los de las etapas que no se ven al empezar.

| Paso | Juego | Chicos | El menor |
|---|---|---|---|
| `m2_s1` | Centinela Dosimétrico | 4 de 4 | 22 px: las fichas de la sala |
| `m4_s2` | Ortogonalidad y Láser | 13 de 14 | 24 px: toda la fila de botones |
| `m3_s3` | Navegador del Arco | 17 de 19 | 20 px: las flechas y «Dictar» del dictado |
| `m1_s3` | Comando Isocentro | 7 de 8 | 35 px: las flechas del dictado |
| `m5_s2` | Muñeca y Manos Fuera del Haz | 16 de 19 | 21 px: los botones del escafoides |
| `m1_s2` | Control del Haz | 10 de 12 | 17 px: los «−» y «+» de las perillas |
| `m5_s3` | Desafío Espinal | 10 de 12 | 20 px: «Tracción» |
| `m1_s1` | Sala Segura | 9 de 11 | 22 px: las fichas de la sala |
| `m3_s2` | Maestro de Consola | 10 de 13 | 22 px: los «−» y «+» de las perillas |
| `m5_s1` | Hombro y Codo | 9 de 12 | 22 px: «Nada que señalar» y los «−» y «+» |
| `m4_s3` | Mortaja y Barrido 3D | 11 de 15 | 22 px: los «−» y «+» de las perillas |
| `m3_s1` | Arquitecto del Haz | 10 de 16 | 22 px: los «−» y «+» del colimador |
| `m4_s1` | Estación Cadera | 5 de 8 | 22 px: las fichas de la sala |
| `m2_s3` | Zona Segura 5-P | 8 de 13 | 22 px: las fichas y los «−» y «+» |
| `m2_s2` | Escáner de Blindaje | 14 de 24 | 25 px: las prendas de la bandeja |

* **Comunes a todos los juegos:** la «×» de la tarjeta de consecuencia (18×18), el botón de sonido de la barra (64×18), «Continuar» de los mensajes de la Dra. Nova (151×24) y «Volver al menú» del cierre (215×32).
* **Qué se repite:** los «−» y «+» de las perillas (unos 22 px de ancho), las fichas de la sala (22×22) y las filas de botones de 20 a 36 px de alto. Ningún juego pasa sin rediseño: van del 58 % al 100 % de controles chicos.
* **Verificación (2026-12-12):** compila sin errores ni advertencias. Un guion jugó los 15 juegos en el editor con la CLI de Unity: abrir el paso, empezar el caso 1, medir y capturar la vista. Al terminar, la vista del juego volvió a 1101×597.

### 15.3.23 Menos trabajo en los cuadros de empezar un caso, disparar y cerrar (F7, 2026-12-13)
La sección 15.3.18 dejó anotado lo que queda en los cuadros largos: empezar un caso, soltar el pedal y el fin de la partida. Esta rama le quita trabajo a esos cuadros y al movimiento de la nube de partículas.
* **Cambios:**
  * **Fichas de la sala reusadas (`Kit/SalaVista.cs`):** `PrepararFichas(n)` deja n fichas creadas y ocultas antes del primer caso, una por cuadro. `QuitarFichas` las oculta en vez de destruirlas, y el caso siguiente las vuelve a usar con otro nombre, texto y color (`Ficha.Reutilizar`). Sala Segura, Zona Segura y Centinela piden 5 (`SalaComun.FichasPorCaso`: sus bancos traen 3 o 4 personas por caso). Navegador del Arco y Estación Cadera piden 3.
  * **Mapa de dispersión guardado:** `PintarDispersion(arco, tasaDeReferencia, opacidad)` recuerda los 7 datos del arco que cambian el mapa y la tasa de referencia. Si son los mismos que la vez anterior, solo cambia la opacidad y no vuelve a calcular la textura.
  * **Rótulos de las fichas en dos líneas (`SalaComun.Rotular`):** «Circulante» y «SIN DELANTAL» en dos renglones. En uno no cabían en el ancho de la ficha y el tamaño automático de TextMeshPro probaba seis tamaños cada vez que cambiaba el rótulo.
  * **Títulos de una línea (`Ui.EnUnaLinea`):** pone el texto al tamaño más grande que cabe en una línea con una sola medida, en vez de dejar que el tamaño automático pruebe uno por uno. Lo usan el título del juego y la línea del caso en la barra (`Cascaron`): con los títulos largos, el tamaño automático probaba 10 tamaños en el cuadro en que se presenta el caso.
  * **Tarjeta de cierre (`Kit/Cierre.cs`):** el título y el puntaje tienen dos líneas y en 60 de alto no cabían; el tamaño automático probaba 10 tamaños de cada uno en el cuadro en que aparece el cierre. Con 88 de alto caben enteros. En el editor, armar los dos textos pasó de 0,53 a 0,11 ms.
  * **JSON precalentado (`Plataforma/Web/PuentePlataforma.cs`):** la primera vez que `JsonUtility` serializa un tipo arma sus metadatos. Con el resultado de la fase eran unos 12 ms dentro del cuadro en que termina la partida. `Awake` serializa una vez un resultado vacío, así ese costo cae en la carga.
  * **Partículas movidas por su posición (`Kit/SalaVista.cs`):** cada partícula de la nube se movía cambiando sus anclas, y eso pone su gráfico en la cola de reconstrucción y marca su diseño, en cada cuadro. Ahora las anclas quedan fijas en el centro de la capa y cambia `anchoredPosition`. Una sonda en el editor (Unity 6000.6) lo comprobó con la cola de `CanvasUpdateRegistry`: cambiar las anclas encola el gráfico; cambiar la posición, o poner las mismas anclas, no. Las anclas fuera de 0–1 no se recortan, así que las partículas siguen saliendo del plano como antes.
  * **El texto del puntaje, dibujado durante la carga (`Plataforma/UI/HudJuice.cs`):** el «+10» que sube al sumar puntos usa el material con contorno de TextMeshPro (`LiberationSans SDF - Outline`, variante `OUTLINE_ON` del shader `TextMeshPro/Mobile/Distance Field`). Ningún otro texto lo usa, así que el navegador enlazaba ese programa de WebGL en el cuadro del primer puntaje. `HudJuice.Setup` dibuja ese texto una vez, casi transparente (alfa 0,004), y lo apaga dos cuadros después.
* **Script de perfil:** `profile-webgl.mjs` toca «Seguir en este equipo» si sale el aviso de pantalla chica (sección 15.3.21). Sin eso, con el perfil celular se quedaba esperando que el simulador arrancara. `npm run play:webgl` usa una ventana de 1366×860 y no ve el aviso.
* **Medición:** dos builds de desarrollo, iguales salvo por estos cambios, con `profile:webgl --jugar --cpuprofile` en el celular emulado, en dos rondas alternadas. Cada celda muestra las dos rondas, antes → después. El cambio de las partículas se midió aparte (más abajo).

  Tiempo incluido de cada función en los 15 s medidos de la fase, sumando todas sus llamadas (ms):

  | Función | `m1_s1` Sala Segura | `m2_s3` Zona Segura | `m2_s1` Centinela |
  |---|---|---|---|
  | `EmpezarCaso` del juego | 73,0 y 68,2 → 25,8 y 24,1 | 64,3 y 58,5 → 23,2 y 25,0 | — |
  | `SalaComun.ArmarFichas` | 61,3 y 56,3 → 12,4 y 13,0 | 47,9 y 45,5 → 8,8 y 11,5 | — |
  | `SalaVista.PintarDispersion` | 101,6 y 98,7 → 25,7 y 29,5 | 106,1 y 110,0 → 59,3 y 65,7 | 27,1 y 29,6 → 2,7 y 2,8 |
  | `Soltar` del juego (el disparo) | 53,9 y 49,9 → 36,9 y 37,1 | 80,2 y 76,4 → 56,4 y 58,0 | — |
  | `Cascaron.Finalizar` | 35,5 y 31,7 → 23,6 y 22,7 | 31,6 y 34,6 → 22,3 y 22,7 | — |
  | `JsonUtility.ToJson` | 12,8 y 11,3 → 2,7 y 2,2 | 11,8 y 13,6 → 2,7 y 2,3 | — |
  | Texto de TextMeshPro (`GenerateTextMesh`) | 246 y 236 → 208 y 211 | 148 y 152 → 140 y 140 | 198 y 241 → 229 y 231 |

  Los cuadros de las mismas corridas:

  | Fase | FPS | p95 (ms) | CPU de Unity, prom. (ms) | Cuadros > 50 ms | Máximo (ms) |
  |---|---|---|---|---|---|
  | `m1_s1` | 31,1 y 33,1 → 35,3 y 34,1 | 52,2 y 51,7 → 35,5 y 41,2 | 12,0 y 11,4 → 11,2 y 11,2 | 12 y 12 → 13 y 12 | 135 y 122 → 118 y 77 |
  | `m2_s3` | 36,5 y 36,4 → 34,8 y 35,0 | 35,8 y 35,4 → 35,6 y 35,4 | 10,9 y 10,5 → 10,5 y 11,0 | 10 y 9 → 9 y 10 | 126 y 82 → 120 y 489 |
  | `m2_s1` | 30,1 y 28,7 → 30,5 y 28,6 | 52,5 y 52,5 → 52,3 y 52,3 | 14,2 y 14,0 → 13,5 y 13,6 | 5 y 2 → 3 y 4 | 67 y 67 → 72 y 61 |

  * Empezar un caso cuesta un 63 % menos en Sala Segura y en Zona Segura, y el mapa de dispersión entre un 40 y un 90 % menos según el juego.
  * En Sala Segura bajó el p95 (de 52 a 36–41 ms) y subieron los FPS. En Zona Segura y en Centinela los cuadros quedaron iguales.
  * En esta comparación, la cantidad de cuadros de más de 50 ms no cambió: esos cuadros tienen menos trabajo, pero siguen pasando de 50 ms en el celular emulado (CPU ×6, con el Profiler de Unity del build de desarrollo).
  * **El cuadro de 489 ms** fue el enlace de un shader en el navegador (`getProgramParameter`, 451 ms), una sola vez en 12 fases medidas. En las otras 11, ese enlace tomó 0–25 ms. Es una espera del proceso de la GPU del navegador, no de este cambio.
* **Las partículas, medidas aparte:** un tercer build de desarrollo, igual al segundo más el cambio de las partículas, con la misma corrida (antes → después, dos rondas alternadas):

  | Fase | FPS | p95 (ms) | CPU de Unity, prom. (ms) | Cuadros > 50 ms | Reconstrucción de gráficos (ms) |
  |---|---|---|---|---|---|
  | `m2_s1` Centinela | 30,8 y 30,5 → 35,6 y 35,0 | 52,3 y 52,4 → 35,3 y 35,2 | 13,8 y 14,0 → 11,7 y 11,8 | 4 y 4 → 2 y 1 | 1377 y 1376 → 281 y 302 |
  | `m1_s1` Sala Segura | 32,7 y 34,9 → 37,0 y 34,6 | 39,7 y 35,4 → 35,3 y 35,6 | 11,8 y 11,4 → 10,7 y 10,7 | 11 y 12 → 12 y 9 | 287 y 300 → 98 y 100 |
  | `m2_s3` Zona Segura | 32,5 y 34,6 → 36,7 y 38,3 | 35,3 y 35,5 → 35,4 y 35,3 | 10,8 y 10,9 → 10,5 y 10,2 | 7 y 9 → 8 y 8 | 273 y 285 → 111 y 102 |

  * En Centinela, que emite partículas mientras dura el haz, el `Update` de `SalaVista` pasó de 685 y 692 ms a 96 y 84 ms en los 15 s medidos, y la reconstrucción de los lienzos (`Canvas.SendWillRenderCanvases`) de 1830 y 1801 ms a 777 y 793 ms.
  * Lo que sigue moviendo anclas en cada cuadro es la barra del reloj de Centinela, que sí cambia de ancho.
  * **Enlace de shaders en el primer disparo:** en esta segunda comparación, el primer dibujo de un shader nuevo, al primer disparo de Sala Segura o de Zona Segura, tomó de 440 a 506 ms (`getProgramParameter`) en 6 de las 12 fases, en los dos builds. En las otras tomó de 0 a 24 ms. Depende del momento del navegador y no del build, y en un teléfono puede pasar lo mismo. Era el texto del puntaje, con su material de contorno (ver los cambios). Un cuarto build, con ese texto dibujado durante la carga, se midió en dos corridas más: el enlace no apareció durante el juego en ninguna de las 6 fases (0 ms), y el cuadro más largo de Sala Segura fue de 76 y 78 ms (antes, de 90 a 118 ms, o de 483 a 592 ms cuando el navegador tardaba). La carga siguió en 26–31 s.
* **Lo que queda en los cuadros largos** (perfil del build nuevo):
  * Al primer disparo, la reconstrucción de la interfaz y la animación del puntaje. El enlace del shader del texto del puntaje ya no cae ahí (ver arriba).
  * Al aparecer la tarjeta de cierre, armar su texto: 36 ms de TextMeshPro en un cuadro de 70 ms.
  * Al terminar la partida, `Cascaron.Finalizar` (24 ms, 11 de ellos en prender la pantalla de cierre) y el aviso a la plataforma.
  * Una vez, 48 ms de `getBoundingClientRect`: Unity mide el lienzo y el navegador tiene que recalcular la página, que la plataforma acaba de cambiar con el resultado. Es costo de la página, no del simulador.
* **Verificación (2026-12-13):** compila sin errores ni advertencias y pasan las 79 pruebas de EditMode. En el editor, el puente de pruebas jugó Sala Segura, Centinela, Zona Segura, Navegador del Arco y Estación Cadera con los mismos resultados que antes (100, 100, 85, 100 y 100; Zona Segura dio 85 y 86 según los casos sorteados). Una sonda en Play confirmó que el texto del puntaje se dibuja al armar el HUD y queda apagado. `npm run play:webgl` dio 15/15 *perfect* y código 0 con el build de desarrollo sin el texto precalentado y otra vez con el build final, sin avisos nuevos (`m1_s1`, solo los conocidos de Chromium).

### 15.3.24 Las cuatro vistas: operador, frenos, codo y mini arco (F7, 2026-12-13)
Son las cuatro vistas que pedía la auditoría de origen (`docs/rediseno_minijuegos.md`, sección 11.2, punto 2). Antes, lo que muestran se contaba con texto o con controles de estado.
* **El lienzo común (`Kit/Esquema.cs`):** mide 620×380 unidades y se escala sin deformarse dentro de su panel.
  * Dibuja cajas, círculos, líneas y rótulos.
  * Los grupos se mueven o giran sobre su pivote.
  * `Animar` pasa de 0 a 1 en el tiempo pedido. Con el movimiento reducido, salta a 1 en el acto.
* **Reglas de las cuatro:**
  * Ninguna marca lo que está mal antes de que el estudiante actúe (pilar 4).
  * Cuando una acción tiene consecuencia, primero se ve la consecuencia y después sale la tarjeta (regla R4).
  * Mientras dura la animación, los controles del juego no responden.
* **Sala Segura (`m1_s1`, `Juegos/M1/VistaOperador.cs`):** la silueta del operador, de frente, con el delantal, el protector tiroideo y el dosímetro que lleva puestos. Reemplaza la lista de tres prendas de «Tu equipo».
  * Lo que falta no se dibuja: se ve el pijama o el cuello.
  * Cada prenda se toca sobre la silueta o en su nombre, y el nombre no dice si está puesta.
  * Tocar una prenda que ya estaba puesta sigue siendo falsa alarma.
  * Con el tutor activo, el nombre de la prenda que falta se pinta de rojo, como las fichas de la sala.
* **Navegador del Arco (`m3_s3`, `Juegos/M3/VistaFrenos.cs`):** en la etapa 1, el arco visto de lado. Tiene las cuatro palancas en su lugar (columna, brazo, pivote y órbita), pintadas con los colores de la leyenda del caso.
  * Al liberar un freno, su eje se mueve durante 0,7 s, sea el correcto o no: la columna sube, el brazo sale, el arco se angosta al girar sobre el pivote o corre por su curva.
  * Después sale la tarjeta. Con el freno correcto, se pasa a la etapa 2.
  * **El orden de los botones delataba la respuesta:** el banco trae primero el freno que se necesita, así que el primer botón siempre era el correcto. Ahora la leyenda y los botones se barajan en cada caso, y tampoco hay un lugar fijo para cada eje.
* **Hombro y Codo (`m5_s1`, `Juegos/M5/VistaCodo.cs`):** en la etapa 3, el brazo del paciente sobre la mesa auxiliar visto desde los pies, con el arco alrededor del codo. Antes había dos opciones; ahora hay tres, las de la escena 4 del video `m5_v1`:
  * **FLEXIONAR EL CODO:** si se puede, el antebrazo se flexiona a 90° y el arco no se mueve. Si la lesión no lo permite, el codo se marca en rojo y no se flexiona.
  * **ROTAR EL ARCO 90°:** el arco gira hasta chocar con la mesa auxiliar. Con la mesa puesta, siempre es un error.
  * **RETIRAR LA MESA Y ROTAR EL ARCO:** la mesa se retira y el arco gira 90°. Es lo correcto cuando el codo no se flexiona, y un error cuando sí se puede.
  * Solo se dispara y se suma dosis si se llega a tomar la imagen: no con el choque ni con el codo que no se flexiona.
  * `LateralCodo` y `EvaluarLateralCodo` (`Logica/LogicaM5.cs`) tienen las tres opciones. La prueba está en `Pruebas/HombroYCodoTests.cs`.
* **Muñeca y Manos, etapa del mini arco (`m5_s2`, `Juegos/M5/VistaMiniArco.cs`):** el armado visto desde arriba. Reemplaza la lectura de los cuatro controles de estado. Muestra:
  * la mesa de mano con la muñeca y el mini arco, en vertical u horizontal;
  * el cirujano, del lado del detector o del tubo;
  * su mano, a la distancia de la pinza, con o sin guante plomado.
* **El disparo del mini arco:**
  * El haz no se ve hasta el disparo. Entonces aparece sobre el armado durante 0,6 s.
  * Después, el monitor muestra la imagen y sale la tarjeta.
  * Si la tarjeta va a decir que la mano del cirujano recibió el haz o mucha dispersión, la mano se tiñe del color del haz. Pasa en horizontal, del lado del tubo o con una pinza corta.
  * Los cuatro controles solo cambian el armado en la etapa 3, fuera de la pausa y no durante el disparo. Antes se podían cambiar con el juego en pausa.
* **Lo que se corrigió al revisarlas en el editor:**
  * La columna del arco ya no se separa del brazo al subir.
  * El detector ya no tapa el texto de estado de los frenos.
  * El texto de estado del codo ya no cruza la pata de la mesa.
  * Con guante plomado, el rótulo de la pinza va en dos líneas, porque en una se cortaba.
* **Verificación (2026-12-13):**
  * Compila sin errores ni advertencias, y pasan las 80 pruebas EditMode.
  * Cada vista se jugó en el editor con casos del banco y errores provocados: la prenda que falta y la falsa alarma en Sala Segura, el freno equivocado y el correcto en el Navegador, las tres opciones del codo con un codo que se flexiona y uno que no, y el mini arco en horizontal y con pinzas de distintos largos. En el Navegador, en Hombro y Codo y en el mini arco, la consecuencia se vio antes de la tarjeta.
  * El puente de pruebas jugó en el editor Sala Segura, el Navegador, Hombro y Codo y Muñeca: 100 puntos en los cuatro, sin errores.
  * `npm run play:webgl` jugó los 15 juegos en el navegador con el build de desarrollo: 15 de 15 en nivel *perfect* y sin avisos nuevos de Unity.

### 15.3.25 Diseño compacto para teléfono: etapa 1 (F7, 2026-12-13)
Es el punto 3 de la sección 11.2 de `docs/rediseno_minijuegos.md` (decisión D1 = c): el rediseño para teléfono va por etapas. La etapa 1 cubre lo común a los 15 juegos y los 5 juegos con más controles chicos según el medidor (sección 15.3.22): Centinela Dosimétrico, Ortogonalidad y Láser, Navegador del Arco, Comando Isocentro y Muñeca y Manos. La estimación anterior del rediseño nombraba otros cinco; la medición cambió la lista.
* **Cuándo se usa:** la plataforma agrega `layout=compact` a la URL del simulador cuando el lado corto de la pantalla mide menos de 500 px, el mismo criterio del aviso de pantalla chica (`SimulatorView.js`, `buildSimulatorUrl`). Unity lo lee en `WebLaunchContext.CompactLayout`. En el editor se pide con `MedidorTactil.Compacto(true)` o con el menú «ArcoC/Simulador/Diseño compacto de teléfono: pedirlo en Play», y vale desde la siguiente vez que se entra en Play.
* **La medida (`Kit/Pantalla.cs`):** el lienzo sigue en 1920×1080 con `match` 0,5. En un teléfono horizontal de 844×390 queda a escala 0,398, así que 44 px son unas 110 unidades. En el diseño compacto cada control mide al menos `Pantalla.Tactil` = 120 unidades por lado, y los px dependen del tamaño del iframe, que es el del lienzo:
  * En pantalla completa, el juego ocupa la pantalla menos la franja de 52 px del botón de salir («Pantalla completa en la plataforma», en «Interfaz del Simulador (uGUI)»). En un teléfono de 844×390 mide 792×390 px y los controles, 46 px. En Safari de un iPhone horizontal, que no tiene la pantalla completa del navegador y usa la de la plataforma, hecha con CSS, queda 792×334 con la barra de Safari, y los controles miden 43 px.
  * En teléfonos más chicos, menos: unos 41 px en 740×360 y 40 en 667×375 (un iPhone SE). Están por debajo de los 44 px de la pauta, pero lejos de los 24 px que pide como mínimo la WCAG 2.5.8.
  * Sin pantalla completa, el iframe se ve en la página y es más chico: en un teléfono de 844×390 mide 482×293 px (la página va en dos columnas desde 769 px de ancho, y el iframe tiene `max-height: 75vh`, `globals.css`), y los controles, unos 31 px. En 768 px de ancho o menos la página va en una columna y el iframe queda ancho y bajo, como uno de 812×292, con controles de unos 36 a 41 px. Por eso la plataforma le pide a quien usa un celular «Pantalla completa» y el teléfono horizontal, y `npm run play:webgl -- --celular` juega así (sección 15.3.11).
* **Lo común, en los 15 juegos:**
  * **Barra superior:** 124 unidades de alto en vez de 72, con el botón de sonido de 120 y letras más grandes. En el teléfono, el título y el caso pueden achicarse hasta 20 y 16 pt para caber en una línea. El caso tiene 16 unidades de margen a cada lado, en los dos diseños: con un título largo, se tocaban («…DEL HAZCASO 1/3…»).
  * **Dra. Nova:** la tarjeta de consecuencia es más alta y más ancha, con letras de 30 y 26 pt, y se cierra tocándola en cualquier parte: la «×» queda como señal. El mensaje ocupa casi toda la pantalla, con «Continuar» de 640×124.
  * **Cierre:** la caja ocupa casi toda la pantalla, y «Volver al menú» mide 124 de alto.
  * **Fichas de la sala:** se tocan en 120×120 aunque el disco se vea del mismo tamaño (`Kit/AreaDeToque.cs`: un gráfico que recibe toques y no dibuja nada). Sus nombres van más grandes.
  * **Dosímetro:** letras más grandes. El valor y el estado van en una sola línea y se achican si la caja es angosta, también en el diseño normal. En el teléfono, la barra de cada persona es más corta y el valor y el estado tienen más ancho (`Dosimetro.AgregarPersona`): en las cajas angostas de Comando Isocentro y Centinela, «0,00 mGy», «16 mSv/año» y «▲ ALERTA» se achicaban a la mitad para caber.
* **Lo que pide cada juego:** la perilla compacta (`Perilla.CrearCompacta`, unas 180 unidades de alto, con «−» y «+» de 120 y la barra entre ellos, que se toca en toda su altura) y el dictado compacto (`DictadoOrdenes.Crear` con `compacta`, unas 650 de alto: cada columna en un renglón de 130 con «◄» y «►» de 120 y, entre ellos, su nombre arriba del valor) necesitan más lugar que el que tienen en los juegos sin disposición compacta. En esos juegos, una perilla compacta se montaría sobre la de arriba, así que siguen con la de siempre hasta su etapa del rediseño (los 10 la tienen desde la etapa 2, sección 15.3.26).
* **La disposición de los 5 juegos:** lo que hay que mirar (el monitor o la sala) queda a la izquierda, como en el diseño normal, y la columna derecha muestra solo los controles de la etapa en curso, en renglones de alto fijo (`Pantalla.Renglon`, `Pantalla.Boton`). Un alto fijo y no una fracción del área: en una pantalla más baja que 844×390, un control a fracción del alto quedaba por debajo de 44 px.
  * **Centinela Dosimétrico (`m2_s1`):** el botón del modo tiene alto fijo (128 unidades) y cuelga del dosímetro del equipo; las fichas se tocan en 48 px.
  * **Ortogonalidad y Láser (`m4_s2`):** primero solo el centrado (rodilla y cadera, cada una con «Láser» y «Reparos óseos»); con el centrado completo, la proyección, la posición, el disparo y la decisión, en renglones de 126.
  * **Navegador del Arco (`m3_s3`):** los frenos van debajo de la leyenda; en la etapa 3, la perilla de angulación y el disparo, solos; en la etapa 4, el dictado ocupa toda la columna.
  * **Comando Isocentro (`m1_s3`):** el dictado ocupa toda la columna derecha. La orientación del paciente, los disparos y el dosímetro del paciente pasan debajo del monitor.
  * **Muñeca y Manos (`m5_s2`):** la columna empieza bajo el dosímetro de anillo. Las cuatro vistas de la placa y los cuatro cambios del mini arco van de dos en dos, y las dos perillas del escafoides, una debajo de la otra, con su alto mínimo.
* **El medidor mide lo que se toca:** la unión de los gráficos que reciben toques y los llevan al control (el suyo, los de adentro que no son de otro control y un `AreaDeToque`). Antes medía el rectángulo del control, y en una perilla eso era la perilla entera, con su nombre y sus botones. `MedidorTactil.Solapes()` busca además controles encimados o fuera de la vista: compara los que se ven juntos (los visibles entre sí, y los de cada capa oculta entre sí, como una etapa que todavía no se ve) y no cuenta dos fichas ni una pieza con su zona de soltar, que se enciman al jugar.
* **Resultado (844×390, caso 1 de cada juego, el mismo método en los dos diseños):** controles de menos de 44 px, de todos los que tiene el juego; cada cuenta incluye los 4 comunes (sonido, cerrar la tarjeta de la Dra. Nova, «Continuar» y «Volver al menú»).

| Juego | Normal | Compacto |
|---|---|---|
| **Centinela Dosimétrico (`m2_s1`)** | 10 de 10 | **0 de 10** |
| **Ortogonalidad y Láser (`m4_s2`)** | 17 de 18 | **0 de 18** |
| **Navegador del Arco (`m3_s3`)** | 22 de 23 | **0 de 23** |
| **Comando Isocentro (`m1_s3`)** | 11 de 12 | **0 de 12** |
| **Muñeca y Manos (`m5_s2`)** | 22 de 23 | **0 de 23** |
| Sala Segura (`m1_s1`) | 16 de 19 | 7 de 19 |
| Control del Haz (`m1_s2`) | 14 de 16 | 10 de 16 |
| Escáner de Blindaje (`m2_s2`) | 18 de 28 | 14 de 28 |
| Zona Segura 5-P (`m2_s3`) | 16 de 19 | 7 de 19 |
| Arquitecto del Haz (`m3_s1`) | 15 de 20 | 11 de 20 |
| Maestro de Consola (`m3_s2`) | 16 de 17 | 12 de 17 |
| Estación Cadera (`m4_s1`) | 9 de 12 | 2 de 12 |
| Mortaja y Barrido 3D (`m4_s3`) | 17 de 19 | 13 de 19 |
| Hombro y Codo (`m5_s1`) | 16 de 17 | 12 de 17 |
| Desafío Espinal (`m5_s3`) | 15 de 16 | 11 de 16 |
| **Total** | **234 de 269** | **99 de 269** |

* **Los controles comunes:** en el diseño normal, la «×» de la tarjeta mide 18×18 px, el sonido 64×18, «Continuar» 151×24 y «Volver al menú» 215×32. En el compacto, el sonido 71×48, «Continuar» 255×49, «Volver al menú» 286×49 y la tarjeta, que se cierra tocándola, 414×159. Las fichas pasan de 22×22 a 48×48, «◄» y «►» del dictado miden 48×48 y «Dictar» 333×48; la perilla compacta, 218×48 con «−» y «+» de 48×48. El control más chico de los 5 juegos rediseñados es el sonido, con 71×48.
* **Otros tamaños (`MedidorTactil.Solapes()` y `Medir()`, los 5 juegos rediseñados):** en ninguno hay controles encimados ni fuera de la vista.
  * 844×390 y 792×390, la pantalla completa sin y con la franja del botón de salir: controles de 44 px o más.
  * 844×334 y 792×334, lo mismo en Safari de un iPhone, con su barra: 44 px o más sin la franja y 43 px con ella.
  * 482×293, el iframe en la página de un teléfono de 844×390: unos 31 px. 812×292, un iframe ancho y bajo como el que queda en la página de un teléfono de 768 px de ancho o menos: unos 41 px.
  * Ajustes: para que todo quepa con la barra del navegador, se achicaron el dictado compacto (de unos 730 a unos 650 de alto) y los renglones de Ortogonalidad (de 130 a 126), y «Modo» de Centinela pasó a alto fijo. En 812×292, la segunda perilla de la etapa del escafoides de Muñeca se montaba 2 px sobre «Disparar»: ahora las dos tienen su alto mínimo (180).
  * Los otros 10 juegos, en 844×334: nada queda fuera de la vista. En Sala Segura se enciman las prendas de la silueta (de 2 a 12 px), y en Sala Segura y Zona Segura el área de toque de una ficha cercana al arco se monta unos 8 px sobre la zona del arco que voltea el tubo: si se toca ahí, se toma la ficha. Quedan para la etapa 2 (resueltos en la sección 15.3.26).
* **Lo que quedaba para la etapa 2 (los otros 10 juegos; hecho, sección 15.3.26):** las perillas de siempre («−» y «+» de 22×16 a 30 px, y barras de 14 a 29 px de alto); en Sala Segura, las prendas y los nombres de la silueta (14 a 23 px), el modo del pedal (31) y el aviso (41); en Escáner de Blindaje, las piezas de la bandeja (24 a 27); en Maestro de Consola, los interruptores (22); en Hombro y Codo, «Nada» (21) y las opciones del codo (28); en Desafío Espinal, «Tracción» (19), y en Estación Cadera, «Aceptar» y «Reposicionar» (160×39).
* **Problema conocido (resuelto en la etapa 2, sección 15.3.26):** en los juegos de sala (Sala Segura, Centinela y Zona Segura), los nombres de dos fichas muy cercanas se enciman, como Cirujano e Instrumentador en algunos casos; pasa más seguido en el teléfono porque las letras son más grandes (20 pt y no 15). En el teléfono también se enciman sus áreas de toque, de 120×120: se toma la ficha de arriba. Queda para la etapa 2.
* **Verificación (2026-12-13):**
  * Unity compila sin errores ni avisos y pasan las 80 pruebas EditMode. Pasan `npm run lint` y las 78 pruebas unitarias.
  * El `Parse` de `WebLaunchContext` lee `layout=compact` de la URL.
  * El medidor en 844×390 en los dos diseños (la tabla) y `Solapes()` en los tamaños de arriba, con capturas de los 5 juegos en cada uno.
  * `npm run play:webgl -- --celular`, con el build de desarrollo: los 15 juegos, perfectos, con `layout=compact` y sin avisos nuevos de Unity. El iframe midió 482×293 px en la página y 844×390 en pantalla completa; con la franja del botón de salir, 792×390, y así se volvieron a jugar Comando Isocentro, Navegador y Muñeca, perfectos.
  * `npm run play:webgl` en el diseño normal: los 15, perfectos, sin avisos nuevos de Unity.
  * Las suites E2E 02, 19, 26, 32, 36, 39 y 55, en una SQLite temporal y con el build de producción nuevo: 38 de 38. La 19 incluye el aviso de pantalla chica con `layout=compact` y la pantalla completa con la franja del botón de salir; la 55, la auditoría de axe-core.

### 15.3.26 Diseño compacto para teléfono: etapa 2 (F7, 2026-12-13)
Termina el punto 3 de la sección 11.2 de `docs/rediseno_minijuegos.md`: los otros 10 juegos tienen su disposición compacta (sección 15.3.25). En un teléfono de 844×390, ninguno de los 15 tiene controles de menos de 44 px.
* **La disposición:** como en la etapa 1, lo que hay que mirar (el monitor o la sala) queda a la izquierda y los controles van en renglones de alto fijo (`Pantalla.Renglon`, `Pantalla.Boton`, `Pantalla.BotonAbajo`). En los juegos por etapas, la columna derecha muestra solo los controles de la etapa en curso; en los de una sola pantalla, el lugar se reparte en columnas.
  * **Sala Segura (`m1_s1`):** el pedal, el modo del pedal y el aviso van en un renglón debajo de la sala. A la derecha, tu equipo, el dosímetro y el estado del aviso. En el teléfono, cada prenda se toca solo en su nombre, de unos 49 px de alto (122 unidades del lienzo): sobre la silueta, el protector y el dosímetro medían menos de 20 px y se montaban entre sí (de 2 a 12 px). La silueta queda como dibujo, y lo que falta sigue sin dibujarse. Por eso tiene 16 controles en vez de 19.
  * **Control del Haz (`m1_s2`):** tres columnas: el monitor con el pedal debajo; la consola con sus tres perillas compactas, y el dosímetro, el ánodo, «Dar un paso atrás» y la distancia.
  * **Escáner de Blindaje (`m2_s2`):** la columna de la etapa en curso: en el control de calidad, colgar y retirar; al vestirse, las 5 prendas en dos renglones y frotar el collar; en el DRF, las 4 telas de a 2. «Listo», abajo.
  * **Zona Segura 5-P (`m2_s3`):** tres columnas: la sala, con el pedal y el aviso debajo; la consola (detector, campo y modo), y el protocolo 5-P con el dosímetro. La sala se ve algo más chica que en la etapa 1 (en un teléfono de 844×390, unas 847×565 unidades en vez de 1000×667), y sus fichas se siguen tocando en 120×120.
  * **Arquitecto del Haz (`m3_s1`):** por etapa: los 5 bloques de a 2 por renglón; el receptor, que se elige tocando la imagen, y el colimador en vivo con el pedal.
  * **Maestro de Consola (`m3_s2`):** la consola en dos columnas: PPS, SSD y rejilla en una; cine, zoom, metal y retirar el separador en la otra. «Disparar», abajo y a lo ancho.
  * **Estación Cadera (`m4_s1`):** el lado del equipo y la decisión, en renglones de alto fijo. «Aceptar» y «Reposicionar» medían 160×39 px.
  * **Mortaja y Barrido 3D (`m4_s3`):** por etapa: la rotación, con disparar y usar; los obstáculos, que se arrastran fuera del radio de giro, y los cortes, con «Nada».
  * **Hombro y Codo (`m5_s1`):** por etapa: el Grashey; la rotación en vivo, con «Nada», y las tres opciones del codo.
  * **Desafío Espinal (`m5_s3`):** por etapa: el paralelaje; la lateral, con gafas, manos y tracción arriba y, abajo, «Girar la cabeza» junto al pedal, para sostener los dos con los pulgares, y el CBCT, con «Nada».
* **Piezas que se arrastran (`Kit/Arrastrar.cs`):** `PiezaArrastrable.Crear` acepta un renglón fijo (su distancia al borde de arriba y su alto), como `Pantalla.Boton`. En el teléfono, una pieza soltada en una zona mide 120 de alto si cabe; si no, menos, hasta 60, para que quepan todas (`PiezaArrastrable.Apilar`). Antes medía un quinto de la zona, unos 10 px, y costaba volver a tomarla. Soltadas en el editor en 844×390: las 5 prendas de Escáner, 48 px de alto (de 97 a 154 de ancho); las 4 telas del DRF, 48; los 3 obstáculos de Mortaja, juntos fuera del radio de giro, 120×48. Si dos bloques caen en el mismo lugar de la cadena de Arquitecto, que es bajo (un error del estudiante), miden 24 px cada uno. Al tomar una pieza de su zona, las que quedan se vuelven a apilar: sacado uno de esos dos bloques, el otro vuelve a 48 px.
* **Un error de los dos diseños, en Escáner de Blindaje:** los botones del control de calidad y las bandejas de vestir y del DRF se creaban en la columna y después se pasaban a su panel, conservando su lugar en la pantalla (`SetParent(…, true)`). Así quedaban fijos para el tamaño de pantalla del comienzo y se corrían al cambiarlo, por ejemplo al entrar en pantalla completa. Ahora se crean en su panel.
* **La sala (`Kit/SalaVista.cs`):** los dos problemas que quedaban de la etapa 1 y la letra.
  * **Los toques:** en el teléfono, el área de toque de una ficha (120×120) se montaba sobre la de otra ficha o sobre la zona del arco que voltea el tubo, y el toque iba a la de arriba. Ahora va a la más cercana por su centro, entre las que lo tienen en su área y reciben algo, un toque o un arrastre (`SalaVista.EsDeLaFicha`, con `AreaDeToque.Acepta`, un `ICanvasRaycastFilter`: el toque rechazado pasa al gráfico de abajo). El disco de una ficha, que se ve, no cede. Una ficha que no recibe nada (la meta de Navegador, el poste de Estación Cadera) cede siempre. Medido en el editor en 844×390: en Zona Segura, con el cirujano a unos 42 px del centro del arco, los toques del camino entre los dos se reparten en la mitad; en Sala Segura, con el ayudante a 15 px, su disco, que no cede, ocupa casi todo el camino, y el resto de la zona del arco sigue siendo del arco.
  * **Los nombres:** de 24 pt en el teléfono, en una caja con lugar para dos renglones, como «Circulante / SIN DELANTAL». Eran de 20 pt, y los de dos renglones se achicaban a unos 17 (7 px). Cada uno va debajo de su disco o arriba: de todas las combinaciones, la que menos se monta sobre otros nombres, otras fichas, los rótulos de la sala y el borde (`SalaVista.AcomodarRotulos`, al final del cuadro en que una ficha se movió o cambió su texto). Con las 5 fichas de una sala son 32 combinaciones. Una primera versión los ponía de a uno, de arriba abajo, y en un caso de Zona Segura dejaba encimados a Cirujano y Ayudante, junto al arco. Vale en los dos diseños.
  * **Borde negro:** los nombres y los rótulos de la sala usan el material «Outline» de LiberationSans, que está en Resources y por eso entra en el build con su variante (`OUTLINE_ON`). En rojo («EN EL HAZ») o en ámbar («SIN DELANTAL»), sobre el mapa de dispersión o el tubo rojo, no se leían.
  * **Las iniciales** van en un renglón: «POSTE» y «ENTRE», de Estación Cadera, se partían dentro del disco.
  * **Los rótulos** («2 m», «CABEZA» y el del arco) van más grandes en el teléfono, de 20 a 22 pt (eran de 14 a 16, unos 6 px). El del arco va en una placa del tamaño de su texto, de uno o dos renglones: roja con letra blanca si el tubo queda arriba en AP, oscura si no. Era texto rojo sobre el centro rojo del mapa. La placa elige la esquina del arco que menos pisa fichas, nombres, rótulos y el borde, y si nada estorba queda arriba a la derecha, como siempre. Los nombres esquivan los tres rótulos: en Zona Segura, el del estudiante tapaba «CABEZA» y se leía un solo texto revuelto.
  * **El medidor** cuenta aparte, como «repartidos», los pares que se reparten los toques donde se montan (`IReparteToques`): una ficha y la zona del arco.
* **Aviso de pantalla chica:** sigue, por la letra y las imágenes. Ahora dice «En esta se pueden jugar, pero la letra y las imágenes quedan chicas»; antes decía que en varios minijuegos también los botones y controles quedaban chicos (`SimulatorView.js`, sección 15.3.21).
* **Resultado (844×390, caso 1 de cada juego, el mismo método que en la etapa 1):** controles de menos de 44 px, de todos los que tiene el juego. En negrita, los 10 de esta etapa.

| Juego | Normal | Compacto |
|---|---|---|
| Centinela Dosimétrico (`m2_s1`) | 10 de 10 | 0 de 10 |
| Ortogonalidad y Láser (`m4_s2`) | 17 de 18 | 0 de 18 |
| Navegador del Arco (`m3_s3`) | 22 de 23 | 0 de 23 |
| Comando Isocentro (`m1_s3`) | 11 de 12 | 0 de 12 |
| Muñeca y Manos (`m5_s2`) | 22 de 23 | 0 de 23 |
| **Sala Segura (`m1_s1`)** | 16 de 19 | **0 de 16** |
| **Control del Haz (`m1_s2`)** | 14 de 16 | **0 de 16** |
| **Escáner de Blindaje (`m2_s2`)** | 18 de 28 | **0 de 28** |
| **Zona Segura 5-P (`m2_s3`)** | 16 de 19 | **0 de 19** |
| **Arquitecto del Haz (`m3_s1`)** | 15 de 20 | **0 de 20** |
| **Maestro de Consola (`m3_s2`)** | 16 de 17 | **0 de 17** |
| **Estación Cadera (`m4_s1`)** | 9 de 12 | **0 de 12** |
| **Mortaja y Barrido 3D (`m4_s3`)** | 17 de 19 | **0 de 19** |
| **Hombro y Codo (`m5_s1`)** | 16 de 17 | **0 de 17** |
| **Desafío Espinal (`m5_s3`)** | 15 de 16 | **0 de 16** |
| **Total** | **234 de 269** | **0 de 266** |

* **En el diseño compacto:** el control más chico de los 15 es la zona del arco de Zona Segura, de 47×50 px, porque esa sala se ve algo más chica; los demás miden 48 px o más. Ninguno queda encimado ni fuera de la vista. En Sala Segura y Zona Segura, el medidor cuenta como «repartidos» la ficha cercana al arco y la zona del arco (de 25×6 a 36×9 px).
* **En el diseño normal no cambió nada:** 234 de 269, como en la etapa 1. En 844×390, solo Sala Segura tiene controles encimados, los de antes: en la silueta, el dosímetro sobre el protector tiroideo y el delantal (13×3 y 13×15 px), que también se tocan en su nombre, y el disco del ayudante sobre la zona del arco (22×22 px), que se toma primero porque se ve.
* **Otros tamaños (`Solapes()` y `Medir()`, los 10 juegos de esta etapa):** en ninguno hay controles encimados ni fuera de la vista. En 844×334 y 792×390, como en 844×390, los controles miden 44 px o más; en 792×334 hay de 43 px, y en 812×292 y 482×293, de unos 41 y 31 px, por la escala del lienzo, como en la etapa 1. En Sala Segura y Zona Segura, la ficha cercana al arco y la zona del arco se reparten los toques en todos los tamaños. Las dos salas se volvieron a medir al final; los otros 8 juegos, antes de los últimos cambios de la sala, que no tocan sus controles.
* **Verificación (2026-12-13):**
  * Unity compila sin errores ni avisos y pasan las 80 pruebas EditMode. Pasan `npm run lint` y las 78 pruebas unitarias.
  * El puente jugó en el editor los 15 juegos en los dos diseños, el compacto con la vista en 844×390: los 30, aprobados y sin errores. Control del Haz y Zona Segura quedan debajo de 100 (de 95 a 97 y de 85 a 86, en el editor y en el navegador, según los casos que salen), como antes de esta etapa: el puente no busca el mejor puntaje.
  * En el editor, en 844×390: las piezas soltadas en Escáner, Arquitecto y Mortaja (las medidas de arriba), y `Solapes()` en cada etapa de Desafío Espinal, Hombro y Codo, Mortaja, Arquitecto y Escáner, sin controles encimados ni fuera de la vista. Con capturas, las salas de Sala Segura, Centinela, Zona Segura y Estación Cadera en el diseño compacto, y las de Sala Segura y Zona Segura en el normal, en 1280×720: ningún nombre encimado ni sobre los rótulos, y la placa del arco se lee.
  * `npm run play:webgl -- --celular`, con el build de desarrollo: los 15 juegos, perfectos, con `layout=compact` y sin avisos nuevos de Unity. El iframe midió 482×293 px en la página y 792×390 en pantalla completa, con la franja del botón de salir.
  * `npm run play:webgl` en el diseño normal: los 15, perfectos, sin avisos nuevos de Unity.
  * Las suites E2E 02, 19, 26, 32, 36, 39 y 55, en una SQLite temporal y con el build de producción nuevo: 38 de 38. La 19 comprueba además el texto nuevo del aviso de pantalla chica.

### 15.4 Pipeline de Compilación y Renderizado Documental
Para regenerar los PDFs oficiales tras cualquier modificación en los textos en Markdown:
```bash
# Compilar todos los documentos Markdown a PDF en client/public/documents/
node public/documents/convert.js
```
El script aplica reglas CSS de paginación para evitar cortes viudos en títulos, formatea tablas médicas con bordes cian de alto contraste y embebe las imágenes clínicas en resolución nativa para impresión profesional.
* **Se puede ejecutar desde `ArcoC`** (rutas relativas al script). El servidor local de `md-to-pdf` usa `ArcoC` como raíz (`basedir`), así las imágenes `../../client/public/images/...` de los `.md` quedan dentro del PDF. Hasta el 2026-12-10 no se embebían: los PDF mostraban un ícono roto con el texto alternativo (lectura 2 pasó de 0,2 a 8,5 MB al corregirlo).
* **Sin LaTeX:** `md-to-pdf` no renderiza fórmulas `$…$`; se escriben en texto plano con símbolos Unicode (≥, ≤, μ, ², ₄, ±, →).
* **Guiones de video (2026-12-10):** `docs/guiones/guion_modulo_5.md` (videos por producir) quedó con las mismas cifras verificadas, en el prompt y en la «Solo Locución Limpia». La sección final de minijuegos de `guion_modulo_4.md` y `guion_modulo_5.md` ahora resume los juegos 2D actuales con sus códigos reales y remite a `docs/rediseno_minijuegos.md`. El video M2 V3 ya publicado sigue diciendo 25x: corregirlo exige volver a producirlo.
* **Cifras corregidas (2026-12-10):** las lecturas y la guía de bolsillo usan las cifras verificadas de `docs/rediseno_minijuegos.md` (sección 2): dispersión del lado del tubo «varias veces mayor» (2,7–10×) en lugar de 25×; tubo arriba ≈5× a la altura de los ojos en lugar de «triplica»; pulsado sin porcentajes por marca (hasta −72 % en un ensayo); Cine «multiplica la dosis»; rejilla en pediatría 20–47 % y criterio por tamaño; mini arco: salida del equipo 0,7 frente a 10 mGy y cerca del doble de dosis en las manos (no 10×); radio distal con PA ~11°, lateral ~22°, tangencial dorsal y oblicuas a 45°; código de colores de frenos según el fabricante; Yeo et al. 2014; límites de dosis atribuidos a ICRP 103/118 y OIEA GSR Part 3 (la Resolución 1811 de 2025 reglamenta equipos y licencias); sin las cifras no verificadas (88,9 % del collar, giro de cabeza a 90°, 85 % de carcinomas papilares, IMC > 40 en la cadera).
* **Descripciones de los videos publicados (2026-12-14):** las del `m2_v3` y el `m3_v3` en `courseConfig.js` ya no dicen «25x torso» (sin fuente; ahora «de ese lado la dispersión es varias veces mayor») ni «palancas por color» (el código de colores depende del fabricante; ahora «según la leyenda de cada equipo»). Yeo et al. se cita como **2014** (*ANZ J Surg*), no 2013, en las descripciones, la pregunta del examen sobre comunicación (volver a ejecutar `npm run seed:questions`), `guion_modulo_3.md` y la justificación. **Los videos `m2_v3` y `m3_v3` de HeyGen siguen diciendo «25 veces» y mostrando el código de colores como universal:** corregirlos requiere volver a producirlos.

---

## 16. Flujo de Trabajo con Git (Ramas, Versiones y Limpieza)

Regla general: **cada rama tiene una sola función y desaparece cuando la cumple.** No se crean ramas «por si acaso».

### 16.1 Ramas
* **`main`** es la única rama permanente. Siempre debe estar verde: lint sin errores y la suite E2E pasando en SQLite y en PostgreSQL. De ella se despliega.
* **Ramas de trabajo:** una por propósito, de vida corta y con un nombre que diga para qué existen.

| Prefijo | Para | Ejemplo |
| :--- | :--- | :--- |
| `feature/` | Una funcionalidad o una fase del plan | `feature/fase-2-seguimiento` |
| `fix/` | Una corrección | `fix/main-tras-merge-5` |
| `docs/` | Solo documentación | `docs/flujo-git-e-infraestructura` |
| `chore/` | Mantenimiento: dependencias, CI, limpieza | `chore/node-24` |
| `test/` | Solo pruebas | `test/pruebas-unitarias` |

* Las sesiones paralelas de Claude Code trabajan en ramas `claude/<nombre>` dentro de `.claude/worktrees/`. Siguen la misma regla: al fusionar su PR se borra la rama y se quita el worktree.

### 16.2 Ciclo de una rama
1. Partir de `main` actualizado (`git pull --ff-only`).
2. Commits con mensajes descriptivos en español (`tipo: resumen`), con `DOCUMENTATION.md` al día en el mismo trabajo.
3. Antes de fusionar, en `ArcoC/`, correr estos comandos (los mismos que el CI):
   * `npm ci`
   * `npm run lint` (backend y frontend) y `npm run test:unit`
   * `npm test` (SQLite)
   * `npm run test:pg` (PostgreSQL)

   Si hay otras sesiones trabajando, tomar antes el cerrojo compartido `%TEMP%\arcoc-e2e.lock`. O correr la suite en otros puertos: `E2E_API_PORT=5100 E2E_WEB_PORT=3100 npx playwright test` levanta su propio backend y frontend en esos puertos. La base, en cambio, sigue siendo `database.sqlite`, la misma de la otra corrida y del servidor de desarrollo. Para una base propia: `E2E_API_PORT=5100 E2E_WEB_PORT=3100 npm run test:sqlite` (sección 13). Hasta el 2026-12-12 este párrafo decía que cada corrida tenía su base. Los helpers leen los orígenes de [`tests/helpers/urls.js`](tests/helpers/urls.js); ningún test usa `localhost:5000` ni `localhost:3000` fijos.
   * **El frontend recibe también `NEXT_PUBLIC_SOCKET_URL`:** `playwright.config.js` lo apunta al backend de la corrida.
     * **El problema (corregido el 2026-12-11):** Next toma las variables del proceso antes que las de `client/.env.local`. Antes solo se pasaba `NEXT_PUBLIC_API_URL`, así que el socket de la supervisión seguía en el puerto 5000 del `.env.local`.
     * **El síntoma:** en otros puertos, la página del examen fallaba al conectarse. La suite 55 (axe) lo veía como errores de consola. El CI no lo notaba porque usa el puerto 5000 y no tiene `.env.local`.
   * **Suite 43, en la misma revisión:** comparaba la URL por defecto de `scripts/load-test.mjs` con el backend de la corrida. Ese valor es fijo (`http://localhost:5000`), así que la prueba fallaba en otros puertos. Ahora compara con el valor fijo del script. La corrida real ya pasaba `--url` con el backend de la suite.
4. Fusionar en `main` (PR en GitHub o `git merge --no-ff` local) y subir.
5. **Podar:** borrar la rama local (`git branch -d`) y la remota (`git push origin --delete <rama>`), y quitar su worktree (`git worktree remove`, luego `git worktree prune`).

**Conflictos en `package-lock.json`:** no se elige una versión a mano. Se regenera con `npm install` y se comprueba con `npm ci`. El merge del PR #5 perdió así la dependencia `@vladmandic/face-api` y dejó `main` sin poder instalarse limpio hasta que se regeneró.

### 16.3 Respaldos y versiones
* **Trabajo no fusionado que vale la pena conservar:** antes de borrar la rama, crear una etiqueta anotada `git tag -a archive/<nombre> -m "<por qué se guarda>"` y subirla con `git push origin archive/<nombre>`. La rama se borra y el trabajo queda recuperable.
* **Hitos:** al cerrar cada fase se crea una etiqueta anotada `vX.Y.Z` sobre `main`, opcionalmente con una *GitHub Release* que resuma la fase. Sirve de punto de retorno.
* **Numeración:** se usa `0.x` mientras la plataforma no esté en producción. `v1.0.0` será el lanzamiento con los 5 módulos completos. La versión oficial es la etiqueta: el campo `version` de los `package.json` no se usa, porque no se publican en npm.

| Etiqueta | Hito |
| :--- | :--- |
| `v0.1.0` | Módulo 1 integrado con el simulador, protección de contenido y reglas anti-trampa |
| `v0.2.0` | Fase 0: paridad PostgreSQL, migraciones, CI y arreglos del estudiante (con los PR #3, #4 y #6) |
| `v0.3.0` | Fase 1: promociones, matrícula por enlace, gestión de cuentas, correo y bitácora. Incluye la migración a `@vladmandic/face-api` (PR #5) y la reparación de `main` tras ese merge |
| `v0.4.0` | Fase 2: malla de 30 pasos, todo minijuego con partida obligatoria, examen sin preguntas repetidas, preparación del lanzamiento, seguimiento del avance por promoción y ficha del estudiante |
| `v0.5.0` | Fase 3: modo revisión del administrador en el curso y estudiantes de prueba (fuera de estadísticas, actas, CSV, sellos y verificación; reiniciar, llevar a un paso y copiar el estado). Incluye la corrección de las clases CSS que faltaban |
| `v0.6.0` | Fase 4: «Reportar un problema» con bandeja de casos del admin, reintentos auditados (reabrir pasos y conceder intentos del examen) y detalle de errores de las partidas del simulador |
| `v0.7.0` | Fase 5: bandeja de alertas del admin (posponer, descartar, historial) y correos de refuerzo aprobados por el admin (vista previa, envío en grupo, plantillas editables y límite por estudiante) |
| `v0.8.0` | Fase 6: experiencia del estudiante (correcciones de cámara y móvil, «Mi progreso» con historial de puntos, preguntas frecuentes, videos que retoman donde quedó el estudiante con subtítulos, práctica libre de los minijuegos finalizados y avisos dentro de la plataforma) |

### 16.4 Auditoría rápida
* `git branch -a` y `git worktree list`: fuera de una tarea en curso solo debe aparecer `main`.
* `git branch --merged main`: todo lo que aparezca, salvo `main`, se puede borrar.

### 16.5 Configuración recomendada en GitHub
La aplica el dueño del repositorio en *Settings*:
* **General → Pull Requests → Automatically delete head branches:** GitHub borra la rama al fusionar el PR.
* **Branches → protección de `main`** (cuando el CI pueda ejecutarse): exigir PR y checks en verde antes de fusionar.

### 16.6 Configuración común del monorepo
En la raíz, compartida por la plataforma y el simulador:

| Archivo | Para qué |
| :--- | :--- |
| `.editorconfig` | UTF-8, salto de línea final y sangría de 2 espacios (4 en C#). Los `.ps1` llevan BOM porque PowerShell 5.1 lo necesita para leer las tildes. No toca los archivos que serializa Unity. |
| `.gitattributes` | `* text=auto` (el repositorio guarda todo con LF) y los binarios (imágenes, videos, fuentes, `.fbx`, `.sqlite`) marcados como tales. Los atributos propios siguen en `ArcoC/.gitattributes` (LF en los scripts del servidor) y `Simulador_ArcoEnC_M01/.gitattributes` (YAML de Unity). |
| `.gitignore` | Sistema operativo, editores, `node_modules/` y lo personal de Claude Code (`.claude/worktrees/`, `.claude/settings.local.json`). Cada proyecto conserva su propio `.gitignore`. |
| `.nvmrc` | Versión mayor de Node (26), la de las imágenes Docker. La usan el CI y `nvm use`. `ArcoC/package.json` exige `node >= 22` en `engines`. |
| `.claude/launch.json` | Arranca la API (puerto 5000) y el frontend (3000) desde Claude Code: `arcoc-api` y `arcoc-web`. |
| `.github/pull_request_template.md` | Lista de verificación de cada PR: lint, pruebas, documentación, `.env.example` y una sola función por rama. |

---

*C-Arm Master MVP — v0.5.0 (Fase 3; numeración de versiones en la sección 16.3). Documentación consolidada y actualizada al 24 de noviembre de 2026.*
