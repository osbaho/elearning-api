import { Providers } from "./Providers";
import "./globals.css";

export const metadata = {
  title: 'C-Arm Master — Entrenamiento en Fluoroscopía',
  description: 'Plataforma de entrenamiento avanzado en Arco en C para personal médico. Aprende radioprotección, operación y normativas de seguridad.',
  keywords: 'arco en C, fluoroscopía, radioprotección, entrenamiento médico',
};

export const viewport = {
  width: 'device-width',
  initialScale: 1,
  // Sin maximumScale: bloquear el zoom impide ampliar el texto en móvil (WCAG 1.4.4)
};

export default function RootLayout({ children }) {
  return (
    <html lang="es" className="font-sans antialiased" data-scroll-behavior="smooth">
      <body>
        <a href="#contenido" className="skip-link">Saltar al contenido</a>
        <Providers>{children}</Providers>
      </body>
    </html>
  );
}
