'use client';

import Link from 'next/link';
import { formatDay } from '../lib/api';
import { useLegalInfo } from '../lib/legal';

const OTHER_DOCUMENT = {
  privacy: { href: '/terminos', label: 'Términos de uso' },
  terms: { href: '/privacidad', label: 'Política de tratamiento de datos personales' },
};

/**
 * Política de datos o términos de uso (kind: 'privacy' | 'terms'), con la versión vigente que
 * publica GET /api/legal. Mientras sean borrador lo dice arriba, con los datos por completar.
 */
export default function LegalDocumentView({ kind }) {
  const { info, error } = useLegalInfo();

  if (error) {
    return <div className="card p-24 text-red" id="legal-error">No pudimos cargar el documento: {error}</div>;
  }
  if (!info) return <div className="text-secondary text-center">Cargando…</div>;

  const doc = info.documents[kind];
  const other = OTHER_DOCUMENT[kind];
  return (
    <article className="legal-doc" id={`legal-${kind}`} data-version={info.version}>
      <h1 className="title-lg mb-8">{doc.title}</h1>
      <div className="text-secondary text-sm mb-16" id="legal-version">
        Versión {info.version} · vigente desde el {formatDay(info.updatedOn)}
      </div>
      {info.draft && (
        <div className="legal-draft-banner" id="legal-draft-banner" role="note">
          ⚠️ <strong>Borrador pendiente de revisión legal.</strong> Este texto todavía no es la versión
          definitiva; lo que aparece entre corchetes está por completar.
        </div>
      )}

      <nav className="legal-toc" aria-label="Contenido del documento">
        <ol>
          {doc.sections.map((section) => (
            <li key={section.id}><a href={`#${section.id}`}>{section.title}</a></li>
          ))}
        </ol>
      </nav>

      {doc.sections.map((section, index) => (
        <section key={section.id} id={section.id} className="legal-section">
          <h2 className="title-sm">{index + 1}. {section.title}</h2>
          {section.content.map((block, blockIndex) => (typeof block === 'string'
            ? <p key={blockIndex}>{block}</p>
            : (
              <ul key={blockIndex}>
                {block.list.map((item, itemIndex) => <li key={itemIndex}>{item}</li>)}
              </ul>
            )))}
        </section>
      ))}

      <p className="text-sm text-secondary mt-24">
        Consulta también: <Link href={other.href} id="legal-other-document">{other.label}</Link>.
      </p>
    </article>
  );
}
