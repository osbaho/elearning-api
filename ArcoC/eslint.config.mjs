// ESLint del backend, las pruebas y los scripts de ArcoC (npm run lint:server).
// El frontend tiene su propia configuración en client/eslint.config.mjs (reglas de Next.js).
import js from '@eslint/js';
import globals from 'globals';

export default [
  {
    ignores: [
      'client/**',
      'node_modules/**',
      'public/**',
      'deploy/**',
      'docs/**',
      'test-results/**',
      'playwright-report/**',
      'tests/screenshots/**',
      'scripts/pg-test/node_modules/**',
    ],
  },
  js.configs.recommended,
  {
    files: ['**/*.js', '**/*.mjs'],
    languageOptions: {
      ecmaVersion: 'latest',
      sourceType: 'module',
      globals: { ...globals.node },
    },
    rules: {
      // Un argumento sin usar que empieza con _ es intencional (p. ej. el _next del manejador de errores de Express)
      'no-unused-vars': ['error', { argsIgnorePattern: '^_', varsIgnorePattern: '^_' }],
      eqeqeq: ['error', 'always', { null: 'ignore' }],
      'no-var': 'error',
      'prefer-const': 'error',
    },
  },
  {
    // Las pruebas E2E también ejecutan código dentro de la página (page.evaluate)
    files: ['tests/**/*.js'],
    languageOptions: { globals: { ...globals.node, ...globals.browser } },
  },
  {
    // Videos provisionales: el generador evalúa código en la página y las escenas corren en el navegador
    files: ['scripts/provisional-videos/**/*.{js,mjs}'],
    languageOptions: { globals: { ...globals.node, ...globals.browser } },
  },
];
