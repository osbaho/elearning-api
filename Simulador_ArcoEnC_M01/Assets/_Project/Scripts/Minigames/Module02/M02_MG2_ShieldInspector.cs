using System;
using System.Collections.Generic;
using UnityEngine;
using CArmSimulator.Core;
using CArmSimulator.Audio;

namespace CArmSimulator.Minigames.Module02
{
    public enum ShieldInspectionStage
    {
        Stage1_ApronScanning,
        Stage2_SanitationAndGestation,
        Stage3_DrfDrapesPlacement
    }

    public enum ApronStorageAction
    {
        HangOnCurvedRack,
        FoldOnChair,
        DiscardDamaged
    }

    public enum FetalDosimeterPlacement
    {
        None,
        OutsideApron,
        UnderApronAbdomen
    }

    /// <summary>
    /// Module 2 - Minigame 2 (Phase 2): "Escáner de Blindaje" (M02_MG2_ShieldInspector)
    ///
    /// Pre-surgical PPE quality control station across 3 sequential sub-stages:
    ///   1. Fluoroscopic inspection of 4 lead aprons + proper curved-rack storage
    ///   2. Shared thyroid shield disinfection + gestational double apron (1.0mm Pb) & internal abdominal dosimeter
    ///   3. Sterile barium-sulfate DRF drape placement protecting hands without occluding the fracture ROI
    /// </summary>
    public class M02_MG2_ShieldInspector : MinigameBase
    {
        private const int PTS_STAGE_COMPLETE = 30;
        private const int PTS_PERFECT_BONUS  = 10;

        [Serializable]
        public class ApronSpecimen
        {
            public string id;
            public string label;
            public bool hasInternalCracks;
            public bool isScanned;
            public bool isResolved;
        }

        private readonly List<ApronSpecimen> aprons = new List<ApronSpecimen>();
        private bool thyroidSanitized = false;
        private bool doubleApronEquipped = false;
        private bool leadedGlassesEquipped = false;
        private FetalDosimeterPlacement fetalDosimeter = FetalDosimeterPlacement.None;
        private bool drfPlacedSafely = false;
        private int totalErrorsInRun = 0;

        public ShieldInspectionStage CurrentStage { get; private set; } = ShieldInspectionStage.Stage1_ApronScanning;
        public IReadOnlyList<ApronSpecimen> Aprons => aprons;
        public bool ThyroidSanitized => thyroidSanitized;
        public bool DoubleApronEquipped => doubleApronEquipped;
        public bool LeadedGlassesEquipped => leadedGlassesEquipped;
        public FetalDosimeterPlacement FetalDosimeter => fetalDosimeter;
        public bool DrfPlacedSafely => drfPlacedSafely;

        public event Action<ShieldInspectionStage> OnStageChanged;
        public event Action<string, bool> OnApronScanned;
        public event Action<bool, string> OnInspectionEvaluated;

        protected override void InitializeMinigame()
        {
            ResetFailedAttempts();
            totalErrorsInRun = 0;
            thyroidSanitized = false;
            doubleApronEquipped = false;
            leadedGlassesEquipped = false;
            fetalDosimeter = FetalDosimeterPlacement.None;
            drfPlacedSafely = false;

            aprons.Clear();
            aprons.Add(new ApronSpecimen { id = "APRON_1", label = "Delantal #1 (0.5 mm Pb)", hasInternalCracks = false });
            aprons.Add(new ApronSpecimen { id = "APRON_2", label = "Delantal #2 (Doblado en silla)", hasInternalCracks = true });
            aprons.Add(new ApronSpecimen { id = "APRON_3", label = "Delantal #3 (0.5 mm Pb)", hasInternalCracks = false });
            aprons.Add(new ApronSpecimen { id = "APRON_4", label = "Delantal #4 (Plegado en estante)", hasInternalCracks = true });

            CurrentStage = ShieldInspectionStage.Stage1_ApronScanning;
            OnStageChanged?.Invoke(CurrentStage);
        }

        // ── Stage 1: Apron Fluoroscopic Scan & Storage ──────────────────────

        public void ScanApron(int index)
        {
            if (CurrentStage != ShieldInspectionStage.Stage1_ApronScanning) return;
            if (index < 0 || index >= aprons.Count) return;

            aprons[index].isScanned = true;
            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayBeepXRay();
            OnApronScanned?.Invoke(aprons[index].id, aprons[index].hasInternalCracks);
        }

