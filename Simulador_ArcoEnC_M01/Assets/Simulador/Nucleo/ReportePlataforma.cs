using System.Text.RegularExpressions;
using ArcoC.Simulador.Kit;
using ArcoC.Simulador.Logica;
using CArmSimulator.Data;
using CArmSimulator.Scorm;
using CArmSimulator.Web;

namespace ArcoC.Simulador.Nucleo
{
    /// <summary>
    /// Traduce una partida terminada al mensaje phase-result que ya conoce la plataforma
    /// (client/src/components/SimulatorView.js). El contrato no cambia con el simulador nuevo:
    /// score, maxScore, passed, errorCount, errors[], doseMsv (dosis del operador) y timeSeconds.
    /// </summary>
    public static class ReportePlataforma
    {
        private static readonly Regex FaseDelPaso = new Regex("_s([0-9]+)$");

        public static PhaseResultMessage Construir(SesionDeJuego s, string paso, int fase)
        {
            var errores = new ErrorEntry[s.Errores.Count];
            for (int i = 0; i < errores.Length; i++)
            {
                var e = s.Errores[i];
                errores[i] = new ErrorEntry { code = e.Codigo, message = e.Mensaje, atSeconds = (float)e.Segundo, caseId = e.CasoId };
            }
            return new PhaseResultMessage
            {
                attemptId = WebLaunchContext.AttemptId ?? string.Empty,
                stepId = paso ?? string.Empty,
                phase = fase > 0 ? fase : FaseDe(paso),
                score = s.Puntaje,
                maxScore = ReglasDePuntaje.PuntajeMaximo,
                passed = s.Aprobada,
                errorCount = s.Errores.Count,
                doseMsv = (float)s.DosisOperadorMsv,
                timeSeconds = (float)s.Segundos,
                errors = errores,
            };
        }

        /// <summary>m1_s2 → 2. La plataforma también envía phase= en la URL; esto es el respaldo.</summary>
        public static int FaseDe(string paso)
        {
            if (string.IsNullOrEmpty(paso)) return 1;
            var m = FaseDelPaso.Match(paso);
            return m.Success && int.TryParse(m.Groups[1].Value, out int f) ? f : 1;
        }

        /// <summary>Texto y tono del cierre según la confirmación de la plataforma.</summary>
        public static (string texto, Tono tono) DescribirConfirmacion(HostMessage ack)
        {
            if (ack.type != "phase-ack")
                return ("La plataforma no pudo registrar el resultado. " + (ack.error ?? string.Empty), Tono.Peligro);
            string nivel = ack.tier == "perfect" ? "partida perfecta"
                : ack.tier == "intermediate" ? "aprobada con errores"
                : "no aprobada";
            Tono tono = ack.tier == "failed" ? Tono.Peligro : ack.tier == "intermediate" ? Tono.Tutor : Tono.Exito;
            string texto = ack.pointsAwarded > 0
                ? $"Resultado registrado ({nivel}): +{ack.pointsAwarded} Puntos de Reserva."
                : $"Resultado registrado ({nivel}).";
            return (texto, tono);
        }
    }
}
