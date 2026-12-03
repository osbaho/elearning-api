using System;
using System.Collections.Generic;

namespace ArcoC.Simulador.Logica
{
    /// <summary>M5 MG1 «Hombro y Codo» (m5_s1).</summary>
    public sealed class HombroYCodo
    {
        public const string FalsoApHombro = "SE_FALSE_AP_SHOULDER";
        public const string CalcarOmitido = "SE_CALCAR_BREACH_MISSED";
        public const string ColisionCodo = "SE_ELBOW_GANTRY_COLLISION";

        public int InclinacionGlenaDeg { get; }
        public bool PerforacionCalcar { get; }
        public bool CodoPuedeFlexionar { get; }

        public int AnguloGrasheyDeg { get; set; } = 10;
        public int RotacionHumeroDeg { get; set; }

        public HombroYCodo(int inclinacionGlenaDeg, bool perforacionCalcar, bool codoPuedeFlexionar)
        {
            InclinacionGlenaDeg = inclinacionGlenaDeg;
            PerforacionCalcar = perforacionCalcar;
            CodoPuedeFlexionar = codoPuedeFlexionar;
        }

        public bool GrasheyCorrecta => Math.Abs(AnguloGrasheyDeg - InclinacionGlenaDeg) <= 5;
        public bool TornilloVisible => PerforacionCalcar && Math.Abs(RotacionHumeroDeg) >= 25;

        public (bool ok, string codigo, string mensaje) VerificarGrashey()
        {
            if (GrasheyCorrecta) return (true, null, "Interlínea glenohumeral abierta (proyección de Grashey verdadera).");
            return (false, FalsoApHombro, "La glena sigue superpuesta a la cabeza humeral: angula el arco hasta abrir la interlínea.");
        }

        public (bool ok, string codigo, string mensaje) EvaluarCalcar(bool reportaBreach, bool tocoTornillo)
        {
            if (PerforacionCalcar && (!reportaBreach || !tocoTornillo))
                return (false, CalcarOmitido, "Rota el húmero dinámicamente: el tornillo calcar asoma en la articulación; señálalo.");
            if (!PerforacionCalcar && reportaBreach)
                return (false, CalcarOmitido, "Los tornillos calcar quedan subcondrales durante toda la rotación.");
            return (true, null, "Evaluación dinámica del calcar correcta.");
        }

        public (bool ok, string codigo, string mensaje) EvaluarLateralCodo(bool flexionoCodo)
        {
            if (CodoPuedeFlexionar && !flexionoCodo)
                return (false, ColisionCodo, "Si el codo puede flexionarse, flexiona al paciente en vez de rotar el arco contra la mesa.");
            if (!CodoPuedeFlexionar && flexionoCodo)
                return (false, ColisionCodo, "Este codo no debe flexionarse por la lesión asociada: retira la mesa auxiliar y rota el arco.");
            return (true, null, "Lateral de codo sin colisión.");
        }

        public static ReferenciaExperta Referencia() => new ReferenciaExperta(3, 0.0003d);
    }

    /// <summary>M5 MG2 «Muñeca y Manos Fuera del Haz» (m5_s2).</summary>
    public sealed class MunecaMiniArco
    {
        public const string TornilloDorsalOmitido = "WM_DORSAL_SCREW_MISSED";
        public const string TornilloDrujOmitido = "WM_DRUJ_SCREW_MISSED";
        public const string VistaIncorrecta = "WM_WRONG_VIEW";
        public const string ManoEnElHaz = "WM_HAND_IN_BEAM";
        public const string GuantePlomadoEnHaz = "WM_LEAD_GLOVE_IN_BEAM";

        public bool ProtrusionEpl { get; }
        public bool InvasionDruj { get; }
        public readonly int[] PinzasDisponiblesCm;

        public MunecaMiniArco(bool protrusionEpl, bool invasionDruj, int[] pinzasCm)
        {
            ProtrusionEpl = protrusionEpl;
            InvasionDruj = invasionDruj;
            PinzasDisponiblesCm = pinzasCm ?? new[] { 12, 18 };
        }

