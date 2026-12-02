using System;
using UnityEngine;
using CArmSimulator.Core;
using CArmSimulator.Domain;
using CArmSimulator.Audio;

namespace CArmSimulator.Minigames.Module05
{
    public enum ShoulderElbowCase
    {
        Case1_GrasheyTrueAp,
        Case2_CalcarScrewDynamicCheck,
        Case3_ElbowLateralFlexion
    }

    /// <summary>
    /// Module 5 - Minigame 1 (Phase 1): "Hombro y Codo Ortogonal" (M05_MG1_ShoulderElbowViews)
    ///
    /// Upper limb positioning in beach-chair & radiolucent hand table (AO Trauma Station 1):
    ///   1. Grashey view (true shoulder AP): angle C-arm 30°-45° from beach-chair head end to clear glenohumeral joint space
    ///   2. Dynamic humeral rotation check to detect an inferomedial calcar screw breaching glenoid cartilage
    ///   3. Lateral elbow without gantry collision: flex elbow 90° (thumb up) over radiolucent support instead of rotating heavy gantry 90°
    /// </summary>
    public class M05_MG1_ShoulderElbowViews : MinigameBase
    {
        private const int PTS_CASE_PASSED = 30;
        private const int PTS_PERFECT_BONUS = 10;

        private float grasheyAngleDeg = 0f;
        private bool dynamicHumeralRotationDone = false;
        private bool elbowFlexed90ThumbUp = false;
        private int totalErrorsInRun = 0;

        public ShoulderElbowCase CurrentCase { get; private set; } = ShoulderElbowCase.Case1_GrasheyTrueAp;
        public float GrasheyAngleDeg => grasheyAngleDeg;
        public bool DynamicHumeralRotationDone => dynamicHumeralRotationDone;
        public bool ElbowFlexed90ThumbUp => elbowFlexed90ThumbUp;

        public event Action<ShoulderElbowCase> OnCaseStarted;
        public event Action<bool, string> OnUpperLimbEvaluated;

        protected override void InitializeMinigame()
        {
            ResetFailedAttempts();
            totalErrorsInRun = 0;
            grasheyAngleDeg = 0f;
            dynamicHumeralRotationDone = false;
            elbowFlexed90ThumbUp = false;

            CurrentCase = ShoulderElbowCase.Case1_GrasheyTrueAp;
            OnCaseStarted?.Invoke(CurrentCase);
        }

        // ── Case 1: Grashey True Shoulder AP (30°-45°) ──────────────────────

        public void SetGrasheyObliquity(float angleDegrees)
        {
            grasheyAngleDeg = Mathf.Clamp(angleDegrees, 0f, 60f);
            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayMotorMove();
        }

        public void ConfirmGrasheyView()
        {
            if (CurrentCase != ShoulderElbowCase.Case1_GrasheyTrueAp) return;

            if (!OrthopedicViewEvaluator.IsGrasheyAngleValid(grasheyAngleDeg))
            {
                RegisterFailure("SE_FALSE_AP_SHOULDER",
                    "Aceptó una AP paralela a la camilla sin alinear los 30°-45° de la glena (Grashey).",
                    $"Dra. Nova: Ángulo de {grasheyAngleDeg:F0}° insuficiente o excesivo. Una AP paralela a la mesa superpone cabeza humeral y glena; angula 30°-45° para obtener la proyección de Grashey.");
                return;
            }

            ResetFailedAttempts();
            AddScore(PTS_CASE_PASSED);
            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayBeepXRay();
            CurrentCase = ShoulderElbowCase.Case2_CalcarScrewDynamicCheck;
            OnCaseStarted?.Invoke(CurrentCase);
            OnUpperLimbEvaluated?.Invoke(true, "OK: Proyección de Grashey (30°-45°) lograda: interlínea glenohumeral despejada.");
        }

        // ── Case 2: Dynamic Calcar Screw Check ──────────────────────────────

        public void RotateHumerusDynamically()
        {
            if (CurrentCase != ShoulderElbowCase.Case2_CalcarScrewDynamicCheck) return;
            dynamicHumeralRotationDone = true;
            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayBeepXRay();
        }

        public void EvaluateCalcarScrew(bool flaggedGlenoidBreach)
        {
            if (CurrentCase != ShoulderElbowCase.Case2_CalcarScrewDynamicCheck) return;

            if (!dynamicHumeralRotationDone || !flaggedGlenoidBreach)
            {
                RegisterFailure("SE_CALCAR_BREACH_MISSED",
                    "Pasó por alto un tornillo calcar penetrando la articulación glenohumeral.",
                    "Dra. Nova: ¡Tornillo intraarticular no detectado! Rota suavemente el húmero bajo fluoroscopia para descubrir el tornillo calcar inferomedial que invade la glena.");
                return;
            }

            ResetFailedAttempts();
            AddScore(PTS_CASE_PASSED);
            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayBeepXRay();
            CurrentCase = ShoulderElbowCase.Case3_ElbowLateralFlexion;
            OnCaseStarted?.Invoke(CurrentCase);
            OnUpperLimbEvaluated?.Invoke(true, "OK: Tornillo calcar penetrante detectado antes del cierre.");
        }

        // ── Case 3: Elbow Lateral Without Gantry Collision ──────────────────

        public void PositionElbow90ThumbUp()
        {
            if (CurrentCase != ShoulderElbowCase.Case3_ElbowLateralFlexion) return;
            elbowFlexed90ThumbUp = true;
            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayUIClick();
        }

        public void ShootElbowLateral(bool rotateHeavyGantry90InsteadOfLimb)
        {
            if (CurrentCase != ShoulderElbowCase.Case3_ElbowLateralFlexion) return;

            if (rotateHeavyGantry90InsteadOfLimb)
            {
                RegisterFailure("SE_ELBOW_GANTRY_COLLISION",
                    "Intentó rotar 90° la maquinaria pesada en codo en lugar de flexionar la extremidad.",
                    "Dra. Nova: ¡Colisión del gantry contra la mesa auxiliar! En codo sobre soporte radiolúcido, mantén el haz vertical y flexiona el codo del paciente a 90° con el pulgar hacia arriba.");
                return;
            }

            if (!elbowFlexed90ThumbUp)
            {
                OnUpperLimbEvaluated?.Invoke(false, "Dra. Nova: Flexiona primero el codo a 90° con el pulgar hacia arriba sobre el soporte radiolúcido.");
                return;
            }

            ResetFailedAttempts();
            AddScore(PTS_CASE_PASSED);
            if (totalErrorsInRun == 0) AddScore(PTS_PERFECT_BONUS);

            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayBeepXRay();
            OnUpperLimbEvaluated?.Invoke(true, "OK: Lateral estricta de codo obtenida con haz vertical y cero colisiones.");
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
                    "RESCATE CLÍNICO - HOMBRO Y CODO ORTOGONAL\n\n" +
                    "- Caso 1 (Grashey): Angula el arco 30°-45° para despejar la interlínea glenohumeral.\n" +
                    "- Caso 2 (Calcar): Rota dinámicamente el húmero y señala el tornillo inferomedial intraarticular.\n" +
                    "- Caso 3 (Codo): Flexiona el codo a 90° (pulgar arriba) dejando el haz vertical para no chocar el gantry.");
                return;
            }

            failedAttemptsCount++;
            RecordError(10, code, logMessage);
            OnUpperLimbEvaluated?.Invoke(false, novaFeedback);
        }
    }
}
