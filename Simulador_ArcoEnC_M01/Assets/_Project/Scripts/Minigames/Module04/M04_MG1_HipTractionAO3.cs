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
        Step3_CenterCenterScrew
    }

    /// <summary>
    /// Module 4 - Minigame 1 (Phase 1): "Estación Cadera (AO 3)" (M04_MG1_HipTractionAO3)
    ///
    /// Cephalomedullary nailing on orthopedic traction table (AO Trauma Station 3):
    ///   1. Enter C-arm between legs at 45° with tube under table & detector close to thigh (SSD >= 30cm)
    ///   2. Transition AP -> Axial Translateral (~15° from floor) moving team to intensifier side
    ///   3. Center-Center femoral head screw placement (AP center-inferior, Lateral geometric center) avoiding cut-out
    /// </summary>
    public class M04_MG1_HipTractionAO3 : MinigameBase
    {
        private const int PTS_STEP_PASSED = 30;
        private const int PTS_PERFECT_BONUS = 10;

        private float entryAngleDeg = 0f;
        private bool tubeUnderTable = true;
        private float ssdCm = 32f;
        private bool teamOnIntensifierSide = false;
        private Vector2 apScrewOffset = new Vector2(0f, 0.35f); // Starts superior (cut-out risk)
        private Vector2 latScrewOffset = new Vector2(0.30f, 0f);
        private int totalErrorsInRun = 0;

        public HipTractionStep CurrentStep { get; private set; } = HipTractionStep.Step1_TableAccess45Deg;
        public float EntryAngleDeg => entryAngleDeg;
        public Vector2 ApScrewOffset => apScrewOffset;
        public Vector2 LatScrewOffset => latScrewOffset;

        public event Action<HipTractionStep> OnStepChanged;
        public event Action<bool, string> OnHipActionEvaluated;

        protected override void InitializeMinigame()
        {
            ResetFailedAttempts();
            totalErrorsInRun = 0;
            entryAngleDeg = 0f;
            tubeUnderTable = true;
            ssdCm = 32f;
            teamOnIntensifierSide = false;
            apScrewOffset = new Vector2(0f, 0.35f);
            latScrewOffset = new Vector2(0.30f, 0f);

            CurrentStep = HipTractionStep.Step1_TableAccess45Deg;
            OnStepChanged?.Invoke(CurrentStep);
        }

        // ── Step 1: 45° Entry Between Traction Posts ────────────────────────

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
                    "Dra. Nova: ¡Colisión con el poste de tracción! Ingresa el Arco en C exactamente a 45° entre las piernas con el tubo debajo de la mesa.");
                return;
            }

            if (!ConsoleBrandModel.IsSsdCompliant(ssdCm, isMiniCArm: false))
            {
                OnHipActionEvaluated?.Invoke(false, "Dra. Nova: Acerca el detector al muslo respetando siempre SSD >=30 cm respecto al tubo emisor.");
                return;
            }

            ResetFailedAttempts();
            AddScore(PTS_STEP_PASSED);
            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayBeepXRay();
            CurrentStep = HipTractionStep.Step2_AxialTranslateralSafety;
            OnStepChanged?.Invoke(CurrentStep);
            OnHipActionEvaluated?.Invoke(true, "OK: Acceso a 45° entre piernas en mesa de tracción sin colisiones.");
        }

        // ── Step 2: AP -> Axial Translateral (~15° from floor) ──────────────

        public void SetTeamOnIntensifierSide(bool onIntensifierSide)
        {
            teamOnIntensifierSide = onIntensifierSide;
            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayUIClick();
        }

        public void ShootAxialTranslateral(float floorElevationDeg)
        {
            if (CurrentStep != HipTractionStep.Step2_AxialTranslateralSafety) return;

            if (!teamOnIntensifierSide)
            {
                RegisterFailure("HT_TRANSLATERAL_TUBE_SIDE",
                    "Permaneció del lado del tubo emisor durante la proyección axial de cadera.",
                    "Dra. Nova: ¡Alerta en axial translateral! Al inclinar a ~15° del suelo, el equipo debe pasar al lado del intensificador ('Hug the Intensifier').");
                return;
            }

            if (floorElevationDeg < 10f || floorElevationDeg > 22f)
            {
                OnHipActionEvaluated?.Invoke(false, "Dra. Nova: Ajusta el arco aproximadamente a 15° respecto al suelo para despejar el cuello femoral en axial translateral.");
                return;
            }

            ResetFailedAttempts();
            AddScore(PTS_STEP_PASSED);
            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayBeepXRay();
            CurrentStep = HipTractionStep.Step3_CenterCenterScrew;
            OnStepChanged?.Invoke(CurrentStep);
            OnHipActionEvaluated?.Invoke(true, "OK: Proyección axial translateral segura con equipo en lado del receptor.");
        }

        // ── Step 3: Center-Center Screw Trajectory ──────────────────────────

        public void SetScrewTrajectory(Vector2 apNormalized, Vector2 lateralNormalized)
        {
            apScrewOffset = apNormalized;
            latScrewOffset = lateralNormalized;
            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayUIClick();
        }

        public void LockCephalicScrew()
        {
            if (CurrentStep != HipTractionStep.Step3_CenterCenterScrew) return;

            if (!OrthopedicViewEvaluator.IsCenterCenterScrewSafe(apScrewOffset, latScrewOffset))
            {
                RegisterFailure("HT_CUTOUT_RISK",
                    "Ubicó el tornillo cefálico excéntrico o superior con alto riesgo de cut-out.",
                    "Dra. Nova: ¡Riesgo crítico de cut-out! Posiciona el tornillo cefálico en zona Centro-Centro (centro-inferior en AP y centro geométrico en Lateral).");
                return;
            }

            ResetFailedAttempts();
            AddScore(PTS_STEP_PASSED);
            if (totalErrorsInRun == 0) AddScore(PTS_PERFECT_BONUS);

            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayBeepXRay();
            OnHipActionEvaluated?.Invoke(true, "OK: Tornillo cefálico Centro-Centro verificado en AP y Lateral.");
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
                    "RESCATE CLÍNICO - ESTACIÓN CADERA (AO 3)\n\n" +
                    "- Paso 1: Ingresa a 45° entre las piernas, tubo abajo y SSD >=30 cm.\n" +
                    "- Paso 2: En axial translateral (~15° del suelo), ubica al equipo del lado del intensificador.\n" +
                    "- Paso 3: Alinea el tornillo cefálico Centro-Centro en AP y Lateral para evitar el cut-out superior.");
                return;
            }

            failedAttemptsCount++;
            RecordError(10, code, logMessage);
            OnHipActionEvaluated?.Invoke(false, novaFeedback);
        }
    }
}