        public List<(string codigo, string mensaje)> Evaluar(
            string vistaDorsal, string vistaDruj, bool tocoDorsal, bool tocoDruj,
            bool escafoidesCubitalExtension, bool miniArcoVertical, bool ladoDetector, int pinzaCm, bool guantePlomadoEnHaz)
        {
            var e = new List<(string, string)>();
            if (vistaDorsal != "tangencial_dorsal" || vistaDruj != "oblicua_45")
                e.Add((VistaIncorrecta, "Usa tangencial dorsal para tornillos dorsales (EPL) y oblicua a 45° para la radiocubital distal."));
            if (ProtrusionEpl && !tocoDorsal)
                e.Add((TornilloDorsalOmitido, "Señala en la vista tangencial dorsal el tornillo que protruye en el 3er/4to compartimento."));
            if (!ProtrusionEpl && tocoDorsal)
                e.Add((TornilloDorsalOmitido, "En la tangencial dorsal no hay tornillos protruyendo."));
            if (InvasionDruj && !tocoDruj)
                e.Add((TornilloDrujOmitido, "Señala en la oblicua a 45° el tornillo que invade la radiocubital distal."));
            if (!InvasionDruj && tocoDruj)
                e.Add((TornilloDrujOmitido, "La articulación radiocubital distal está libre."));
            if (!escafoidesCubitalExtension)
                e.Add((VistaIncorrecta, "El escafoides se despeja con desviación cubital y extensión."));
            if (!miniArcoVertical || !ladoDetector || pinzaCm <= 15)
                e.Add((ManoEnElHaz, "Mini arco vertical, ubícate del lado del detector y usa pinza larga (> 15 cm) para sacar las manos del haz."));
            if (guantePlomadoEnHaz)
                e.Add((GuantePlomadoEnHaz, "Los guantes plomados dentro del haz hacen que el ABC suba la técnica y aumentan la dosis (Wagner 1996)."));
            return e;
        }

        public static ReferenciaExperta Referencia() => new ReferenciaExperta(3, 0.0002d);
    }

    /// <summary>M5 MG3 «Desafío Espinal» (m5_s3).</summary>
    public sealed class DesafioEspinal
    {
        public const string ErrorParalelaje = "SP_PARALLAX_ERROR";
        public const string SinGiroCabeza = "SP_NO_HEAD_TURN";
        public const string ManosEnElHaz = "SP_HANDS_IN_BEAM";
        public const string PerforacionOmitida = "SP_PEDICLE_BREACH_MISSED";

        public double DesfaseInicial { get; }
        public double DesfaseActual { get; set; }
        public bool Cervicotoracica { get; }
        public string Perforacion { get; } // "medial", "lateral", "ninguna"

        public DesafioEspinal(double desfaseInicial, bool cervicotoracica, string perforacion)
        {
            DesfaseInicial = desfaseInicial;
            DesfaseActual = desfaseInicial;
            Cervicotoracica = cervicotoracica;
            Perforacion = perforacion ?? "ninguna";
        }

        public bool PlatillosAlineados => Math.Abs(DesfaseActual) <= 0.08d;

        public (bool ok, string codigo, string mensaje) VerificarParalelaje()
        {
            if (PlatillosAlineados) return (true, null, "Platillos vertebrales alineados sin doble contorno.");
            return (false, ErrorParalelaje, "Los platillos siguen viéndose dobles: centra la vértebra para eliminar el paralelaje.");
        }

        public List<(string codigo, string mensaje)> EvaluarLateral(bool giroCabezaSostenido, bool gafasPuestas, bool manosFuera, bool traccionHombros)
        {
            var e = new List<(string, string)>();
            if (!giroCabezaSostenido || !gafasPuestas)
                e.Add((SinGiroCabeza, "En lateral de columna, mantén el giro de cabeza sostenido junto con el pedal y usa gafas plomadas."));
            if (!manosFuera)
                e.Add((ManosEnElHaz, "Saca las manos del haz primario antes de disparar."));
            if (Cervicotoracica && !traccionHombros)
                e.Add((ErrorParalelaje, "En la unión cervicotorácica (C7–T1) aplica tracción suave de hombros para despejar el nivel."));
            return e;
        }

        public (bool ok, string codigo, string mensaje) EvaluarCbct(bool reportaMedial, bool tocoTornillo)
        {
            bool hayMedial = Perforacion == "medial";
            if (hayMedial && (!reportaMedial || !tocoTornillo))
                return (false, PerforacionOmitida, "El tornillo pedicular rompe la cortical medial hacia el canal medular: tócalo en el corte axial.");
            if (!hayMedial && reportaMedial)
                return (false, PerforacionOmitida, "No hay invasión medial al canal (cortical medial intacta).");
            return (true, null, "Lectura CBCT axial correcta.");
        }

        public static ReferenciaExperta Referencia() => new ReferenciaExperta(3, 0.0004d);
    }
}
