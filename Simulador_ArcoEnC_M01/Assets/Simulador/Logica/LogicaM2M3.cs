using System;
using System.Collections.Generic;

namespace ArcoC.Simulador.Logica
{
    /// <summary>Un delantal tal como lo ve la radioscopia: si tiene grieta, dónde está (coordenadas −1..1) y si es sutil.</summary>
    public readonly struct DelantalQc
    {
        public readonly bool Fisurado;
        public readonly float X, Y, AnguloDeg;
        public readonly bool Sutil;
        public DelantalQc(bool fisurado, float x = 0, float y = 0, float anguloDeg = 0, bool sutil = false)
        {
            Fisurado = fisurado; X = x; Y = y; AnguloDeg = anguloDeg; Sutil = sutil;
        }

        public const float LargoGrieta = 0.45f;
        public const float ToleranciaToque = 0.10f;

        /// <summary>Distancia del punto a la grieta (segmento centrado en X,Y con el ángulo dado).</summary>
        public float DistanciaAGrieta(float px, float py)
        {
            if (!Fisurado) return float.MaxValue;
            double a = AnguloDeg * Math.PI / 180d;
            float dx = (float)Math.Cos(a) * LargoGrieta / 2f, dy = (float)Math.Sin(a) * LargoGrieta / 2f;
            float ax = X - dx, ay = Y - dy, bx = X + dx, by = Y + dy;
            float vx = bx - ax, vy = by - ay, wx = px - ax, wy = py - ay;
            float t = Math.Max(0f, Math.Min(1f, (wx * vx + wy * vy) / (vx * vx + vy * vy)));
            float qx = ax + vx * t - px, qy = ay + vy * t - py;
            return (float)Math.Sqrt(qx * qx + qy * qy);
        }

        public bool SobreGrieta(float px, float py) => DistanciaAGrieta(px, py) <= ToleranciaToque;
    }

    /// <summary>
    /// M2 MG2 «Escáner de Blindaje» (m2_s2; docs/rediseno_minijuegos.md). C# puro y con pruebas.
    ///
    /// 1. Control de calidad: cada delantal se ve en radioscopia. Para retirarlo hay que señalar la grieta en la
    ///    imagen (algunas son sutiles); colgar uno fisurado o retirar uno sano es error.
    /// 2. Vestir a la persona del caso arrastrando las prendas: collar desinfectado (gesto de frotar), y si hay
    ///    gestación, doble delantal y un segundo dosímetro en el abdomen bajo el delantal. Sin gestación, un solo
    ///    dosímetro en la solapa, sobre el delantal.
    /// 3. Tela DRF: detrás en la zona de interés y por fuera de ella en ambas caras; nunca adelante en la ROI
    ///    (Cha 2020).
    /// </summary>
    public sealed class EscannerBlindaje
    {
        public const string GrietaOmitida = "SI_CRACK_MISSED";
        public const string SanoDescartado = "SI_HEALTHY_DISCARDED";
        public const string TiroidesSinDesinfectar = "SI_THYROID_NOT_SANITIZED";
        public const string DosimetroFetalMal = "SI_FETAL_DOSIMETER_MISPLACED";
        public const string SinDobleDelantal = "SI_PREGNANT_APRON_MISSING";
        public const string DrfMalUbicada = "SI_DRF_MISPLACED";

        // Zonas de la silueta y de la mesa
        public const string Ojos = "ojos", Cuello = "cuello", Solapa = "solapa", Tronco = "tronco", AbdomenBajo = "abdomen_bajo";
        public const string DetrasRoi = "detras_roi", DetrasFuera = "detras_fuera", AdelanteRoi = "adelante_roi", AdelanteFuera = "adelante_fuera";
        // Prendas
        public const string Collar = "collar", DelantalExtra = "delantal_extra", Gafas = "gafas", Dosimetro1 = "dosimetro_1", Dosimetro2 = "dosimetro_2";

        public readonly DelantalQc[] Delantales;
        public readonly bool HayGestante;
        public int IndiceDelantal { get; private set; }
        public (float x, float y)? Marca { get; private set; }
        public bool ControlCalidadTerminado => IndiceDelantal >= Delantales.Length;
        public DelantalQc Actual => Delantales[Math.Min(IndiceDelantal, Delantales.Length - 1)];

        public EscannerBlindaje(DelantalQc[] delantales, bool hayGestante)
        {
            Delantales = delantales ?? Array.Empty<DelantalQc>();
            HayGestante = hayGestante;
        }

        public void Marcar(float x, float y) => Marca = (x, y);

        /// <summary>Colgar el delantal actual en la percha (decir que está sano).</summary>
        public (bool ok, string codigo, string mensaje) Colgar()
        {
            if (ControlCalidadTerminado) return (true, null, null);
            if (Actual.Fisurado)
                return (false, GrietaOmitida, Actual.Sutil
                    ? "Este delantal tiene una grieta fina en el plomo: mírala con calma en la radioscopia. No puede volver a la percha."
                    : "Este delantal tiene una grieta en el plomo: no puede volver a la percha.");
            Avanzar();
            return (true, null, "Delantal íntegro: a la percha curva, sin doblar.");
        }

