using System;

namespace ArcoC.Simulador.Logica
{
    /// <summary>
    /// Disparos y dosis con que un experto resuelve un caso. Viene con cada caso del banco del servidor
    /// ("referencia": { "disparos": 3, "dosisMsv": 0.02 }) y alimenta el bono de eficiencia y el cierre.
    /// Un valor 0 significa "sin referencia" para esa medida.
    /// </summary>
    public readonly struct ReferenciaExperta
    {
        public readonly int Disparos;
        public readonly double DosisMsv;

        public ReferenciaExperta(int disparos, double dosisMsv)
        {
            Disparos = Math.Max(0, disparos);
            DosisMsv = Math.Max(0d, dosisMsv);
        }

        public bool Vacia => Disparos == 0 && DosisMsv <= 0d;
    }

    /// <summary>
    /// Puntaje común a los 15 minijuegos (docs/rediseno_minijuegos.md, sección 1):
    /// 25 por caso resuelto, bono de eficiencia de 0 a 8 por caso, −10 por intento fallido y +1 por
    /// partida sin errores (3 casos perfectos = 100). Aprueba con 70. Tocar un control no da puntos.
    /// </summary>
    public static class ReglasDePuntaje
    {
        public const int PuntosPorCaso = 25;
        public const int BonoMaximo = 8;
        public const int Penalizacion = 10;
        public const int BonoSinErrores = 1;
        public const int PuntajeMaximo = 100;
        public const int PuntajeAprobacion = 70;
        /// <summary>El tutor aparece en el tercer intento fallido del mismo caso (decisión del 2026-12-02).</summary>
        public const int FallosParaTutor = 3;
        /// <summary>Tope del detalle de errores, igual que la API.</summary>
        public const int MaximoErroresAnotados = 50;

        /// <summary>
        /// Bono de eficiencia: completo si los disparos y la dosis no superan la referencia; baja en línea
        /// recta hasta 0 cuando llegan al doble. Se toma la peor de las dos medidas.
        /// </summary>
        public static int BonoEficiencia(int disparos, double dosisMsv, ReferenciaExperta referencia)
        {
            if (referencia.Vacia) return BonoMaximo;
            double factor = 1d;
            if (referencia.Disparos > 0) factor = Math.Min(factor, Fraccion(disparos, referencia.Disparos));
            if (referencia.DosisMsv > 0d) factor = Math.Min(factor, Fraccion(dosisMsv, referencia.DosisMsv));
            return (int)Math.Round(BonoMaximo * factor, MidpointRounding.AwayFromZero);
        }

        /// <summary>1 hasta la referencia, 0 desde el doble, lineal entre ambos.</summary>
        private static double Fraccion(double valor, double referencia)
        {
            double r = valor / referencia;
            if (r <= 1d) return 1d;
            if (r >= 2d) return 0d;
            return 2d - r;
        }
    }
}
