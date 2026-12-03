using System;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using CArmSimulator.Core;
using CArmSimulator.Domain;
using CArmSimulator.Minigames.Module02;

namespace CArmSimulator.UI.Binders
{
    public class Module02HudBinder : IModuleHudBinder
    {
        private ModuleSceneHudController host;
        private Transform root;
        private M02_MG1_DoseSentinel mg1;
        private M02_MG2_ShieldInspector mg2;
        private M02_MG3_ScatterZone5P mg3;

        public void BuildPhaseWorkspace(ModuleSceneHudController hudHost, Transform workspaceRoot, int phase, MinigameBase controller)
        {
            host = hudHost;
            root = workspaceRoot;

            if (phase == 1 && controller is M02_MG1_DoseSentinel d) { mg1 = d; BindMG1(); }
            else if (phase == 2 && controller is M02_MG2_ShieldInspector s) { mg2 = s; BindMG2(); }
            else if (phase == 3 && controller is M02_MG3_ScatterZone5P z) { mg3 = z; BindMG3(); }
        }

        public void Unbind()
        {
            if (mg1 != null)
            {
                mg1.OnScenarioStarted -= HandleMg1Scenario;
                mg1.OnDosimetryUpdated -= HandleMg1Dosimetry;
                mg1.OnInterventionEvaluated -= HandleEvaluated;
            }
            if (mg2 != null)
            {
                mg2.OnStageChanged -= HandleMg2Stage;
                mg2.OnInspectionEvaluated -= HandleEvaluated;
            }
            if (mg3 != null)
            {
                mg3.OnCaseStarted -= HandleMg3Case;
                mg3.OnChecklistProgressed -= HandleMg3Checklist;
                mg3.OnShotEvaluated -= HandleEvaluated;
            }
        }

        private void HandleEvaluated(bool ok, string msg)
        {
            if (host != null) host.ShowDraNovaDialog(ok ? "QUIRÓFANO // VERIFICADO" : "QUIRÓFANO // ALERTA CLÍNICA", msg,
                ok ? NovaCardTone.GreenSuccess : NovaCardTone.RedDanger);
        }

        // ── MG1: DoseSentinel ───────────────────────────────────────────────
        private TMP_Text mg1CaseHeader;
        private TMP_Text mg1SemaphoreLabel;
        private Button mg1BtnCont;
        private Button mg1BtnPulsed;
        private Slider mg1DistSlider;
        private Toggle mg1BioToggle;

        private static string FormatMg1Dist(float v) =>
            $"{v:F1} m (Factor x{DosimetryMonitorModel.CalculateInverseSquareFactor(v):F2})";

