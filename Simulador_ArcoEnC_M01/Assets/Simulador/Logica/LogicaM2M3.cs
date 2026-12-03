using System;
using System.Collections.Generic;

namespace ArcoC.Simulador.Logica
{
    /// <summary>M2 MG2 «Escáner de Blindaje» (m2_s2).</summary>
    public sealed class EscannerBlindaje
    {
        public const string GrietaOmitida = "SI_CRACK_MISSED";
        public const string SanoDescartado = "SI_HEALTHY_DISCARDED";
        public const string TiroidesSinDesinfectar = "SI_THYROID_NOT_SANITIZED";
        public const string DosimetroFetalMal = "SI_FETAL_DOSIMETER_MISPLACED";
        public const string DrfMalUbicada = "SI_DRF_MISPLACED";

        public readonly bool[] DelantalesFisurados;
        public readonly bool HayGestante;
        public int IndiceDelantal { get; private set; }
        public bool CollarDesinfectado { get; set; }
        public bool DobleDelantal { get; set; }
        public bool DosimetroEnAbdomenBajoDelantal { get; set; }
        public bool DrfDetrasRoi { get; set; }
        public bool DrfFueraRoiAmbasCaras { get; set; }
        public bool ControlCalidadTerminado => IndiceDelantal >= DelantalesFisurados.Length;

        public EscannerBlindaje(bool[] delantalesFisurados, bool hayGestante)
        {
            DelantalesFisurados = delantalesFisurados ?? Array.Empty<bool>();
            HayGestante = hayGestante;
        }

        public (bool ok, string codigo, string mensaje) EvaluarDelantal(bool retirar)
        {
            if (ControlCalidadTerminado) return (true, null, null);
            bool fisurado = DelantalesFisurados[IndiceDelantal];
            if (fisurado && !retirar)
                return (false, GrietaOmitida, "Este delantal tiene grietas internas en el plomo: debe retirarse de servicio.");
            if (!fisurado && retirar)
                return (false, SanoDescartado, "El plomo está íntegro: colgar en percha curva sin doblar.");
            IndiceDelantal++;
            return (true, null, fisurado ? "Delantal fisurado retirado correctamente." : "Delantal íntegro colgado en percha curva.");
        }

        public List<(string codigo, string mensaje)> EvaluarProteccionYDrf()
        {
            var e = new List<(string, string)>();
            if (HayGestante)
            {
                if (!CollarDesinfectado)
                    e.Add((TiroidesSinDesinfectar, "El collar tiroideo compartido debe desinfectarse antes de colocarlo."));
                if (!DobleDelantal || !DosimetroEnAbdomenBajoDelantal)
                    e.Add((DosimetroFetalMal, "En personal gestante: doble delantal y segundo dosímetro en el abdomen, debajo del delantal."));
            }
            if (!DrfDetrasRoi || !DrfFueraRoiAmbasCaras)
                e.Add((DrfMalUbicada, "La tela DRF va detrás en la zona de interés y por fuera de ella en ambas caras (Cha 2020)."));
            return e;
        }

        public static ReferenciaExperta Referencia() => new ReferenciaExperta(4, 0.0001d);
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
