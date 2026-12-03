using System;
using System.Collections.Generic;

namespace ArcoC.Simulador.Logica
{
    /// <summary>
    /// Imagen fluoroscópica procedimental (kit K1, docs/rediseno_minijuegos.md). Se calcula en el procesador
    /// una sola vez por disparo: anatomía con formas suaves (cortical y trabecular), partes blandas según el
    /// grosor y la física del disparo (penetración, ruido cuántico, velo de dispersión y colimación).
    ///
    /// Convención de radiografía: el hueso se ve blanco y el aire negro. Devuelve valores de 0 a 1, fila por
    /// fila desde abajo (el orden de Texture2D). C# puro: se prueba sin Unity.
    /// </summary>
    public static class ImagenFluoroscopica
    {
        public const string Hombro = "hombro";
        public const string Femur = "femur";
        public const string Pelvis = "pelvis";
        public const string Muneca = "muneca";

        public static readonly string[] Plantillas = { Hombro, Femur, Pelvis, Muneca };

        private abstract class Forma
        {
            /// <summary>Distancia con signo al borde (negativa adentro), en unidades del campo [-1, 1].</summary>
            public abstract double Distancia(double x, double y);
        }

        private sealed class Capsula : Forma
        {
            private readonly double ax, ay, bx, by, r;
            public Capsula(double ax, double ay, double bx, double by, double r) { this.ax = ax; this.ay = ay; this.bx = bx; this.by = by; this.r = r; }
            public override double Distancia(double x, double y)
            {
                double px = x - ax, py = y - ay, dx = bx - ax, dy = by - ay;
                double h = Math.Max(0d, Math.Min(1d, (px * dx + py * dy) / (dx * dx + dy * dy + 1e-9)));
                double qx = px - dx * h, qy = py - dy * h;
                return Math.Sqrt(qx * qx + qy * qy) - r;
            }
        }

        private sealed class Elipse : Forma
        {
            private readonly double cx, cy, rx, ry;
            public Elipse(double cx, double cy, double rx, double ry) { this.cx = cx; this.cy = cy; this.rx = rx; this.ry = ry; }
            public override double Distancia(double x, double y)
            {
                double nx = (x - cx) / rx, ny = (y - cy) / ry;
                return (Math.Sqrt(nx * nx + ny * ny) - 1d) * Math.Min(rx, ry);
            }
        }

        /// <summary>Hueco con forma de elipse y pared de grosor fijo (anillo pélvico).</summary>
        private sealed class Anillo : Forma
        {
            private readonly Elipse elipse; private readonly double grosor;
            public Anillo(double cx, double cy, double rx, double ry, double grosor) { elipse = new Elipse(cx, cy, rx, ry); this.grosor = grosor; }
            public override double Distancia(double x, double y) => Math.Abs(elipse.Distancia(x, y)) - grosor;
        }

        private sealed class Anatomia
        {
            public readonly List<Forma> Huesos = new List<Forma>();
            public Forma Cuerpo;
        }

        private static Anatomia Crear(string plantilla)
        {
            var a = new Anatomia();
            switch (plantilla)
            {
                case Femur:
                    // Diáfisis más larga que el campo: no debe verse el final del hueso
                    a.Cuerpo = new Capsula(0.02, -3, 0.08, 3, 0.62);
                    a.Huesos.Add(new Capsula(0.0, -3, 0.1, 3, 0.19));
                    break;
                case Pelvis:
                    a.Cuerpo = new Elipse(0, -0.1, 1.35, 1.25);
                    a.Huesos.Add(new Anillo(0, 0.02, 0.44, 0.33, 0.035));          // estrecho superior (anillo pélvico)
                    a.Huesos.Add(new Elipse(-0.66, 0.42, 0.3, 0.42));               // alas ilíacas
                    a.Huesos.Add(new Elipse(0.66, 0.42, 0.3, 0.42));
                    a.Huesos.Add(new Capsula(0, 0.62, 0, 0.12, 0.15));              // sacro
                    for (int s = -1; s <= 1; s += 2)
                    {
                        a.Huesos.Add(new Elipse(s * 0.62, -0.26, 0.15, 0.15));         // cabeza femoral en el acetábulo
                        a.Huesos.Add(new Capsula(s * 0.64, -0.3, s * 0.84, -0.52, 0.085)); // cuello femoral
                        a.Huesos.Add(new Elipse(s * 0.93, -0.5, 0.1, 0.12));          // trocánter mayor
                        a.Huesos.Add(new Capsula(s * 0.86, -0.55, s * 0.88, -1.3, 0.13)); // diáfisis
                        a.Huesos.Add(new Capsula(s * 0.5, -0.36, s * 0.05, -0.42, 0.055)); // rama superior del pubis
                        a.Huesos.Add(new Capsula(s * 0.46, -0.6, s * 0.05, -0.55, 0.05));  // rama inferior (entre ambas, el agujero obturador)
                        a.Huesos.Add(new Capsula(s * 0.5, -0.36, s * 0.46, -0.6, 0.05));
                    }
                    break;
                case Muneca:
                    a.Cuerpo = new Capsula(0.02, -1.4, 0.02, 0.9, 0.58);
                    a.Huesos.Add(new Capsula(-0.2, -1.2, -0.16, 0.08, 0.2));  // radio
                    a.Huesos.Add(new Capsula(0.26, -1.2, 0.25, 0.02, 0.12));  // cúbito
                    for (int i = 0; i < 4; i++) a.Huesos.Add(new Elipse(-0.27 + i * 0.18, 0.3, 0.09, 0.1)); // carpo
                    for (int i = 0; i < 4; i++) a.Huesos.Add(new Capsula(-0.27 + i * 0.18, 0.48, -0.3 + i * 0.2, 1.2, 0.06)); // metacarpos
                    break;
                default: // Hombro
                    a.Cuerpo = new Elipse(0.1, 0, 1.15, 1.25);
                    a.Huesos.Add(new Elipse(0.18, 0.1, 0.32, 0.32));          // cabeza humeral
                    a.Huesos.Add(new Capsula(0.28, -0.15, 0.38, -1.3, 0.17)); // diáfisis humeral
                    a.Huesos.Add(new Elipse(-0.24, 0.12, 0.08, 0.27));        // glena
                    a.Huesos.Add(new Capsula(-0.32, 0.1, -0.62, -0.9, 0.13)); // cuerpo escapular
                    a.Huesos.Add(new Capsula(-1.0, 0.64, 0.3, 0.78, 0.07));   // clavícula
                    a.Huesos.Add(new Capsula(-0.12, 0.56, 0.36, 0.5, 0.06));  // acromion
                    break;
            }
            return a;
        }