        private void BindMG1()
        {
            var col = CyanNeonUiFactory.CreateVerticalSection("M2_MG1", root, 8f);
            CyanNeonUiFactory.CreateText("Title", col.transform, "CENTINELA DOSIMÉTRICO (ICRP 118)", 19, CyanNeonUiFactory.CyanNeon);
            mg1CaseHeader = CyanNeonUiFactory.CreateText("CaseHdr", col.transform, "", 14, CyanNeonUiFactory.GreenSuccess, minHeight: 60f);
            mg1SemaphoreLabel = CyanNeonUiFactory.CreateText("SemLbl", col.transform, "SEMÁFORO: VERDE | CRISTALINO: 0.0 / 20 mSv", 16, CyanNeonUiFactory.TextLight, minHeight: 34f);
            // Etiqueta nueva: el primer aviso de dosimetría debe pintarla aunque los valores coincidan con los anteriores
            mg1LastSemaphore = -1;
            mg1LastLensTenths = int.MinValue;
            mg1LastDistTenths = int.MinValue;

            var rowMode = CyanNeonUiFactory.CreateHorizontalRow("RowMode", col.transform, 44f);
            mg1BtnCont = CyanNeonUiFactory.CreateButton("BtnCont", rowMode.transform, "Modo Continuo", CyanNeonUiFactory.BtnDarkBg, CyanNeonUiFactory.TextLight, () =>
            {
                mg1.SetPulsedMode(false);
                RefreshMg1ModeButtons();
            });
            mg1BtnPulsed = CyanNeonUiFactory.CreateButton("BtnPulsed", rowMode.transform, "Modo Pulsado", CyanNeonUiFactory.BtnDarkBg, CyanNeonUiFactory.TextLight, () =>
            {
                mg1.SetPulsedMode(true);
                RefreshMg1ModeButtons();
            });
            CyanNeonUiFactory.ShuffleLastChildren(rowMode.transform, 2);

            mg1DistSlider = CyanNeonUiFactory.CreateLabeledSlider("DistSlider", col.transform, "Distancia del Ayudante (mínima que cumple el límite)", 0.5f, 3.0f, 0.8f, false,
                FormatMg1Dist,
                v => mg1.SetTeamDistance(v));

            mg1BioToggle = CyanNeonUiFactory.CreateToggle("BioToggle", col.transform, "Activar Biofeedback Activo Inalámbrico", false,
                on => { if (on) mg1.EnableActiveBiofeedback(); });

            CyanNeonUiFactory.CreateButton("BtnConfirm", col.transform, "CONFIRMAR INTERVENCIÓN ALARA",
                new Color(0f, 0.45f, 0.62f, 1f), CyanNeonUiFactory.TextLight, () =>
                {
                    if (host != null) host.TriggerFluoroPulseVisual();
                    mg1.ConfirmAlaraIntervention();
                }, height: 50f);

            mg1.OnScenarioStarted += HandleMg1Scenario;
            mg1.OnDosimetryUpdated += HandleMg1Dosimetry;
            mg1.OnInterventionEvaluated += HandleEvaluated;

            if (mg1.CurrentScenario != null) HandleMg1Scenario(mg1.CurrentCaseIndex, mg1.CurrentScenario);
        }

        private void RefreshMg1ModeButtons()
        {
            if (mg1 == null) return;
            CyanNeonUiFactory.SetButtonSelected(mg1BtnCont, mg1.IsContinuousMode);
            CyanNeonUiFactory.SetButtonSelected(mg1BtnPulsed, !mg1.IsContinuousMode);
        }

        private void HandleMg1Scenario(int idx, M02_MG1_DoseSentinel.DoseScenario sc)
        {
            if (mg1CaseHeader != null && sc != null)
                mg1CaseHeader.text = $"CASO {idx + 1}/{mg1.CaseCount}: {sc.title}\n{sc.context}\nDosímetro activo: {sc.measuredRateUSvH:0.##} µSv/h a {sc.referenceDistanceMeters:0.##} m. Límite del ayudante: {sc.limitRateUSvH:0.##} µSv/h.";
            if (mg1DistSlider != null && sc != null)
                CyanNeonUiFactory.SyncSliderWithoutNotify(mg1DistSlider, "Distancia del Ayudante (mínima que cumple el límite)", FormatMg1Dist, sc.initialDistanceMeters);
            if (mg1BioToggle != null)
                mg1BioToggle.SetIsOnWithoutNotify(false);
            RefreshMg1ModeButtons();
        }

        // Último estado mostrado: el evento llega en cada cuadro, pero el texto solo cambia con el semáforo
        // o con la décima de la dosis o la distancia (evita armar un string y reconstruir el Text por cuadro).
        private int mg1LastSemaphore = -1;
        private int mg1LastLensTenths = int.MinValue;
        private int mg1LastDistTenths = int.MinValue;

        private void HandleMg1Dosimetry(DosimetrySemaphore sem, float lensMsv, float distM)
        {
            if (mg1SemaphoreLabel == null) return;
            int semKey = (int)sem;
            int lensTenths = Mathf.RoundToInt(lensMsv * 10f);
            int distTenths = Mathf.RoundToInt(distM * 10f);
            if (semKey == mg1LastSemaphore && lensTenths == mg1LastLensTenths && distTenths == mg1LastDistTenths) return;
            mg1LastSemaphore = semKey;
            mg1LastLensTenths = lensTenths;
            mg1LastDistTenths = distTenths;

            string semStr = sem == DosimetrySemaphore.Red ? "ROJO" : sem == DosimetrySemaphore.Amber ? "ÁMBAR" : "VERDE";
            mg1SemaphoreLabel.color = sem == DosimetrySemaphore.Red ? CyanNeonUiFactory.RedDanger
                : sem == DosimetrySemaphore.Amber ? CyanNeonUiFactory.AmberTutor : CyanNeonUiFactory.GreenSuccess;
            mg1SemaphoreLabel.text = $"SEMÁFORO: {semStr} | CRISTALINO: {lensMsv:F1} / 20.0 mSv | DIST: {distM:F1} m";
        }

