using System;
using UnityEngine;
using CArmSimulator.Core;
using CArmSimulator.Domain;
using CArmSimulator.Audio;

namespace CArmSimulator.Minigames.Module05
{
    /// <summary>Pasos de cada caso (el nombre se conserva por compatibilidad con el HUD).</summary>
    public enum ShoulderElbowCase
    {
        Case1_GrasheyTrueAp,
        Case2_CalcarScrewDynamicCheck,
        Case3_ElbowLateralFlexion
    }

    /// <summary>Caso clínico de Hombro y Codo Ortogonal (lo sortea la plataforma; banco m5_s1.json).</summary>
    [Serializable]
    public class ShoulderElbowClinicalCase
    {
        public string id;
        public string title;
        public string context;
        /// <summary>Inclinación de la glena respecto de la camilla en este paciente (°): la angulación de Grashey debe igualarla (±5°).</summary>
        public float glenoidTiltDeg;
        /// <summary>Si la rotación dinámica revela un tornillo calcar dentro de la glenohumeral.</summary>
        public bool calcarBreach;
        /// <summary>Lo que se ve al rotar el húmero bajo fluoroscopia.</summary>
        public string rotationFinding;
        /// <summary>El codo puede flexionarse a 90°; si no (fijador, lesión asociada), se rota el arco tras retirar la mesa auxiliar.</summary>
        public bool elbowCanFlex;
    }

    /// <summary>
    /// Module 5 - Minigame 1 (Phase 1): "Hombro y Codo Ortogonal" (M05_MG1_ShoulderElbowViews)
    ///
    /// Miembro superior en silla de playa y mesa de mano radiolúcida (AO Estación 1). 3 casos por partida:
    ///   1. Grashey (AP verdadera de hombro): angular el arco igual a la inclinación de la glena del paciente (±5°, dentro de 30°-45°).
    ///   2. Rotación dinámica del húmero: según lo que muestra, señalar el tornillo calcar intraarticular o aprobar.
    ///   3. Lateral de codo: flexionar el codo a 90° con haz vertical; si el codo no puede flexionarse, rotar el
    ///      arco 90° tras retirar la mesa auxiliar.
    /// Puntaje: 10 por paso (3 casos × 3 pasos = 90) + 10 sin errores.
    /// </summary>
    public class M05_MG1_ShoulderElbowViews : MinigameBase
    {
        private const int PTS_STEP_PASSED = 10;
        private const int PTS_PERFECT_BONUS = 10;
        private const float GRASHEY_TOLERANCE_DEG = 5f;

        [Serializable] private class CaseList { public ShoulderElbowClinicalCase[] cases; }

        private ShoulderElbowClinicalCase[] cases = Array.Empty<ShoulderElbowClinicalCase>();
        private int caseIndex;
        private float grasheyAngleDeg = 0f;
        private bool dynamicHumeralRotationDone = false;
        private bool elbowFlexed90ThumbUp = false;
        private bool auxiliaryTableCleared = false;
        private int totalErrorsInRun = 0;

        public ShoulderElbowCase CurrentCase { get; private set; } = ShoulderElbowCase.Case1_GrasheyTrueAp;
        public ShoulderElbowClinicalCase CurrentClinicalCase => caseIndex < cases.Length ? cases[caseIndex] : null;
        public int CaseIndex => caseIndex;
        public int CaseCount => cases.Length;
        public float GrasheyAngleDeg => grasheyAngleDeg;
        public bool DynamicHumeralRotationDone => dynamicHumeralRotationDone;
        public bool ElbowFlexed90ThumbUp => elbowFlexed90ThumbUp;

        public event Action<ShoulderElbowCase> OnCaseStarted;
        public event Action<bool, string> OnUpperLimbEvaluated;

        protected override void InitializeMinigame()
        {
            ResetFailedAttempts();
            totalErrorsInRun = 0;
            cases = JsonUtility.FromJson<CaseList>(casesJson ?? "{}")?.cases ?? Array.Empty<ShoulderElbowClinicalCase>();
            if (cases.Length == 0)
            {
                cases = new[] { new ShoulderElbowClinicalCase { id = "sin_caso", title = "Caso de práctica", context = "", glenoidTiltDeg = 40f, calcarBreach = true, rotationFinding = "Un tornillo calcar asoma en la glenohumeral.", elbowCanFlex = true } };
            }
            StartClinicalCase(0);
        }

