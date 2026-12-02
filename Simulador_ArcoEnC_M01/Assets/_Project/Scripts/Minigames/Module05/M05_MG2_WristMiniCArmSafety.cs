using System;
using UnityEngine;
using CArmSimulator.Core;
using CArmSimulator.Domain;
using CArmSimulator.Audio;

namespace CArmSimulator.Minigames.Module05
{
    public enum WristChallengeStep
    {
        Challenge1_DistalRadiusDrujEpl,
        Challenge2_ScaphoidView,
        Challenge3_MiniCArmAndGloveTrap
    }

    /// <summary>
    /// Module 5 - Minigame 2 (Phase 2): "Muñeca y Manos Fuera del Haz" (M05_MG2_WristMiniCArmSafety)
    ///
    /// Distal radius osteosynthesis (AO Station 2), scaphoid view, and Mini C-Arm biosafety (Vosbikian 2014):
    ///   1. Tangential tilt 11°-15° + 20°-30° pronosupination obliques to detect DRUJ breach & dorsal EPL screw
    ///   2. Scaphoid positioning (maximal ulnar deviation + 30° dorsal extension + tight collimation)
    ///   3. Reject Mini C-Arm table effect (10x hand dose) & lead glove inside primary beam (ABC overdrive);
    ///      use independent hand table, full team PPE, and long Kocher forceps (>15 cm)
    /// </summary>
    public class M05_MG2_WristMiniCArmSafety : MinigameBase
    {
        private const int PTS_CHALLENGE_PASSED = 30;
        private const int PTS_PERFECT_BONUS = 10;

        private float tangentialTiltDeg = 0f;
        private float obliquePronosupinationDeg = 0f;
        private bool ulnarDeviationMax = false;
        private float dorsalExtensionDeg = 0f;
        private float wristCollimation = 1.0f;

        private bool independentHandTableUsed = false;
        private bool teamFullPpeEquipped = false;
        private float forcepsLengthCm = 10f;
        private int totalErrorsInRun = 0;

        public WristChallengeStep CurrentStep { get; private set; } = WristChallengeStep.Challenge1_DistalRadiusDrujEpl;
        public float TangentialTiltDeg => tangentialTiltDeg;
        public float ObliquePronosupinationDeg => obliquePronosupinationDeg;

        public event Action<WristChallengeStep> OnStepChanged;
        public event Action<bool, string> OnWristEvaluated;

        protected override void InitializeMinigame()
        {
            ResetFailedAttempts();
            totalErrorsInRun = 0;
            tangentialTiltDeg = 0f;
            obliquePronosupinationDeg = 0f;
            ulnarDeviationMax = false;
            dorsalExtensionDeg = 0f;
            wristCollimation = 1.0f;
            independentHandTableUsed = false;
            teamFullPpeEquipped = false;
            forcepsLengthCm = 10f;

            CurrentStep = WristChallengeStep.Challenge1_DistalRadiusDrujEpl;
            OnStepChanged?.Invoke(CurrentStep);
        }

        // ── Challenge 1: Distal Radius (DRUJ & EPL) ─────────────────────────

        public void SetDistalRadiusAngles(float tiltDeg, float obliqueDeg)
        {
            tangentialTiltDeg = Mathf.Clamp(tiltDeg, 0f, 30f);
            obliquePronosupinationDeg = Mathf.Clamp(obliqueDeg, 0f, 45f);
            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayUIClick();
        }

        public void ConfirmDrujAndEplAudit(bool flaggedDrujAndEplScrews)
        {
            if (CurrentStep != WristChallengeStep.Challenge1_DistalRadiusDrujEpl) return;

            bool anglesValid =
                OrthopedicViewEvaluator.IsWithinRange(tangentialTiltDeg,
                    OrthopedicViewEvaluator.DISTAL_RADIUS_TANGENTIAL_MIN_DEG,
                    OrthopedicViewEvaluator.DISTAL_RADIUS_TANGENTIAL_MAX_DEG) &&
                OrthopedicViewEvaluator.IsWithinRange(obliquePronosupinationDeg,
                    OrthopedicViewEvaluator.DISTAL_RADIUS_OBLIQUE_MIN_DEG,
                    OrthopedicViewEvaluator.DISTAL_RADIUS_OBLIQUE_MAX_DEG);

            if (!anglesValid || !flaggedDrujAndEplScrews)
            {
                RegisterFailure("WM_DRUJ_EPL_MISSED",
                    "No identificó la invasión de la DRUJ o el tornillo dorsal amenazando al tendón EPL.",
                    "Dra. Nova: Aplica inclinación tangencial de 11°-15° y oblicuas de pronosupinación a 20°-30° para detectar el tornillo en DRUJ y el que protruye hacia el tendón EPL.");
                return;
            }

            ResetFailedAttempts();
            AddScore(PTS_CHALLENGE_PASSED);
            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayBeepXRay();
            CurrentStep = WristChallengeStep.Challenge2_ScaphoidView;
            OnStepChanged?.Invoke(CurrentStep);
            OnWristEvaluated?.Invoke(true, "OK: Tornillos en DRUJ y dorsal (EPL) identificados antes del cierre.");
        }

