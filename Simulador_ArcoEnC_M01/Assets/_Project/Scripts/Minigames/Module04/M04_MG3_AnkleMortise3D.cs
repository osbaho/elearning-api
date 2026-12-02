using System;
using UnityEngine;
using CArmSimulator.Core;
using CArmSimulator.Domain;
using CArmSimulator.Audio;

namespace CArmSimulator.Minigames.Module04
{
    public enum AnkleMortiseStep
    {
        Step1_MortiseRotation,
        Step2_Cbct3DSweep,
        Step3_MprIntraArticularScrew
    }

    /// <summary>
    /// Module 4 - Minigame 3 (Phase 3): "Mortaja y Barrido 3D" (M04_MG3_AnkleMortise3D)
    ///
    /// Ankle osteosynthesis, syndesmosis (AO Station 4), and pilon/calcaneus 3D CBCT control:
    ///   1. Laser center between malleoli + 15°-20° internal rotation for true mortise view (detect hidden diastasis)
    ///   2. Initiate 180°-200° CBCT 3D rotational scan after verifying obstacle clearance
    ///   3. Inspect axial/coronal MPR slices to flag and remove screw penetrating the subtalar joint
    /// </summary>
    public class M04_MG3_AnkleMortise3D : MinigameBase
    {
        private const int PTS_STEP_PASSED = 30;
        private const int PTS_PERFECT_BONUS = 10;

        private bool laserCenteredMalleoli = false;
        private float ankleInternalRotationDeg = 0f;
        private bool obstaclesClearedFor3D = false;
        private bool cbctScanCompleted = false;
        private int totalErrorsInRun = 0;

        public AnkleMortiseStep CurrentStep { get; private set; } = AnkleMortiseStep.Step1_MortiseRotation;
        public float AnkleInternalRotationDeg => ankleInternalRotationDeg;

        public event Action<AnkleMortiseStep> OnStepChanged;
        public event Action<bool, string> OnAnkleEvaluated;

        protected override void InitializeMinigame()
        {
            ResetFailedAttempts();
            totalErrorsInRun = 0;
            laserCenteredMalleoli = false;
            ankleInternalRotationDeg = 0f;
            obstaclesClearedFor3D = false;
            cbctScanCompleted = false;

            CurrentStep = AnkleMortiseStep.Step1_MortiseRotation;
            OnStepChanged?.Invoke(CurrentStep);
        }

        // ── Step 1: Laser Centering & 15°-20° Mortise View ──────────────────

        public void CenterLaserBetweenMalleoli()
        {
            laserCenteredMalleoli = true;
            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayUIClick();
        }

        public void SetAnkleInternalRotation(float degrees)
        {
            ankleInternalRotationDeg = Mathf.Clamp(degrees, 0f, 40f);
            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayUIClick();
        }

        public void EvaluateSyndesmosisMortise()
        {
            if (CurrentStep != AnkleMortiseStep.Step1_MortiseRotation) return;

            if (!laserCenteredMalleoli)
            {
                OnAnkleEvaluated?.Invoke(false, "Dra. Nova: Centra primero el haz con la cruz láser entre ambos maléolos.");
                return;
            }

            if (!OrthopedicViewEvaluator.IsAnkleMortiseAngleValid(ankleInternalRotationDeg))
            {
                RegisterFailure("AM_INVALID_MORTISE_ANGLE",
                    "Evaluó la sindesmosis con AP pura (0°) o rotación fuera del rango 15°-20°.",
                    $"Dra. Nova: Rotación inválida ({ankleInternalRotationDeg:F0}°). La proyección de mortaja exige rotación interna exacta de 15° a 20° para abrir el espacio claro sindesmótico.");
                return;
            }

            ResetFailedAttempts();
            AddScore(PTS_STEP_PASSED);
            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayBeepXRay();
            CurrentStep = AnkleMortiseStep.Step2_Cbct3DSweep;
            OnStepChanged?.Invoke(CurrentStep);
            OnAnkleEvaluated?.Invoke(true, "OK: Proyección de mortaja (15°-20°) obtenida y diástasis sindesmótica detectada.");
        }

        // ── Step 2: CBCT 3D Rotational Sweep (180°-200°) ────────────────────

        public void Verify3DObstacleClearance(bool cleared)
        {
            obstaclesClearedFor3D = cleared;
            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayUIClick();
        }

        public void RunCbct3DSweep(bool trust2DOnlyInstead)
        {
            if (CurrentStep != AnkleMortiseStep.Step2_Cbct3DSweep) return;

            if (trust2DOnlyInstead)
            {
                RegisterFailure("AM_MISSED_3D_SCREW",
                    "Confiaba en 2D o no señaló el tornillo intraarticular en el volumen CBCT.",
                    "Dra. Nova: En fracturas articulares de calcáneo o pilón tibial, el 2D oculta invasiones articulares. Ejecuta el barrido CBCT 3D.");
                return;
            }

            if (!obstaclesClearedFor3D)
            {
                OnAnkleEvaluated?.Invoke(false, "Dra. Nova: Verifica el despeje de obstáculos alrededor de la mesa antes de iniciar el giro 3D (180°-200°).");
                return;
            }

            cbctScanCompleted = true;
            ResetFailedAttempts();
            AddScore(PTS_STEP_PASSED);
            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayMotorMove();
            CurrentStep = AnkleMortiseStep.Step3_MprIntraArticularScrew;
            OnStepChanged?.Invoke(CurrentStep);
            OnAnkleEvaluated?.Invoke(true, "OK: Barrido CBCT 3D (180°-200°) completado. Revisa los cortes MPR.");
        }

        // ── Step 3: MPR Slice Audit (Subtalar Intra-Articular Screw) ────────

        public void SubmitMprScrewAudit(bool flaggedSubtalarIntraArticularScrew)
        {
            if (CurrentStep != AnkleMortiseStep.Step3_MprIntraArticularScrew || !cbctScanCompleted) return;

            if (!flaggedSubtalarIntraArticularScrew)
            {
                RegisterFailure("AM_MISSED_3D_SCREW",
                    "Confiaba en 2D o no señaló el tornillo intraarticular en el volumen CBCT.",
                    "Dra. Nova: ¡Invasión articular pasada por alto! Revisa los cortes axiales/coronales MPR y retira el tornillo que perfora la articulación subastragalina.");
                return;
            }

            ResetFailedAttempts();
            AddScore(PTS_STEP_PASSED);
            if (totalErrorsInRun == 0) AddScore(PTS_PERFECT_BONUS);

            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayBeepXRay();
            OnAnkleEvaluated?.Invoke(true, "OK: Tornillo subastragalino intraarticular retirado antes de cerrar piel.");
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
                    "RESCATE CLÍNICO - MORTAJA Y BARRIDO 3D\n\n" +
                    "- Paso 1: Centra el láser entre maléolos y rota el tobillo 15°-20° internos.\n" +
                    "- Paso 2: Verifica despeje de obstáculos e inicia el barrido CBCT 3D (180°-200°).\n" +
                    "- Paso 3: Señala y retira el tornillo que perfora la articulación subastragalina en los cortes MPR.");
                return;
            }

            failedAttemptsCount++;
            RecordError(10, code, logMessage);
            OnAnkleEvaluated?.Invoke(false, novaFeedback);
        }
    }
}
