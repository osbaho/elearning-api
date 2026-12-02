using System;
using UnityEngine;
using CArmSimulator.Core;
using CArmSimulator.Domain;
using CArmSimulator.Audio;

namespace CArmSimulator.Minigames.Module03
{
    public enum ConsoleMasterCase
    {
        Case1_MultiBrandAndSsd,
        Case2_MetallicRetractorAbc,
        Case3_PediatricImageGently
    }

    /// <summary>
    /// Module 3 - Minigame 2 (Phase 2): "Maestro de Consola" (M03_MG2_ConsoleMaster)
    ///
    /// Multi-brand console mastery & patient dose protection:
    ///   Case 1: Assigned brand (GE OEC, Philips, Siemens, Ziehm) low-dose pulsed preset + SSD >= 30cm (avoid Cine & Digital Zoom)
    ///   Case 2: Open osteosynthesis Hohmann metallic retractor ABC trap (colimate/reposition or enable Metal Mode)
    ///   Case 3: Pediatric 6-year-old wrist (remove anti-scatter grid, SSD >= 20cm if mini C-arm, 1-4 pps)
    /// </summary>
    public class M03_MG2_ConsoleMaster : MinigameBase
    {
        private const int PTS_CASE_PASSED = 30;
        private const int PTS_PERFECT_BONUS = 10;

        private CArmBrand assignedBrand = CArmBrand.GE_OEC;
        private bool lowDosePulsedSelected = false;
        private bool cineModeSelected = false;
        private bool digitalZoomEnabled = false;
        private float ssdDistanceCm = 22f;

        private bool metalModeActive = false;
        private bool retractorMovedOutOfCenter = false;

        private bool antiScatterGridInstalled = true;
        private int pediatricPulseRatePps = 8;
        private int totalErrorsInRun = 0;

        public ConsoleMasterCase CurrentCase { get; private set; } = ConsoleMasterCase.Case1_MultiBrandAndSsd;
        public CArmBrand AssignedBrand => assignedBrand;
        public float SsdDistanceCm => ssdDistanceCm;
        public bool MetalModeActive => metalModeActive;
        public bool AntiScatterGridInstalled => antiScatterGridInstalled;

        public event Action<ConsoleMasterCase, CArmBrand> OnCaseStarted;
        public event Action<bool, string> OnConsoleEvaluated;

        protected override void InitializeMinigame()
        {
            ResetFailedAttempts();
            totalErrorsInRun = 0;
            assignedBrand = (CArmBrand)UnityEngine.Random.Range(0, 4);
            StartCase(ConsoleMasterCase.Case1_MultiBrandAndSsd);
        }

        public void StartCase(ConsoleMasterCase targetCase)
        {
            CurrentCase = targetCase;
            ResetFailedAttempts();

            lowDosePulsedSelected = false;
            cineModeSelected = false;
            digitalZoomEnabled = false;
            metalModeActive = false;
            retractorMovedOutOfCenter = false;

            if (targetCase == ConsoleMasterCase.Case1_MultiBrandAndSsd)
            {
                ssdDistanceCm = 22f;
            }
            else if (targetCase == ConsoleMasterCase.Case3_PediatricImageGently)
            {
                ssdDistanceCm = 15f;
                antiScatterGridInstalled = true;
                pediatricPulseRatePps = 8;
            }

            OnCaseStarted?.Invoke(CurrentCase, assignedBrand);
        }

        // ── Controls ────────────────────────────────────────────────────────

        public void SelectLowDosePulsedPreset(bool selected)
        {
            lowDosePulsedSelected = selected;
            if (selected) cineModeSelected = false;
            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayUIClick();
        }

        public void SelectCineMode(bool selected)
        {
            cineModeSelected = selected;
            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayUIClick();
        }

        public void SetDigitalZoom(bool enabled)
        {
            digitalZoomEnabled = enabled;
            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayUIClick();
        }

        public void SetSsdDistanceCm(float cm)
        {
            ssdDistanceCm = Mathf.Clamp(cm, 10f, 50f);
            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayUIClick();
        }

        public void SetMetalMode(bool active)
        {
            metalModeActive = active;
            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayUIClick();
        }

        public void RepositionMetallicRetractor(bool outOfCenter)
        {
            retractorMovedOutOfCenter = outOfCenter;
            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayUIClick();
        }

        public void RemoveAntiScatterGrid(bool removed)
        {
            antiScatterGridInstalled = !removed;
            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayUIClick();
        }

        public void SetPediatricPulseRate(int pps)
        {
            pediatricPulseRatePps = Mathf.Clamp(pps, 1, 15);
            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayUIClick();
        }

        // ── Exposure Evaluation ─────────────────────────────────────────────