        /// <summary>Atenuación de la anatomía (0 aire, ~0,3 partes blandas, ~0,6–0,95 hueso) en un punto.</summary>
        private static double Atenuacion(Anatomia a, double x, double y, double grosorCm)
        {
            double cuerpo = a.Cuerpo.Distancia(x, y);
            if (cuerpo > 0) return 0d;
            // Partes blandas: más densas con más grosor y hacia el centro del cuerpo
            double blandas = 0.18d + 0.14d * Math.Min(1.6d, grosorCm / 18d) * Math.Min(1d, -cuerpo * 4d);
            double hueso = 0d;
            foreach (var f in a.Huesos)
            {
                double d = f.Distancia(x, y);
                if (d > 0.004) continue;
                double adentro = -d;
                // Cortical: anillo denso de ~0,035; trabecular: interior más claro y con textura
                double v = adentro < 0.035 ? 0.95d : 0.58d + 0.08d * Trabecula(x, y);
                if (d > 0) v *= 1d - d / 0.004; // borde suavizado
                if (v > hueso) hueso = v;
            }
            return Math.Max(blandas, hueso);
        }

        private static double Trabecula(double x, double y) =>
            0.5d + 0.25d * Math.Sin(x * 47d + Math.Sin(y * 23d) * 2d) + 0.25d * Math.Sin(y * 53d + Math.Sin(x * 19d) * 2d);

        /// <summary>Ruido determinista por píxel (mismo disparo, misma imagen), aproximadamente normal.</summary>
        private static double Gauss(int i, int semilla)
        {
            uint h = (uint)(i * 747796405 + semilla * 2891336453);
            double s = 0d;
            for (int k = 0; k < 3; k++)
            {
                h ^= h >> 16; h *= 0x7feb352d; h ^= h >> 15; h *= 0x846ca68b; h ^= h >> 16;
                s += (h & 0xFFFFFF) / (double)0xFFFFFF;
            }
            return (s - 1.5d) * 2d; // suma de 3 uniformes: media 0, desvío ~1
        }

        /// <summary>Genera la imagen del disparo. <paramref name="tam"/> × <paramref name="tam"/> valores de 0 a 1.</summary>
        public static float[] Generar(string plantilla, double grosorCm, CalidadDeImagen q, int tam = 256, int semilla = 1)
        {
            var a = Crear(plantilla);
            // La anatomía ocupa el centro del campo: colimada al 60 % se ve entera; abierta, sobra campo alrededor
            const double escala = 0.58d;
            var px = new float[tam * tam];
            double medioCampo = q.Colimacion; // los obturadores recortan un cuadrado centrado
            double pen = q.Penetracion;
            // Subpenetrada: todo el cuerpo se va a blanco. Lavada: todo se comprime hacia un gris.
            double blanco = pen < 0 ? Math.Min(0.92d, 0.55d + (-pen) * 1.2d) : 0d;
            double gris = pen > 1 ? Math.Min(0.9d, 0.5d + (pen - 1d) * 1.2d) : 0d;

            for (int j = 0; j < tam; j++)
            {
                double y = (j + 0.5d) / tam * 2d - 1d;
                for (int i = 0; i < tam; i++)
                {
                    double x = (i + 0.5d) / tam * 2d - 1d;
                    int k = j * tam + i;
                    if (Math.Abs(x) > medioCampo || Math.Abs(y) > medioCampo) { px[k] = 0.02f; continue; }

                    double v = Atenuacion(a, x / escala, y / escala, grosorCm);
                    bool enCuerpo = v > 0d;
                    v = 0.04d + v * 0.94d;
                    if (blanco > 0 && enCuerpo) v = v + (0.97d - v) * blanco;
                    if (gris > 0) v = v + (0.48d - v) * gris;
                    if (q.Velo > 0) v = v * (1d - q.Velo) + q.Velo * 0.85d;
                    v += Gauss(k, semilla) * q.Ruido;
                    px[k] = (float)Math.Max(0d, Math.Min(1d, v));
                }
            }
            return px;
        }

        /// <summary>
        /// Detalle anatómico de una imagen (para pruebas): desvío de los valores en el centro del campo, donde
        /// todo es cuerpo, así no cuenta el borde entre el aire y el paciente.
        /// </summary>
        public static double Contraste(float[] px)
        {
            int tam = (int)Math.Round(Math.Sqrt(px.Length));
            int a = (int)(tam * 0.3), b = (int)(tam * 0.7);
            double s = 0, s2 = 0; int n = 0;
            for (int j = a; j < b; j++)
                for (int i = a; i < b; i++) { double v = px[j * tam + i]; s += v; s2 += v * v; n++; }
            double m = s / n;
            return Math.Sqrt(Math.Max(0d, s2 / n - m * m));
        }
    }
}