        public void ResolveApron(int index, ApronStorageAction action)
        {
            if (CurrentStage != ShieldInspectionStage.Stage1_ApronScanning) return;
            if (index < 0 || index >= aprons.Count) return;

            var apron = aprons[index];
            if (!apron.isScanned)
            {
                OnInspectionEvaluated?.Invoke(false, "Dra. Nova: Escanea primero el delantal bajo el arco en C para detectar microfisuras internas.");
                return;
            }

            bool isValid = apron.hasInternalCracks
                ? action == ApronStorageAction.DiscardDamaged
                : action == ApronStorageAction.HangOnCurvedRack;

            if (!isValid)
            {
                RegisterFailure("SI_CRACKED_APRON_APPROVED",
                    "Aprobó o colgó mal un delantal con fisuras internas en el plomo.",
                    "Dra. Nova: ¡Error de control de calidad! Los delantales con grietas internas deben descartarse y los íntegros colgarse estirados en percha curva, nunca doblarse.");
                return;
            }

            apron.isResolved = true;
            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayUIClick();

            foreach (var a in aprons)
            {
                if (!a.isResolved) return;
            }

            ResetFailedAttempts();
            AddScore(PTS_STAGE_COMPLETE);
            CurrentStage = ShieldInspectionStage.Stage2_SanitationAndGestation;
            OnStageChanged?.Invoke(CurrentStage);
            OnInspectionEvaluated?.Invoke(true, "OK: Los 4 delantales fueron inspeccionados y almacenados correctamente.");
        }

        // ── Stage 2: Thyroid Sanitation & Gestational PPE ───────────────────

        public void SanitizeThyroidShield()
        {
            thyroidSanitized = true;
            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayUIClick();
        }

        public void EquipGestationalDoubleApron(bool equipped)
        {
            doubleApronEquipped = equipped;
            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayUIClick();
        }

        public void EquipSideShieldGlasses(bool equipped)
        {
            leadedGlassesEquipped = equipped;
            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayUIClick();
        }

        public void SetFetalDosimeterPlacement(FetalDosimeterPlacement placement)
        {
            fetalDosimeter = placement;
            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayUIClick();
        }

        public void ConfirmStage2Equipment()
        {
            if (CurrentStage != ShieldInspectionStage.Stage2_SanitationAndGestation) return;

            if (!thyroidSanitized)
            {
                RegisterFailure("SI_THYROID_NOT_SANITIZED",
                    "Asignó un protector tiroideo compartido sin desinfección previa.",
                    "Dra. Nova: El collarín tiroideo es de uso compartido y está en contacto directo con la piel del cuello. Desinféctalo antes de asignarlo.");
                return;
            }

            if (!doubleApronEquipped || fetalDosimeter != FetalDosimeterPlacement.UnderApronAbdomen)
            {
                RegisterFailure("SI_GESTATION_DOSIMETER_OUTSIDE",
                    "Colocó el segundo dosímetro fetal por fuera del delantal o omitió el doble blindaje.",
                    "Dra. Nova: Para personal gestante (límite 1 mSv), es obligatorio doble mandil envolvente (1.0 mm Pb eq.) y el segundo dosímetro DEBAJO del mandil a nivel abdominal.");
                return;
            }

            if (!leadedGlassesEquipped)
            {
                OnInspectionEvaluated?.Invoke(false, "Dra. Nova: Ajusta también las gafas plomadas con protección lateral para cuidar el cristalino.");
                return;
            }

            ResetFailedAttempts();
            AddScore(PTS_STAGE_COMPLETE);
            CurrentStage = ShieldInspectionStage.Stage3_DrfDrapesPlacement;
            OnStageChanged?.Invoke(CurrentStage);
            OnInspectionEvaluated?.Invoke(true, "OK: Desinfección tiroidea y blindaje gestacional verificados correctamente.");
        }

        // ── Stage 3: Barium-Sulfate DRF Drapes ──────────────────────────────

        public void PlaceDrfDrape(bool occludesFractureRoi)
        {
            if (CurrentStage != ShieldInspectionStage.Stage3_DrfDrapesPlacement) return;

            if (occludesFractureRoi)
            {
                RegisterFailure("SI_DRF_BLOCKS_ROI",
                    "Colocó la manta DRF tapando directamente el foco de fractura (ROI).",
                    "Dra. Nova: La manta estéril de sulfato de bario (DRF) protege las manos alrededor del campo, pero si tapa el foco de fractura bloqueará la visión y disparará el ABC.");
                return;
            }

            drfPlacedSafely = true;
            ResetFailedAttempts();
            AddScore(PTS_STAGE_COMPLETE);
            if (totalErrorsInRun == 0) AddScore(PTS_PERFECT_BONUS);

            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayBeepXRay();
            OnInspectionEvaluated?.Invoke(true, "OK: Manta DRF posicionada sin ocluir el ROI. ¡Alistamiento de blindaje completado!");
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
                    "RESCATE CLÍNICO - ESCÁNER DE BLINDAJE\n\n" +
                    "- Etapa 1: Descarta los delantales con fisuras internas y cuelga los íntegros en percha curva.\n" +
                    "- Etapa 2: Desinfecta el collarín tiroideo, equipa doble mandil (1.0 mm Pb) y ubica el dosímetro fetal DEBAJO del mandil en el abdomen.\n" +
                    "- Etapa 3: Coloca la manta DRF bordeando la zona quirúrgica sin tapar el hueso fracturado (ROI).");
                return;
            }

            failedAttemptsCount++;
            RecordError(10, code, logMessage);
            OnInspectionEvaluated?.Invoke(false, novaFeedback);
        }
    }
}
