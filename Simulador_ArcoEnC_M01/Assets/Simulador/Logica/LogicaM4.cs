using System;
using System.Collections.Generic;

namespace ArcoC.Simulador.Logica
{
    /// <summary>M4 MG1 «Estación Cadera» (m4_s1).</summary>
    public sealed class EstacionCadera
    {
        public const string ColisionPoste = "HT_TABLE_POST_COLLISION";
        public const string LadoTuboTranslateral = "HT_TRANSLATERAL_TUBE_SIDE";
        public const string RiesgoCutout = "HT_CUTOUT_RISK";
        public const string BuenaRechazada = "HT_GOOD_POSITION_REJECTED";

        public bool CaderaDerecha { get; }
        public int TadApMm { get; }
        public int TadLatMm { get; }
        public int TadTotal => TadApMm + TadLatMm;
        public bool TadAceptable => TadTotal < 25;

        public Pos PosicionArco { get; private set; } = new Pos(-1.8, -1.0);
        public Pos PosteTraccion { get; } = new Pos(-0.7, -0.4);
        public bool ArcoEntrePiernas { get; private set; }
        public bool EquipoLadoDetector { get; set; }
        public bool MedicionHecha { get; set; }

        public EstacionCadera(bool caderaDerecha, int tadApMm, int tadLatMm)
        {
            CaderaDerecha = caderaDerecha;
            TadApMm = tadApMm;
            TadLatMm = tadLatMm;
        }

        public (bool choco, bool llego, string mensaje) MoverArco(Pos p)
        {
            double dx = p.X - PosteTraccion.X, dy = p.Y - PosteTraccion.Y;
            if (Math.Sqrt(dx * dx + dy * dy) < 0.55d)
                return (true, false, "Colisión con el poste de tracción: entra entre las piernas a ~45°.");
            PosicionArco = p;
            if (p.Distancia <= 0.40d)
            {
                ArcoEntrePiernas = true;
                return (false, true, "Arco ubicado entre las piernas sin golpear los postes.");
            }
            return (false, false, null);
        }

        public List<(string codigo, string mensaje)> EvaluarDecision(bool aceptarGuia)
        {
            var e = new List<(string, string)>();
            if (!EquipoLadoDetector)
                e.Add((LadoTuboTranslateral, "En axial translateral de cadera, el equipo va del lado del detector (cadera operada)."));
            if (!MedicionHecha)
                e.Add((RiesgoCutout, "Señala la punta del tornillo y el ápex femoral en el monitor antes de decidir."));
            if (aceptarGuia && !TadAceptable)
                e.Add((RiesgoCutout, $"TAD = {TadTotal} mm (≥ 25 mm): alto riesgo de cut-out, debes reposicionar la guía."));
            if (!aceptarGuia && TadAceptable)
                e.Add((BuenaRechazada, $"TAD = {TadTotal} mm (< 25 mm): la posición centro-centro es aceptable y no requiere más disparos."));
            return e;
        }

        public static ReferenciaExperta Referencia() => new ReferenciaExperta(2, 0.0003d);
    }

    /// <summary>M4 MG2 «Ortogonalidad y Láser» (m4_s2).</summary>
    public sealed class OrtogonalidadLaser
    {
        public const string DisparoCiego = "KL_BLIND_SHOT";
        public const string LaserEnCadera = "KL_LASER_ON_HIP";
        public const string MovioTodoElArco = "KL_MOVED_WHOLE_ARC";
        public const string UnSoloPlano = "KL_SINGLE_PLANE";

        public bool CaderaObesa { get; }
        public int ErrorCondilarInicialDeg { get; }
        public int ErrorCondilarActualDeg { get; private set; }
        public int DesplazamientoOcultoMm { get; }
        public bool Etapa1Completa { get; set; }
        public bool LateralTomada { get; set; }

        public OrtogonalidadLaser(bool caderaObesa, int errorCondilarInicialDeg, int desplazamientoOcultoMm)
        {
            CaderaObesa = caderaObesa;
            ErrorCondilarInicialDeg = errorCondilarInicialDeg;
            ErrorCondilarActualDeg = errorCondilarInicialDeg;
            DesplazamientoOcultoMm = desplazamientoOcultoMm;
        }

