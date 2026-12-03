using System;
using System.Collections.Generic;

namespace ArcoC.Simulador.Logica
{
    /// <summary>Lo que el estudiante eligió para un disparo (M1 MG2 «Control del Haz»).</summary>
    public readonly struct TecnicaDisparo
    {
        public readonly double Kvp;
        public readonly double MA;
        /// <summary>Fracción del campo abierta por el colimador: 1 = abierto del todo, 0,3 = muy cerrado.</summary>
        public readonly double Colimacion;
        /// <summary>True si el operador dio el paso atrás (2 m en lugar de 1 m).</summary>
        public readonly bool Alejado;

        public TecnicaDisparo(double kvp, double mA, double colimacion, bool alejado)
        {
            Kvp = kvp;
            MA = mA;
            Colimacion = Math.Max(0.1d, Math.Min(1d, colimacion));
            Alejado = alejado;
        }
    }

    /// <summary>
    /// Lo que decide la técnica correcta de un caso. Sale del banco del servidor (m1_s2.json) y nunca se
    /// muestra al estudiante salvo con el tutor.
    /// </summary>
    public readonly struct CasoDeHaz
    {
        public readonly double KvpMin, KvpMax, MaMin, MaMax, ColimacionMax, GrosorCm;

        public CasoDeHaz(double kvpMin, double kvpMax, double maMin, double maMax, double colimacionMax, double grosorCm)
        {
            KvpMin = kvpMin; KvpMax = kvpMax; MaMin = maMin; MaMax = maMax;
            ColimacionMax = colimacionMax > 0 ? colimacionMax : 0.6d;
            GrosorCm = grosorCm > 0 ? grosorCm : 15d;
        }

        public bool Valido => KvpMax > KvpMin && MaMax > MaMin && KvpMin > 0 && MaMin > 0;
    }

    /// <summary>Cómo sale la imagen con una técnica: lo que dibuja el monitor (K1).</summary>
    public readonly struct CalidadDeImagen
    {
        /// <summary>Posición del kVp en la ventana del caso: &lt; 0 no atraviesa, 0–1 justa, &gt; 1 lavada.</summary>
        public readonly double Penetracion;
        /// <summary>Desvío del ruido cuántico (0,03 limpio; 0,2 o más, granulado).</summary>
        public readonly double Ruido;
        /// <summary>Velo gris por dispersión Compton (0 colimado; hasta ~0,25 con el campo abierto).</summary>
        public readonly double Velo;
        public readonly double Colimacion;

        public CalidadDeImagen(double penetracion, double ruido, double velo, double colimacion)
        {
            Penetracion = penetracion; Ruido = ruido; Velo = velo; Colimacion = colimacion;
        }
    }

    /// <summary>
    /// Reglas del minijuego «Control del Haz» (docs/rediseno_minijuegos.md, M1 MG2). C# puro y con pruebas.
    ///
    /// Lo que enseña (video M1 V2): kVp = penetración (poco: hueso blanco sin detalle; mucho: imagen lavada),
    /// mA = cantidad de fotones (poco: ruido; mucho: dosis sin mejorar la imagen), colimar reduce la
    /// dispersión, un paso atrás es ¼ de la dosis y el ánodo se calienta (99 % calor, 1 % rayos X).
    /// Las cifras de dosis son didácticas: mantienen las proporciones, no pretenden ser dosimetría real.
    /// </summary>
    public static class ControlDelHaz
    {
        public const string Subpenetrada = "CH_UNDERPENETRATED";
        public const string Lavada = "CH_WASHED_OUT";
        public const string Ruidosa = "CH_NOISY";
        public const string DosisDeMas = "CH_EXCESS_DOSE";
        public const string AnodoBloqueado = "CH_ANODE_BLOCKED";
        public const string SinColimar = "CH_NO_COLLIMATION";
        public const string SinPasoAtras = "CH_NO_STEP_BACK";

        /// <summary>Segundos de haz para que se forme la imagen.</summary>
        public const double SegundosParaImagen = 0.4d;
        /// <summary>Más allá de esto, el pedal sostenido solo suma dosis.</summary>
        public const double SegundosMaximosUtiles = 1.5d;
        /// <summary>Duración de un disparo experto (para la referencia del caso).</summary>
        public const double SegundosDeReferencia = 0.6d;

        /// <summary>Calor del ánodo en % por kVp·mA·s.</summary>
        public const double CalorPorKvpMaS = 0.035d;
        /// <summary>Enfriamiento del ánodo en % por segundo sin disparar.</summary>
        public const double EnfriamientoPorSegundo = 3d;
        /// <summary>Tras bloquearse, el pedal vuelve a funcionar cuando el ánodo baja de este %.</summary>
        public const double CalorDeRearme = 60d;

