using System;
using UnityEngine;
using CArmSimulator.Core;
using CArmSimulator.Domain;
using CArmSimulator.Audio;

namespace CArmSimulator.Minigames.Module03
{
    /// <summary>Pasos de cada caso (el nombre se conserva por compatibilidad con el HUD).</summary>
    public enum ConsoleMasterCase
    {
        Case1_MultiBrandAndSsd,
        Case2_MetallicRetractorAbc,
        Case3_PediatricImageGently
    }

    /// <summary>Caso clínico del Maestro de Consola (lo sortea la plataforma; banco m3_s2.json).</summary>
    [Serializable]
    public class ConsoleClinicalCase
    {
        public string id;
        public string title;
        public string context;
        /// <summary>Marca de la consola: GE_OEC, Philips, Siemens o Ziehm.</summary>
        public string brand;
        /// <summary>Mini arco en C: la SSD mínima es 20 cm (30 cm en el arco estándar).</summary>
        public bool miniCArm;
        /// <summary>El metal del centro del campo se puede retirar (separador); si no (implante), solo queda Metal Mode.</summary>
        public bool metalRemovable;
        /// <summary>Paciente pediátrico o extremidad delgada: sin rejilla y 1-4 pps. Si no (pieza gruesa de adulto), la rejilla se mantiene.</summary>
        public bool pediatric;
    }

    /// <summary>
    /// Module 3 - Minigame 2 (Phase 2): "Maestro de Consola" (M03_MG2_ConsoleMaster)
    ///
    /// 3 casos por partida. En cada caso:
    ///   1. Consola de la marca del caso en su modo pulsado de baja dosis, sin Modo Cine ni zoom digital y con la
    ///      SSD mínima del equipo (30 cm estándar, 20 cm mini arco).
    ///   2. Metal en el centro del ABC: retirarlo si es un separador o activar Metal Mode; si es un implante, solo Metal Mode.
    ///   3. Imagen del paciente: pediátrico o extremidad delgada sin rejilla y a 1-4 pps; pieza gruesa de adulto con rejilla.
    /// Puntaje: 10 por paso (3 casos × 3 pasos = 90) + 10 sin errores.
    /// </summary>
    public class M03_MG2_ConsoleMaster : MinigameBase
    {
        private const int PTS_CASE_PASSED = 10;
        private const int PTS_PERFECT_BONUS = 10;

        [Serializable] private class CaseList { public ConsoleClinicalCase[] cases; }

        private ConsoleClinicalCase[] cases = Array.Empty<ConsoleClinicalCase>();
        private int caseIndex;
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
        public ConsoleClinicalCase CurrentClinicalCase => caseIndex < cases.Length ? cases[caseIndex] : null;
        public int CaseIndex => caseIndex;
        public int CaseCount => cases.Length;
        public CArmBrand AssignedBrand => assignedBrand;
        public float SsdDistanceCm => ssdDistanceCm;
        public bool MetalModeActive => metalModeActive;
        public bool AntiScatterGridInstalled => antiScatterGridInstalled;
        public float MinSsdCm => CurrentClinicalCase != null && CurrentClinicalCase.miniCArm
            ? ConsoleBrandModel.MINI_CARM_MIN_SSD_CM : ConsoleBrandModel.STANDARD_MIN_SSD_CM;

        public event Action<ConsoleMasterCase, CArmBrand> OnCaseStarted;
        public event Action<bool, string> OnConsoleEvaluated;

        protected override void InitializeMinigame()
        {
            ResetFailedAttempts();
            totalErrorsInRun = 0;
            cases = JsonUtility.FromJson<CaseList>(casesJson ?? "{}")?.cases ?? Array.Empty<ConsoleClinicalCase>();
            if (cases.Length == 0)
            {
                cases = new[] { new ConsoleClinicalCase { id = "sin_caso", title = "Caso de práctica", context = "", brand = "GE_OEC", miniCArm = false, metalRemovable = true, pediatric = true } };
            }
            StartClinicalCase(0);
        }

