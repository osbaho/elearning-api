using System;
using UnityEngine;
using CArmSimulator.Core;
using CArmSimulator.Domain;
using CArmSimulator.Audio;

namespace CArmSimulator.Minigames.Module05
{
    public enum SpineChallengeStep
    {
        Step1_ParallaxCorrection,
        Step2_Lee2012BehavioralSafety,
        Step3_OArm3DPedicleAudit
    }

    /// <summary>Caso clínico del Desafío Espinal 3D (lo sortea la plataforma; banco m5_s3.json).</summary>
    [Serializable]
    public class SpineClinicalCase
    {
        public string id;
        public string title;
        public string context;
        /// <summary>Posición inicial de la vértebra en el monitor (-1 a 1; el signo indica hacia dónde trasladar).</summary>
        public float initialVertebraOffset;
        /// <summary>Nivel cervicotorácico (C7-T1): la lateral necesita tracción caudal de hombros; en lumbar no se aplica.</summary>
        public bool cervicothoracic;
        /// <summary>Lo que muestra el corte axial 3D del O-Arm / CBCT.</summary>
        public string axialFinding;
        /// <summary>"medial" (invade el canal: revisar), "lateral" (menor de 2 mm: aceptable) o "ninguna".</summary>
        public string breach;
    }

    /// <summary>
    /// Module 5 - Minigame 3 (Phase 3): "Desafío Espinal 3D" (M05_MG3_SpineParallax3D)
    ///
    /// 3 casos por partida. En cada caso:
    ///   1. Paralelaje: centrar la vértebra en el monitor desde la posición del caso (±0,08).
    ///   2. Lateral espinal (Lee 2012): gafas plomadas, giro cefálico 90°, manos fuera del haz y, solo en el
    ///      nivel cervicotorácico, tracción caudal de hombros (en lumbar no aporta y tracciona el plexo braquial).
    ///   3. Corte axial 3D: revisar el tornillo que invade el canal (perforación medial); una lateral menor de
    ///      2 mm o ninguna perforación se aprueban.
    /// Puntaje: 10 por paso (3 casos × 3 pasos = 90) + 10 sin errores.
    /// </summary>
    public class M05_MG3_SpineParallax3D : MinigameBase
    {
        private const int PTS_STEP_PASSED = 10;
        private const int PTS_PERFECT_BONUS = 10;

        [Serializable] private class CaseList { public SpineClinicalCase[] cases; }

        private SpineClinicalCase[] cases = Array.Empty<SpineClinicalCase>();
        private int caseIndex;
        private float vertebraNormalizedOffset = 0.45f;
        private bool leadedGlassesEquipped = false;
        private float headTurnAwayDeg = 0f;
        private bool handsOutsidePrimaryBeam = false;
        private bool c7T1ShoulderTractionApplied = false;
        private int totalErrorsInRun = 0;

        public SpineChallengeStep CurrentStep { get; private set; } = SpineChallengeStep.Step1_ParallaxCorrection;
        public float VertebraNormalizedOffset => vertebraNormalizedOffset;
        public float HeadTurnAwayDeg => headTurnAwayDeg;
        public int CaseIndex => caseIndex;
        public int CaseCount => cases.Length;
        public SpineClinicalCase CurrentCase => caseIndex < cases.Length ? cases[caseIndex] : null;

        public event Action<SpineChallengeStep> OnStepChanged;
        public event Action<bool, string> OnSpineEvaluated;

        protected override void InitializeMinigame()
        {
            ResetFailedAttempts();
            totalErrorsInRun = 0;
            cases = JsonUtility.FromJson<CaseList>(casesJson ?? "{}")?.cases ?? Array.Empty<SpineClinicalCase>();
            if (cases.Length == 0)
            {
                cases = new[] { new SpineClinicalCase { id = "sin_caso", title = "Caso de práctica", context = "", initialVertebraOffset = 0.45f, cervicothoracic = true, axialFinding = "El tornillo izquierdo invade el canal.", breach = "medial" } };
            }
            StartCase(0);
        }

        private void StartCase(int index)
        {
            caseIndex = index;
            currentCaseId = CurrentCase.id;
            ResetFailedAttempts();
            vertebraNormalizedOffset = Mathf.Clamp(CurrentCase.initialVertebraOffset, -1f, 1f);
            leadedGlassesEquipped = false;
            headTurnAwayDeg = 0f;
            handsOutsidePrimaryBeam = false;
            c7T1ShoulderTractionApplied = false;
            CurrentStep = SpineChallengeStep.Step1_ParallaxCorrection;
            OnStepChanged?.Invoke(CurrentStep);
        }

        // ── Paso 1: paralelaje ──────────────────────────────────────────────

        public void TranslateLongitudinalToCenterVertebra(float newNormalizedOffset)
        {
            if (CurrentStep != SpineChallengeStep.Step1_ParallaxCorrection) return;
            vertebraNormalizedOffset = Mathf.Clamp(newNormalizedOffset, -1f, 1f);
        }

        public void ShootTrueApVertebra()
        {
            if (CurrentStep != SpineChallengeStep.Step1_ParallaxCorrection) return;
            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayBeepXRay();
            if (!OrthopedicViewEvaluator.IsParallaxCentered(vertebraNormalizedOffset))
            {
                RegisterFailure("SP_PARALLAX_ERROR",
                    "Disparó con la vértebra desplazada al borde de la pantalla (doble contorno de platillos).",
                    "Dra. Nova: ¡Error de paralelaje! La vértebra en el borde muestra doble contorno de platillos y pedículos asimétricos. Céntrala en la pantalla antes de disparar.");
                return;
            }
            PassStep(SpineChallengeStep.Step2_Lee2012BehavioralSafety, "OK: AP verdadera sin paralelaje (platillos nítidos y pedículos simétricos).");
        }

