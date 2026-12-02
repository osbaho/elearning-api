import { API_ORIGIN } from './urls.js';
/**
 * Inicia sesión por el formulario. El recorrido guiado de bienvenida del curso queda marcado como visto
 * (su capa bloquea los clics); las pruebas que lo revisan pasan { showTour: true }.
 */
export async function performLogin(page, email = 'student@test.com', password = 'student123', reset = true, { showTour = false } = {}) {
  if (!showTour) {
    await page.addInitScript(() => {
      if (window.top === window) localStorage.setItem('tour_completed_arco', 'true');
    });
  }
  if (reset) {
    try {
      await page.request.post(`${API_ORIGIN}/api/test-reset`, {
        data: { email, password },
        headers: {
          'x-test-secret': process.env.TEST_RESET_SECRET || 'test-reset-secret-local'
        }
      });
    } catch {
      // Ignore if test-reset is unavailable
    }
  }

  await page.goto('/login');
  await page.fill('#email', email);
  await page.fill('#password', password);
  await page.click('button[type="submit"]');
  await page.waitForURL(/\/(course|onboarding|admin)/);
}

export async function resetStudentState(request, options = {}) {
  const {
    email = 'student@test.com',
    password = 'student123',
    name,
    reserve_points,
    exam_attempts,
    exam_score,
    is_onboarded,
    complete_course,
    pass_exam
  } = options;

  const res = await request.post(`${API_ORIGIN}/api/test-reset`, {
    data: {
      email,
      password,
      name,
      reserve_points,
      exam_attempts,
      exam_score,
      is_onboarded,
      complete_course,
      pass_exam
    },
    headers: {
      'x-test-secret': process.env.TEST_RESET_SECRET || 'test-reset-secret-local'
    }
  });
  return res.json();
}

/**
 * Token de sesión de una respuesta de /api/login, leído de la cookie que fija (el token ya no viaja
 * en el cuerpo: auditoría 2026-11-30, S-05). Para pruebas que lo envían como `Authorization: Bearer`.
 */
export function sessionTokenFrom(response) {
  const header = response.headersArray().find((h) => h.name.toLowerCase() === 'set-cookie' && /^token=/.test(h.value));
  return header ? decodeURIComponent(header.value.split(';')[0].slice('token='.length)) : null;
}