        private void StartClinicalCase(int index)
        {
            caseIndex = index;
            currentCaseId = CurrentClinicalCase.id;
            assignedBrand = Enum.TryParse(CurrentClinicalCase.brand, out CArmBrand parsed) ? parsed : CArmBrand.GE_OEC;
            antiScatterGridInstalled = true;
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
                ssdDistanceCm = 15f;
            }
            else if (targetCase == ConsoleMasterCase.Case3_PediatricImageGently)
            {
                ssdDistanceCm = 15f;
                antiScatterGridInstalled = true;
                pediatricPulseRatePps = 8;
            }
            OnCaseStarted?.Invoke(CurrentCase, assignedBrand);
        }

        public void SelectLowDosePulsedPreset(bool selected)
        {
            lowDosePulsedSelected = selected;
            if (selected) cineModeSelected = false;
        }

        public void SelectCineMode(bool selected)
        {
            cineModeSelected = selected;
            if (selected) lowDosePulsedSelected = false;
        }

        public void SetDigitalZoom(bool enabled) => digitalZoomEnabled = enabled;
        public void SetSsdDistanceCm(float cm) => ssdDistanceCm = Mathf.Clamp(cm, 10f, 50f);
        public void SetMetalMode(bool active) => metalModeActive = active;
        public void RepositionMetallicRetractor(bool outOfCenter) => retractorMovedOutOfCenter = outOfCenter;
        public void RemoveAntiScatterGrid(bool removed) => antiScatterGridInstalled = !removed;
        public void SetPediatricPulseRate(int pps) => pediatricPulseRatePps = Mathf.Clamp(pps, 1, 15);

        public void TriggerConsoleExposure()
        {
            if (!isActive || isCompleted) return;
            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayBeepXRay();

            if (cineModeSelected)
            {
                RegisterFailure("CM_CINE_MODE_USED",
                    "Activó el Modo Cine en trauma ortopédico (300% dosis).",
                    "Dra. Nova: ¡Modo Cine bloqueado! En traumatología ortopédica el Modo Cine triplica la dosis (300%). Usa el modo pulsado de baja dosis.");
                return;
            }

            switch (CurrentCase)
            {
                case ConsoleMasterCase.Case1_MultiBrandAndSsd: EvaluateConsoleSetup(); break;
                case ConsoleMasterCase.Case2_MetallicRetractorAbc: EvaluateMetal(); break;
                case ConsoleMasterCase.Case3_PediatricImageGently: EvaluatePatientImaging(); break;
            }
        }

        private void EvaluateConsoleSetup()
        {
            if (ssdDistanceCm < MinSsdCm)
            {
                RegisterFailure("CM_SSD_VIOLATION",
                    $"Disparó con SSD de {ssdDistanceCm:F0} cm (mínimo {MinSsdCm:F0} cm en este equipo).",
                    $"Dra. Nova: Distancia foco-piel insuficiente ({ssdDistanceCm:F0} cm). En {(CurrentClinicalCase.miniCArm ? "mini arco" : "arco estándar")} el mínimo es {MinSsdCm:F0} cm.");
                return;
            }
            if (!lowDosePulsedSelected || digitalZoomEnabled)
            {
                string preset = ConsoleBrandModel.GetRecommendedLowDosePreset(assignedBrand);
                OnConsoleEvaluated?.Invoke(false,
                    $"Dra. Nova: Configura la consola {assignedBrand} en '{preset}' y desactiva el zoom digital para no perder campo ni elevar dosis.");
                return;
            }
            PassStep(ConsoleMasterCase.Case2_MetallicRetractorAbc, $"OK: Consola {assignedBrand} en baja dosis y SSD de {ssdDistanceCm:F0} cm.");
        }

