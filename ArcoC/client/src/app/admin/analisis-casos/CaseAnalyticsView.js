'use client';

import Link from 'next/link';
import { useEffect, useState } from 'react';
import { apiRequest } from '../../../lib/api';

/**
 * Análisis de errores por caso clínico (GET /api/admin/analytics/cases): por fase, cuántas partidas
 * con puntos usaron cada caso del banco, cuántos errores produjo y cuáles fueron los más frecuentes.
 * Un caso marcado tiene el doble de errores por partida que el promedio de su fase: es difícil o está
 * mal planteado, y es el primero que conviene que revise un clínico.
 */
export default function CaseAnalyticsView({ cohort }) {
  const [data, setData] = useState(null);
  const [error, setError] = useState(null);

  useEffect(() => {
    let cancelled = false;
    const params = new URLSearchParams();
    if (cohort && cohort !== 'all') params.set('cohort', cohort);
    apiRequest(`/admin/analytics/cases?${params}`).then((res) => {
      if (cancelled) return;
      if (res.ok) setData(res.data);
      else setError(res.error);
    });
    return () => { cancelled = true; };
  }, [cohort]);

  const backLink = <Link href="/admin" className="text-cyan text-sm" id="link-back-admin">← Volver al panel</Link>;

  if (error) {
    return (
      <div className="container container-wide py-course">
        {backLink}
        <div className="card p-16 mt-16 text-red" id="case-analytics-error">{error}</div>
      </div>
    );
  }
  if (!data) return <div className="container py-course text-center text-secondary">Cargando análisis...</div>;

  return (
    <div className="container container-wide py-course" id="case-analytics">
      {backLink}
      <h1 className="title-lg mt-16 mb-8">Análisis por caso clínico{cohort && cohort !== 'all' ? ` — ${cohort}` : ''}</h1>
      <p className="text-secondary text-sm mb-24">
        Partidas con puntos de los estudiantes (sin práctica libre, partidas anuladas ni estudiantes de prueba). Cada partida
        juega 3 casos del banco de su fase. ⚠️ marca un caso con al menos 3 partidas y el doble de errores por partida que el
        promedio de la fase.
      </p>

      {data.steps.map((step) => (
        <section key={step.stepId} className="card p-16 mb-16" data-step={step.stepId}>
          <div className="flex-between items-center flex-wrap gap-8 mb-8">
            <h2 className="title-sm m-0 text-cyan">{step.title} <span className="text-muted text-xs">({step.stepId})</span></h2>
            <span className="text-xs text-secondary">
              {step.plays} partida(s){step.averageErrorsPerPlay !== null ? ` · ${step.averageErrorsPerPlay} errores por partida en promedio` : ''}
              {step.unattributedErrors > 0 ? ` · ${step.unattributedErrors} error(es) sin caso (builds anteriores)` : ''}
            </span>
          </div>
          <div className="overflow-auto" tabIndex={0} role="region" aria-label={`Casos de ${step.title}`}>
            <table className="admin-table text-xs">
              <thead>
                <tr>
                  <th scope="col">Caso</th><th scope="col">Partidas</th><th scope="col">Abandonadas</th>
                  <th scope="col">Errores</th><th scope="col">Errores por partida</th><th scope="col">Errores más frecuentes</th>
                </tr>
              </thead>
              <tbody>
                {step.cases.map((c) => (
                  <tr key={c.id} data-case={c.id} data-flagged={c.flagged ? 'true' : undefined}>
                    <td>
                      {c.flagged && <span title="Mucho más difícil que los demás casos de la fase" aria-label="Caso marcado">⚠️ </span>}
                      {c.title} <span className="text-muted">({c.id})</span>
                    </td>
                    <td>{c.plays}</td>
                    <td>{c.abandoned}</td>
                    <td>{c.errors}</td>
                    <td>{c.errorsPerPlay === null ? '—' : c.errorsPerPlay}</td>
                    <td>
                      {c.topErrors.length === 0 ? '—' : c.topErrors.map((e) => (
                        <div key={e.code} title={e.message}>{e.code} × {e.count}</div>
                      ))}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </section>
      ))}
    </div>
  );
}