        // ── Paso 2: protección conductual (Lee 2012) ───────────────────────

        public void ConfigureLateralProtection(bool glassesOn, float headTurnDeg, bool handsClear, bool shoulderTraction)
        {
            leadedGlassesEquipped = glassesOn;
            headTurnAwayDeg = Mathf.Clamp(headTurnDeg, 0f, 90f);
            handsOutsidePrimaryBeam = handsClear;
            c7T1ShoulderTractionApplied = shoulderTraction;
        }

        public void ShootLateralSpine()
        {
            if (CurrentStep != SpineChallengeStep.Step2_Lee2012BehavioralSafety) return;
            if (!leadedGlassesEquipped || headTurnAwayDeg < 85f)
            {
                RegisterFailure("SP_NO_HEAD_TURN_90",
                    "Expuso al cristalino y tiroides sin gafas ni giro cefálico de 90° en el disparo lateral.",
                    "Dra. Nova: ¡Protocolo Lee 2012! Gafas plomadas y giro de la cabeza 90° en sentido opuesto al paciente al momento del disparo.");
                return;
            }
            if (!handsOutsidePrimaryBeam)
            {
                RegisterFailure("SP_HANDS_IN_BEAM",
                    "Mantuvo las manos en el haz lateral espinal (>20x dosis directa).",
                    "Dra. Nova: Retira de inmediato las manos del haz primario lateral (exposición >20x según Lee et al. 2012).");
                return;
            }
            bool needsTraction = CurrentCase.cervicothoracic;
            if (needsTraction && !c7T1ShoulderTractionApplied)
            {
                RegisterFailure("SP_C7T1_NOT_CLEARED",
                    "Disparó la lateral cervicotorácica sin tracción de hombros: los hombros tapan C7-T1.",
                    "Dra. Nova: En el nivel cervicotorácico los hombros tapan C7-T1. Aplica tracción caudal de hombros antes de disparar.");
                return;
            }
            if (!needsTraction && c7T1ShoulderTractionApplied)
            {
                RegisterFailure("SP_UNNEEDED_TRACTION",
                    "Aplicó tracción de hombros en una lateral lumbar.",
                    "Dra. Nova: En lumbar los hombros no tapan el nivel: la tracción no aporta y tracciona el plexo braquial. Retírala.");
                return;
            }
            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayBeepXRay();
            PassStep(SpineChallengeStep.Step3_OArm3DPedicleAudit, "OK: Protección conductual Lee 2012 aplicada en la lateral.");
        }

        // ── Paso 3: auditoría del corte axial 3D ───────────────────────────

        /// <summary>revise = revisar el tornillo antes de cerrar; false = aprobar la instrumentación.</summary>
        public void SubmitPedicle3DAudit(bool revise)
        {
            if (CurrentStep != SpineChallengeStep.Step3_OArm3DPedicleAudit) return;
            bool medial = string.Equals(CurrentCase.breach, "medial", StringComparison.OrdinalIgnoreCase);
            if (revise != medial)
            {
                if (medial)
                    RegisterFailure("SP_PEDICLE_BREACH_MISSED",
                        "Aprobó la instrumentación con una perforación medial del canal en el corte 3D.",
                        "Dra. Nova: ¡Perforación medial crítica! El corte axial muestra un tornillo dentro del canal medular: revísalo antes de cerrar.");
                else
                    RegisterFailure("SP_UNNEEDED_REVISION",
                        "Revisó un tornillo sin perforación medial (lateral menor de 2 mm o intrapedicular).",
                        "Dra. Nova: Ningún tornillo invade el canal. Una perforación lateral menor de 2 mm se acepta: revisar alarga la cirugía y la radiación.");
                return;
            }

            ResetFailedAttempts();
            AddScore(PTS_STEP_PASSED);
            OnSpineEvaluated?.Invoke(true, medial
                ? "OK: Perforación medial detectada en 3D y revisada antes del cierre."
                : "OK: Sin invasión del canal. Instrumentación aprobada.");

            if (caseIndex + 1 < cases.Length)
            {
                StartCase(caseIndex + 1);
                return;
            }
            if (totalErrorsInRun == 0) AddScore(PTS_PERFECT_BONUS);
            CompleteMinigame(currentScore >= (config != null ? config.passScorePercent : 70f));
        }

        private void PassStep(SpineChallengeStep next, string message)
        {
            ResetFailedAttempts();
            AddScore(PTS_STEP_PASSED);
            CurrentStep = next;
            OnStepChanged?.Invoke(CurrentStep);
            OnSpineEvaluated?.Invoke(true, message);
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
                    "RESCATE CLÍNICO - DESAFÍO ESPINAL 3D\n\n" +
                    "- Paso 1: Centra la vértebra en el monitor (±0,08) para eliminar el doble contorno.\n" +
                    "- Paso 2 (Lee 2012): Gafas, giro de cabeza 90°, manos fuera del haz; tracción de hombros solo en C7-T1.\n" +
                    "- Paso 3: En el corte axial 3D revisa solo el tornillo que invade el canal (perforación medial).");
                return;
            }

            failedAttemptsCount++;
            RecordError(10, code, logMessage);
            OnSpineEvaluated?.Invoke(false, novaFeedback);
        }
    }
}
