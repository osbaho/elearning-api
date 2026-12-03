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

    /// <summary>Caso clínico del Arquitecto del Haz (lo sortea la plataforma; banco m3_s1.json).</summary>
    [Serializable]
    public class HardwareOpticsCase
    {
        public string id;
        public string title;
        public string context;
        /// <summary>Cómo se ve la imagen del clavo recto en el monitor de este equipo.</summary>
        public string receptorImage;
        /// <summary>Receptor del equipo: "II" (intensificador) o "FPD" (detector plano).</summary>
        public string receptor;
        /// <summary>Desviación vertical del hueso al rotar 90° (cm, con signo; múltiplo de 4). 0 = equipo isocéntrico.</summary>
        public float heightOffsetCm;
    }

    /// <summary>
    /// Module 3 - Minigame 1 (Phase 1): "Arquitecto del Haz" (M03_MG1_HardwareOptics)
    ///
    /// Laboratorio de receptor y óptica, 3 casos por partida. En cada caso:
    ///   1. Identificar el receptor del equipo por la imagen (II: campo circular, distorsión en corsé o en S;
    ///      FPD: campo cuadrado, sin distorsión). Cambia con el caso.
    ///   2. Colimar el iris (&lt;=45%), un pulso corto y medir sobre la última imagen (LIH) sin radiar.
    ///   3. Al rotar 90°: compensar la altura hasta ±2 cm desde la desviación del caso (0 si el equipo es isocéntrico).
    /// Puntaje: 10 por fase (3 casos × 3 fases = 90) + 10 sin errores.
    /// </summary>
    public class M03_MG1_HardwareOptics : MinigameBase
    {
        private const int PTS_PHASE_PASSED = 10;
        private const int PTS_PERFECT_BONUS = 10;

        [Serializable] private class CaseList { public HardwareOpticsCase[] cases; }

        private HardwareOpticsCase[] cases = Array.Empty<HardwareOpticsCase>();
        private int caseIndex;
        private float irisCollimation = 1.0f; // 1.0 = abierto; <= 0.45 = colimado
        private bool hasFrozenLih = false;
        private bool isLiveFluoroHeld = false;
        private float liveFluoroHoldSeconds = 0f;
        private float tableOrArcHeightOffsetCm = 12f;
        private int totalErrorsInRun = 0;

        public OpticsPhase CurrentPhase { get; private set; } = OpticsPhase.Phase1_ReceptorDiagnosis;
        public float IrisCollimation => irisCollimation;
        public bool HasFrozenLih => hasFrozenLih;
        public float TableOrArcHeightOffsetCm => tableOrArcHeightOffsetCm;
        public int CaseIndex => caseIndex;
        public int CaseCount => cases.Length;
        public HardwareOpticsCase CurrentCase => caseIndex < cases.Length ? cases[caseIndex] : null;

        public event Action<OpticsPhase> OnPhaseChanged;
        public event Action<bool, string> OnOpticsEvaluated;

        protected override void InitializeMinigame()
        {
            ResetFailedAttempts();
            totalErrorsInRun = 0;
            cases = JsonUtility.FromJson<CaseList>(casesJson ?? "{}")?.cases ?? Array.Empty<HardwareOpticsCase>();
            if (cases.Length == 0)
            {
                cases = new[] { new HardwareOpticsCase { id = "sin_caso", title = "Caso de práctica", context = "", receptorImage = "Campo cuadrado, clavo recto.", receptor = "FPD", heightOffsetCm = 12f } };
            }
            StartCase(0);
        }

        private void StartCase(int index)
        {
            caseIndex = index;
            currentCaseId = CurrentCase.id;
            ResetFailedAttempts();
            irisCollimation = 1.0f;
            hasFrozenLih = false;
            isLiveFluoroHeld = false;
            liveFluoroHoldSeconds = 0f;
            tableOrArcHeightOffsetCm = CurrentCase.heightOffsetCm;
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

        // ── Fase 1: identificar el receptor del equipo ──────────────────────

        public void SubmitReceptorComparison(ReceptorType chosen)
        {
            if (CurrentPhase != OpticsPhase.Phase1_ReceptorDiagnosis) return;
            ReceptorType actual = string.Equals(CurrentCase.receptor, "II", StringComparison.OrdinalIgnoreCase)
                ? ReceptorType.ImageIntensifier_II
                : ReceptorType.FlatPanelDetector_FPD;
            if (chosen != actual)
            {
                RegisterFailure("HO_RECEPTOR_MISMATCH",
                    $"Identificó mal el receptor del equipo (era {(actual == ReceptorType.ImageIntensifier_II ? "II" : "FPD")}).",
                    "Dra. Nova: Campo circular con distorsión en corsé (pincushion) o en S: Intensificador de Imagen (II). Campo cuadrado sin distorsión: Detector Plano Digital (FPD).");
                return;
            }
            PassPhase(OpticsPhase.Phase2_CollimationAndLih, actual == ReceptorType.ImageIntensifier_II
                ? "OK: Intensificador de imagen identificado: corrige mentalmente la distorsión de los bordes."
                : "OK: Detector plano identificado: campo cuadrado sin distorsión geométrica.");
        }

        // ── Fase 2: colimación y LIH ────────────────────────────────────────

        public void SetIrisCollimation(float opennessNormalized)
        {
            irisCollimation = Mathf.Clamp(opennessNormalized, 0.15f, 1.0f);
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

            PassPhase(OpticsPhase.Phase3_NonIsocentricCompensation, "OK: Colimación y medición sobre LIH completadas sin radiación innecesaria.");
        }

        // ── Fase 3: compensación de altura al rotar 90° ────────────────────

        public void AdjustVerticalHeightCm(float deltaCm)
        {
            if (CurrentPhase != OpticsPhase.Phase3_NonIsocentricCompensation) return;
            tableOrArcHeightOffsetCm = Mathf.Clamp(tableOrArcHeightOffsetCm + deltaCm, -20f, 20f);
            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayMotorMove();
        }

        public void ShootLateralAfter90Rotation()
        {
            if (CurrentPhase != OpticsPhase.Phase3_NonIsocentricCompensation) return;
            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayBeepXRay();

            if (Mathf.Abs(tableOrArcHeightOffsetCm) > 2.0f)
            {
                RegisterFailure("HO_ISOCENTER_HEIGHT_LOST",
                    $"Disparó la lateral con el hueso {tableOrArcHeightOffsetCm:+0;-0} cm fuera del centro.",
                    "Dra. Nova: Al pasar a lateral la estructura quedó fuera del eje vertical. Compensa la altura hasta centrar el hueso (±2 cm) antes de disparar.");
                return;
            }

            ResetFailedAttempts();
            AddScore(PTS_PHASE_PASSED);
            OnOpticsEvaluated?.Invoke(true, Mathf.Approximately(CurrentCase.heightOffsetCm, 0f)
                ? "OK: Equipo isocéntrico: el hueso siguió centrado al rotar."
                : "OK: Altura compensada en arco no isocéntrico.");

            if (caseIndex + 1 < cases.Length)
            {
                StartCase(caseIndex + 1);
                return;
            }
            if (totalErrorsInRun == 0) AddScore(PTS_PERFECT_BONUS);
            CompleteMinigame(currentScore >= (config != null ? config.passScorePercent : 70f));
        }

        private void PassPhase(OpticsPhase next, string message)
        {
            ResetFailedAttempts();
            AddScore(PTS_PHASE_PASSED);
            CurrentPhase = next;
            OnPhaseChanged?.Invoke(CurrentPhase);
            OnOpticsEvaluated?.Invoke(true, message);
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
                    "RESCATE CLÍNICO - ARQUITECTO DEL HAZ\n\n" +
                    "- Fase 1: II = campo circular con distorsión en corsé o en S. FPD = campo cuadrado sin distorsión.\n" +
                    "- Fase 2: Colima (<=45% apertura), da un pulso corto y mide sobre la pantalla LIH con el pedal suelto.\n" +
                    "- Fase 3: Al rotar 90°, compensa la altura hasta ±2 cm antes de disparar en lateral.");
                return;
            }

            failedAttemptsCount++;
            RecordError(10, code, logMessage);
            OnOpticsEvaluated?.Invoke(false, novaFeedback);
        }
    }
}
