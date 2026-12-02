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

    /// <summary>
    /// Module 5 - Minigame 3 (Phase 3): "Desafío Espinal 3D" (M05_MG3_SpineParallax3D)
    ///
    /// Spinal pedicle instrumentation, parallax elimination & Lee (2012) dosimetry:
    ///   1. Longitudinal translation to center vertebra in monitor (eliminate double endplate contour & asymmetric pedicles)
    ///   2. Lateral spinal view (with C7-T1 shoulder traction): turn head 90° away from patient during shot & keep hands out (>20x direct)
    ///   3. Intraoperative CBCT/O-Arm axial slice audit to flag medial canal cortical breach before skin closure
    /// </summary>
    public class M05_MG3_SpineParallax3D : MinigameBase
    {
        private const int PTS_STEP_PASSED = 30;
        private const int PTS_PERFECT_BONUS = 10;

        private float vertebraNormalizedOffset = 0.45f; // Starts near edge of monitor (parallax double contour)
        private bool leadedGlassesEquipped = false;
        private float headTurnAwayDeg = 0f;
        private bool handsOutsidePrimaryBeam = false;
        private bool c7T1ShoulderTractionApplied = false;
        private int totalErrorsInRun = 0;

        public SpineChallengeStep CurrentStep { get; private set; } = SpineChallengeStep.Step1_ParallaxCorrection;
        public float VertebraNormalizedOffset => vertebraNormalizedOffset;
        public float HeadTurnAwayDeg => headTurnAwayDeg;

        public event Action<SpineChallengeStep> OnStepChanged;
        public event Action<bool, string> OnSpineEvaluated;

        protected override void InitializeMinigame()
        {
            ResetFailedAttempts();
            totalErrorsInRun = 0;
            vertebraNormalizedOffset = 0.45f;
            leadedGlassesEquipped = false;
            headTurnAwayDeg = 0f;
            handsOutsidePrimaryBeam = false;
            c7T1ShoulderTractionApplied = false;

            CurrentStep = SpineChallengeStep.Step1_ParallaxCorrection;
            OnStepChanged?.Invoke(CurrentStep);
        }

        // ── Step 1: Parallax Elimination ────────────────────────────────────

        public void TranslateLongitudinalToCenterVertebra(float newNormalizedOffset)
        {
            if (CurrentStep != SpineChallengeStep.Step1_ParallaxCorrection) return;
            vertebraNormalizedOffset = Mathf.Clamp(newNormalizedOffset, -1f, 1f);
            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayMotorMove();
        }

        public void ShootTrueApVertebra()
        {
            if (CurrentStep != SpineChallengeStep.Step1_ParallaxCorrection) return;

            if (!OrthopedicViewEvaluator.IsParallaxCentered(vertebraNormalizedOffset))
            {
                RegisterFailure("SP_PARALLAX_ERROR",
                    "Disparó con la vértebra desplazada al borde de la pantalla (doble contorno de platillos).",
                    "Dra. Nova: ¡Error de paralelaje! La vértebra en el borde muestra doble contorno de platillos y pedículos asimétricos. Céntrala en la pantalla antes de disparar.");
                return;
            }

            ResetFailedAttempts();
            AddScore(PTS_STEP_PASSED);
            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayBeepXRay();
            CurrentStep = SpineChallengeStep.Step2_Lee2012BehavioralSafety;
            OnStepChanged?.Invoke(CurrentStep);
            OnSpineEvaluated?.Invoke(true, "OK: AP verdadera espinal sin paralelaje (platillos nítidos y pedículos simétricos).");
        }

        // ── Step 2: Lee 2012 Lateral Protection & 90° Head Turn ─────────────

        public void ConfigureLateralProtection(bool glassesOn, float headTurnDeg, bool handsClear, bool shoulderTraction)
        {
            leadedGlassesEquipped = glassesOn;
            headTurnAwayDeg = Mathf.Clamp(headTurnDeg, 0f, 90f);
            handsOutsidePrimaryBeam = handsClear;
            c7T1ShoulderTractionApplied = shoulderTraction;
            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayUIClick();
        }

        public void ShootLateralSpine()
        {
            if (CurrentStep != SpineChallengeStep.Step2_Lee2012BehavioralSafety) return;

            if (!leadedGlassesEquipped || headTurnAwayDeg < 85f)
            {
                RegisterFailure("SP_NO_HEAD_TURN_90",
                    "Expuso al cristalino y tiroides sin gafas ni giro cefálico de 90° en disparo lateral espinal.",
                    "Dra. Nova: ¡Protocolo Lee 2012! Equipa gafas plomadas y gira la cabeza 90° en sentido opuesto al paciente al momento del disparo para proteger cristalino y tiroides.");
                return;
            }

            if (!handsOutsidePrimaryBeam)
            {
                RegisterFailure("SP_NO_HEAD_TURN_90",
                    "Mantuvo las manos en el haz lateral espinal (>20x dosis directa).",
                    "Dra. Nova: Retira de inmediato las manos del haz primario lateral espinal (exposición >20x según Lee et al. 2012).");
                return;
            }

            if (!c7T1ShoulderTractionApplied)
            {
                OnSpineEvaluated?.Invoke(false, "Dra. Nova: Aplica tracción caudal de hombros para despejar la unión cervicotorácica C7-T1.");
                return;
            }

            ResetFailedAttempts();
            AddScore(PTS_STEP_PASSED);
            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayBeepXRay();
            CurrentStep = SpineChallengeStep.Step3_OArm3DPedicleAudit;
            OnStepChanged?.Invoke(CurrentStep);
            OnSpineEvaluated?.Invoke(true, "OK: Protección conductual Lee 2012 aplicada en lateral espinal.");
        }

        // ── Step 3: CBCT / O-Arm 3D Pedicle Screw Audit ─────────────────────

        public void SubmitPedicle3DAudit(bool flaggedMedialCanalBreach)
        {
            if (CurrentStep != SpineChallengeStep.Step3_OArm3DPedicleAudit) return;

            if (!flaggedMedialCanalBreach)
            {
                RegisterFailure("SP_PEDICLE_BREACH_MISSED",
                    "Aprobó la instrumentación sin detectar la perforación medial del canal en el corte 3D.",
                    "Dra. Nova: ¡Perforación medial crítica no detectada! Revisa el corte axial 3D del O-Arm/CBCT y marca el tornillo transpedicular que invade el canal medular.");
                return;
            }

            ResetFailedAttempts();
            AddScore(PTS_STEP_PASSED);
            if (totalErrorsInRun == 0) AddScore(PTS_PERFECT_BONUS);

            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayBeepXRay();
            OnSpineEvaluated?.Invoke(true, "OK: Invasión medial del canal detectada en 3D antes del cierre. ¡Curso práctico completado!");
            CompleteMinigame(currentScore >= (config != null ? config.passScorePercent : 70f));
        }

        private void RegisterFailure(string code, string logMessage, string novaFeedback)
        {
            totalErrorsInRun++;
            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayWarningScatter();

            if (failedAttemptsCount >= 2)
            {
                failedAttemptsCount++;
                RecordError(10, code, logMessage);
                TriggerTutorRescue(
                    "RESCATE CLÍNICO - DESAFÍO ESPINAL 3D\n\n" +
                    "- Paso 1: Centra la vértebra en el monitor (±8%) para eliminar el doble contorno por paralelaje.\n" +
                    "- Paso 2 (Lee 2012): Usa gafas plomadas, gira la cabeza 90° opuesto al paciente, retira manos y aplica tracción C7-T1.\n" +
                    "- Paso 3: En corte axial O-Arm/CBCT 3D, marca el tornillo pedicular que perfora la cortical medial.");
                return;
            }

            failedAttemptsCount++;
            RecordError(10, code, logMessage);
            OnSpineEvaluated?.Invoke(false, novaFeedback);
        }
    }
}