        // ── MG2: ShieldInspector ────────────────────────────────────────────
        private Transform mg2StageContainer;

        private void BindMG2()
        {
            var col = CyanNeonUiFactory.CreateVerticalSection("M2_MG2", root, 8f);
            CyanNeonUiFactory.CreateText("Title", col.transform, "ESCÁNER DE BLINDAJE Y GESTACIÓN", 19, CyanNeonUiFactory.CyanNeon);
            mg2StageContainer = CyanNeonUiFactory.CreateVerticalSection("StageV", col.transform, 6f).transform;

            mg2.OnStageChanged += HandleMg2Stage;
            mg2.OnInspectionEvaluated += HandleEvaluated;
            HandleMg2Stage(mg2.CurrentStage);
        }

        private void HandleMg2Stage(ShieldInspectionStage stage)
        {
            for (int i = mg2StageContainer.childCount - 1; i >= 0; i--)
                UnityEngine.Object.Destroy(mg2StageContainer.GetChild(i).gameObject);

            var shieldCase = mg2.CurrentCase;
            if (shieldCase != null)
            {
                CyanNeonUiFactory.CreateText("CaseHdr", mg2StageContainer, $"CASO {mg2.CaseIndex + 1}/{mg2.CaseCount}: {shieldCase.title}", 15, CyanNeonUiFactory.AmberTutor);
                if (!string.IsNullOrEmpty(shieldCase.context))
                    CyanNeonUiFactory.CreateText("CaseCtx", mg2StageContainer, shieldCase.context, 13, CyanNeonUiFactory.TextLight);
            }

            if (stage == ShieldInspectionStage.Stage1_ApronScanning)
            {
                CyanNeonUiFactory.CreateText("Sub", mg2StageContainer, "Etapa 1/3: Escanea los delantales y decide qué hacer con cada uno:", 15, CyanNeonUiFactory.GreenSuccess);
                // Un mismo orden de opciones para los 4 delantales (desordenado en cada partida): si cada
                // fila tuviera el suyo, las columnas cambiarían de significado de una fila a otra
                int[] optionOrder = { 0, 1, 2 };
                for (int k = optionOrder.Length - 1; k > 0; k--)
                {
                    int j = UnityEngine.Random.Range(0, k + 1);
                    (optionOrder[k], optionOrder[j]) = (optionOrder[j], optionOrder[k]);
                }
                for (int i = 0; i < mg2.Aprons.Count; i++)
                {
                    int idx = i;
                    var a = mg2.Aprons[idx];
                    // Nombre del delantal a todo el ancho y las 3 opciones debajo: en una sola fila de 4
                    // columnas el nombre se cortaba y el texto quedaba diminuto
                    var scanRow = CyanNeonUiFactory.CreateHorizontalRow($"ApronScan_{idx}", mg2StageContainer, 38f, 4f);
                    var row = CyanNeonUiFactory.CreateHorizontalRow($"ApronRow_{idx}", mg2StageContainer, 40f, 4f);
                    var scanBtn = CyanNeonUiFactory.CreateButton("Scan", scanRow.transform, $"{a.label} [Escanear]", CyanNeonUiFactory.BtnDarkBg, CyanNeonUiFactory.CyanNeon, null, 38f, 15);
                    var scanTxt = scanBtn.GetComponentInChildren<TMP_Text>();
                    Button hangBtn = null, foldBtn = null, discBtn = null;
                    void MarkRowResolvedIfDone()
                    {
                        if (!a.isResolved) return;
                        scanTxt.text = $"{a.label} [OK: LISTO]";
                        scanTxt.color = CyanNeonUiFactory.GreenSuccess;
                        scanBtn.interactable = false;
                        if (hangBtn != null) hangBtn.interactable = false;
                        if (foldBtn != null) foldBtn.interactable = false;
                        if (discBtn != null) discBtn.interactable = false;
                    }

                    scanBtn.onClick.AddListener(() =>
                    {
                        mg2.ScanApron(idx);
                        if (host != null) host.TriggerFluoroPulseVisual();
                        scanTxt.text = a.hasInternalCracks ? "GRIETAS EN PLOMO" : "Íntegro 0.5mm Pb";
                        scanTxt.color = a.hasInternalCracks ? CyanNeonUiFactory.RedDanger : CyanNeonUiFactory.GreenSuccess;
                    });
                    hangBtn = CyanNeonUiFactory.CreateButton("Hang", row.transform, "Percha Curva", CyanNeonUiFactory.BtnDarkBg, CyanNeonUiFactory.TextLight, () => { mg2.ResolveApron(idx, ApronStorageAction.HangOnCurvedRack); MarkRowResolvedIfDone(); }, 40f, 14);
                    foldBtn = CyanNeonUiFactory.CreateButton("Fold", row.transform, "Doblar en Silla", CyanNeonUiFactory.BtnDarkBg, CyanNeonUiFactory.TextLight, () => { mg2.ResolveApron(idx, ApronStorageAction.FoldOnChair); MarkRowResolvedIfDone(); }, 40f, 14);
                    discBtn = CyanNeonUiFactory.CreateButton("Disc", row.transform, "Descartar", CyanNeonUiFactory.BtnDarkBg, CyanNeonUiFactory.TextLight, () => { mg2.ResolveApron(idx, ApronStorageAction.DiscardDamaged); MarkRowResolvedIfDone(); }, 40f, 14);
                    hangBtn.transform.SetSiblingIndex(optionOrder[0]);
                    foldBtn.transform.SetSiblingIndex(optionOrder[1]);
                    discBtn.transform.SetSiblingIndex(optionOrder[2]);
                    MarkRowResolvedIfDone();
                }
            }
            else if (stage == ShieldInspectionStage.Stage2_SanitationAndGestation)
            {
                CyanNeonUiFactory.CreateText("Sub", mg2StageContainer, "Etapa 2/3: Collarín compartido y protección del equipo de este caso (gestante: límite 1 mSv):", 15, CyanNeonUiFactory.GreenSuccess);
                Button sanBtn = null;
                sanBtn = CyanNeonUiFactory.CreateButton("Sanitize", mg2StageContainer, "1. Desinfectar Collarín Tiroideo Compartido", CyanNeonUiFactory.BtnDarkBg, CyanNeonUiFactory.CyanNeon, () =>
                {
                    mg2.SanitizeThyroidShield();
                    var st = sanBtn.GetComponentInChildren<TMP_Text>();
                    if (st != null) st.text = "1. OK: Collarín Tiroideo Desinfectado";
                    CyanNeonUiFactory.SetButtonSelected(sanBtn, true);
                });
                CyanNeonUiFactory.CreateToggle("DblApron", mg2StageContainer, "2. Equipar Doble Mandil Envolvente (1.0 mm Pb eq.)", false, v => mg2.EquipGestationalDoubleApron(v));
                CyanNeonUiFactory.CreateToggle("Glasses", mg2StageContainer, "3. Ajustar Gafas Plomadas con Protección Lateral", false, v => mg2.EquipSideShieldGlasses(v));

                var rowDos = CyanNeonUiFactory.CreateHorizontalRow("RowDos", mg2StageContainer, 44f);
                Button dosOutBtn = null, dosInBtn = null;
                dosOutBtn = CyanNeonUiFactory.CreateButton("DosOut", rowDos.transform, "Dosímetro Fetal Fuera del Delantal", CyanNeonUiFactory.BtnDarkBg, CyanNeonUiFactory.TextLight, () =>
                {
                    mg2.SetFetalDosimeterPlacement(FetalDosimeterPlacement.OutsideApron);
                    CyanNeonUiFactory.SetButtonSelected(dosOutBtn, true);
                    CyanNeonUiFactory.SetButtonSelected(dosInBtn, false);
                }, 42f, 14);
                dosInBtn = CyanNeonUiFactory.CreateButton("DosIn", rowDos.transform, "Dosímetro Fetal Bajo el Delantal", CyanNeonUiFactory.BtnDarkBg, CyanNeonUiFactory.TextLight, () =>
                {
                    mg2.SetFetalDosimeterPlacement(FetalDosimeterPlacement.UnderApronAbdomen);
                    CyanNeonUiFactory.SetButtonSelected(dosInBtn, true);
                    CyanNeonUiFactory.SetButtonSelected(dosOutBtn, false);
                }, 42f, 14);
                CyanNeonUiFactory.ShuffleLastChildren(rowDos.transform, 2);

                CyanNeonUiFactory.CreateButton("ConfirmS2", mg2StageContainer, "CONFIRMAR ALISTAMIENTO GESTACIONAL",
                    new Color(0f, 0.45f, 0.62f, 1f), CyanNeonUiFactory.TextLight, () => mg2.ConfirmStage2Equipment(), 48f);
            }
            else
            {
                CyanNeonUiFactory.CreateText("Sub", mg2StageContainer, "Etapa 3/3: Telas estériles DRF de sulfato de bario:", 15, CyanNeonUiFactory.GreenSuccess);
                CyanNeonUiFactory.CreateButton("DrfBorder", mg2StageContainer, "Colocar Manta DRF Bordeando la ROI",
                    CyanNeonUiFactory.BtnDarkBg, CyanNeonUiFactory.TextLight, () => mg2.PlaceDrfDrape(occludesFractureRoi: false), 56f);
                CyanNeonUiFactory.CreateButton("DrfCover", mg2StageContainer, "Colocar Manta DRF Sobre la Fractura",
                    CyanNeonUiFactory.BtnDarkBg, CyanNeonUiFactory.TextLight, () => mg2.PlaceDrfDrape(occludesFractureRoi: true), 56f);
                CyanNeonUiFactory.ShuffleLastChildren(mg2StageContainer, 2);
            }
        }