        /// <summary>
        /// Retirar el delantal actual. Hace falta una marca sobre la grieta: retirar sin marca no se juzga (pide
        /// señalar), y marcar donde no hay grieta es error.
        /// </summary>
        public (bool ok, string codigo, string mensaje) Retirar()
        {
            if (ControlCalidadTerminado) return (true, null, null);
            if (Marca == null) return (false, null, "Antes de retirarlo, toca en la radioscopia dónde ves el daño.");
            var (x, y) = Marca.Value;
            if (!Actual.Fisurado)
            {
                Marca = null;
                return (false, SanoDescartado, "Donde marcaste el plomo está íntegro: este delantal está sano y va a la percha.");
            }
            if (!Actual.SobreGrieta(x, y))
            {
                Marca = null;
                return (false, GrietaOmitida, "Ahí no hay grieta. Busca la línea oscura que corta el plomo.");
            }
            Avanzar();
            return (true, null, "Grieta confirmada: delantal retirado de servicio.");
        }

        private void Avanzar()
        {
            IndiceDelantal++;
            Marca = null;
        }

        /// <summary>Evalúa la persona vestida: qué prenda quedó en qué zona (las que siguen en la bandeja no están).</summary>
        public List<(string codigo, string mensaje)> EvaluarVestido(bool collarDesinfectado, IDictionary<string, string> prendaAZona)
        {
            var e = new List<(string, string)>();
            string Z(string prenda) => prendaAZona != null && prendaAZona.TryGetValue(prenda, out var z) ? z : null;

            if (Z(Collar) != Cuello)
                e.Add((TiroidesSinDesinfectar, "El collar tiroideo va en el cuello."));
            else if (!collarDesinfectado)
                e.Add((TiroidesSinDesinfectar, "El collar es compartido: se frota con toallita desinfectante antes de ponerlo."));

            int enSolapa = 0, enAbdomen = 0, fuera = 0;
            foreach (var d in new[] { Dosimetro1, Dosimetro2 })
            {
                var z = Z(d);
                if (z == Solapa) enSolapa++;
                else if (z == AbdomenBajo) enAbdomen++;
                else if (z != null) fuera++;
            }
            if (HayGestante)
            {
                var extra = Z(DelantalExtra);
                if (extra != Tronco && extra != AbdomenBajo)
                    e.Add((SinDobleDelantal, "Con gestación se usa doble delantal (o uno de 1 mm Pb) sobre el tronco y el abdomen."));
                if (enSolapa != 1 || enAbdomen != 1 || fuera > 0)
                    e.Add((DosimetroFetalMal, "Con gestación van dos dosímetros: uno en la solapa sobre el delantal y otro en el abdomen, debajo del delantal (dosis al feto)."));
            }
            else if (enSolapa != 1 || enAbdomen > 0 || fuera > 0)
                e.Add((DosimetroFetalMal, "Sin gestación se usa un solo dosímetro, en la solapa, sobre el delantal."));
            return e;
        }

        /// <summary>Evalúa dónde quedaron las piezas de tela DRF (zonas cubiertas, con repetición).</summary>
        public static List<(string codigo, string mensaje)> EvaluarDrf(IEnumerable<string> zonasCubiertas)
        {
            var e = new List<(string, string)>();
            var z = new HashSet<string>(zonasCubiertas ?? Array.Empty<string>());
            if (z.Contains(AdelanteRoi))
                e.Add((DrfMalUbicada, "La tela adelante, sobre la zona de interés, se interpone entre el haz y lo que hay que ver: ahí no va."));
            if (!z.Contains(DetrasRoi))
                e.Add((DrfMalUbicada, "Detrás, en la zona de interés, la tela atenúa la dispersión sin tapar la imagen (Cha 2020): falta ahí."));
            if (!z.Contains(DetrasFuera) || !z.Contains(AdelanteFuera))
                e.Add((DrfMalUbicada, "Fuera de la zona de interés la tela va en ambas caras, adelante y detrás."));
            return e;
        }

        public const double DosisPorRadioscopiaMsv = 0.00001d;

        public static ReferenciaExperta Referencia() => new ReferenciaExperta(4, 4 * DosisPorRadioscopiaMsv);
    }

    /// <summary>M3 MG1 «Arquitecto del Haz» (m3_s1).</summary>
    public sealed class ArquitectoDelHaz
    {
        public const string ComponenteIncorrecto = "HO_COMPONENT_WRONG";
        public const string ReceptorIncorrecto = "HO_RECEPTOR_MISMATCH";
        public const string DisparoSinColimar = "HO_UNCOLLIMATED_SHOT";
        public const string FluoroInnecesaria = "HO_UNNECESSARY_LIVE_FLUORO";

