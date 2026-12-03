using System;
using UnityEngine;
using CArmSimulator.Core;
using CArmSimulator.Domain;
using CArmSimulator.Audio;

namespace CArmSimulator.Minigames.Module02
{
    /// <summary>
    /// Module 2 - Minigame 1 (Phase 1): "Centinela Dosimétrico" (M02_MG1_DoseSentinel)
    ///
    /// Supervises real-time wireless active dosimetry (green/amber/red semaphore for surgeon,
    /// scrub nurse, and eye lens) across 3 progressive surgical scenarios:
    ///   Case 1: Enclavado MIPO Tibial
    ///   Case 2: Reducción de Pelvis
    ///   Case 3: Revisión Prolongada
    /// </summary>
    public class M02_MG1_DoseSentinel : MinigameBase
    {
        private const int PTS_CASE_RESOLVED = 30;
        private const int PTS_PERFECT_BONUS = 10;

        /// <summary>Caso clínico (lo sortea la plataforma; banco m2_s1.json).</summary>
        [Serializable]
        public class DoseScenario
        {
            public string id;
            public string title;
            public string context;
            public float initialProjectedLensMsv;
            public float doseAccumulationRatePerSec;
            public bool startsContinuous;
            public float initialDistanceMeters;
            /// <summary>Tasa medida por el dosímetro activo a referenceDistanceMeters (µSv/h, modo pulsado).</summary>
            public float measuredRateUSvH;
            public float referenceDistanceMeters;
            /// <summary>Tasa máxima operativa para el ayudante (µSv/h).</summary>
            public float limitRateUSvH;

            /// <summary>Distancia mínima que cumple el límite por la ley del inverso del cuadrado.</summary>
            public float RequiredDistanceMeters => limitRateUSvH > 0f
                ? referenceDistanceMeters * Mathf.Sqrt(measuredRateUSvH / limitRateUSvH)
                : DosimetryMonitorModel.SAFE_PERIMETER_METERS;
        }

        [Serializable] private class CaseList { public DoseScenario[] cases; }

        /// <summary>Margen sobre la distancia mínima: más lejos el ayudante ya no puede asistir.</summary>
        public const float DISTANCE_TOLERANCE_ABOVE_M = 0.3f;

        private DoseScenario[] scenarios = Array.Empty<DoseScenario>();

        private int currentCaseIndex = 0;
        private bool isContinuousMode = true;
        private float teamDistanceMeters = 0.8f;
        private bool activeBiofeedbackEnabled = false;
        private float projectedLensDoseMsv = 0f;
        private DosimetrySemaphore currentSemaphore = DosimetrySemaphore.Green;
        private int totalErrorsInRun = 0;

        public int CurrentCaseIndex => currentCaseIndex;
        public int CaseCount => scenarios.Length;
        public DoseScenario CurrentScenario => scenarios != null && currentCaseIndex < scenarios.Length ? scenarios[currentCaseIndex] : null;
        public bool IsContinuousMode => isContinuousMode;
        public float TeamDistanceMeters => teamDistanceMeters;
        public bool ActiveBiofeedbackEnabled => activeBiofeedbackEnabled;
        public float ProjectedLensDoseMsv => projectedLensDoseMsv;
        public DosimetrySemaphore CurrentSemaphore => currentSemaphore;

        public event Action<int, DoseScenario> OnScenarioStarted;
        public event Action<DosimetrySemaphore, float, float> OnDosimetryUpdated;
        public event Action<bool, string> OnInterventionEvaluated;

        protected override void InitializeMinigame()
        {
            ResetFailedAttempts();
            totalErrorsInRun = 0;
            scenarios = JsonUtility.FromJson<CaseList>(casesJson ?? "{}")?.cases ?? Array.Empty<DoseScenario>();
            if (scenarios.Length == 0)
            {
                scenarios = new[] { new DoseScenario { id = "sin_caso", title = "Caso de práctica", context = "", initialProjectedLensMsv = 10.5f, doseAccumulationRatePerSec = 0.18f, startsContinuous = true, initialDistanceMeters = 0.8f, measuredRateUSvH = 4f, referenceDistanceMeters = 1f, limitRateUSvH = 1f } };
            }
            StartScenario(0);
        }

        public void StartScenario(int index)
        {
            if (scenarios == null || index < 0 || index >= scenarios.Length) return;

            currentCaseIndex = index;
            ResetFailedAttempts();
            DoseScenario sc = scenarios[index];
            currentCaseId = sc.id;

            isContinuousMode = sc.startsContinuous;
            teamDistanceMeters = sc.initialDistanceMeters;
            activeBiofeedbackEnabled = false;
            projectedLensDoseMsv = sc.initialProjectedLensMsv;
            UpdateSemaphoreState();

            OnScenarioStarted?.Invoke(index, sc);
            OnDosimetryUpdated?.Invoke(currentSemaphore, projectedLensDoseMsv, teamDistanceMeters);
        }

        protected override void Update()
        {
            base.Update();
            if (!isActive || isCompleted || isPaused || isTimerFrozenByTutor) return;
            if (CurrentScenario == null) return;

            float rate = DosimetryMonitorModel.CalculateOperatorDoseRate(isContinuousMode, teamDistanceMeters, false);
            projectedLensDoseMsv += rate * CurrentScenario.doseAccumulationRatePerSec * Time.deltaTime;

            DosimetrySemaphore previous = currentSemaphore;
            UpdateSemaphoreState();

            if (projectedLensDoseMsv >= DosimetryMonitorModel.ICRP118_ANNUAL_LENS_LIMIT_MSV)
            {
                HandleOcularThresholdExceeded();
                return;
            }

            if (currentSemaphore != previous)
            {
                if (currentSemaphore == DosimetrySemaphore.Red)
                {
                    if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayWarningScatter();
                }
            }

            OnDosimetryUpdated?.Invoke(currentSemaphore, projectedLensDoseMsv, teamDistanceMeters);
        }

