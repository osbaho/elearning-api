import CertificateVerification from '../../../components/CertificateVerification';

export const metadata = {
  title: 'Verificar una constancia — C-Arm Master',
};

/** Página que abre el QR de la constancia: /verificar/CARM-XXXXXXXXXXXX. */
export default async function VerifyCodePage({ params }) {
  const { code } = await params;
  return <CertificateVerification code={decodeURIComponent(code || '')} />;
}