        public string ReceptorObjetivo { get; }
        public int AlturaInicialCm { get; }
        public int AlturaActualCm { get; set; }
        public double ColimacionLih { get; set; } = 1.0d;
        public bool Etapa1Completa { get; set; }
        public bool Etapa2Completa { get; set; }

        public ArquitectoDelHaz(string receptorObjetivo, int alturaInicialCm)
        {
            ReceptorObjetivo = receptorObjetivo;
            AlturaInicialCm = alturaInicialCm;
            AlturaActualCm = alturaInicialCm;
        }

        public (bool ok, string codigo, string mensaje) VerificarReceptor(string elegido)
        {
            if (string.Equals(elegido, ReceptorObjetivo, StringComparison.OrdinalIgnoreCase))
            {
                Etapa2Completa = true;
                return (true, null, ReceptorObjetivo == "II"
                    ? "Correcto: campo circular con distorsión en corsé/S propio del intensificador (II)."
                    : "Correcto: campo cuadrado sin distorsión geométrica propio del panel plano (FPD).");
            }
            return (false, ReceptorIncorrecto, "Observa la forma del campo y si el clavo recto se curva hacia los bordes.");
        }

        public List<(string codigo, string mensaje)> EvaluarLih(bool disparoVivoInnecesario)
        {
            var e = new List<(string, string)>();
            if (disparoVivoInnecesario)
                e.Add((FluoroInnecesaria, "Ya tienes la última imagen retenida (LIH): colima y planifica sobre ella sin volver a pisar el pedal."));
            if (ColimacionLih > 0.6d)
                e.Add((DisparoSinColimar, "Cierra el colimador iris sobre la fractura (≤ 60 %) antes de confirmar."));
            if (AlturaActualCm != 0)
                e.Add((ComponenteIncorrecto, $"Ajusta la altura en pasos de 4 cm para centrar la desviación ({AlturaActualCm:+#;-#;0} cm restantes)."));
            return e;
        }

        public static ReferenciaExperta Referencia() => new ReferenciaExperta(1, 0.0001d);
    }

    /// <summary>M3 MG2 «Maestro de Consola» (m3_s2).</summary>
    public sealed class MaestroDeConsola
    {
        public const string CineUsado = "CM_CINE_MODE_USED";
        public const string SsdViolada = "CM_SSD_VIOLATION";
        public const string SobrecargaMetal = "CM_ABC_METAL_OVERDRIVE";
        public const string RejillaPuesta = "CM_GRID_LEFT_IN";
        public const string ZoomInnecesario = "CM_ZOOM_UNNEEDED";

        public bool MiniArco { get; }
        public bool MetalRemovible { get; }
        public bool Pediatrico { get; }

        public bool ModoCine { get; set; }
        public int PulsosPorSegundo { get; set; } = 15;
        public bool BajaDosis { get; set; }
        public bool MetalMode { get; set; }
        public bool SeparadorRetirado { get; set; }
        public bool RejillaPuestaEstado { get; set; } = true;
        public bool ZoomActivo { get; set; }
        public int SsdCm { get; set; } = 22;

        public MaestroDeConsola(bool miniArco, bool metalRemovible, bool pediatrico)
        {
            MiniArco = miniArco;
            MetalRemovible = metalRemovible;
            Pediatrico = pediatrico;
            SsdCm = miniArco ? 18 : 24;
        }

        public int SsdMinimaCm => MiniArco ? 20 : 30;

        public List<(string codigo, string mensaje)> EvaluarDisparo()
        {
            var e = new List<(string, string)>();
            if (ModoCine)
                e.Add((CineUsado, "El modo Cine multiplica la dosis: usa fluoroscopia pulsada."));
            if (SsdCm < SsdMinimaCm)
                e.Add((SsdViolada, $"Distancia foco-piel (SSD) bajo el mínimo de referencia ({SsdMinimaCm} cm)."));
            if (!MetalMode && (!MetalRemovible || !SeparadorRetirado))
                e.Add((SobrecargaMetal, MetalRemovible
                    ? "El separador metálico dispara el brillo automático (ABC): retíralo o activa Metal Mode."
                    : "El implante metálico en el centro dispara el ABC: activa Metal Mode."));
            if (Pediatrico && RejillaPuestaEstado)
                e.Add((RejillaPuesta, "En pacientes pequeños o extremidades delgadas (< 20 kg), retira la rejilla antidifusora."));
            if (ZoomActivo)
                e.Add((ZoomInnecesario, "El zoom electrónico aumenta innecesariamente la dosis al paciente."));
            if (PulsosPorSegundo > 8)
                e.Add((CineUsado, "Reduce la tasa a 1–8 pulsos por segundo (baja dosis) para ahorrar radiación."));
            return e;
        }

        public static ReferenciaExperta Referencia() => new ReferenciaExperta(1, 0.00015d);
    }
}
