import { useCallback, useEffect, useState } from 'react';
import { apiRequest } from './api';

// Una sola petición por página: los documentos cambian solo con un despliegue
let cached = null;

/**
 * Documentos legales y textos de la autorización (GET /api/legal, Fase 7). `reload` vuelve a
 * pedir la versión vigente (por ejemplo, si el servidor respondió LEGAL_VERSION_OUTDATED).
 */
export function fetchLegalInfo({ reload = false } = {}) {
  if (!cached || reload) {
    cached = apiRequest('/legal').then((res) => {
      if (!res.ok) cached = null;
      return res;
    });
  }
  return cached;
}

/** { info, error, reload }: info = { version, updatedOn, draft, contact, consent, documents }. */
export function useLegalInfo() {
  const [state, setState] = useState({ info: null, error: null });
  const load = useCallback((reload = false) => fetchLegalInfo({ reload }).then((res) => {
    setState(res.ok ? { info: res.data, error: null } : { info: null, error: res.error });
  }), []);

  useEffect(() => {
    load();
  }, [load]);

  return { ...state, reload: () => load(true) };
}
