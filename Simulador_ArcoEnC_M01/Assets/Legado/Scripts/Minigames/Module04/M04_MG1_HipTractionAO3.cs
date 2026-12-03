using System;
using UnityEngine;
using CArmSimulator.Core;
using CArmSimulator.Domain;
using CArmSimulator.Audio;

namespace CArmSimulator.Minigames.Module04
{
    public enum HipTractionStep
    {
        Step1_TableAccess45Deg,
        Step2_AxialTranslateralSafety,
        Step3_TipApexDistance
    }

    /// <summary>Caso clínico de la Estación Cadera (lo sortea la plataforma; banco m4_s1.json).</summary>
    [Serializable]
    public class HipTractionCase
    {
        public string id;
        public string title;
        public string context;
        /// <summary>Cadera operada: "derecha" o "izquierda". El equipo se ubica de ese lado (lado del detector).</summary>
        public string side;
        /// <summary>Distancia punta-ápex medida en AP y en lateral (mm). TAD = suma; se acepta si es &lt; 25 mm.</summary>
        public float tadApMm;
        public float tadLatMm;
    }

    /// <summary>
    /// Module 4 - Minigame 1 (Phase 1): "Estación Cadera (AO 3)" (M04_MG1_HipTractionAO3)
    ///
    /// Enclavado cefalomedular en mesa de tracción, 3 casos por partida. En cada caso:
    ///   1. Ingreso del arco entre las piernas a 45° con el tubo bajo la mesa y SSD &gt;= 30 cm.
    ///   2. Axial translateral (~15° del suelo): el equipo pasa al lado del detector, que es el lado de
    ///      la cadera operada (cambia con el caso).
    ///   3. Distancia punta-ápex (Baumgaertner): con las medidas del caso, aceptar si TAD &lt; 25 mm o
    ///      reposicionar la guía si no (riesgo de cut-out).
    /// Puntaje: 10 por paso (3 casos × 3 pasos = 90) + 10 sin errores.
    /// </summary>
    public class M04_MG1_HipTractionAO3 : MinigameBase
    {
        private const int PTS_STEP_PASSED = 10;
        private const int PTS_PERFECT_BONUS = 10;
        public const float TAD_LIMIT_MM = 25f;

        [Serializable] private class CaseList { public HipTractionCase[] cases; }

        private HipTractionCase[] cases = Array.Empty<HipTractionCase>();
        private int caseIndex;
        private float entryAngleDeg = 0f;
        private bool tubeUnderTable = true;
        private float ssdCm = 32f;
        private string teamSide = string.Empty;
        private int totalErrorsInRun = 0;

        public HipTractionStep CurrentStep { get; private set; } = HipTractionStep.Step1_TableAccess45Deg;
        public float EntryAngleDeg => entryAngleDeg;
        public int CaseIndex => caseIndex;
        public int CaseCount => cases.Length;
        public HipTractionCase CurrentCase => caseIndex < cases.Length ? cases[caseIndex] : null;
        public float TipApexDistanceMm => CurrentCase != null ? CurrentCase.tadApMm + CurrentCase.tadLatMm : 0f;

        public event Action<HipTractionStep> OnStepChanged;
        public event Action<bool, string> OnHipActionEvaluated;

        protected override void InitializeMinigame()
        {
            ResetFailedAttempts();
            totalErrorsInRun = 0;
            cases = JsonUtility.FromJson<CaseList>(casesJson ?? "{}")?.cases ?? Array.Empty<HipTractionCase>();
            if (cases.Length == 0)
            {
                // Sin casos no hay partida (el HUD no arranca la fase sin ellos); esto solo evita nulos
                cases = new[] { new HipTractionCase { id = "sin_caso", title = "Caso de práctica", context = "", side = "derecha", tadApMm = 10f, tadLatMm = 10f } };
            }
            StartCase(0);
        }

        private void StartCase(int index)
        {
            caseIndex = index;
            currentCaseId = CurrentCase.id;
            ResetFailedAttempts();
            entryAngleDeg = 0f;
            tubeUnderTable = true;
            ssdCm = 32f;
            teamSide = string.Empty;
            CurrentStep = HipTractionStep.Step1_TableAccess45Deg;
            OnStepChanged?.Invoke(CurrentStep);
        }

        // ── Paso 1: ingreso a 45° entre los postes de tracción ──────────────

        public void SetTableEntryGeometry(float angleDegrees, bool isTubeUnderTable, float ssdDistanceCm)
        {
            entryAngleDeg = angleDegrees;
            tubeUnderTable = isTubeUnderTable;
            ssdCm = ssdDistanceCm;
            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayMotorMove();
        }

        public void ConfirmTableAccess()
        {
            if (CurrentStep != HipTractionStep.Step1_TableAccess45Deg) return;

            if (!OrthopedicViewEvaluator.IsHipTractionEntryValid(entryAngleDeg, tubeUnderTable))
            {
                RegisterFailure("HT_TABLE_POST_COLLISION",
                    "Ingresó el arco con ángulo incorrecto chocando con los postes de tracción.",
                    "Dra. Nova: ¡Colisión con el poste de tracción! Ingresa el Arco en C a 45° entre las piernas con el tubo debajo de la mesa.");
                return;
            }

            if (!ConsoleBrandModel.IsSsdCompliant(ssdCm, isMiniCArm: false))
            {
                OnHipActionEvaluated?.Invoke(false, "Dra. Nova: Acerca el detector al muslo respetando siempre SSD >=30 cm respecto al tubo emisor.");
                return;
            }

            PassStep(HipTractionStep.Step2_AxialTranslateralSafety, "OK: Acceso a 45° entre piernas en mesa de tracción sin colisiones.");
        }