        // ── Challenge 2: Scaphoid Positioning ───────────────────────────────

        public void ConfigureScaphoidPosition(bool maximalUlnarDeviation, float extensionDeg, float collimationOpenness)
        {
            ulnarDeviationMax = maximalUlnarDeviation;
            dorsalExtensionDeg = extensionDeg;
            wristCollimation = Mathf.Clamp(collimationOpenness, 0.15f, 1.0f);
            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayUIClick();
        }

        public void ShootScaphoidView()
        {
            if (CurrentStep != WristChallengeStep.Challenge2_ScaphoidView) return;

            if (!ulnarDeviationMax || Mathf.Abs(dorsalExtensionDeg - 30f) > 5f || wristCollimation > 0.45f)
            {
                OnWristEvaluated?.Invoke(false,
                    "Dra. Nova: El escafoides requiere desviación cubital máxima, extensión dorsal de 30° y colimación cerrada (<=45% apertura).");
                return;
            }

            ResetFailedAttempts();
            AddScore(PTS_CHALLENGE_PASSED);
            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayBeepXRay();
            CurrentStep = WristChallengeStep.Challenge3_MiniCArmAndGloveTrap;
            OnStepChanged?.Invoke(CurrentStep);
            OnWristEvaluated?.Invoke(true, "OK: Cintura del escafoides elongada y colimada sin superposición.");
        }

        // ── Challenge 3: Mini C-Arm Table Effect & Lead Glove Trap ──────────

        public void ConfigureMiniCArmSafety(bool useIndependentTable, bool fullPpe, float forcepsCm)
        {
            independentHandTableUsed = useIndependentTable;
            teamFullPpeEquipped = fullPpe;
            forcepsLengthCm = forcepsCm;
            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayUIClick();
        }

        public void ShootMiniCArm(bool handRestedOnDetector, bool leadGloveInsideBeam)
        {
            if (CurrentStep != WristChallengeStep.Challenge3_MiniCArmAndGloveTrap) return;

            if (handRestedOnDetector || !independentHandTableUsed)
            {
                RegisterFailure("WM_MINI_CARM_TABLE_EFFECT",
                    "Apoyó la mano del paciente sobre el receptor del Mini C-Arm (10x dosis a manos).",
                    "Dra. Nova: ¡Table Effect (10x dosis)! Nunca uses el receptor del Mini C-Arm como mesa. Opera sobre mesa de mano independiente (Vosbikian 2014).");
                return;
            }

            if (leadGloveInsideBeam || forcepsLengthCm <= OrthopedicViewEvaluator.MIN_FORCEPS_LENGTH_CM)
            {
                RegisterFailure("WM_LEAD_GLOVE_IN_BEAM",
                    "Metió la mano con guante plomado dentro del haz disparando el ABC, en vez de usar pinzas largas (>15 cm).",
                    "Dra. Nova: ¡Mito del guante plomado! El plomo dentro del haz dispara el ABC e irradia más tu mano. Usa pinza larga de Kocher (>15 cm) fuera del haz.");
                return;
            }

            if (!teamFullPpeEquipped)
            {
                OnWristEvaluated?.Invoke(false, "Dra. Nova: Incluso con Mini C-Arm todo el equipo debe vestir EPP plomado completo.");
                return;
            }

            ResetFailedAttempts();
            AddScore(PTS_CHALLENGE_PASSED);
            if (totalErrorsInRun == 0) AddScore(PTS_PERFECT_BONUS);

            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayBeepXRay();
            OnWristEvaluated?.Invoke(true, "OK: Bioseguridad en cirugía de mano y Mini C-Arm dominada al 100%.");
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
                    "RESCATE CLÍNICO - MUÑECA Y MANOS FUERA DEL HAZ\n\n" +
                    "- Reto 1: Inclinación tangencial 11°-15° y oblicuas 20°-30° para detectar tornillos en DRUJ y EPL.\n" +
                    "- Reto 2: Escafoides en desviación cubital máxima + 30° extensión dorsal + colimación cerrada.\n" +
                    "- Reto 3: Mesa independiente (sin Table Effect), EPP completo y pinza Kocher >15 cm (sin guante plomado dentro del haz).");
                return;
            }

            failedAttemptsCount++;
            RecordError(10, code, logMessage);
            OnWristEvaluated?.Invoke(false, novaFeedback);
        }
    }
}
