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
        /// <summary>
        /// Tocó la imagen donde no asoma ningún tornillo (F7, decisión D2 del 2026-12-12). Antes ese toque solo daba un
        /// aviso, así que se podía tocar por todas partes hasta acertar. Ahora cuesta como en Sala Segura
        /// (<c>SS_FALSE_ALARM</c>): descuenta y cuenta para el tutor.
        /// </summary>
        public const string FalsaAlarma = "SE_FALSE_ALARM";

        /// <summary>Punta del tornillo del calcar en la imagen, en coordenadas del monitor (de −1 a 1).</summary>
        public static readonly (float x, float y) PosPuntaCalcar = (-0.18f, -0.1f);

        /// <summary>Base del tornillo del calcar, donde sale de la placa; el tornillo se dibuja de la base a la punta.</summary>
        public static readonly (float x, float y) PosBaseCalcar = (0.1f, -0.35f);

        /// <summary>Un toque a esta distancia de la punta visible la señala.</summary>
        public const float RadioPunta = 0.15f;

        /// <summary>
        /// Un toque que no llega a la punta visible pero cae a esta distancia es falta de puntería, no una falsa alarma:
        /// solo se pide precisión. No delata nada, porque la punta ya se ve en la imagen.
        /// </summary>
        public const float RadioCerca = 0.30f;

        /// <summary>
        /// Lo mismo para un toque sobre el tornillo que asoma, aunque caiga lejos de la punta (cerca de la base): quien lo
        /// toca vio el tornillo, así que solo se pide precisión.
        /// </summary>
        public const float MargenTornillo = 0.08f;

        public enum Toque { SobreLaPunta, CercaDeLaPunta, FalsaAlarma, FueraDelCampo }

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

        /// <summary>
        /// Qué significa un toque en la imagen de la rotación. Fuera del campo circular de la imagen (el anillo negro) no
        /// señala nada. Dentro, todo toque es una respuesta: sobre la punta visible, la señala; en cualquier otro lugar
        /// donde no asoma un tornillo, es una falsa alarma.
        /// </summary>
        public Toque ClasificarToque(float x, float y)
        {
            if (x * x + y * y > 0.96f) return Toque.FueraDelCampo;
            if (TornilloVisible)
            {
                float d = Distancia(x, y, PosPuntaCalcar.x, PosPuntaCalcar.y);
                if (d <= RadioPunta) return Toque.SobreLaPunta;
                if (d <= RadioCerca || DistanciaAlTornillo(x, y) <= MargenTornillo) return Toque.CercaDeLaPunta;
            }
            return Toque.FalsaAlarma;
        }

        private static float Distancia(float x, float y, float px, float py) =>
            (float)Math.Sqrt((x - px) * (x - px) + (y - py) * (y - py));

        /// <summary>Distancia al segmento del tornillo del calcar, de la base a la punta.</summary>
        private static float DistanciaAlTornillo(float x, float y)
        {
            float ax = PosBaseCalcar.x, ay = PosBaseCalcar.y;
            float dx = PosPuntaCalcar.x - ax, dy = PosPuntaCalcar.y - ay;
            float t = ((x - ax) * dx + (y - ay) * dy) / (dx * dx + dy * dy);
            t = Math.Max(0f, Math.Min(1f, t));
            return Distancia(x, y, ax + t * dx, ay + t * dy);
        }

        /// <summary>
        /// El mensaje dice lo que el estudiante ve en ese lugar de la imagen y no si el caso tiene un tornillo que asoma en
        /// otro ángulo: eso delataría el hallazgo.
        /// </summary>
        public static (bool ok, string codigo, string mensaje) EvaluarFalsaAlarma() =>
            (false, FalsaAlarma, "Ahí no asoma ningún tornillo: los que quedan dentro del hueso están bien. Señala solo una punta que salga de la cabeza humeral.");

        /// <summary>
        /// La lateral del codo, con las tres opciones de la escena 4 del video m5_v1 (F7, 2026-12-12). Rotar el arco 90° con
        /// la mesa auxiliar puesta siempre choca. Si el codo puede flexionarse, se flexiona y el arco no se mueve; si la
        /// lesión no lo permite, se retira la mesa y después se rota el arco. Los tres errores llevan el mismo código.
        /// </summary>
        public (bool ok, string codigo, string mensaje) EvaluarLateralCodo(LateralCodo eleccion)
        {
            switch (eleccion)
            {
                case LateralCodo.RotarArco:
                    return (false, ColisionCodo, "El arco chocó con la mesa auxiliar: con la mesa puesta no hay lugar para rotarlo 90° alrededor del codo.");
                case LateralCodo.FlexionarCodo when !CodoPuedeFlexionar:
                    return (false, ColisionCodo, "Este codo no debe flexionarse por la lesión asociada: retira la mesa auxiliar y rota el arco.");
                case LateralCodo.RetirarMesaYRotar when CodoPuedeFlexionar:
                    return (false, ColisionCodo, "Este codo se puede flexionar: deja el arco quieto y flexiona el codo a 90°, sin mover la mesa ni rotar el arco.");
                default:
                    return (true, null, "Lateral de codo sin colisión.");
            }
        }

        public static ReferenciaExperta Referencia() => new ReferenciaExperta(3, 0.0003d);
    }

    /// <summary>Cómo se toma la lateral del codo en Hombro y Codo (F7).</summary>
    public enum LateralCodo { FlexionarCodo, RotarArco, RetirarMesaYRotar }

    public enum VistaMuneca { PaInclinada11, LateralInclinada22, TangencialDorsal, Oblicua45 }
    public enum PreguntaMuneca { TornilloDorsal, RadiocubitalDistal }

    /// <summary>
    /// M5 MG2 «Muñeca y Manos Fuera del Haz» (m5_s2; docs/rediseno_minijuegos.md, con las correcciones de la
    /// sección 2). C# puro y con pruebas.
    ///
    /// 1. Placa volar: dos preguntas (¿algún tornillo protruye por dorsal? ¿alguno entra en la radiocubital
    ///    distal?). Se dispara una proyección y se responde tocando el tornillo o "nada que señalar". Solo la
    ///    tangencial dorsal muestra la cortical dorsal y solo la oblicua a 45° la radiocubital distal:
    ///    responder con otra vista es <see cref="VistaIncorrecta"/>.
    /// 2. Escafoides: desviación cubital y extensión hasta que se vea alargado.
    /// 3. Mini arco: configuración, lugar del cirujano, pinza y guante. La imagen muestra los dedos o el
    ///    guante si quedaron en el haz.
    /// </summary>
    public sealed class MunecaMiniArco
    {
        public const string TornilloDorsalOmitido = "WM_DORSAL_SCREW_MISSED";
        public const string TornilloDrujOmitido = "WM_DRUJ_SCREW_MISSED";
        public const string VistaIncorrecta = "WM_WRONG_VIEW";
        public const string ManoEnElHaz = "WM_HAND_IN_BEAM";
        public const string GuantePlomadoEnHaz = "WM_LEAD_GLOVE_IN_BEAM";

        /// <summary>Dónde aparece cada tornillo en el monitor (coordenadas −1..1) y la tolerancia del toque.</summary>
        public static readonly (float x, float y) PosTornilloDorsal = (0.30f, 0.22f), PosTornilloDruj = (-0.38f, -0.10f);
        public const float ToleranciaToque = 0.17f;
        public const int PinzaMinimaCm = 16;
        public const int DesviacionCubitalMinima = 15, ExtensionMinima = 10;
        public const double DosisPorDisparoMsv = 0.00003d;

        public bool ProtrusionEpl { get; }
        public bool InvasionDruj { get; }
        public readonly int[] PinzasDisponiblesCm;

        public VistaMuneca? UltimaVista { get; private set; }
        public bool DorsalRespondida { get; private set; }
        public bool DrujRespondida { get; private set; }
        public bool PlacaTerminada => DorsalRespondida && DrujRespondida;

        public int DesviacionDeg { get; set; }   // − radial, + cubital
        public int ExtensionDeg { get; set; }    // − flexión, + extensión
        public bool? UltimoEscafoidesAlargado { get; private set; }
        public bool EscafoidesTerminado { get; private set; }

        public bool MiniArcoVertical { get; set; }
        public bool CirujanoLadoDetector { get; set; }
        public int PinzaCm { get; set; }
        public bool GuantePlomado { get; set; }

        public MunecaMiniArco(bool protrusionEpl, bool invasionDruj, int[] pinzasCm)
        {
            ProtrusionEpl = protrusionEpl;
            InvasionDruj = invasionDruj;
            PinzasDisponiblesCm = pinzasCm != null && pinzasCm.Length > 0 ? pinzasCm : new[] { 12, 18 };
            PinzaCm = PinzasDisponiblesCm[0];
        }

        // ── 1. Placa volar ───────────────────────────────────────────────────

        public void Disparar(VistaMuneca v) => UltimaVista = v;

        public bool MuestraTornilloDorsal => UltimaVista == VistaMuneca.TangencialDorsal && ProtrusionEpl;
        public bool MuestraTornilloDruj => UltimaVista == VistaMuneca.Oblicua45 && InvasionDruj;

        public static bool TocaTornillo((float x, float y) toque, (float x, float y) tornillo)
        {
            float dx = toque.x - tornillo.x, dy = toque.y - tornillo.y;
            return dx * dx + dy * dy <= ToleranciaToque * ToleranciaToque;
        }

        /// <summary>
        /// Responde una pregunta con la última imagen. <paramref name="senalo"/>: el estudiante tocó el tornillo
        /// (true) o dijo "nada que señalar" (false). Si hay error la pregunta queda abierta.
        /// </summary>
        public List<(string codigo, string mensaje)> Responder(PreguntaMuneca q, bool senalo)
        {
            var e = new List<(string, string)>();
            bool dorsal = q == PreguntaMuneca.TornilloDorsal;
            var necesaria = dorsal ? VistaMuneca.TangencialDorsal : VistaMuneca.Oblicua45;
            if (UltimaVista == null)
            {
                e.Add((VistaIncorrecta, "Responde con una imagen: primero dispara una proyección."));
                return e;
            }
            if (UltimaVista != necesaria)
            {
                e.Add((VistaIncorrecta, dorsal
                    ? $"La {Nombre(UltimaVista.Value)} no muestra la cortical dorsal: un tornillo largo puede quedar escondido."
                    : $"La {Nombre(UltimaVista.Value)} no abre la radiocubital distal: un tornillo dentro de la articulación no se ve."));
                return e;
            }
            bool hay = dorsal ? ProtrusionEpl : InvasionDruj;
            string codigo = dorsal ? TornilloDorsalOmitido : TornilloDrujOmitido;
            if (hay && !senalo) e.Add((codigo, dorsal ? "En la tangencial dorsal un tornillo protruye en los compartimentos extensores: había que señalarlo." : "En la oblicua a 45° un tornillo entra en la radiocubital distal: había que señalarlo."));
            if (!hay && senalo) e.Add((codigo, dorsal ? "En la tangencial dorsal todos los tornillos quedan dentro de la cortical." : "En la oblicua a 45° la radiocubital distal está libre."));
            if (e.Count == 0)
            {
                if (dorsal) DorsalRespondida = true; else DrujRespondida = true;
            }
            return e;
        }

        public static string Nombre(VistaMuneca v) => v switch
        {
            VistaMuneca.PaInclinada11 => "PA inclinada 11°",
            VistaMuneca.LateralInclinada22 => "lateral inclinada 22°",
            VistaMuneca.TangencialDorsal => "tangencial dorsal",
            _ => "oblicua a 45°",
        };

        // ── 2. Escafoides ────────────────────────────────────────────────────

        public bool EscafoidesAlargado => DesviacionDeg >= DesviacionCubitalMinima && ExtensionDeg >= ExtensionMinima;

        public void DispararEscafoides() => UltimoEscafoidesAlargado = EscafoidesAlargado;

        public (bool ok, string codigo, string mensaje) UsarProyeccionEscafoides()
        {
            if (UltimoEscafoidesAlargado == null) return (false, VistaIncorrecta, "Dispara la proyección antes de usarla.");
            if (UltimoEscafoidesAlargado == false)
                return (false, VistaIncorrecta, "En esa imagen el escafoides sale acortado y superpuesto: se alarga con desviación cubital y algo de extensión.");
            EscafoidesTerminado = true;
            return (true, null, "Escafoides alargado: la cintura se ve completa.");
        }

        // ── 3. Mini arco ─────────────────────────────────────────────────────

        public bool DedosEnElHaz => PinzaCm < PinzaMinimaCm || !MiniArcoVertical;

        /// <summary>Dosis relativa en la mano del cirujano (1 = vertical, lado del detector, pinza larga, sin guante).</summary>
        public double DosisManoRelativa
        {
            get
            {
                double d = 1d;
                if (!MiniArcoVertical) d *= 3d;      // en horizontal la mano queda junto al tubo
                if (!CirujanoLadoDetector) d *= 2d;
                if (PinzaCm < PinzaMinimaCm) d *= 20d; // haz directo: al menos 20 veces la dispersa
                if (GuantePlomado) d *= 1.6d;        // el ABC sube la técnica
                return d;
            }
        }

        public List<(string codigo, string mensaje)> DispararMiniArco()
        {
            var e = new List<(string, string)>();
            if (!MiniArcoVertical)
                e.Add((ManoEnElHaz, "Con el mini arco en horizontal la mano del cirujano queda en el camino del haz, junto al tubo: se trabaja en vertical."));
            if (!CirujanoLadoDetector)
                e.Add((ManoEnElHaz, "Del lado del tubo la mano recibe mucha más dispersión: el cirujano trabaja del lado del detector."));
            if (PinzaCm < PinzaMinimaCm)
                e.Add((ManoEnElHaz, $"Con la pinza de {PinzaCm} cm los dedos aparecen en la imagen: la dosis directa es al menos 20 veces la dispersa."));
            if (GuantePlomado)
                e.Add((GuantePlomadoEnHaz, "El guante plomado en el haz hizo que el control automático subiera la técnica: más dosis para todos (Wagner 1996)."));
            return e;
        }

        public static ReferenciaExperta Referencia() => new ReferenciaExperta(4, 4 * DosisPorDisparoMsv);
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