        public (bool ok, string codigo, string mensaje) DecidirMetodo(bool usarLaserEnRodilla, bool usarLaserEnCadera)
        {
            if (!usarLaserEnRodilla)
                return (false, DisparoCiego, "En rodilla y tobillo el láser reduce los disparos (Shuler 2013).");
            if (usarLaserEnCadera && CaderaObesa)
                return (false, LaserEnCadera, "En cadera (y más aún con IMC alto) el láser no ayuda: usa reparos óseos.");
            Etapa1Completa = true;
            return (true, null, "Método de alineación correcto para cada articulación.");
        }

        public void RotarPierna(int deltaDeg) => ErrorCondilarActualDeg += deltaDeg;
        public bool CondilosSuperpuestos => Math.Abs(ErrorCondilarActualDeg) <= 3;

        public List<(string codigo, string mensaje)> EvaluarCierre(bool aprobarSinCorregir, bool intentoMoverArco)
        {
            var e = new List<(string, string)>();
            if (intentoMoverArco)
                e.Add((MovioTodoElArco, "Para obtener la lateral condilar verdadera se rota la pierna, no todo el arco."));
            if (!CondilosSuperpuestos)
                e.Add((DisparoCiego, $"Los cóndilos siguen desalineados ({ErrorCondilarActualDeg:+#;-#;0}°): rótalos hasta superponerlos."));
            if (!LateralTomada)
                e.Add((UnSoloPlano, "Nunca apruebes una reducción en un solo plano: toma la vista lateral ortogonal."));
            else if (aprobarSinCorregir && DesplazamientoOcultoMm > 0)
                e.Add((UnSoloPlano, $"La lateral reveló {DesplazamientoOcultoMm} mm de desplazamiento oculto: hay que corregir antes de aprobar."));
            else if (!aprobarSinCorregir && DesplazamientoOcultoMm == 0)
                e.Add((DisparoCiego, "La lateral confirma alineación sin desplazamiento oculto: puedes aprobar."));
            return e;
        }

        public static ReferenciaExperta Referencia() => new ReferenciaExperta(2, 0.0003d);
    }

    /// <summary>M4 MG3 «Mortaja y Barrido 3D» (m4_s3).</summary>
    public sealed class MortajaBarrido3D
    {
        public const string MortajaInvalida = "AM_INVALID_MORTISE";
        public const string ColisionBarrido = "AM_SWEEP_COLLISION";
        public const string TornilloOmitido = "AM_MISSED_3D_SCREW";
        public const string FalsoTornillo = "AM_FALSE_SCREW";

        public string ArticulacionInvadida { get; }
        public int RotacionInternaDeg { get; set; }
        public bool ObstaculoDespejado { get; set; }
        public int CorteMprActual { get; set; } = 1;
        public int CorteConTornillo => ArticulacionInvadida == "ninguna" ? -1 : 4;

        public MortajaBarrido3D(string articulacionInvadida)
        {
            ArticulacionInvadida = articulacionInvadida ?? "ninguna";
        }

        public bool MortajaAbierta => RotacionInternaDeg >= 15 && RotacionInternaDeg <= 22;

        public (bool ok, string codigo, string mensaje) VerificarMortaja()
        {
            if (MortajaAbierta) return (true, null, "Espacio claro tibioperoneo abierto (mortaja verdadera).");
            return (false, MortajaInvalida, "Rota internamente el tobillo hasta abrir el espacio claro tibioperoneo.");
        }

        public (bool ok, string codigo, string mensaje) IniciarBarrido3D()
        {
            if (!ObstaculoDespejado)
                return (false, ColisionBarrido, "Despeja los cables y soportes fuera del radio de giro antes del barrido 3D.");
            return (true, null, "Despeje confirmado: barrido 3D completado.");
        }

        public (bool ok, string codigo, string mensaje) EvaluarMpr(bool reportaInvasion, bool tocoTornillo)
        {
            bool hayInvasion = ArticulacionInvadida != "ninguna";
            if (hayInvasion && (!reportaInvasion || !tocoTornillo))
                return (false, TornilloOmitido, $"Hay un tornillo intraarticular en la {ArticulacionInvadida}: recórrelo en los cortes MPR y tócalo.");
            if (!hayInvasion && reportaInvasion)
                return (false, FalsoTornillo, "Todos los tornillos están extraarticulares en los cortes MPR.");
            return (true, null, "Lectura MPR correcta.");
        }

        public static ReferenciaExperta Referencia() => new ReferenciaExperta(2, 0.0004d);
    }
}