        private void UpdateSemaphoreState()
        {
            currentSemaphore = DosimetryMonitorModel.EvaluateSemaphore(projectedLensDoseMsv);
        }

        /// <summary>Switches between continuous fluoroscopy and short pulsed bursts (Time).</summary>
        public void SetPulsedMode(bool pulsed)
        {
            isContinuousMode = !pulsed;
            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayUIClick();
            OnDosimetryUpdated?.Invoke(currentSemaphore, projectedLensDoseMsv, teamDistanceMeters);
        }

        /// <summary>Moves assistants back to target distance (Distance: 1/d²).</summary>
        public void SetTeamDistance(float meters)
        {
            teamDistanceMeters = Mathf.Clamp(meters, 0.5f, 3.0f);
            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayUIClick();
            OnDosimetryUpdated?.Invoke(currentSemaphore, projectedLensDoseMsv, teamDistanceMeters);
        }

        /// <summary>Confirms transition from monthly passive TLD to real-time active biofeedback.</summary>
        public void EnableActiveBiofeedback()
        {
            activeBiofeedbackEnabled = true;
            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayUIClick();
            OnDosimetryUpdated?.Invoke(currentSemaphore, projectedLensDoseMsv, teamDistanceMeters);
        }

        /// <summary>Evaluates the operator's ALARA interventions for the active scenario.</summary>
        public void ConfirmAlaraIntervention()
        {
            if (!isActive || isCompleted) return;

            if (isContinuousMode)
            {
                RegisterFailure("DS_CONTINUOUS_EXPOSURE",
                    "Mantuvo fluoroscopia continua disparando la dosis acumulada.",
                    "Dra. Nova: ¡Alerta de tiempo! Mantienes el pedal en modo continuo. Cambia a ráfagas pulsadas para recortar la emisión hasta un 75%.");
                return;
            }

            float required = CurrentScenario.RequiredDistanceMeters;
            if (teamDistanceMeters < required - 0.05f)
            {
                RegisterFailure("DS_TOO_CLOSE",
                    $"Dejó al ayudante a {teamDistanceMeters:F1} m; el límite se cumple desde {required:F1} m (1/d²).",
                    $"Dra. Nova: A {teamDistanceMeters:F1} m la tasa supera el límite. Calcula con 1/d²: tasa × (distancia medida / distancia nueva)² debe quedar bajo el límite.");
                return;
            }
            if (teamDistanceMeters > required + DISTANCE_TOLERANCE_ABOVE_M)
            {
                RegisterFailure("DS_TOO_FAR",
                    $"Alejó al ayudante a {teamDistanceMeters:F1} m; bastaba con {required:F1} m y desde ahí ya no puede asistir.",
                    $"Dra. Nova: A {teamDistanceMeters:F1} m el ayudante ya no alcanza el campo. Ubícalo a la distancia mínima que cumple el límite (1/d²).");
                return;
            }

            if (!activeBiofeedbackEnabled)
            {
                RegisterFailure("DS_NO_ACTIVE_BIOFEEDBACK",
                    "No activó el monitoreo dosimétrico activo en tiempo real.",
                    "Dra. Nova: Confirma la transición de lectura pasiva mensual a biofeedback activo inalámbrico antes de continuar.");
                return;
            }

            ResetFailedAttempts();
            AddScore(PTS_CASE_RESOLVED);
            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayBeepXRay();
            OnInterventionEvaluated?.Invoke(true,
                $"OK: {CurrentScenario.title}: ayudante a {teamDistanceMeters:F1} m, en pulsado y con biofeedback. Cristalino bajo el límite ICRP 118 (20 mSv/año).");

            AdvanceScenario();
        }

        private void HandleOcularThresholdExceeded()
        {
            projectedLensDoseMsv = 14.5f; // Reset to amber recovery margin with fair reaction window
            RegisterFailure("DS_OCULAR_THRESHOLD",
                "Superó el margen seguro proyectado para cristalino (ICRP 118) sin intervención.",
                "Dra. Nova: ¡Umbral ocular ICRP 118 superado (20 mSv/año)! Intervén de inmediato con pulsos cortos y retroceso a 2 metros.");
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
                    "RESCATE CLÍNICO - CENTINELA DOSIMÉTRICO (ICRP 118 y LEY 1/d²)\n\n" +
                    "1. TIEMPO: Cambia de fluoroscopia continua a ráfagas pulsadas.\n" +
                    "2. DISTANCIA (1/d²): Ubica al ayudante a la distancia mínima donde tasa × (d medida / d nueva)² queda bajo el límite.\n" +
                    "3. BIOFEEDBACK ACTIVO: Activa la lectura inalámbrica en tiempo real para mantener el cristalino bajo 20 mSv/año.");
                return;
            }

            failedAttemptsCount++;
            RecordError(10, code, logMessage);
            OnInterventionEvaluated?.Invoke(false, novaFeedback);
        }

        private void AdvanceScenario()
        {
            int next = currentCaseIndex + 1;
            if (scenarios != null && next < scenarios.Length)
            {
                StartScenario(next);
            }
            else
            {
                if (totalErrorsInRun == 0) AddScore(PTS_PERFECT_BONUS);
                CompleteMinigame(currentScore >= (config != null ? config.passScorePercent : 70f));
            }
        }
    }
}