        private void StartClinicalCase(int index)
        {
            caseIndex = index;
            currentCaseId = CurrentClinicalCase.id;
            ResetFailedAttempts();
            grasheyAngleDeg = 0f;
            dynamicHumeralRotationDone = false;
            elbowFlexed90ThumbUp = false;
            auxiliaryTableCleared = false;
            CurrentCase = ShoulderElbowCase.Case1_GrasheyTrueAp;
            OnCaseStarted?.Invoke(CurrentCase);
        }

        // ── Paso 1: Grashey según la inclinación de la glena del paciente ──

        public void SetGrasheyObliquity(float angleDegrees)
        {
            grasheyAngleDeg = Mathf.Clamp(angleDegrees, 0f, 60f);
        }

        public void ConfirmGrasheyView()
        {
            if (CurrentCase != ShoulderElbowCase.Case1_GrasheyTrueAp) return;
            float target = CurrentClinicalCase.glenoidTiltDeg;
            if (!OrthopedicViewEvaluator.IsGrasheyAngleValid(grasheyAngleDeg) || Mathf.Abs(grasheyAngleDeg - target) > GRASHEY_TOLERANCE_DEG)
            {
                RegisterFailure("SE_FALSE_AP_SHOULDER",
                    $"Angulación de {grasheyAngleDeg:F0}° con una glena inclinada {target:F0}°: la interlínea glenohumeral queda superpuesta.",
                    $"Dra. Nova: Con {grasheyAngleDeg:F0}° la cabeza humeral y la glena se superponen. Angula el arco igual a la inclinación de la glena de este paciente para obtener la Grashey.");
                return;
            }
            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayBeepXRay();
            PassStep(ShoulderElbowCase.Case2_CalcarScrewDynamicCheck, "OK: Proyección de Grashey lograda: interlínea glenohumeral despejada.");
        }

        // ── Paso 2: control dinámico de los tornillos calcar ───────────────

        public void RotateHumerusDynamically()
        {
            if (CurrentCase != ShoulderElbowCase.Case2_CalcarScrewDynamicCheck) return;
            dynamicHumeralRotationDone = true;
            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayBeepXRay();
        }

        public void EvaluateCalcarScrew(bool flaggedGlenoidBreach)
        {
            if (CurrentCase != ShoulderElbowCase.Case2_CalcarScrewDynamicCheck) return;
            if (!dynamicHumeralRotationDone)
            {
                RegisterFailure("SE_NO_DYNAMIC_CHECK",
                    "Decidió sobre los tornillos calcar sin la rotación dinámica del húmero.",
                    "Dra. Nova: Una sola proyección no muestra si el tornillo calcar invade la glena. Rota el húmero bajo fluoroscopia antes de decidir.");
                return;
            }
            bool breach = CurrentClinicalCase.calcarBreach;
            if (flaggedGlenoidBreach != breach)
            {
                if (breach)
                    RegisterFailure("SE_CALCAR_BREACH_MISSED",
                        "Aprobó un tornillo calcar que penetraba la articulación glenohumeral.",
                        "Dra. Nova: ¡Tornillo intraarticular! La rotación muestra la punta del tornillo calcar dentro de la glenohumeral: señálalo para cambiarlo.");
                else
                    RegisterFailure("SE_FALSE_CALCAR_BREACH",
                        "Señaló como intraarticular un tornillo calcar que quedaba dentro del hueso.",
                        "Dra. Nova: En toda la rotación la punta del tornillo queda subcondral, sin entrar en la articulación. Cambiarlo no aporta: aprueba.");
                return;
            }
            PassStep(ShoulderElbowCase.Case3_ElbowLateralFlexion, breach
                ? "OK: Tornillo calcar intraarticular detectado antes del cierre."
                : "OK: Tornillos calcar dentro del hueso en toda la rotación. Aprobados.");
        }

