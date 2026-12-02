// Orígenes del backend y del frontend de la suite. Por defecto, los puertos fijos 5000 y 3000; con
// E2E_API_PORT / E2E_WEB_PORT (los fija playwright.config.js) dos checkouts pueden correr la suite a la
// vez sin chocar: cada uno levanta su backend, su frontend y su base en otros puertos.
export const API_ORIGIN = process.env.E2E_API_ORIGIN || 'http://localhost:5000';
export const WEB_ORIGIN = process.env.E2E_WEB_ORIGIN || 'http://localhost:3000';
export const API_URL = `${API_ORIGIN}/api`;