        // ── Paso 2: axial translateral con el equipo del lado del detector ──

        /// <summary>Lado del paciente donde se ubica el equipo: "derecha" o "izquierda".</summary>
        public void SetTeamSide(string side)
        {
            teamSide = side ?? string.Empty;
            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayUIClick();
        }

        public void ShootAxialTranslateral(float floorElevationDeg)
        {
            if (CurrentStep != HipTractionStep.Step2_AxialTranslateralSafety) return;

            if (string.IsNullOrEmpty(teamSide))
            {
                OnHipActionEvaluated?.Invoke(false, "Dra. Nova: Indica de qué lado del paciente se ubica el equipo antes de disparar.");
                return;
            }

            if (!string.Equals(teamSide, CurrentCase.side, StringComparison.OrdinalIgnoreCase))
            {
                RegisterFailure("HT_TRANSLATERAL_TUBE_SIDE",
                    $"Ubicó al equipo del lado {teamSide}, del lado del tubo, con la cadera {CurrentCase.side} operada.",
                    "Dra. Nova: ¡Alerta en axial translateral! El detector queda del lado de la cadera operada y el tubo del lado contrario: el equipo va del lado del detector.");
                return;
            }

            if (floorElevationDeg < 10f || floorElevationDeg > 22f)
            {
                OnHipActionEvaluated?.Invoke(false, "Dra. Nova: Ajusta el arco aproximadamente a 15° respecto al suelo para despejar el cuello femoral en axial translateral.");
                return;
            }

            PassStep(HipTractionStep.Step3_TipApexDistance, "OK: Proyección axial translateral segura con el equipo del lado del detector.");
        }

        // ── Paso 3: distancia punta-ápex (Baumgaertner) ─────────────────────

        /// <summary>accept = aceptar la posición del tornillo; false = reposicionar la guía.</summary>
        public void DecideTipApexDistance(bool accept)
        {
            if (CurrentStep != HipTractionStep.Step3_TipApexDistance) return;

            float tad = TipApexDistanceMm;
            bool safe = tad < TAD_LIMIT_MM;
            if (accept && !safe)
            {
                RegisterFailure("HT_CUTOUT_RISK",
                    $"Aceptó un tornillo cefálico con TAD de {tad:F0} mm (límite 25 mm): alto riesgo de cut-out.",
                    $"Dra. Nova: ¡Riesgo de cut-out! La TAD es {CurrentCase.tadApMm:F0} + {CurrentCase.tadLatMm:F0} = {tad:F0} mm, por encima de 25 mm. Reposiciona la guía hacia centro-centro.");
                return;
            }
            if (!accept && safe)
            {
                RegisterFailure("HT_UNNECESSARY_REPOSITION",
                    $"Reposicionó una guía con TAD de {tad:F0} mm, dentro del límite: más tiempo de radiación sin beneficio.",
                    $"Dra. Nova: La TAD es {CurrentCase.tadApMm:F0} + {CurrentCase.tadLatMm:F0} = {tad:F0} mm, menor de 25 mm. La posición es segura: reposicionar solo suma radiación y tiempo.");
                return;
            }

            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayBeepXRay();
            ResetFailedAttempts();
            AddScore(PTS_STEP_PASSED);
            OnHipActionEvaluated?.Invoke(true, accept
                ? $"OK: TAD de {tad:F0} mm (< 25 mm). Tornillo cefálico aceptado."
                : $"OK: TAD de {tad:F0} mm (>= 25 mm). Guía reposicionada hacia centro-centro antes de fijar.");

            if (caseIndex + 1 < cases.Length)
            {
                StartCase(caseIndex + 1);
                return;
            }
            if (totalErrorsInRun == 0) AddScore(PTS_PERFECT_BONUS);
            CompleteMinigame(currentScore >= (config != null ? config.passScorePercent : 70f));
        }

        private void PassStep(HipTractionStep next, string message)
        {
            ResetFailedAttempts();
            AddScore(PTS_STEP_PASSED);
            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayBeepXRay();
            CurrentStep = next;
            OnStepChanged?.Invoke(CurrentStep);
            OnHipActionEvaluated?.Invoke(true, message);
        }

        private void RegisterFailure(string code, string logMessage, string novaFeedback)
        {
            totalErrorsInRun++;
            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayWarningScatter();

            // Modo tutor al tercer error (decisión del 2026-12-02)
            if (failedAttemptsCount >= 2)
            {
                failedAttemptsCount++;
                RecordError(10, code, logMessage);
                TriggerTutorRescue(
                    "RESCATE CLÍNICO - ESTACIÓN CADERA (AO 3)\n\n" +
                    "- Paso 1: Ingresa a 45° entre las piernas, tubo abajo y SSD >=30 cm.\n" +
                    "- Paso 2: En axial translateral (~15° del suelo), el equipo va del lado de la cadera operada (lado del detector).\n" +
                    "- Paso 3: Suma la distancia punta-ápex en AP y lateral. Menos de 25 mm: aceptar. 25 mm o más: reposicionar hacia centro-centro.");
                return;
            }

            failedAttemptsCount++;
            RecordError(10, code, logMessage);
            OnHipActionEvaluated?.Invoke(false, novaFeedback);
        }
    }
}
