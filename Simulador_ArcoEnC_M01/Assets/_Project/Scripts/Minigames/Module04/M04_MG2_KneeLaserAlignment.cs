using System;
using UnityEngine;
using CArmSimulator.Core;
using CArmSimulator.Audio;

namespace CArmSimulator.Minigames.Module04
{
    public enum KneeLaserPhase
    {
        Phase1_SelectiveLaserDecision,
        Phase2_CondylarSuperposition,
        Phase3_Orthogonal90Validation
    }

    /// <summary>
    /// Module 4 - Minigame 2 (Phase 2): "Ortogonalidad y Láser" (M04_MG2_KneeLaserAlignment)
    ///
    /// Selective laser aiming (Shuler 2013) & true condylar lateral in knee/femoral shaft:
    ///   1. Use laser cross without irradiating on knee patella/condyles, and REJECT relying solely on laser in high-BMI hip
    ///   2. Correct oblique knee lateral by rotating patient's limb instead of moving the entire C-arm
    ///   3. Discover hidden displacement in 90° lateral view and correct reduction in <= 4 shots
    /// </summary>
    public class M04_MG2_KneeLaserAlignment : MinigameBase
    {
        private const int PTS_PHASE_PASSED = 30;
        private const int PTS_PERFECT_BONUS = 10;
        private const int MAX_ORTHOGONAL_SHOTS = 4;

        private bool kneeLaserCentered = false;
        private bool obeseHipAnatomicalLandmarksUsed = false;
        private float condylarRotationErrorDeg = 12f;
        private bool lateralViewChecked = false;
        private bool reductionCorrected = false;
        private int orthogonalShotsUsed = 0;
        private int totalErrorsInRun = 0;

        public KneeLaserPhase CurrentPhase { get; private set; } = KneeLaserPhase.Phase1_SelectiveLaserDecision;
        public bool KneeLaserCentered => kneeLaserCentered;
        public bool ObeseHipAnatomicalLandmarksUsed => obeseHipAnatomicalLandmarksUsed;
        public float CondylarRotationErrorDeg => condylarRotationErrorDeg;
        public bool LateralViewChecked => lateralViewChecked;
        public bool ReductionCorrected => reductionCorrected;
        public int OrthogonalShotsUsed => orthogonalShotsUsed;

        public event Action<KneeLaserPhase> OnPhaseChanged;
        public event Action<bool, string> OnKneeEvaluated;

        protected override void InitializeMinigame()
        {
            ResetFailedAttempts();
            totalErrorsInRun = 0;
            kneeLaserCentered = false;
            obeseHipAnatomicalLandmarksUsed = false;
            condylarRotationErrorDeg = 12f;
            lateralViewChecked = false;
            reductionCorrected = false;
            orthogonalShotsUsed = 0;

            CurrentPhase = KneeLaserPhase.Phase1_SelectiveLaserDecision;
            OnPhaseChanged?.Invoke(CurrentPhase);
        }

        // ── Phase 1: Selective Laser Use (Shuler 2013) ──────────────────────

        public void AimKneeWithLaser(bool laserOn)
        {
            if (CurrentPhase != KneeLaserPhase.Phase1_SelectiveLaserDecision) return;

            if (!laserOn)
            {
                RegisterFailure("KL_BLIND_SHOT_NO_LASER",
                    "Disparó tanteando en rodilla sin aprovechar el centrado con puntería láser.",
                    "Dra. Nova: En rodilla (tejido superficial), enciende la cruz láser sobre rótula/cóndilos para centrar antes de irradiar.");
                return;
            }

            kneeLaserCentered = true;
            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayBeepXRay();
        }

        public void EvaluateObeseHipCase(bool reliedOnlyOnExternalLaser)
        {
            if (CurrentPhase != KneeLaserPhase.Phase1_SelectiveLaserDecision) return;

            if (!kneeLaserCentered)
            {
                OnKneeEvaluated?.Invoke(false, "Dra. Nova: Primero centra la rodilla usando el puntero láser.");
                return;
            }

            if (reliedOnlyOnExternalLaser)
            {
                RegisterFailure("KL_RELIED_ON_LASER_OBESE_HIP",
                    "Confiaba únicamente en referencia externa láser en cadera obesa ignorando reparos anatómicos.",
                    "Dra. Nova: ¡Cuidado! En cadera de paciente con alto IMC el tejido blando engaña al láser externo (Shuler 2013). Usa reparos anatómicos óseos.");
                return;
            }

            obeseHipAnatomicalLandmarksUsed = true;
            ResetFailedAttempts();
            AddScore(PTS_PHASE_PASSED);
            CurrentPhase = KneeLaserPhase.Phase2_CondylarSuperposition;
            OnPhaseChanged?.Invoke(CurrentPhase);
            OnKneeEvaluated?.Invoke(true, "OK: Criterio selectivo de puntería láser dominado.");
        }