        // ── Paso 3: lateral de codo sin colisión ───────────────────────────

        public void PositionElbow90ThumbUp()
        {
            if (CurrentCase != ShoulderElbowCase.Case3_ElbowLateralFlexion) return;
            elbowFlexed90ThumbUp = true;
            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayUIClick();
        }

        /// <summary>Retirar la mesa auxiliar antes de rotar el arco (cuando el codo no puede flexionarse).</summary>
        public void ClearAuxiliaryTable()
        {
            if (CurrentCase != ShoulderElbowCase.Case3_ElbowLateralFlexion) return;
            auxiliaryTableCleared = true;
            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayUIClick();
        }

        public void ShootElbowLateral(bool rotateHeavyGantry90InsteadOfLimb)
        {
            if (CurrentCase != ShoulderElbowCase.Case3_ElbowLateralFlexion) return;
            bool canFlex = CurrentClinicalCase.elbowCanFlex;

            if (rotateHeavyGantry90InsteadOfLimb)
            {
                if (canFlex)
                {
                    RegisterFailure("SE_ELBOW_GANTRY_COLLISION",
                        "Rotó 90° la maquinaria pesada en un codo que podía flexionarse.",
                        "Dra. Nova: Este codo se puede flexionar: deja el haz vertical y flexiona el codo a 90° con el pulgar arriba. Rotar el gantry arriesga colisiones con la mesa auxiliar.");
                    return;
                }
                if (!auxiliaryTableCleared)
                {
                    RegisterFailure("SE_ELBOW_GANTRY_COLLISION",
                        "Rotó el arco 90° sin retirar la mesa auxiliar: colisión.",
                        "Dra. Nova: ¡Colisión! Este codo no se puede flexionar, así que se rota el arco, pero antes hay que retirar la mesa auxiliar.");
                    return;
                }
            }
            else
            {
                if (!canFlex)
                {
                    RegisterFailure("SE_ELBOW_FORCED_FLEXION",
                        "Forzó la flexión de un codo que no debía movilizarse.",
                        "Dra. Nova: Este codo no puede flexionarse (revisa el caso). Retira la mesa auxiliar y rota el arco 90° para la lateral.");
                    return;
                }
                if (!elbowFlexed90ThumbUp)
                {
                    OnUpperLimbEvaluated?.Invoke(false, "Dra. Nova: Flexiona primero el codo a 90° con el pulgar hacia arriba sobre el soporte radiolúcido.");
                    return;
                }
            }

            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayBeepXRay();
            ResetFailedAttempts();
            AddScore(PTS_STEP_PASSED);
            OnUpperLimbEvaluated?.Invoke(true, canFlex
                ? "OK: Lateral estricta de codo con haz vertical y codo a 90°."
                : "OK: Lateral de codo rotando el arco, con la mesa auxiliar retirada.");

            if (caseIndex + 1 < cases.Length)
            {
                StartClinicalCase(caseIndex + 1);
                return;
            }
            if (totalErrorsInRun == 0) AddScore(PTS_PERFECT_BONUS);
            CompleteMinigame(currentScore >= (config != null ? config.passScorePercent : 70f));
        }

        private void PassStep(ShoulderElbowCase next, string message)
        {
            ResetFailedAttempts();
            AddScore(PTS_STEP_PASSED);
            CurrentCase = next;
            OnCaseStarted?.Invoke(CurrentCase);
            OnUpperLimbEvaluated?.Invoke(true, message);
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
                    "RESCATE CLÍNICO - HOMBRO Y CODO ORTOGONAL\n\n" +
                    "- Paso 1 (Grashey): Angula el arco igual a la inclinación de la glena del paciente (30°-45°).\n" +
                    "- Paso 2 (Calcar): Rota el húmero bajo fluoroscopia; señala el tornillo solo si entra en la articulación.\n" +
                    "- Paso 3 (Codo): Si el codo flexiona, haz vertical y codo a 90°. Si no, retira la mesa auxiliar y rota el arco.");
                return;
            }

            failedAttemptsCount++;
            RecordError(10, code, logMessage);
            OnUpperLimbEvaluated?.Invoke(false, novaFeedback);
        }
    }
}
