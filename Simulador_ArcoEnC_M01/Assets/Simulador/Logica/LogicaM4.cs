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

    public enum MetodoDeCentrado { Laser, ReparosOseos }
    public enum VistaRodilla { AP, Lateral }

    /// <summary>
    /// M4 MG2 «Ortogonalidad y Láser» (m4_s2; docs/rediseno_minijuegos.md). C# puro y con pruebas.
    ///
    /// 1. Centrado: la lista trae la rodilla (este caso) y una cadera. Para cada una se elige con qué apuntar
    ///    el primer disparo. En rodilla el láser centra al primer disparo y los reparos cuestan más disparos
    ///    (Shuler 2013: −39 %); en cadera el láser no ayuda y, con IMC alto, desvía el centrado (error).
    /// 2. Lateral condilar verdadera: se rota la pierna hasta que los cóndilos se superpongan en la imagen.
    ///    Rotar el arco pierde el centrado (error) y obliga a centrar otra vez.
    /// 3. Desplazamiento oculto: solo se ve en una lateral verdadera. Se decide con la última imagen.
    /// </summary>
    public sealed class OrtogonalidadLaser
    {
        public const string DisparoCiego = "KL_BLIND_SHOT";
        public const string LaserEnCadera = "KL_LASER_ON_HIP";
        public const string MovioTodoElArco = "KL_MOVED_WHOLE_ARC";
        public const string UnSoloPlano = "KL_SINGLE_PLANE";
        public const string CorreccionInnecesaria = "KL_NEEDLESS_CORRECTION";

        public const int PasoDeRotacionDeg = 4;
        public const int ToleranciaCondilosDeg = 3;
        public const int DisparosConLaser = 1;
        public const int DisparosConReparosRodilla = 3;
        public const int DisparosCadera = 2;

        public bool CaderaObesa { get; }
        public int ErrorCondilarActualDeg { get; private set; }
        public int DesplazamientoOcultoMm { get; }

        public bool RodillaCentrada { get; private set; }
        public bool CaderaCentrada { get; private set; }
        public VistaRodilla Vista { get; set; } = VistaRodilla.AP;

        /// <summary>Última imagen tomada (null = ninguna desde el último cambio que la invalida).</summary>
        public VistaRodilla? UltimaVista { get; private set; }
        public int UltimoErrorCondilar { get; private set; }
        public bool HuboLateralVerdadera { get; private set; }

        public OrtogonalidadLaser(bool caderaObesa, int errorCondilarInicialDeg, int desplazamientoOcultoMm)
        {
            CaderaObesa = caderaObesa;
            ErrorCondilarActualDeg = errorCondilarInicialDeg;
            DesplazamientoOcultoMm = desplazamientoOcultoMm;
        }

        public bool CondilosSuperpuestos => Math.Abs(ErrorCondilarActualDeg) <= ToleranciaCondilosDeg;
        public bool CentradoCompleto => RodillaCentrada && CaderaCentrada;

        /// <summary>Centra la rodilla: devuelve los disparos que costó y un mensaje (nunca es error).</summary>
        public (int disparos, string mensaje) CentrarRodilla(MetodoDeCentrado m)
        {
            RodillaCentrada = true;
            return m == MetodoDeCentrado.Laser
                ? (DisparosConLaser, "El láser marcó el centro: rodilla centrada al primer disparo.")
                : (DisparosConReparosRodilla, $"Con reparos óseos hicieron falta {DisparosConReparosRodilla} disparos para centrar la rodilla; con láser basta uno (Shuler 2013).");
        }

        /// <summary>Centra la cadera de la lista. Con IMC alto el láser desvía el centrado: error y sin centrar.</summary>
        public (int disparos, string codigo, string mensaje) CentrarCadera(MetodoDeCentrado m)
        {
            if (m == MetodoDeCentrado.Laser && CaderaObesa)
                return (DisparosCadera, LaserEnCadera, "Con IMC alto la luz del láser cae lejos del hueso: la cadera salió descentrada. En cadera se centra con reparos óseos.");
            CaderaCentrada = true;
            return m == MetodoDeCentrado.Laser
                ? (DisparosCadera, null, "Cadera centrada, pero el láser no ahorró disparos: en cadera no ayuda (Shuler 2013).")
                : (DisparosCadera, null, "Cadera centrada con reparos óseos.");
        }

        public void RotarPierna(int signo)
        {
            ErrorCondilarActualDeg += Math.Sign(signo) * PasoDeRotacionDeg;
            UltimaVista = null;
        }

        /// <summary>Rotar el arco entero: pierde el centrado de la rodilla y es error.</summary>
        public (string codigo, string mensaje) RotarArco()
        {
            RodillaCentrada = false;
            UltimaVista = null;
            return (MovioTodoElArco, "Rotaste el arco entero: la rodilla quedó fuera del centro y la lateral sigue sin ser verdadera. Para superponer los cóndilos se rota la pierna.");
        }

        /// <summary>Un disparo en la vista actual: deja la imagen que se juzga al decidir.</summary>
        public void Disparar()
        {
            UltimaVista = Vista;
            UltimoErrorCondilar = ErrorCondilarActualDeg;
            if (Vista == VistaRodilla.Lateral && CondilosSuperpuestos) HuboLateralVerdadera = true;
        }

        /// <summary>Decisión final con la última imagen: aprobar la reducción o pedir corrección.</summary>
        public List<(string codigo, string mensaje)> Decidir(bool aprobar)
        {
            var e = new List<(string, string)>();
            bool ultimaEsLateralVerdadera = UltimaVista == VistaRodilla.Lateral && Math.Abs(UltimoErrorCondilar) <= ToleranciaCondilosDeg;
            if (UltimaVista == null)
            {
                e.Add((UnSoloPlano, "Decidiste sin una imagen actual: dispara antes de aprobar o corregir."));
                return e;
            }
            if (UltimaVista == VistaRodilla.AP)
            {
                if (aprobar) e.Add((UnSoloPlano, "Aprobaste con la AP sola. El desplazamiento puede estar en el otro plano: falta la lateral."));
                else e.Add((UnSoloPlano, "En la AP no se ve desplazamiento: decide con la lateral."));
                return e;
            }
            if (!ultimaEsLateralVerdadera)
            {
                e.Add((DisparoCiego, $"Decidiste con una lateral con doble contorno condilar ({UltimoErrorCondilar:+#;-#;0}°): no es una lateral verdadera."));
                return e;
            }
            if (aprobar && DesplazamientoOcultoMm > 0)
                e.Add((UnSoloPlano, $"La lateral mostraba {DesplazamientoOcultoMm} mm de desplazamiento: había que pedir la corrección."));
            if (!aprobar && DesplazamientoOcultoMm == 0)
                e.Add((CorreccionInnecesaria, "La lateral verdadera estaba alineada: la corrección no hacía falta y costó más tiempo y dosis."));
            return e;
        }

        /// <summary>Referencia: láser en rodilla (1), reparos en cadera (2), una lateral verdadera (1).</summary>
        /// <summary>Dosis del operador por disparo de control (mSv), igual en todas las vistas.</summary>
        public const double DosisPorDisparoMsv = 0.00005d;

        public static ReferenciaExperta Referencia() => new ReferenciaExperta(DisparosConLaser + DisparosCadera + 1, (DisparosConLaser + DisparosCadera + 1) * DosisPorDisparoMsv);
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
        public const int Cortes = 6;
        private readonly int corte;
        /// <summary>Corte MPR donde se ve el tornillo intraarticular (−1 si no hay). Cambia con el caso.</summary>
        public int CorteConTornillo => ArticulacionInvadida == "ninguna" ? -1 : corte;
        public bool[] CortesVistos { get; } = new bool[Cortes + 1];
        public bool TodosLosCortesVistos { get { for (int i = 1; i <= Cortes; i++) if (!CortesVistos[i]) return false; return true; } }

        public MortajaBarrido3D(string articulacionInvadida, int corteConTornillo = 4)
        {
            ArticulacionInvadida = articulacionInvadida ?? "ninguna";
            corte = Math.Max(1, Math.Min(Cortes, corteConTornillo));
        }

        /// <summary>Corte del tornillo según el id del caso (2 a 5), estable entre plataformas.</summary>
        public static int CorteDelCaso(string id)
        {
            int h = 0;
            foreach (char c in id ?? "") h = unchecked(h * 31 + c);
            return 2 + Math.Abs(h % 4);
        }

        public void VerCorte(int n)
        {
            CorteMprActual = Math.Max(1, Math.Min(Cortes, n));
            CortesVistos[CorteMprActual] = true;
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