        // ── Imagen ───────────────────────────────────────────────────────────

        public static CalidadDeImagen Calidad(CasoDeHaz c, TecnicaDisparo t)
        {
            double pen = (t.Kvp - c.KvpMin) / (c.KvpMax - c.KvpMin);
            double ruido = 0.03d;
            if (t.MA < c.MaMin) ruido += 0.10d + 0.25d * (1d - t.MA / c.MaMin);
            double velo = t.Colimacion > c.ColimacionMax
                ? 0.08d + 0.17d * (t.Colimacion - c.ColimacionMax) / Math.Max(0.05d, 1d - c.ColimacionMax)
                : 0d;
            return new CalidadDeImagen(pen, ruido, velo, t.Colimacion);
        }

        /// <summary>
        /// Errores de un disparo terminado. Lista vacía = imagen diagnóstica con la dosis justa: caso resuelto.
        /// Un disparo soltado antes de formarse la imagen no se juzga (gastó dosis sin imagen: lo cobra el bono).
        /// </summary>
        public static List<(string codigo, string mensaje)> Evaluar(CasoDeHaz c, TecnicaDisparo t, double segundos)
        {
            var e = new List<(string, string)>();
            if (t.Kvp < c.KvpMin)
                e.Add((Subpenetrada, $"Con {t.Kvp:0} kVp el haz no atravesó {c.GrosorCm:0} cm: hueso blanco y sin detalle."));
            else if (t.Kvp > c.KvpMax)
                e.Add((Lavada, $"Con {t.Kvp:0} kVp sobra penetración: la imagen sale gris y sin contraste."));

            if (t.MA < c.MaMin)
                e.Add((Ruidosa, $"Con {t.MA:0.0} mA faltan fotones: la imagen sale granulada."));
            else if (t.MA > c.MaMax)
                e.Add((DosisDeMas, $"Con {t.MA:0.0} mA la imagen no mejora y la dosis sí."));

            if (segundos > SegundosMaximosUtiles)
                e.Add((DosisDeMas, $"Mantuvo el pedal {segundos:0.0} s: la imagen ya estaba; el resto fue dosis."));

            if (t.Colimacion > c.ColimacionMax)
                e.Add((SinColimar, $"Campo abierto al {t.Colimacion * 100:0} %: más dispersión y menos contraste."));

            if (!t.Alejado)
                e.Add((SinPasoAtras, "Disparó a 1 m del paciente: un paso atrás es la cuarta parte de tu dosis."));
            return e;
        }

        // ── Dosis (didáctica) ────────────────────────────────────────────────

        /// <summary>Tasa de dosis del paciente en mGy/s: crece con el mA y con el cuadrado del kVp.</summary>
        public static double TasaPacienteMGy(TecnicaDisparo t) => 0.12d * t.MA * Math.Pow(t.Kvp / 70d, 2d);

        /// <summary>
        /// Tasa de dosis del operador en mSv/s por la radiación dispersa: proporcional a la del paciente, al
        /// área irradiada (colimación) y al grosor, y con el inverso del cuadrado de la distancia (1 m o 2 m).
        /// </summary>
        public static double TasaOperadorMsv(CasoDeHaz c, TecnicaDisparo t)
        {
            double area = 0.3d + 0.7d * t.Colimacion;
            double aUnMetro = TasaPacienteMGy(t) * 0.0012d * area * (c.GrosorCm / 15d);
            return FisicaDeDosis.InversoDelCuadrado(aUnMetro, 1d, t.Alejado ? 2d : 1d);
        }

        /// <summary>Técnica de un experto: centro de las ventanas, colimado y con el paso atrás.</summary>
        public static TecnicaDisparo TecnicaExperta(CasoDeHaz c) =>
            new TecnicaDisparo((c.KvpMin + c.KvpMax) / 2d, (c.MaMin + c.MaMax) / 2d, c.ColimacionMax * 0.75d, true);

        /// <summary>Referencia del caso: un disparo de 0,6 s con la técnica experta.</summary>
        public static ReferenciaExperta Referencia(CasoDeHaz c) =>
            new ReferenciaExperta(1, TasaOperadorMsv(c, TecnicaExperta(c)) * SegundosDeReferencia);

        // ── Ánodo ────────────────────────────────────────────────────────────

        public static double Calentar(double calor, TecnicaDisparo t, double dt) => calor + t.Kvp * t.MA * dt * CalorPorKvpMaS;

        public static double Enfriar(double calor, double dt) => Math.Max(0d, calor - EnfriamientoPorSegundo * dt);
    }
}
