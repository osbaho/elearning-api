# elearning-api — C-Arm Master

Plataforma web de capacitación médica en el **manejo del Arco en C y protección radiológica**. Tiene:

- curso secuencial de 5 módulos y 30 pasos (videos y minijuegos);
- simulador Unity WebGL;
- examen final supervisado por cámara;
- constancia verificable;
- panel de administración para la institución (promociones, matrícula, seguimiento, actas).

## Estructura del monorepo

| Carpeta | Qué es |
| :--- | :--- |
| [`ArcoC/`](ArcoC) | La plataforma: API Express (`server/`, `server.js`), frontend Next.js (`client/`), pruebas Playwright (`tests/`), despliegue con Docker y Caddy (`deploy/`, `docker-compose*.yml`) |
| [`Simulador_ArcoEnC_M01/`](Simulador_ArcoEnC_M01) | Proyecto Unity 6 del simulador, que se publica como build WebGL. Una sola escena (`Assets/Simulador/Simulador.unity`) corre los 15 minijuegos; `Herramientas/` guarda scripts de medición que usan el editor abierto |

## Documentación

- [`ArcoC/docs/REQUERIMIENTOS_SERVIDOR.md`](ArcoC/docs/REQUERIMIENTOS_SERVIDOR.md): qué servidor, dominio y correo contratar para el piloto, cuántas personas aguanta y qué necesita cada estudiante, con cifras medidas.
- [`ArcoC/docs/GUIA_DE_MONTAJE.md`](ArcoC/docs/GUIA_DE_MONTAJE.md): el paso a paso para poner la plataforma en un servidor nuevo, desde contratarlo hasta abrirla a estudiantes. GitHub la ensaya en un Ubuntu limpio (flujo «Ensayo del montaje»).
- [`ArcoC/docs/GUIA_BUILD_MINIJUEGOS.md`](ArcoC/docs/GUIA_BUILD_MINIJUEGOS.md): cómo hacer el build de los minijuegos aparte, empaquetarlo, revisarlo y juntarlo con la plataforma en tu equipo y en el servidor.
- [`ArcoC/GUIA_DEL_SERVIDOR.md`](ArcoC/GUIA_DEL_SERVIDOR.md): la operación del servidor ya montado: actualizar, publicar contenido, registros y el día del despliegue.
- [`ArcoC/DOCUMENTATION.md`](ArcoC/DOCUMENTATION.md): la referencia completa. Cubre arquitectura, base de datos, reglas del curso y del examen, proctoring, constancias, panel de administración, seguridad, despliegue, pruebas y flujo de Git.
- [`AUDITORIA.md`](AUDITORIA.md): auditoría técnica del proyecto, con el estado de cada hallazgo.
- [`PLAN_DE_MEJORAS.md`](PLAN_DE_MEJORAS.md): plan de mejoras y optimización de la API y del simulador, por nivel de impacto y con el estado de cada punto.

## Inicio rápido (desarrollo)

Desde `ArcoC/`:

```bash
npm ci
```

```bash
cp .env.example .env
```

```bash
npm run seed && npm run seed:questions
```

```bash
npm run dev:server
```

```bash
npm run dev:client
```

El backend queda en `http://localhost:5000` y el frontend en `http://localhost:3000`. Hay que definir `JWT_SECRET` en `.env` y el mismo valor en el entorno del frontend.

## Pruebas

Desde `ArcoC/`:

```bash
npm run lint
```

```bash
npm run test:unit
```

```bash
npm test
```

```bash
npm run test:pg
```

```bash
npm run test:sqlite
```

- `lint`: ESLint del backend, las pruebas y los scripts (`ArcoC/eslint.config.mjs`) y del frontend (`client/eslint.config.mjs`).
- `test:unit`: lógica pura del servidor (`tests/unit/`), en segundos y sin levantar servidores.
- `npm test`: suite E2E sobre SQLite. Levanta sus propios servidores.
- `test:pg`: la misma suite sobre un PostgreSQL desechable.
- `test:sqlite`: la misma suite sobre un SQLite temporal, sembrado como el de PostgreSQL. `npm test` usa `database.sqlite`, la base de desarrollo.

El CI ([`.github/workflows/ci.yml`](.github/workflows/ci.yml)) corre el lint, las pruebas unitarias y las dos suites E2E en cada PR, con la versión de Node de [`.nvmrc`](.nvmrc).

## Configuración común

En la raíz están `.editorconfig`, `.gitattributes`, `.gitignore`, `.nvmrc` y la plantilla de PR (`.github/pull_request_template.md`). Cada proyecto conserva además sus propios `.gitignore` y `.gitattributes`. El detalle está en la sección 16.6 de `DOCUMENTATION.md`.

## Flujo de trabajo con Git

Cada rama tiene una sola función y se borra al cumplirla. La guía completa está en la sección 16 de `DOCUMENTATION.md`:

- `main` es la única rama permanente y siempre está en verde.
- Las ramas de trabajo parten de `main` y llevan un prefijo según su propósito: `feature/`, `fix/`, `docs/`, `chore/` o `test/`.
- Todo cambio entra por PR con el CI en verde.
- Al fusionar, GitHub borra la rama remota (está activado «Automatically delete head branches»). La rama local y su worktree se borran a mano.
