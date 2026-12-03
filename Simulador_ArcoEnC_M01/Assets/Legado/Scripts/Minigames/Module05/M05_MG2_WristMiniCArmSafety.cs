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

    /// <summary>Caso clínico de Muñeca y Mini C-Arm (lo sortea la plataforma; banco m5_s2.json).</summary>
    [Serializable]
    public class WristClinicalCase
    {
        public string id;
        public string title;
        public string context;
        /// <summary>Lo que muestra la tangencial dorsal (11°-15°) sobre los tornillos y el tendón EPL.</summary>
        public string tangentialFinding;
        /// <summary>Lo que muestran las oblicuas de pronosupinación (20°-30°) sobre la articulación radiocubital distal.</summary>
        public string obliqueFinding;
        /// <summary>Hay un tornillo dentro de la DRUJ.</summary>
        public bool drujBreach;
        /// <summary>Hay un tornillo que protruye dorsal y amenaza el tendón EPL.</summary>
        public bool eplProtrusion;
        /// <summary>Pinzas disponibles en la mesa (cm). Solo las de más de 15 cm dejan la mano fuera del haz.</summary>
        public float[] forcepsOptionsCm;
    }

    /// <summary>
    /// Module 5 - Minigame 2 (Phase 2): "Muñeca y Manos Fuera del Haz" (M05_MG2_WristMiniCArmSafety)
    ///
    /// 3 casos por partida. En cada caso:
    ///   1. Radio distal: con tangencial 11°-15° y oblicuas 20°-30° se ven los tornillos; según lo que muestran,
    ///      señalar el tornillo en la DRUJ, el que amenaza el EPL, ambos o ninguno (cambia con el caso).
    ///   2. Escafoides: desviación cubital máxima, 30° de extensión y colimación cerrada.
    ///   3. Mini C-Arm (Vosbikian 2014): mesa de mano independiente, EPP completo, nada de guante plomado en el
    ///      haz y una pinza de más de 15 cm de las que hay en la mesa del caso.
    /// Puntaje: 10 por reto (3 casos × 3 retos = 90) + 10 sin errores.
    /// </summary>
    public class M05_MG2_WristMiniCArmSafety : MinigameBase
    {
        private const int PTS_CHALLENGE_PASSED = 10;
        private const int PTS_PERFECT_BONUS = 10;

        [Serializable] private class CaseList { public WristClinicalCase[] cases; }

        private WristClinicalCase[] cases = Array.Empty<WristClinicalCase>();
        private int caseIndex;
        private float tangentialTiltDeg = 0f;
        private float obliquePronosupinationDeg = 0f;
        private bool auditViewsTaken = false;
        private bool ulnarDeviationMax = false;
        private float dorsalExtensionDeg = 0f;
        private float wristCollimation = 1.0f;
        private bool independentHandTableUsed = false;
        private bool teamFullPpeEquipped = false;
        private float forcepsLengthCm = 0f;
        private int totalErrorsInRun = 0;

        public WristChallengeStep CurrentStep { get; private set; } = WristChallengeStep.Challenge1_DistalRadiusDrujEpl;
        public float TangentialTiltDeg => tangentialTiltDeg;
        public float ObliquePronosupinationDeg => obliquePronosupinationDeg;
        public bool AuditViewsTaken => auditViewsTaken;
        public int CaseIndex => caseIndex;
        public int CaseCount => cases.Length;
        public WristClinicalCase CurrentCase => caseIndex < cases.Length ? cases[caseIndex] : null;

        public event Action<WristChallengeStep> OnStepChanged;
        public event Action<bool, string> OnWristEvaluated;

        protected override void InitializeMinigame()
        {
            ResetFailedAttempts();
            totalErrorsInRun = 0;
            cases = JsonUtility.FromJson<CaseList>(casesJson ?? "{}")?.cases ?? Array.Empty<WristClinicalCase>();
            if (cases.Length == 0)
            {
                cases = new[] { new WristClinicalCase { id = "sin_caso", title = "Caso de práctica", context = "", tangentialFinding = "Un tornillo protruye 2 mm dorsal.", obliqueFinding = "Un tornillo entra en la DRUJ.", drujBreach = true, eplProtrusion = true, forcepsOptionsCm = new[] { 12f, 18f } } };
            }
            StartCase(0);
        }

        private void StartCase(int index)
        {
            caseIndex = index;
            currentCaseId = CurrentCase.id;
            ResetFailedAttempts();
            tangentialTiltDeg = 0f;
            obliquePronosupinationDeg = 0f;
            auditViewsTaken = false;
            ulnarDeviationMax = false;
            dorsalExtensionDeg = 0f;
            wristCollimation = 1.0f;
            independentHandTableUsed = false;
            teamFullPpeEquipped = false;
            forcepsLengthCm = 0f;
            CurrentStep = WristChallengeStep.Challenge1_DistalRadiusDrujEpl;
            OnStepChanged?.Invoke(CurrentStep);
        }

        private bool AuditAnglesValid =>
            OrthopedicViewEvaluator.IsWithinRange(tangentialTiltDeg,
                OrthopedicViewEvaluator.DISTAL_RADIUS_TANGENTIAL_MIN_DEG, OrthopedicViewEvaluator.DISTAL_RADIUS_TANGENTIAL_MAX_DEG) &&
            OrthopedicViewEvaluator.IsWithinRange(obliquePronosupinationDeg,
                OrthopedicViewEvaluator.DISTAL_RADIUS_OBLIQUE_MIN_DEG, OrthopedicViewEvaluator.DISTAL_RADIUS_OBLIQUE_MAX_DEG);

        // ── Reto 1: radio distal (DRUJ y EPL) ───────────────────────────────

        public void SetDistalRadiusAngles(float tiltDeg, float obliqueDeg)
        {
            tangentialTiltDeg = Mathf.Clamp(tiltDeg, 0f, 30f);
            obliquePronosupinationDeg = Mathf.Clamp(obliqueDeg, 0f, 45f);
        }

        /// <summary>Toma la tangencial y las oblicuas con los ángulos actuales. Devuelve lo que muestran.</summary>
        public string TakeAuditViews()
        {
            if (CurrentStep != WristChallengeStep.Challenge1_DistalRadiusDrujEpl) return string.Empty;
            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayBeepXRay();
            if (!AuditAnglesValid)
            {
                auditViewsTaken = false;
                RegisterFailure("WM_AUDIT_ANGLES_INVALID",
                    $"Controló los tornillos con tangencial {tangentialTiltDeg:F0}° y oblicua {obliquePronosupinationDeg:F0}°: proyecciones que no los muestran.",
                    "Dra. Nova: Con esos ángulos los tornillos se superponen y no se pueden valorar. Tangencial 11°-15° y oblicuas 20°-30°.");
                return "Proyecciones no válidas: los tornillos se superponen.";
            }
            auditViewsTaken = true;
            return $"Tangencial: {CurrentCase.tangentialFinding}\nOblicuas: {CurrentCase.obliqueFinding}";
        }

        public void ConfirmDrujAndEplAudit(bool flagDruj, bool flagEpl)
        {
            if (CurrentStep != WristChallengeStep.Challenge1_DistalRadiusDrujEpl) return;
            if (!auditViewsTaken)
            {
                OnWristEvaluated?.Invoke(false, "Dra. Nova: Toma primero la tangencial y las oblicuas con los ángulos correctos para ver los tornillos.");
                return;
            }
            if (flagDruj != CurrentCase.drujBreach || flagEpl != CurrentCase.eplProtrusion)
            {
                RegisterFailure("WM_DRUJ_EPL_MISSED",
                    $"Auditoría de tornillos incorrecta (DRUJ: {(flagDruj ? "señalado" : "no")}, EPL: {(flagEpl ? "señalado" : "no")}).",
                    "Dra. Nova: Revisa lo que muestran las proyecciones: señala solo el tornillo que entra en la DRUJ y el que protruye dorsal hacia el EPL, si los hay.");
                return;
            }
            PassStep(WristChallengeStep.Challenge2_ScaphoidView, (CurrentCase.drujBreach || CurrentCase.eplProtrusion)
                ? "OK: Tornillos problemáticos identificados antes del cierre."
                : "OK: Ningún tornillo invade la DRUJ ni amenaza el EPL. Placa aprobada.");
        }

        // ── Reto 2: escafoides ──────────────────────────────────────────────

        public void ConfigureScaphoidPosition(bool maximalUlnarDeviation, float extensionDeg, float collimationOpenness)
        {
            ulnarDeviationMax = maximalUlnarDeviation;
            dorsalExtensionDeg = extensionDeg;
            wristCollimation = Mathf.Clamp(collimationOpenness, 0.15f, 1.0f);
        }

        public void ShootScaphoidView()
        {
            if (CurrentStep != WristChallengeStep.Challenge2_ScaphoidView) return;
            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayBeepXRay();
            if (!ulnarDeviationMax || Mathf.Abs(dorsalExtensionDeg - 30f) > 5f || wristCollimation > 0.45f)
            {
                RegisterFailure("WM_SCAPHOID_VIEW",
                    "Disparó la proyección de escafoides sin desviación cubital, 30° de extensión o colimación cerrada.",
                    "Dra. Nova: El escafoides requiere desviación cubital máxima, extensión dorsal de 30° y colimación cerrada (<=45% de apertura).");
                return;
            }
            PassStep(WristChallengeStep.Challenge3_MiniCArmAndGloveTrap, "OK: Cintura del escafoides elongada y colimada sin superposición.");
        }

        // ── Reto 3: Mini C-Arm ──────────────────────────────────────────────

        public void ConfigureMiniCArmSafety(bool useIndependentTable, bool fullPpe, float forcepsCm)
        {
            independentHandTableUsed = useIndependentTable;
            teamFullPpeEquipped = fullPpe;
            forcepsLengthCm = forcepsCm;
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
            if (forcepsLengthCm <= 0f)
            {
                OnWristEvaluated?.Invoke(false, "Dra. Nova: Elige con qué pinza sostienes la mano fuera del haz.");
                return;
            }
            if (leadGloveInsideBeam || forcepsLengthCm <= OrthopedicViewEvaluator.MIN_FORCEPS_LENGTH_CM)
            {
                RegisterFailure("WM_LEAD_GLOVE_IN_BEAM",
                    leadGloveInsideBeam
                        ? "Metió la mano con guante plomado dentro del haz, que dispara el control automático de brillo."
                        : $"Usó una pinza de {forcepsLengthCm:F0} cm: la mano del cirujano queda en el haz (se necesitan más de 15 cm).",
                    "Dra. Nova: ¡Mano en el haz! El guante plomado dentro del haz dispara el ABC e irradia más tu mano. Usa una pinza de más de 15 cm fuera del haz.");
                return;
            }
            if (!teamFullPpeEquipped)
            {
                OnWristEvaluated?.Invoke(false, "Dra. Nova: Incluso con Mini C-Arm todo el equipo debe vestir EPP plomado completo.");
                return;
            }

            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayBeepXRay();
            ResetFailedAttempts();
            AddScore(PTS_CHALLENGE_PASSED);
            OnWristEvaluated?.Invoke(true, "OK: Bioseguridad en cirugía de mano y Mini C-Arm aplicada.");

            if (caseIndex + 1 < cases.Length)
            {
                StartCase(caseIndex + 1);
                return;
            }
            if (totalErrorsInRun == 0) AddScore(PTS_PERFECT_BONUS);
            CompleteMinigame(currentScore >= (config != null ? config.passScorePercent : 70f));
        }

        private void PassStep(WristChallengeStep next, string message)
        {
            ResetFailedAttempts();
            AddScore(PTS_CHALLENGE_PASSED);
            CurrentStep = next;
            OnStepChanged?.Invoke(CurrentStep);
            OnWristEvaluated?.Invoke(true, message);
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
                    "RESCATE CLÍNICO - MUÑECA Y MANOS FUERA DEL HAZ\n\n" +
                    "- Reto 1: Tangencial 11°-15° y oblicuas 20°-30°; señala solo los tornillos que esas proyecciones muestran en la DRUJ o hacia el EPL.\n" +
                    "- Reto 2: Escafoides en desviación cubital máxima + 30° de extensión + colimación cerrada.\n" +
                    "- Reto 3: Mesa independiente (sin Table Effect), EPP completo y una pinza de más de 15 cm (sin guante plomado en el haz).");
                return;
            }

            failedAttemptsCount++;
            RecordError(10, code, logMessage);
            OnWristEvaluated?.Invoke(false, novaFeedback);
        }
    }
}