        public void TriggerConsoleExposure()
        {
            if (!isActive || isCompleted) return;

            if (cineModeSelected)
            {
                RegisterFailure("CM_CINE_MODE_USED",
                    "Activó el Modo Cine en trauma ortopédico (300% dosis).",
                    "Dra. Nova: ¡Modo Cine bloqueado! En traumatología ortopédica el Modo Cine triplica la dosis (300%). Usa el modo pulsado de baja dosis.");
                return;
            }

            switch (CurrentCase)
            {
                case ConsoleMasterCase.Case1_MultiBrandAndSsd:
                    EvaluateCase1();
                    break;
                case ConsoleMasterCase.Case2_MetallicRetractorAbc:
                    EvaluateCase2();
                    break;
                case ConsoleMasterCase.Case3_PediatricImageGently:
                    EvaluateCase3();
                    break;
            }
        }

        private void EvaluateCase1()
        {
            if (!ConsoleBrandModel.IsSsdCompliant(ssdDistanceCm, isMiniCArm: false))
            {
                RegisterFailure("CM_SSD_VIOLATION",
                    "Disparó con distancia foco-piel inferior al mínimo reglamentario (30 cm).",
                    $"Dra. Nova: Distancia foco-piel (SSD) insuficiente ({ssdDistanceCm:F0} cm). En Arco en C estándar el espaciador exige >=30 cm.");
                return;
            }

            if (!lowDosePulsedSelected || digitalZoomEnabled)
            {
                string preset = ConsoleBrandModel.GetRecommendedLowDosePreset(assignedBrand);
                OnConsoleEvaluated?.Invoke(false,
                    $"Dra. Nova: Configura la consola {assignedBrand} en '{preset}' y desactiva el zoom digital para no perder campo ni elevar dosis.");
                return;
            }

            ResetFailedAttempts();
            AddScore(PTS_CASE_PASSED);
            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayBeepXRay();
            OnConsoleEvaluated?.Invoke(true, $"OK: Consola {assignedBrand} y SSD >=30 cm configuradas correctamente.");
            StartCase(ConsoleMasterCase.Case2_MetallicRetractorAbc);
        }

        private void EvaluateCase2()
        {
            if (!metalModeActive && !retractorMovedOutOfCenter)
            {
                RegisterFailure("CM_ABC_METAL_OVERDRIVE",
                    "Disparó con el separador metálico centrado en el ABC sin colimar ni activar Metal Mode.",
                    "Dra. Nova: ¡Trampa del ABC! El separador de Hohmann en el centro dispara el Control Automático de Brillo al rojo. Activa Metal Mode o retíralo del centro.");
                return;
            }

            ResetFailedAttempts();
            AddScore(PTS_CASE_PASSED);
            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayBeepXRay();
            OnConsoleEvaluated?.Invoke(true, "OK: Sobreimpulso del ABC evitado correctamente ante metal quirúrgico.");
            StartCase(ConsoleMasterCase.Case3_PediatricImageGently);
        }

        private void EvaluateCase3()
        {
            if (antiScatterGridInstalled)
            {
                RegisterFailure("CM_PEDIATRIC_GRID_LEFT_IN",
                    "Mantuvo la rejilla antidifusora puesta en paciente pediátrico/extremidad delgada.",
                    "Dra. Nova: ¡Protocolo Image Gently! En pacientes pediátricos o extremidades delgadas debes desmontar la rejilla antidifusora del detector.");
                return;
            }

            if (!ConsoleBrandModel.IsSsdCompliant(ssdDistanceCm, isMiniCArm: true))
            {
                RegisterFailure("CM_SSD_VIOLATION",
                    "Disparó con distancia foco-piel inferior al mínimo reglamentario (20 cm en mini arco).",
                    $"Dra. Nova: Respeta al menos 20 cm de distancia foco-piel (actual: {ssdDistanceCm:F0} cm).");
                return;
            }

            if (pediatricPulseRatePps < 1 || pediatricPulseRatePps > 4)
            {
                OnConsoleEvaluated?.Invoke(false, "Dra. Nova: En pediatría (muñeca de 6 años) reduce la frecuencia pulsada a 1-4 pps.");
                return;
            }

            ResetFailedAttempts();
            AddScore(PTS_CASE_PASSED);
            if (totalErrorsInRun == 0) AddScore(PTS_PERFECT_BONUS);

            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayBeepXRay();
            OnConsoleEvaluated?.Invoke(true, "OK: Caso pediátrico Image Gently completado con mínima dosis.");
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
                    "RESCATE CLÍNICO - MAESTRO DE CONSOLA\n\n" +
                    $"- Caso 1 ({assignedBrand}): Usa modo pulsado de baja dosis, SSD >=30 cm, sin Modo Cine ni zoom digital.\n" +
                    "- Caso 2 (Metal): Activa Metal Mode o retira el separador del centro del ABC.\n" +
                    "- Caso 3 (Pediátrico): Desmonta la rejilla antidifusora, SSD >=20 cm y fija 1-4 pps.");
                return;
            }

            failedAttemptsCount++;
            RecordError(10, code, logMessage);
            OnConsoleEvaluated?.Invoke(false, novaFeedback);
        }
    }
}
