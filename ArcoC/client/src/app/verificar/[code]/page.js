import CertificateVerification from '../../../components/CertificateVerification';

export const metadata = {
  title: 'Verificar una constancia — C-Arm Master',
};

/** Decodifica el segmento sin fallar: un «%» mal formado se trata como un código inválido. */
function safeDecode(value) {
  try {
    return decodeURIComponent(value || '');
  } catch {
    return String(value || '');
  }
}

/** Página que abre el QR de la constancia: /verificar/CARM-XXXXXXXXXXXX. */
export default async function VerifyCodePage({ params }) {
  const { code } = await params;
  return <CertificateVerification code={safeDecode(code)} />;
}
