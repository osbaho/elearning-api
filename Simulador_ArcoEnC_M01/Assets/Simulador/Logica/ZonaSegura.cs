using System.Collections.Generic;

namespace ArcoC.Simulador.Logica
{
    /// <summary>Las cinco P del protocolo (video M2 V3 y guía de bolsillo).</summary>
    public enum CincoP { Posicion, Proximidad, Precision, Pulsado, Proclamacion }

    /// <summary>
    /// Reglas de M2 MG3 «Zona Segura 5-P» (paso m2_s3; docs/rediseno_minijuegos.md). C# puro y con pruebas.
    ///
    /// Cada P se cumple haciéndola en la sala, no marcando una casilla:
    /// - Posición: tubo abajo en AP; en lateral, nadie a menos de 2 m del lado del tubo; y nadie sin
    ///   delantal dentro de los 2 m.
    /// - Proximidad: detector pegado al paciente (≤ 10 cm).
    /// - Precisión: colimar (campo al 60 % o menos).
    /// - Pulsado: elegido en la consola.
    /// - Proclamación: avisar «¡Disparo!» justo antes del pedal.
    /// No hay un orden que memorizar, salvo que la proclamación va justo antes del pedal.
    /// </summary>
    public static class ZonaSegura
    {
        public const string LadoDelTubo = "SZ_TUBE_SIDE_EXPOSURE";
        public const string TuboArriba = "SZ_TUBE_ABOVE";
        public const string DetectorLejos = "SZ_DETECTOR_FAR";
        public const string Perimetro = "SZ_PERIMETER_BREACH";
        public const string SinAviso = "SZ_SILENT_SHOT";
        public const string SinColimar = "SZ_NO_COLLIMATION";
        public const string Continuo = "SZ_CONTINUOUS_MODE";

        public const double ColimacionMaxima = 0.6d;
        public const string Operador = "op";

        /// <summary>¿Esta P se cumple con la sala como está?</summary>
        public static bool Cumple(EstadoSala s, CincoP p, bool aviso)
        {
            switch (p)
            {
                case CincoP.Posicion: return ErroresDePosicion(s).Count == 0;
                case CincoP.Proximidad: return s.Arco.DetectorCm <= Dispersion.DetectorCercaCm;
                case CincoP.Precision: return s.Arco.Colimacion <= ColimacionMaxima + 1e-6;
                case CincoP.Pulsado: return s.Arco.Pulsado;
                default: return aviso;
            }
        }

        private static List<(string, string)> ErroresDePosicion(EstadoSala s)
        {
            var e = new List<(string, string)>();
            if (!s.Arco.Lateral && s.Arco.TuboArriba)
                e.Add((TuboArriba, "El tubo estaba arriba: la dispersión subió a la altura de los ojos y la tiroides."));
            foreach (var p in s.Personas)
            {
                if (Dispersion.LadoDelTubo(s.Arco, p.Posicion) && Dispersion.DentroDelPerimetro(p.Posicion))
                    e.Add((LadoDelTubo, $"{p.Nombre} quedó del lado del tubo a {p.Posicion.Distancia:0.0} m: ahí la dispersión es varias veces mayor."));
                if (!p.Delantal && Dispersion.DentroDelPerimetro(p.Posicion))
                    e.Add((Perimetro, $"{p.Nombre} está a {p.Posicion.Distancia:0.0} m sin delantal: dentro de los 2 m no se puede."));
            }
            return e;
        }

        /// <summary>Errores de un disparo. Lista vacía = las cinco P cumplidas: caso resuelto.</summary>
        public static List<(string codigo, string mensaje)> Disparar(EstadoSala s, bool aviso)
        {
            var e = ErroresDePosicion(s);
            if (s.Arco.DetectorCm > Dispersion.DetectorCercaCm)
                e.Add((DetectorLejos, $"El detector quedó a {s.Arco.DetectorCm:0} cm del paciente: el equipo sube la técnica y la dispersión."));
            if (s.Arco.Colimacion > ColimacionMaxima + 1e-6)
                e.Add((SinColimar, $"Campo al {s.Arco.Colimacion * 100:0} %: más área irradiada, más dispersión."));
            if (!s.Arco.Pulsado)
                e.Add((Continuo, "Disparaste en continuo: el pulsado da la misma guía con menos dosis."));
            if (!aviso)
                e.Add((SinAviso, "Nadie oyó «¡Disparo!»: el equipo no pudo alejarse ni protegerse."));
            return e;
        }

        /// <summary>Dosis del operador (mSv) en un disparo de <paramref name="segundos"/>.</summary>
        public static double DosisOperadorMsv(EstadoSala s, double segundos)
        {
            var op = s.Buscar(Operador);
            return op == null ? 0d : Dispersion.Tasa(s.Arco, op) * segundos / 1000d;
        }

        /// <summary>
        /// Referencia: un disparo de 1 s con la sala bien armada y el operador a 2 m del lado del detector.
        /// </summary>
        public static ReferenciaExperta Referencia(EstadoSala inicial)
        {
            var a = inicial.Arco.Copia();
            a.TuboArriba = false;
            a.DetectorCm = 5;
            a.Colimacion = 0.5;
            a.Pulsado = true;
            var pos = a.Lateral ? new Pos(0.6, -System.Math.Sign(a.LadoTubo) * 1.9) : new Pos(0.6, 1.9);
            return new ReferenciaExperta(1, Dispersion.Tasa(a, pos, true) / 1000d);
        }
    }
}
