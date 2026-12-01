'use client';

import { useEffect, useState } from 'react';
import Link from 'next/link';
import { useRouter } from 'next/navigation';
import { formatDay } from '../lib/api';
import SiteFooter from './SiteFooter';

const CODE_PATTERN = /^CARM-[0-9A-F]{12}$/;
const normalize = (value) => String(value || '').trim().toUpperCase();

/**
 * Verificación pública de una constancia (/verificar y /verificar/CARM-…). Es la página que abre el
 * QR de la constancia: un empleador o una institución comprueban aquí que es auténtica. Consulta
 * GET /api/verify/:code, que no devuelve la nota (revisión legal L-12) y solo valida constancias con
 * el examen y la práctica presencial aprobados.
 */
export default function CertificateVerification({ code: initialCode = '' }) {
  const router = useRouter();
  const code = normalize(initialCode);
  const [input, setInput] = useState(code);
  // { status: 'loading' | 'valid' | 'not_found' | 'invalid' | 'error', data? }
  const [result, setResult] = useState(code ? { status: 'loading' } : null);

  useEffect(() => {
    if (!code) return undefined;
    if (!CODE_PATTERN.test(code)) {
      // eslint-disable-next-line react-hooks/set-state-in-effect
      setResult({ status: 'invalid' });
      return undefined;
    }
    let cancelled = false;
    setResult({ status: 'loading' });
    fetch(`${process.env.NEXT_PUBLIC_API_URL}/verify/${encodeURIComponent(code)}`)
      .then(async (res) => {
        if (cancelled) return;
        if (res.status === 404) return setResult({ status: 'not_found' });
        if (!res.ok) return setResult({ status: 'error' });
        const data = await res.json();
        // Otra búsqueda pudo empezar mientras se leía la respuesta: no pisar su resultado
        if (!cancelled) setResult({ status: 'valid', data });
      })
      .catch(() => { if (!cancelled) setResult({ status: 'error' }); });
    return () => { cancelled = true; };
  }, [code]);

  const submit = (e) => {
    e.preventDefault();
    const next = normalize(input);
    if (next) router.push(`/verificar/${encodeURIComponent(next)}`);
  };

  return (
    <>
      <header className="modern-header">
        <div className="header-inner">
          <Link href="/" className="header-logo">🏥 C-Arm Master</Link>
          <nav className="header-nav" aria-label="Navegación principal">
            <Link href="/">Inicio</Link>
          </nav>
        </div>
      </header>

      <main id="contenido" tabIndex={-1} className="container section-narrow py-course">
        <div className="verify-page">
          <h1 className="title-lg mb-8">Verificar una constancia</h1>
          <p className="text-secondary text-sm mb-16">
            Escribe el código que aparece en la constancia (por ejemplo, CARM-1A2B3C4D5E6F) o escanea su QR.
          </p>

          <form onSubmit={submit} className="flex gap-8 mb-24 flex-wrap" id="verify-form">
            <input
              className="form-input flex-1"
              id="verify-code-input"
              aria-label="Código de verificación"
              placeholder="CARM-XXXXXXXXXXXX"
              value={input}
              onChange={(e) => setInput(e.target.value)}
              autoComplete="off"
            />
            <button type="submit" className="btn btn-primary" id="verify-submit" disabled={!input.trim()}>Verificar</button>
          </form>

          {result?.status === 'loading' && <div className="text-secondary text-sm" id="verify-loading">Consultando…</div>}

          {result?.status === 'valid' && (
            <section className="card p-24 verify-result verify-valid" id="verify-result" data-status="valid">
              <h2 className="title-sm text-green mb-16">✅ Constancia válida</h2>
              <dl className="verify-fields">
                <dt>Titular</dt><dd id="verify-name">{result.data.studentName}</dd>
                {result.data.identification && (<><dt>Documento</dt><dd id="verify-id">{result.data.identification}</dd></>)}
                <dt>Institución</dt><dd id="verify-institution">{result.data.institution}</dd>
                <dt>Curso</dt><dd id="verify-program">{result.data.program}</dd>
                <dt>Fecha de emisión</dt><dd id="verify-date">{formatDay(result.data.issuedAt)}</dd>
                <dt>Código</dt><dd id="verify-code">{result.data.verificationCode}</dd>
              </dl>
              <p className="text-secondary text-xs mt-16 mb-0">
                Constancia de un curso de formación en el manejo y la operación del Arco en C, con examen y práctica
                presencial aprobados. No es un título ni reemplaza la formación, la habilitación o las licencias que exige
                la Resolución 1811 de 2025 del Ministerio de Salud y Protección Social. Por privacidad, la verificación no
                muestra la nota ni el documento completo.
              </p>
            </section>
          )}

          {(result?.status === 'not_found' || result?.status === 'invalid') && (
            <section className="card p-24 verify-result verify-invalid" id="verify-result" data-status={result.status}>
              <h2 className="title-sm text-red mb-8">❌ No encontramos una constancia válida con ese código</h2>
              <p className="text-secondary text-sm m-0">
                {result.status === 'invalid'
                  ? 'El código debe tener la forma CARM- seguido de 12 letras o números. Revísalo en la constancia.'
                  : 'Revisa que esté bien escrito. Si lo está, la constancia no fue emitida por esta plataforma, fue anulada o venció su plazo de conservación.'}
              </p>
            </section>
          )}

          {result?.status === 'error' && (
            <section className="card p-24 verify-result" id="verify-result" data-status="error">
              <p className="text-red text-sm m-0">No pudimos consultar la verificación. Intenta de nuevo en unos minutos.</p>
            </section>
          )}
        </div>
      </main>

      <SiteFooter />
    </>
  );
}
