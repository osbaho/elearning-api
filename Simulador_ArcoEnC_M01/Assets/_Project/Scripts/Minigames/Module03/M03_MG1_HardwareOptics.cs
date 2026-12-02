using System;
using UnityEngine;
using CArmSimulator.Core;
using CArmSimulator.Audio;

namespace CArmSimulator.Minigames.Module03
{
    public enum OpticsPhase
    {
        Phase1_ReceptorDiagnosis,
        Phase2_CollimationAndLih,
        Phase3_NonIsocentricCompensation
    }

    public enum ReceptorType
    {
        ImageIntensifier_II,
        FlatPanelDetector_FPD
    }

    /// <summary>
    /// Module 3 - Minigame 1 (Phase 1): "Arquitecto del Haz" (M03_MG1_HardwareOptics)
    ///
    /// Optical & receptor lab across 3 phases:
    ///   1. Identify FPD (0% distortion, square FOV) vs legacy II (pincushion / S-distortion)
    ///   2. Iris collimation over fracture + Last Image Hold (LIH) measurement without re-exposing
    ///   3. Non-isocentric C-arm height compensation after 90° lateral rotation
    /// </summary>
    public class M03_MG1_HardwareOptics : MinigameBase
    {
        private const int PTS_PHASE_PASSED = 30;
        private const int PTS_PERFECT_BONUS = 10;

        private float irisCollimation = 1.0f; // 1.0 = fully open, <= 0.45 = properly collimated
        private bool hasFrozenLih = false;
        private float lihFrozenTimeSeconds = 0f;
        private bool isLiveFluoroHeld = false;
        private float liveFluoroHoldSeconds = 0f;
        private float tableOrArcHeightOffsetCm = 12f; // Non-isocentric vertical drift after 90° rotation
        private int totalErrorsInRun = 0;

        public OpticsPhase CurrentPhase { get; private set; } = OpticsPhase.Phase1_ReceptorDiagnosis;
        public float IrisCollimation => irisCollimation;
        public bool HasFrozenLih => hasFrozenLih;
        public float TableOrArcHeightOffsetCm => tableOrArcHeightOffsetCm;

        public event Action<OpticsPhase> OnPhaseChanged;
        public event Action<bool, string> OnOpticsEvaluated;

        protected override void InitializeMinigame()
        {
            ResetFailedAttempts();
            totalErrorsInRun = 0;
            irisCollimation = 1.0f;
            hasFrozenLih = false;
            lihFrozenTimeSeconds = 0f;
            isLiveFluoroHeld = false;
            liveFluoroHoldSeconds = 0f;
            tableOrArcHeightOffsetCm = 12f;

            CurrentPhase = OpticsPhase.Phase1_ReceptorDiagnosis;
            OnPhaseChanged?.Invoke(CurrentPhase);
        }

        protected override void Update()
        {
            base.Update();
            if (!isActive || isCompleted || isPaused || isTimerFrozenByTutor) return;

            if (CurrentPhase == OpticsPhase.Phase2_CollimationAndLih && isLiveFluoroHeld)
            {
                liveFluoroHoldSeconds += Time.deltaTime;
                if (liveFluoroHoldSeconds > 3.5f)
                {
                    isLiveFluoroHeld = false;
                    liveFluoroHoldSeconds = 0f;
                    RegisterFailure("HO_UNNECESSARY_LIVE_FLUORO",
                        "Mantuvo exposición activa en lugar de planificar sobre la pantalla LIH.",
                        "Dra. Nova: ¡No mantengas el pedal pisado para medir! Usa Last Image Hold (LIH) en el monitor derecho para planificar sin radiación.");
                }
            }
        }

        // ── Phase 1: II vs FPD Receptor Identification ──────────────────────

        public void SubmitReceptorComparison(ReceptorType chosenForZeroDistortionSquareFov)
        {
            if (CurrentPhase != OpticsPhase.Phase1_ReceptorDiagnosis) return;

            if (chosenForZeroDistortionSquareFov != ReceptorType.FlatPanelDetector_FPD)
            {
                RegisterFailure("HO_RECEPTOR_MISMATCH",
                    "Confundió las características geométricas o dosimétricas de II y FPD.",
                    "Dra. Nova: La imagen con distorsión en corsé (pincushion) o en S pertenece al Intensificador de Imagen (II) antiguo. El Detector Plano Digital (FPD) ofrece campo cuadrado y 0% distorsión.");
                return;
            }

            ResetFailedAttempts();
            AddScore(PTS_PHASE_PASSED);
            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayBeepXRay();
            CurrentPhase = OpticsPhase.Phase2_CollimationAndLih;
            OnPhaseChanged?.Invoke(CurrentPhase);
            OnOpticsEvaluated?.Invoke(true, "OK: Receptor FPD identificado correctamente (0% distorsión, campo cuadrado).");
        }