        // ── Phase 2: Condylar Superposition ─────────────────────────────────

        public void RotatePatientLimbDeg(float deltaDeg)
        {
            if (CurrentPhase != KneeLaserPhase.Phase2_CondylarSuperposition) return;
            condylarRotationErrorDeg = Mathf.Clamp(condylarRotationErrorDeg + deltaDeg, -30f, 30f);
            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayUIClick();
        }

        public void AttemptMoveWholeCArmForCondyles()
        {
            if (CurrentPhase != KneeLaserPhase.Phase2_CondylarSuperposition) return;
            OnKneeEvaluated?.Invoke(false,
                "Dra. Nova: Es más rápido, estable y preciso rotar suavemente la extremidad del paciente que desplazar todo el brazo en C.");
        }

        public void ShootCondylarLateral()
        {
            if (CurrentPhase != KneeLaserPhase.Phase2_CondylarSuperposition) return;

            if (Mathf.Abs(condylarRotationErrorDeg) > 3.0f)
            {
                OnKneeEvaluated?.Invoke(false,
                    $"Dra. Nova: Los cóndilos aún presentan doble contorno (desviación {condylarRotationErrorDeg:F0}°). Rota la extremidad hasta superponerlos (±3°).");
                return;
            }

            ResetFailedAttempts();
            AddScore(PTS_PHASE_PASSED);
            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayBeepXRay();
            CurrentPhase = KneeLaserPhase.Phase3_Orthogonal90Validation;
            OnPhaseChanged?.Invoke(CurrentPhase);
            OnKneeEvaluated?.Invoke(true, "OK: Lateral condilar verdadera obtenida por superposición perfecta.");
        }

        // ── Phase 3: Orthogonal 90° Validation (<= 4 shots) ─────────────────

        public void TakeOrthogonalShot(bool isLateralView)
        {
            if (CurrentPhase != KneeLaserPhase.Phase3_Orthogonal90Validation) return;

            orthogonalShotsUsed++;
            if (isLateralView) lateralViewChecked = true;
            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayBeepXRay();

            if (orthogonalShotsUsed > MAX_ORTHOGONAL_SHOTS)
            {
                RegisterFailure("KL_SINGLE_PLANE_ERROR",
                    "Excedió los 4 disparos en validación ortogonal.",
                    "Dra. Nova: Superaste el límite de 4 disparos. Revisa la vista lateral a 90° de inmediato.");
                orthogonalShotsUsed = 0;
            }
        }

        public void CorrectHiddenDisplacement()
        {
            if (CurrentPhase != KneeLaserPhase.Phase3_Orthogonal90Validation) return;
            if (!lateralViewChecked)
            {
                OnKneeEvaluated?.Invoke(false, "Dra. Nova: Toma primero la proyección lateral a 90° para descubrir el desplazamiento oculto en AP.");
                return;
            }
            reductionCorrected = true;
            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayUIClick();
        }

        public void ApproveFinalReduction()
        {
            if (CurrentPhase != KneeLaserPhase.Phase3_Orthogonal90Validation) return;

            if (!lateralViewChecked || !reductionCorrected)
            {
                RegisterFailure("KL_SINGLE_PLANE_ERROR",
                    "Dio por aprobada una reducción verificando únicamente la vista AP sin lateral a 90°.",
                    "Dra. Nova: ¡Error de plano único! Nunca apruebes una reducción solo con AP; verifica la vista ortogonal a 90° y corrige el desplazamiento oculto.");
                return;
            }

            ResetFailedAttempts();
            AddScore(PTS_PHASE_PASSED);
            if (totalErrorsInRun == 0) AddScore(PTS_PERFECT_BONUS);

            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayBeepXRay();
            OnKneeEvaluated?.Invoke(true, $"OK: Reducción ortogonal aprobada en {orthogonalShotsUsed}/{MAX_ORTHOGONAL_SHOTS} disparos.");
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
                    "RESCATE CLÍNICO - ORTOGONALIDAD Y LÁSER\n\n" +
                    "- Fase 1: Usa láser en rodilla, pero NO confíes solo en láser en cadera obesa.\n" +
                    "- Fase 2: Rota la extremidad (±3°) para superponer ambos cóndilos.\n" +
                    "- Fase 3: Toma vista lateral a 90°, corrige el desplazamiento y aprueba en <=4 disparos.");
                return;
            }

            failedAttemptsCount++;
            RecordError(10, code, logMessage);
            OnKneeEvaluated?.Invoke(false, novaFeedback);
        }
    }
}