        private void EvaluateMetal()
        {
            bool removable = CurrentClinicalCase.metalRemovable;
            if (!removable && retractorMovedOutOfCenter && !metalModeActive)
            {
                RegisterFailure("CM_IMPLANT_NOT_REMOVABLE",
                    "Intentó retirar del campo un implante ya fijado en lugar de activar Metal Mode.",
                    "Dra. Nova: El metal del centro es un implante fijado: no se puede retirar. Activa Metal Mode para que el ABC no suba la dosis.");
                return;
            }
            if (!metalModeActive && !retractorMovedOutOfCenter)
            {
                RegisterFailure("CM_ABC_METAL_OVERDRIVE",
                    "Disparó con metal en el centro del ABC sin activar Metal Mode ni retirarlo.",
                    removable
                        ? "Dra. Nova: ¡Trampa del ABC! El separador en el centro dispara el Control Automático de Brillo. Activa Metal Mode o retíralo del centro."
                        : "Dra. Nova: ¡Trampa del ABC! El implante en el centro dispara el Control Automático de Brillo. Activa Metal Mode.");
                return;
            }
            PassStep(ConsoleMasterCase.Case3_PediatricImageGently, "OK: Sobreimpulso del ABC evitado ante el metal quirúrgico.");
        }

        private void EvaluatePatientImaging()
        {
            bool pediatric = CurrentClinicalCase.pediatric;
            if (pediatric && antiScatterGridInstalled)
            {
                RegisterFailure("CM_PEDIATRIC_GRID_LEFT_IN",
                    "Mantuvo la rejilla antidifusora en un paciente pediátrico o extremidad delgada.",
                    "Dra. Nova: ¡Image Gently! En pediatría o extremidades delgadas desmonta la rejilla antidifusora: casi no hay dispersión y la rejilla duplica la dosis.");
                return;
            }
            if (!pediatric && !antiScatterGridInstalled)
            {
                RegisterFailure("CM_GRID_REMOVED_THICK_PART",
                    "Retiró la rejilla en una pieza gruesa de adulto.",
                    "Dra. Nova: En una pieza gruesa la dispersión es alta: sin rejilla la imagen pierde contraste. Mantén la rejilla.");
                return;
            }
            if (ssdDistanceCm < MinSsdCm)
            {
                RegisterFailure("CM_SSD_VIOLATION",
                    $"Disparó con SSD de {ssdDistanceCm:F0} cm (mínimo {MinSsdCm:F0} cm en este equipo).",
                    $"Dra. Nova: Respeta al menos {MinSsdCm:F0} cm de distancia foco-piel (actual: {ssdDistanceCm:F0} cm).");
                return;
            }
            if (pediatric && (pediatricPulseRatePps < 1 || pediatricPulseRatePps > 4))
            {
                OnConsoleEvaluated?.Invoke(false, "Dra. Nova: En pediatría reduce la frecuencia pulsada a 1-4 pps.");
                return;
            }
            if (!pediatric && pediatricPulseRatePps > 8)
            {
                OnConsoleEvaluated?.Invoke(false, "Dra. Nova: Aun en adulto, usa una frecuencia pulsada baja (hasta 8 pps).");
                return;
            }

            ResetFailedAttempts();
            AddScore(PTS_CASE_PASSED);
            OnConsoleEvaluated?.Invoke(true, pediatric
                ? "OK: Image Gently: sin rejilla, SSD correcta y 1-4 pps."
                : "OK: Pieza gruesa con rejilla, SSD correcta y pulsado bajo.");

            if (caseIndex + 1 < cases.Length)
            {
                StartClinicalCase(caseIndex + 1);
                return;
            }
            if (totalErrorsInRun == 0) AddScore(PTS_PERFECT_BONUS);
            CompleteMinigame(currentScore >= (config != null ? config.passScorePercent : 70f));
        }

        private void PassStep(ConsoleMasterCase next, string message)
        {
            ResetFailedAttempts();
            AddScore(PTS_CASE_PASSED);
            OnConsoleEvaluated?.Invoke(true, message);
            StartCase(next);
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
                    "RESCATE CLÍNICO - MAESTRO DE CONSOLA\n\n" +
                    $"- Paso 1 ({assignedBrand}): modo pulsado de baja dosis, sin Modo Cine ni zoom, SSD >= 30 cm (20 cm en mini arco).\n" +
                    "- Paso 2 (Metal): retira el separador o activa Metal Mode; con un implante fijado, solo Metal Mode.\n" +
                    "- Paso 3: pediátrico o extremidad delgada sin rejilla y 1-4 pps; pieza gruesa de adulto con rejilla.");
                return;
            }

            failedAttemptsCount++;
            RecordError(10, code, logMessage);
            OnConsoleEvaluated?.Invoke(false, novaFeedback);
        }
    }
}