        // ── Phase 2: Collimation + Last Image Hold (LIH) ────────────────────

        public void SetIrisCollimation(float opennessNormalized)
        {
            irisCollimation = Mathf.Clamp(opennessNormalized, 0.15f, 1.0f);
            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayUIClick();
        }

        public void SetLiveFluoroPedal(bool held)
        {
            if (CurrentPhase != OpticsPhase.Phase2_CollimationAndLih) return;

            if (held)
            {
                if (irisCollimation > 0.45f)
                {
                    RegisterFailure("HO_UNCOLLIMATED_SHOT",
                        "Disparó con las láminas del colimador abiertas en exceso reduciendo el contraste óseo.",
                        "Dra. Nova: Cierra primero el colimador iris sobre la fractura (<=45% de apertura) para eliminar dispersión y ganar nitidez.");
                    return;
                }

                isLiveFluoroHeld = true;
                liveFluoroHoldSeconds = 0f;
                if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayBeepXRay();
            }
            else if (isLiveFluoroHeld)
            {
                isLiveFluoroHeld = false;
                hasFrozenLih = true;
                lihFrozenTimeSeconds = elapsedTime;
            }
        }

        public void MeasureReductionOnLihScreen()
        {
            if (CurrentPhase != OpticsPhase.Phase2_CollimationAndLih) return;

            if (isLiveFluoroHeld)
            {
                isLiveFluoroHeld = false;
                RegisterFailure("HO_UNNECESSARY_LIVE_FLUORO",
                    "Mantuvo exposición activa en lugar de planificar sobre la pantalla LIH.",
                    "Dra. Nova: Suelta el pedal y mide sobre la imagen congelada (LIH) en el monitor derecho.");
                return;
            }

            if (!hasFrozenLih)
            {
                OnOpticsEvaluated?.Invoke(false, "Dra. Nova: Colima el haz y realiza un pulso corto para congelar la imagen en LIH antes de medir.");
                return;
            }

            ResetFailedAttempts();
            AddScore(PTS_PHASE_PASSED);
            CurrentPhase = OpticsPhase.Phase3_NonIsocentricCompensation;
            OnPhaseChanged?.Invoke(CurrentPhase);
            OnOpticsEvaluated?.Invoke(true, "OK: Colimación y medición sobre LIH completadas sin radiación innecesaria.");
        }

        // ── Phase 3: Non-Isocentric Height Compensation ─────────────────────

        public void AdjustVerticalHeightCm(float deltaCm)
        {
            if (CurrentPhase != OpticsPhase.Phase3_NonIsocentricCompensation) return;
            tableOrArcHeightOffsetCm = Mathf.Clamp(tableOrArcHeightOffsetCm + deltaCm, -20f, 20f);
            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayMotorMove();
        }

        public void ShootLateralAfter90Rotation()
        {
            if (CurrentPhase != OpticsPhase.Phase3_NonIsocentricCompensation) return;

            if (Mathf.Abs(tableOrArcHeightOffsetCm) > 2.0f)
            {
                RegisterFailure("HO_ISOCENTER_HEIGHT_LOST",
                    "Rotó a lateral en equipo no isocéntrico sin compensar altura.",
                    "Dra. Nova: En un arco no isocéntrico, al pasar a lateral la estructura cae del eje vertical. Compensa la altura hasta centrar el hueso (±2 cm) antes de disparar.");
                return;
            }

            ResetFailedAttempts();
            AddScore(PTS_PHASE_PASSED);
            if (totalErrorsInRun == 0) AddScore(PTS_PERFECT_BONUS);

            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayBeepXRay();
            OnOpticsEvaluated?.Invoke(true, "OK: Altura compensada en arco no isocéntrico. ¡Arquitecto del Haz completado!");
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
                    "RESCATE CLÍNICO - ARQUITECTO DEL HAZ\n\n" +
                    "- Fase 1: El FPD tiene campo cuadrado y 0% distorsión geométrica (sin corsé/S).\n" +
                    "- Fase 2: Colima (<=45% apertura), da un pulso corto y mide sobre la pantalla LIH con el pedal suelto.\n" +
                    "- Fase 3: En arco no isocéntrico, compensa la altura vertical hasta ±2 cm antes de disparar en lateral.");
                return;
            }

            failedAttemptsCount++;
            RecordError(10, code, logMessage);
            OnOpticsEvaluated?.Invoke(false, novaFeedback);
        }
    }
}
