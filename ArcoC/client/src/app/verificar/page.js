import CertificateVerification from '../../components/CertificateVerification';

export const metadata = {
  title: 'Verificar una constancia — C-Arm Master',
};

/** Verificación pública de constancias: formulario para escribir el código. */
export default function VerifyPage() {
  return <CertificateVerification />;
}
