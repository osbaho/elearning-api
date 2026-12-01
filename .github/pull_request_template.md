## Qué cambia

<!-- Una o dos frases: qué cambia y por qué. -->

## Cómo se verificó

- [ ] `npm run lint` (backend y frontend) y `npm run test:unit`
- [ ] `npm test` (E2E sobre SQLite) y `npm run test:pg` (PostgreSQL), con el candado `%TEMP%\arcoc-e2e.lock`
- [ ] Simulador: compila en Unity 6000.6.10f1 (si se tocó `Simulador_ArcoEnC_M01/`)

## Checklist

- [ ] La rama tiene un solo propósito (`feature/`, `fix/`, `docs/`, `chore/` o `test/`)
- [ ] `ArcoC/DOCUMENTATION.md` refleja el cambio (reglas, variables de entorno, conteo de pruebas)
- [ ] `.env.example` actualizado si cambiaron variables de entorno
- [ ] Sin secretos ni datos personales en el diff