        // ── MG3: ScatterZone5P ────────────────────────────────────────────
        private Transform mg3Container;
        private TMP_Text mg3ChecklistStatus;

        private void BindMG3()
        {
            var col = CyanNeonUiFactory.CreateVerticalSection("M2_MG3", root, 7f);
            CyanNeonUiFactory.CreateText("Title", col.transform, "ZONA SEGURA 5-P (DISPERSIÓN COMPTON 80/20/2)", 18, CyanNeonUiFactory.CyanNeon);
            mg3Container = CyanNeonUiFactory.CreateVerticalSection("Mg3StageV", col.transform, 7f).transform;

            mg3.OnCaseStarted += HandleMg3Case;
            mg3.OnChecklistProgressed += HandleMg3Checklist;
            mg3.OnShotEvaluated += HandleEvaluated;

            if (mg3.CurrentCase != null) HandleMg3Case(mg3.CurrentCaseIndex, mg3.CurrentCase);
        }

        private void HandleMg3Case(int idx, M02_MG3_ScatterZone5P.TacticalCase c)
        {
            if (mg3Container == null || c == null) return;
            for (int i = mg3Container.childCount - 1; i >= 0; i--)
                UnityEngine.Object.Destroy(mg3Container.GetChild(i).gameObject);

            CyanNeonUiFactory.CreateText("CaseHdr", mg3Container, $"CASO {idx + 1}/{mg3.CaseCount}: {c.title}", 15, CyanNeonUiFactory.AmberTutor);
            if (!string.IsNullOrEmpty(c.context))
                CyanNeonUiFactory.CreateText("CaseCtx", mg3Container, c.context, 13, CyanNeonUiFactory.TextLight);

            var rowPos = CyanNeonUiFactory.CreateHorizontalRow("RowPos", mg3Container, 42f);
            Button sideTubeBtn = null, sideIntBtn = null;
            void RefreshSideBtns()
            {
                CyanNeonUiFactory.SetButtonSelected(sideTubeBtn, !mg3.TeamOnIntensifierSide);
                CyanNeonUiFactory.SetButtonSelected(sideIntBtn, mg3.TeamOnIntensifierSide);
            }
            sideTubeBtn = CyanNeonUiFactory.CreateButton("SideTube", rowPos.transform, "Equipo del Lado del Tubo", CyanNeonUiFactory.BtnDarkBg, CyanNeonUiFactory.TextLight, () => { mg3.MoveTeamToIntensifierSide(false); RefreshSideBtns(); }, 40f, 14);
            sideIntBtn = CyanNeonUiFactory.CreateButton("SideInt", rowPos.transform, "Equipo del Lado del Intensificador", CyanNeonUiFactory.BtnDarkBg, CyanNeonUiFactory.TextLight, () => { mg3.MoveTeamToIntensifierSide(true); RefreshSideBtns(); }, 40f, 14);
            CyanNeonUiFactory.ShuffleLastChildren(rowPos.transform, 2);
            RefreshSideBtns();

            CyanNeonUiFactory.CreateToggle("Perim", mg3Container, "Retirar personal sin EPP fuera del perímetro de 2 m (6 pies)", mg3.UnshieldedBeyond2m, v => mg3.SetUnshieldedPerimeterCleared(v));
            CyanNeonUiFactory.CreateToggle("TubeDown", mg3Container, "Verificar tubo emisor debajo de la mesa", mg3.TubeUnderTable, v => mg3.SetTubeUnderTable(v));

            mg3ChecklistStatus = CyanNeonUiFactory.CreateText("ChkLbl", mg3Container, $"Checklist 5-P: {mg3.ChecklistStepIndex}/5 completados", 15, CyanNeonUiFactory.AmberTutor);
            var rowChk = CyanNeonUiFactory.CreateHorizontalRow("RowChk", mg3Container, 42f, 4f);
            string[] labels5P = { "1.Posición", "2.Parámet.", "3.Colimac.", "4.Perímetro", "5.Protecc." };
            var chkBtns = new Button[5];
            for (int i = 0; i < 5; i++)
            {
                int step = i + 1;
                int bIdx = i;
                chkBtns[bIdx] = CyanNeonUiFactory.CreateButton($"P{step}", rowChk.transform, labels5P[i], CyanNeonUiFactory.BtnDarkBg, CyanNeonUiFactory.TextLight, () =>
                {
                    mg3.ConfirmChecklistStep(step);
                    for (int k = 0; k < chkBtns.Length; k++)
                        CyanNeonUiFactory.SetButtonSelected(chkBtns[k], k < mg3.ChecklistStepIndex);
                }, 40f, 12);
            }

            var rowFire = CyanNeonUiFactory.CreateHorizontalRow("RowFire", mg3Container, 48f);
            Button vocalBtn = null;
            vocalBtn = CyanNeonUiFactory.CreateButton("Vocal", rowFire.transform, "PROCLAMAR '¡DISPARO!'", new Color(0f, 0.45f, 0.62f, 1f), CyanNeonUiFactory.TextLight, () =>
            {
                mg3.AnnounceVocalShotAlert();
                if (mg3.VocalAlertAnnounced)
                {
                    var vt = vocalBtn.GetComponentInChildren<TMP_Text>();
                    if (vt != null) vt.text = "OK: '¡DISPARO!' PROCLAMADO";
                    CyanNeonUiFactory.SetButtonSelected(vocalBtn, true, CyanNeonUiFactory.GreenSuccess);
                }
            }, 46f, 15);
            CyanNeonUiFactory.CreateButton("Pedal", rowFire.transform, "PISAR PEDAL DE EXPOSICIÓN", new Color(0f, 0.45f, 0.62f, 1f), CyanNeonUiFactory.TextLight, () =>
            {
                if (host != null) host.TriggerFluoroPulseVisual();
                mg3.AttemptPedalExposure();
            }, 46f, 15);
        }

        private void HandleMg3Checklist(int count)
        {
            if (mg3ChecklistStatus != null)
                mg3ChecklistStatus.text = $"Checklist 5-P: {count}/5 verificados";
        }
    }
}
