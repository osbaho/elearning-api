const CONNECTION_ERROR = 'Error de conexión con el servidor.';

/**
 * Llamada al API con la cookie de sesión. Nunca lanza por errores HTTP: devuelve
 * { ok, status, data, error } con el mensaje del servidor (o uno genérico). Sin conexión, status es 0.
 */
export async function apiRequest(path, { method = 'GET', body } = {}) {
  try {
    const res = await fetch(`${process.env.NEXT_PUBLIC_API_URL}${path}`, {
      method,
      credentials: 'include',
      headers: body !== undefined ? { 'Content-Type': 'application/json' } : undefined,
      body: body !== undefined ? JSON.stringify(body) : undefined,
    });
    let data = null;
    try { data = await res.json(); } catch { /* respuesta sin JSON */ }
    return {
      ok: res.ok,
      status: res.status,
      data,
      error: res.ok ? null : (data?.error || `Error ${res.status}`),
    };
  } catch {
    return { ok: false, status: 0, data: null, error: CONNECTION_ERROR };
  }
}

/** Nombre de archivo de una cabecera Content-Disposition (`filename="x.pdf"` o `filename=x.pdf`), o null. */
export function filenameFromDisposition(header) {
  const match = /filename="?([^";]+)"?/i.exec(header || '');
  return match ? match[1].trim() : null;
}

/**
 * Descarga un archivo del API (PDF, CSV) con la sesión. El nombre lo pone el servidor en Content-Disposition
 * (server.js lo expone por CORS); `fallbackName` es solo para una respuesta que no lo traiga. Si la descarga
 * falla, lanza un Error con el mensaje del servidor o el de conexión.
 */
export async function downloadFromApi(path, fallbackName) {
  let res;
  try {
    res = await fetch(`${process.env.NEXT_PUBLIC_API_URL}${path}`, { credentials: 'include' });
  } catch {
    throw new Error(CONNECTION_ERROR);
  }
  if (!res.ok) {
    let message = `Error ${res.status}`;
    try { message = (await res.json()).error || message; } catch { /* sin JSON */ }
    throw new Error(message);
  }
  const blob = await res.blob().catch(() => { throw new Error(CONNECTION_ERROR); });
  const url = window.URL.createObjectURL(blob);
  const a = document.createElement('a');
  a.href = url;
  a.download = filenameFromDisposition(res.headers.get('Content-Disposition')) || fallbackName;
  document.body.appendChild(a);
  a.click();
  a.remove();
  window.URL.revokeObjectURL(url);
}

/** Fecha y hora legibles (es-CO) para valores ISO o 'AAAA-MM-DD HH:MM:SS' en UTC. */
export function formatDateTime(value) {
  if (!value) return '—';
  const normalized = typeof value === 'string' && /^\d{4}-\d{2}-\d{2} \d{2}:\d{2}/.test(value)
    ? `${value.replace(' ', 'T')}Z`
    : value;
  const date = new Date(normalized);
  return Number.isNaN(date.getTime()) ? String(value) : date.toLocaleString('es-CO');
}

/** «hace 5 min», «hace 3 h», «hace 2 días»: para columnas angostas (la fecha exacta va en un title). */
export function formatRelative(value, now = Date.now()) {
  if (!value) return '—';
  const ms = now - new Date(value).getTime();
  if (Number.isNaN(ms)) return String(value);
  const minutes = Math.floor(ms / 60000);
  if (minutes < 1) return 'hace un momento';
  if (minutes < 60) return `hace ${minutes} min`;
  const hours = Math.floor(minutes / 60);
  if (hours < 24) return `hace ${hours} h`;
  const days = Math.floor(hours / 24);
  return days === 1 ? 'hace 1 día' : `hace ${days} días`;
}

/** 'AAAA-MM-DD' → 'DD/MM/AAAA'. */
export function formatDay(isoDate) {
  if (!isoDate) return '—';
  const [y, m, d] = String(isoDate).slice(0, 10).split('-');
  return d && m && y ? `${d}/${m}/${y}` : String(isoDate);
}
