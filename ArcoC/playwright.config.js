import { defineConfig, devices } from '@playwright/test';

// Reutilizar los servidores que ya estén corriendo agiliza el desarrollo, pero esos servidores
// usan la base de desarrollo (SQLite). En CI y al probar contra PostgreSQL (DATABASE_URL,
// npm run test:pg) siempre se levantan servidores nuevos con el entorno de la prueba.
const reuseExistingServer = !process.env.CI && !process.env.DATABASE_URL && !process.env.E2E_API_PORT && !process.env.E2E_WEB_PORT;

// Endpoints de prueba (/api/test-reset, /api/add-points): la suite los habilita solo en el backend
// que levanta ella misma, sin tocar el .env (que en producción debe dejarlos apagados). Ver
// server/config/testEndpoints.js. El secreto es el mismo que envían los helpers de tests/.
const TEST_RESET_SECRET = process.env.TEST_RESET_SECRET || 'test-reset-secret-local';

// Puertos de la suite: 5000 (backend) y 3000 (frontend) por defecto. Con E2E_API_PORT y E2E_WEB_PORT
// dos checkouts pueden correr la suite a la vez, cada uno con su backend y su frontend. La base no cambia:
// sigue siendo database.sqlite salvo que se pase SQLITE_PATH (npm run test:sqlite usa una temporal).
// Los helpers de tests/ leen los orígenes de E2E_API_ORIGIN / E2E_WEB_ORIGIN (tests/helpers/urls.js).
const API_PORT = Number(process.env.E2E_API_PORT || 5000);
const WEB_PORT = Number(process.env.E2E_WEB_PORT || 3000);
const API_ORIGIN = `http://localhost:${API_PORT}`;
const WEB_ORIGIN = `http://localhost:${WEB_PORT}`;
process.env.E2E_API_ORIGIN = API_ORIGIN;
process.env.E2E_WEB_ORIGIN = WEB_ORIGIN;
const customPorts = API_PORT !== 5000 || WEB_PORT !== 3000;

export default defineConfig({
  testDir: './tests/e2e',
  // Comprueba antes de empezar que el backend tenga los endpoints de prueba (p. ej. uno de
  // desarrollo reutilizado que se arrancó sin ellos) y explica cómo arreglarlo
  globalSetup: './tests/global-setup.js',
  timeout: 45000,
  fullyParallel: false,
  forbidOnly: !!process.env.CI,
  retries: process.env.CI ? 2 : 0,
  workers: 1,
  reporter: 'list',
  use: {
    baseURL: WEB_ORIGIN,
    trace: 'on-first-retry',
    launchOptions: {
      args: [
        '--use-fake-ui-for-media-stream',
        '--use-fake-device-for-media-stream'
      ]
    }
  },
  projects: [
    {
      name: 'chromium',
      use: { ...devices['Desktop Chrome'] },
    },
  ],
  webServer: [
    {
      command: 'node server.js',
      url: `${API_ORIGIN}/api/health`,
      // Sin el resumen diario automático: la suite lo dispara con /api/test-digest para días concretos
      env: {
        ENABLE_TEST_ENDPOINTS: '1', TEST_RESET_SECRET, ADMIN_DIGEST_ENABLED: '0',
        PORT: String(API_PORT),
        // Con puertos propios, el backend acepta y enlaza al frontend de esta corrida
        ...(customPorts ? { ALLOWED_ORIGINS: WEB_ORIGIN, CLIENT_URL: WEB_ORIGIN } : {}),
      },
      reuseExistingServer,
      stdout: 'pipe',
      stderr: 'pipe',
      timeout: 30000,
    },
    {
      command: `npm --workspace=client run dev -- -p ${WEB_PORT}`,
      url: WEB_ORIGIN,
      // También el socket de la supervisión: sin esto, Next toma NEXT_PUBLIC_SOCKET_URL de client/.env.local
      // (puerto 5000) y, con E2E_API_PORT, el examen intenta conectarse a otro backend (o a ninguno)
      env: { NEXT_PUBLIC_API_URL: `${API_ORIGIN}/api`, NEXT_PUBLIC_SOCKET_URL: API_ORIGIN },
      reuseExistingServer,
      stdout: 'pipe',
      stderr: 'pipe',
      timeout: 45000,
    },
  ],
});
