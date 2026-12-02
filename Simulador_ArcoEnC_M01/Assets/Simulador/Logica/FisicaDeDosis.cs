using System;

namespace ArcoC.Simulador.Logica
{
    /// <summary>
    /// Física mínima de dosis que comparten los minijuegos. Los números finos de cada situación vienen del
    /// caso; aquí solo están las relaciones que el curso enseña y que el juego debe respetar.
    /// </summary>
    public static class FisicaDeDosis
    {
        /// <summary>
        /// Ley del inverso del cuadrado: la tasa medida a <paramref name="distanciaReferencia"/> metros,
        /// vista desde <paramref name="distancia"/> metros. Duplicar la distancia deja la cuarta parte
        /// ("un paso atrás = ¼ de la dosis", video M1 V2).
        /// </summary>
        public static double InversoDelCuadrado(double tasaReferencia, double distanciaReferencia, double distancia)
        {
            if (distanciaReferencia <= 0d) throw new ArgumentOutOfRangeException(nameof(distanciaReferencia));
            if (distancia <= 0d) throw new ArgumentOutOfRangeException(nameof(distancia));
            double k = distanciaReferencia / distancia;
            return tasaReferencia * k * k;
        }

        /// <summary>Dosis de una exposición: tasa (por segundo) × segundos de haz.</summary>
        public static double DosisDeExposicion(double tasaPorSegundo, double segundosDeHaz)
        {
            if (tasaPorSegundo < 0d || segundosDeHaz < 0d) return 0d;
            return tasaPorSegundo * segundosDeHaz;
        }

        /// <summary>
        /// Intervalo medio entre clics del dosímetro para una tasa dada (más tasa, clics más seguidos).
        /// <paramref name="tasaReferencia"/> es la tasa que suena a <paramref name="clicsPorSegundoReferencia"/>.
        /// Se limita a 40 clics/s (por encima ya suena continuo) y a un mínimo de 0,4 clics/s.
        /// </summary>
        public static double IntervaloEntreClics(double tasa, double tasaReferencia, double clicsPorSegundoReferencia = 6d)
        {
            if (tasa <= 0d || tasaReferencia <= 0d) return double.PositiveInfinity;
            double cps = clicsPorSegundoReferencia * tasa / tasaReferencia;
            cps = Math.Max(0.4d, Math.Min(40d, cps));
            return 1d / cps;
        }
    }
}
