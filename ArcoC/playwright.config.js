import { defineConfig, devices } from '@playwright/test';

// Reutilizar los servidores que ya estén corriendo agiliza el desarrollo, pero esos servidores
// usan la base de desarrollo (SQLite). En CI y al probar contra PostgreSQL (DATABASE_URL,
// npm run test:pg) siempre se levantan servidores nuevos con el entorno de la prueba.
const reuseExistingServer = !process.env.CI && !process.env.DATABASE_URL;

// Endpoints de prueba (/api/test-reset, /api/add-points): la suite los habilita solo en el backend
// que levanta ella misma, sin tocar el .env (que en producción debe dejarlos apagados). Ver
// server/config/testEndpoints.js. El secreto es el mismo que envían los helpers de tests/.
const TEST_RESET_SECRET = process.env.TEST_RESET_SECRET || 'test-reset-secret-local';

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
    baseURL: 'http://localhost:3000',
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
      url: 'http://localhost:5000/api/health',
      // Sin el resumen diario automático: la suite lo dispara con /api/test-digest para días concretos
      env: { ENABLE_TEST_ENDPOINTS: '1', TEST_RESET_SECRET, ADMIN_DIGEST_ENABLED: '0' },
      reuseExistingServer,
      stdout: 'pipe',
      stderr: 'pipe',
      timeout: 30000,
    },
    {
      command: 'npm --workspace=client run dev',
      url: 'http://localhost:3000',
      reuseExistingServer,
      stdout: 'pipe',
      stderr: 'pipe',
      timeout: 45000,
    },
  ],
});
