using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using CArmSimulator.Core;
using CArmSimulator.Domain;
using CArmSimulator.Minigames.Module03;

namespace CArmSimulator.UI.Binders
{
    public class Module03HudBinder : IModuleHudBinder
    {
        private ModuleSceneHudController host;
        private Transform root;
        private M03_MG1_HardwareOptics mg1;
        private M03_MG2_ConsoleMaster mg2;
        private M03_MG3_KinematicsNavigator mg3;
        private Transform stageContainer;

        public void BuildPhaseWorkspace(ModuleSceneHudController hudHost, Transform workspaceRoot, int phase, MinigameBase controller)
        {
            host = hudHost;
            root = workspaceRoot;

            if (phase == 1 && controller is M03_MG1_HardwareOptics h) { mg1 = h; BindMG1(); }
            else if (phase == 2 && controller is M03_MG2_ConsoleMaster c) { mg2 = c; BindMG2(); }
            else if (phase == 3 && controller is M03_MG3_KinematicsNavigator k) { mg3 = k; BindMG3(); }
        }

        public void Unbind()
        {
            if (mg1 != null) { mg1.OnPhaseChanged -= RenderMg1Phase; mg1.OnOpticsEvaluated -= HandleEvaluated; }
            if (mg2 != null) { mg2.OnCaseStarted -= RenderMg2Case; mg2.OnConsoleEvaluated -= HandleEvaluated; }
            if (mg3 != null) { mg3.OnMissionStarted -= RenderMg3Mission; mg3.OnKinematicsEvaluated -= HandleEvaluated; }
        }

        private void HandleEvaluated(bool ok, string msg)
        {
            if (host != null) host.ShowDraNovaDialog(ok ? "QUIRÓFANO // VERIFICADO" : "QUIRÓFANO // ALERTA TÉCNICA", msg,
                ok ? NovaCardTone.GreenSuccess : NovaCardTone.RedDanger);
        }

        private void PrepareContainer(string title)
        {
            var col = CyanNeonUiFactory.CreateVerticalSection("M3_Root", root, 8f);
            CyanNeonUiFactory.CreateText("Title", col.transform, title, 19, CyanNeonUiFactory.CyanNeon);
            var panel = CyanNeonUiFactory.CreatePanel("Container", col.transform, Color.clear, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            panel.AddComponent<LayoutElement>().flexibleHeight = 1f;
            stageContainer = CyanNeonUiFactory.CreateVerticalSection("StageV", panel.transform, 8f).transform;
        }

        private void ClearContainer()
        {
            for (int i = stageContainer.childCount - 1; i >= 0; i--)
                Object.Destroy(stageContainer.GetChild(i).gameObject);
        }

        // ── MG1: HardwareOptics ─────────────────────────────────────────────
        private Text heightLbl;
        private Text lihStatusLbl;

        private void BindMG1()
        {
            PrepareContainer("ARQUITECTO DEL HAZ (II vs FPD / LIH)");
            mg1.OnPhaseChanged += RenderMg1Phase;
            mg1.OnOpticsEvaluated += HandleEvaluated;
            RenderMg1Phase(mg1.CurrentPhase);
        }

        private void RenderMg1Phase(OpticsPhase p)
        {
            ClearContainer();
            if (p == OpticsPhase.Phase1_ReceptorDiagnosis)
            {
                CyanNeonUiFactory.CreateText("Sub", stageContainer, "Fase 1/3: Compara ambos receptores al evaluar un clavo recto:", 15, CyanNeonUiFactory.GreenSuccess);
                CyanNeonUiFactory.CreateButton("OptA", stageContainer, "Campo circular con bordes curvos: es el FPD",
                    CyanNeonUiFactory.BtnDarkBg, CyanNeonUiFactory.TextLight, () => mg1.SubmitReceptorComparison(ReceptorType.ImageIntensifier_II), 56f);
                CyanNeonUiFactory.CreateButton("OptB", stageContainer, "Campo cuadrado con bordes rectos: es el FPD",
                    CyanNeonUiFactory.BtnDarkBg, CyanNeonUiFactory.TextLight, () => mg1.SubmitReceptorComparison(ReceptorType.FlatPanelDetector_FPD), 56f);
                CyanNeonUiFactory.ShuffleLastChildren(stageContainer, 2);
            }
            else if (p == OpticsPhase.Phase2_CollimationAndLih)
            {
                CyanNeonUiFactory.CreateText("Sub", stageContainer, "Fase 2/3: Colima el iris (<=45%), da un pulso corto y mide sobre LIH:", 15, CyanNeonUiFactory.GreenSuccess);
                CyanNeonUiFactory.CreateLabeledSlider("Iris", stageContainer, "Apertura Colimador Iris", 0.15f, 1.0f, mg1.IrisCollimation, false,
                    v => $"{v * 100f:F0}% (Meta <=45%)", v =>
                    {
                        mg1.SetIrisCollimation(v);
                        if (host != null) host.SetCollimationVisual(v);
                    });
                if (host != null) host.SetCollimationVisual(mg1.IrisCollimation);

                lihStatusLbl = CyanNeonUiFactory.CreateText("LihLbl", stageContainer,
                    mg1.HasFrozenLih ? "Monitor derecho (LIH): OK: Imagen congelada lista" : "Monitor derecho (LIH): Pendiente de pulso corto",
                    14, mg1.HasFrozenLih ? CyanNeonUiFactory.GreenSuccess : CyanNeonUiFactory.AmberTutor);

                var rowFluoro = CyanNeonUiFactory.CreateHorizontalRow("RowFluoro", stageContainer, 48f);
                CyanNeonUiFactory.CreateButton("Pulse", rowFluoro.transform, "PULSO CORTO", CyanNeonUiFactory.BtnDarkBg, CyanNeonUiFactory.TextLight,
                    () => host.StartCoroutine(ShortFluoroPulse()), 46f, 14);
                var holdBtn = CyanNeonUiFactory.CreateButton("LiveHold", rowFluoro.transform, "MANTENER PEDAL EN VIVO", CyanNeonUiFactory.BtnDarkBg, CyanNeonUiFactory.TextLight,
                    null, 46f, 14);
                CyanNeonUiFactory.ShuffleLastChildren(rowFluoro.transform, 2);
                var trigger = holdBtn.gameObject.AddComponent<EventTrigger>();
                var downEntry = new EventTrigger.Entry { eventID = EventTriggerType.PointerDown };
                downEntry.callback.AddListener(_ =>
                {
                    if (host != null) host.TriggerFluoroPulseVisual();
                    mg1.SetLiveFluoroPedal(true);
                });
                trigger.triggers.Add(downEntry);
                var upEntry = new EventTrigger.Entry { eventID = EventTriggerType.PointerUp };
                upEntry.callback.AddListener(_ => mg1.SetLiveFluoroPedal(false));
                trigger.triggers.Add(upEntry);

                CyanNeonUiFactory.CreateButton("MeasureLih", stageContainer, "MEDIR REDUCCIÓN SOBRE MONITOR LIH",
                    new Color(0f, 0.45f, 0.62f, 1f), CyanNeonUiFactory.TextLight, () => mg1.MeasureReductionOnLihScreen(), 48f);
            }
            else
            {
                if (host != null) host.SetCollimationVisual(1f);
                CyanNeonUiFactory.CreateText("Sub", stageContainer, "Fase 3/3: Compensación vertical tras rotar 90° en arco NO isocéntrico:", 15, CyanNeonUiFactory.GreenSuccess);
                heightLbl = CyanNeonUiFactory.CreateText("HLbl", stageContainer, $"Desviación vertical del hueso: {mg1.TableOrArcHeightOffsetCm:+0.0;-0.0;0.0} cm (Meta ±2 cm)", 16, CyanNeonUiFactory.AmberTutor);
                var rowH = CyanNeonUiFactory.CreateHorizontalRow("RowH", stageContainer, 46f);
                CyanNeonUiFactory.CreateButton("HDown", rowH.transform, "Bajar -4 cm", CyanNeonUiFactory.BtnDarkBg, CyanNeonUiFactory.CyanNeon, () => { mg1.AdjustVerticalHeightCm(-4f); UpdateHLbl(); });
                CyanNeonUiFactory.CreateButton("HUp", rowH.transform, "Subir +4 cm", CyanNeonUiFactory.BtnDarkBg, CyanNeonUiFactory.CyanNeon, () => { mg1.AdjustVerticalHeightCm(4f); UpdateHLbl(); });
                CyanNeonUiFactory.CreateButton("ShootLat", stageContainer, "DISPARAR EN LATERAL 90°", new Color(0f, 0.45f, 0.62f, 1f), CyanNeonUiFactory.TextLight, () => { if (host != null) host.TriggerFluoroPulseVisual(); mg1.ShootLateralAfter90Rotation(); }, 48f);
            }
        }

        private void UpdateHLbl()
        {
            if (heightLbl != null)
                heightLbl.text = $"Desviación vertical del hueso: {mg1.TableOrArcHeightOffsetCm:+0.0;-0.0;0.0} cm (Meta ±2 cm)";
        }

        private IEnumerator ShortFluoroPulse()
        {
            if (host != null) host.TriggerFluoroPulseVisual();
            mg1.SetLiveFluoroPedal(true);
            yield return new WaitForSeconds(0.5f);
            mg1.SetLiveFluoroPedal(false);
            if (lihStatusLbl != null && mg1 != null)
            {
                lihStatusLbl.text = mg1.HasFrozenLih ? "Monitor derecho (LIH): OK: Imagen congelada lista" : "Monitor derecho (LIH): Colima primero a <=45%";
                lihStatusLbl.color = mg1.HasFrozenLih ? CyanNeonUiFactory.GreenSuccess : CyanNeonUiFactory.RedDanger;
            }
        }

        // ── MG2: ConsoleMaster ──────────────────────────────────────────────
        private void BindMG2()
        {
            PrepareContainer("MAESTRO DE CONSOLA (MULTI-MARCA Y ABC)");
            mg2.OnCaseStarted += RenderMg2Case;
            mg2.OnConsoleEvaluated += HandleEvaluated;
            RenderMg2Case(mg2.CurrentCase, mg2.AssignedBrand);
        }

        private void RenderMg2Case(ConsoleMasterCase c, CArmBrand brand)
        {
            ClearContainer();
            string presetName = ConsoleBrandModel.GetRecommendedLowDosePreset(brand);
            CyanNeonUiFactory.CreateText("Brand", stageContainer, $"Consola asignada: {brand} | Modo recomendado: {presetName}", 15, CyanNeonUiFactory.CyanHighContrast);

            if (c == ConsoleMasterCase.Case1_MultiBrandAndSsd)
            {
                CyanNeonUiFactory.CreateText("Sub", stageContainer, "Caso 1/3: Configura modo, SSD y zoom para la menor dosis con imagen diagnóstica:", 14, CyanNeonUiFactory.GreenSuccess);
                var rowM = CyanNeonUiFactory.CreateHorizontalRow("RowM", stageContainer, 44f);
                Button lowBtn = null, cineBtn = null;
                lowBtn = CyanNeonUiFactory.CreateButton("LowDose", rowM.transform, presetName, CyanNeonUiFactory.BtnDarkBg, CyanNeonUiFactory.CyanNeon, () =>
                {
                    mg2.SelectLowDosePulsedPreset(true);
                    CyanNeonUiFactory.SetButtonSelected(lowBtn, true);
                    CyanNeonUiFactory.SetButtonSelected(cineBtn, false);
                }, 42f, 13);
                cineBtn = CyanNeonUiFactory.CreateButton("Cine", rowM.transform, "Modo Cine", CyanNeonUiFactory.BtnDarkBg, CyanNeonUiFactory.TextLight, () =>
                {
                    mg2.SelectCineMode(true);
                    CyanNeonUiFactory.SetButtonSelected(cineBtn, true);
                    CyanNeonUiFactory.SetButtonSelected(lowBtn, false);
                }, 42f, 13);
                CyanNeonUiFactory.CreateToggle("Zoom", stageContainer, "Zoom Digital Activo", false, v => mg2.SetDigitalZoom(v));
                CyanNeonUiFactory.CreateLabeledSlider("SSD", stageContainer, "Distancia Foco-Piel (SSD)", 10f, 50f, mg2.SsdDistanceCm, true, v => $"{v:F0} cm (Mín 30 cm)", v => mg2.SetSsdDistanceCm(v));
            }
            else if (c == ConsoleMasterCase.Case2_MetallicRetractorAbc)
            {
                CyanNeonUiFactory.CreateText("Sub", stageContainer, "Caso 2/3: Separador de Hohmann entra al centro del ABC llevando la dosis al rojo:", 14, CyanNeonUiFactory.GreenSuccess);
                CyanNeonUiFactory.CreateToggle("Metal", stageContainer, "Activar Metal Mode / Bloquear ABC", false, v => mg2.SetMetalMode(v));
                CyanNeonUiFactory.CreateToggle("Retract", stageContainer, "Retirar o Colimar fuera el separador metálico", false, v => mg2.RepositionMetallicRetractor(v));
            }
            else
            {
                CyanNeonUiFactory.CreateText("Sub", stageContainer, "Caso 3/3 (Pediátrico 6 años - Image Gently): Muñeca con Mini/Arco en C:", 14, CyanNeonUiFactory.GreenSuccess);
                CyanNeonUiFactory.CreateToggle("Grid", stageContainer, "Desmontar Rejilla Antidifusora del Detector", false, v => mg2.RemoveAntiScatterGrid(v));
                CyanNeonUiFactory.CreateLabeledSlider("SsdPed", stageContainer, "SSD Pediátrico", 10f, 40f, mg2.SsdDistanceCm, true, v => $"{v:F0} cm (Mín 20 cm)", v => mg2.SetSsdDistanceCm(v));
                CyanNeonUiFactory.CreateLabeledSlider("Pps", stageContainer, "Tasa Pulsada", 1f, 15f, 8f, true, v => $"{v:F0} pps (Meta 1-4)", v => mg2.SetPediatricPulseRate(Mathf.RoundToInt(v)));
            }

            CyanNeonUiFactory.CreateButton("FireConsole", stageContainer, "EXPONER CON CONSOLA CONFIGURADA", new Color(0f, 0.45f, 0.62f, 1f), CyanNeonUiFactory.TextLight, () => mg2.TriggerConsoleExposure(), 48f);
        }

        // ── MG3: KinematicsNavigator ────────────────────────────────────────
        private Text shotsLbl;

        private void BindMG3()
        {
            PrepareContainer("NAVEGADOR 8-DOF Y BUCLE CERRADO");
            mg3.OnMissionStarted += RenderMg3Mission;
            mg3.OnKinematicsEvaluated += HandleEvaluated;
            RenderMg3Mission(mg3.CurrentMission);
        }

        private void RenderMg3Mission(KinematicsMission m)
        {
            ClearContainer();
            if (m == KinematicsMission.Mission1_ColorBrakesAndClearance)
            {
                CyanNeonUiFactory.CreateText("Sub", stageContainer, "Misión 1/3: Libera la palanca de Extensión Horizontal y esquiva la mesa auxiliar:", 14, CyanNeonUiFactory.GreenSuccess);
                var brakeStatus = CyanNeonUiFactory.CreateText("BrStatus", stageContainer, "Freno liberado: Ninguno", 14, CyanNeonUiFactory.AmberTutor);
                var r1 = CyanNeonUiFactory.CreateHorizontalRow("Br1", stageContainer, 42f);
                Button bBlue = null, bYellow = null, bOrange = null, bGreen = null;
                void UpdateBrakeStatus()
                {
                    if (mg3.UnlockedBrake.HasValue)
                    {
                        brakeStatus.text = $"Freno liberado: {mg3.UnlockedBrake.Value} OK:";
                        brakeStatus.color = CyanNeonUiFactory.GreenSuccess;
                    }
                    CyanNeonUiFactory.SetButtonSelected(bOrange, mg3.UnlockedBrake == BrakeColor.Orange_Horizontal);
                }
                bBlue = CyanNeonUiFactory.CreateButton("Blue", r1.transform, "Palanca Azul", CyanNeonUiFactory.BtnDarkBg, CyanNeonUiFactory.CyanNeon, () => { mg3.UnlockColorBrake(BrakeColor.Blue_Orbital, KinematicAxis.HorizontalExtension); UpdateBrakeStatus(); });
                bYellow = CyanNeonUiFactory.CreateButton("Yellow", r1.transform, "Palanca Amarilla", CyanNeonUiFactory.BtnDarkBg, CyanNeonUiFactory.AmberTutor, () => { mg3.UnlockColorBrake(BrakeColor.Yellow_WigWag, KinematicAxis.HorizontalExtension); UpdateBrakeStatus(); });
                var r2 = CyanNeonUiFactory.CreateHorizontalRow("Br2", stageContainer, 42f);
                bOrange = CyanNeonUiFactory.CreateButton("Orange", r2.transform, "Palanca Naranja", CyanNeonUiFactory.BtnDarkBg, CyanNeonUiFactory.OrangeWarn, () => { mg3.UnlockColorBrake(BrakeColor.Orange_Horizontal, KinematicAxis.HorizontalExtension); UpdateBrakeStatus(); });
                bGreen = CyanNeonUiFactory.CreateButton("Green", r2.transform, "Palanca Verde", CyanNeonUiFactory.BtnDarkBg, CyanNeonUiFactory.GreenSuccess, () => { mg3.UnlockColorBrake(BrakeColor.Green_Vertical, KinematicAxis.HorizontalExtension); UpdateBrakeStatus(); });

                var rMove = CyanNeonUiFactory.CreateHorizontalRow("RMove", stageContainer, 46f);
                CyanNeonUiFactory.CreateButton("Collide", rMove.transform, "Avanzar en Línea Recta", CyanNeonUiFactory.BtnDarkBg, CyanNeonUiFactory.TextLight, () => mg3.MoveArcAroundAuxTable(false));
                CyanNeonUiFactory.CreateButton("Clear", rMove.transform, "Rodear la Mesa Auxiliar", CyanNeonUiFactory.BtnDarkBg, CyanNeonUiFactory.TextLight, () => mg3.MoveArcAroundAuxTable(true));
                CyanNeonUiFactory.ShuffleLastChildren(rMove.transform, 2);
            }
            else if (m == KinematicsMission.Mission2_GeometricHandProtection)
            {
                CyanNeonUiFactory.CreateText("Sub", stageContainer, "Misión 2/3: Angula >=15° el cono del haz para apartar los dedos del cirujano:", 14, CyanNeonUiFactory.GreenSuccess);
                CyanNeonUiFactory.CreateLabeledSlider("Ang", stageContainer, "Angulación Redundante", -30f, 30f, 0f, true, v => $"{v:+0;-0;0}° (Meta >=|15°|)", v => mg3.SetBeamAngulationDeg(v));
                CyanNeonUiFactory.CreateButton("ShootH", stageContainer, "DISPARAR MANTENIENDO FRACTURA CENTRADA", new Color(0f, 0.45f, 0.62f, 1f), CyanNeonUiFactory.TextLight, () => mg3.ShootWithHandsNearField(), 48f);
            }
            else
            {
                CyanNeonUiFactory.CreateText("Sub", stageContainer, "Misión 3/3: Emite órdenes en bucle cerrado (Movimiento + Dirección + Magnitud) en <=6 disparos:", 14, CyanNeonUiFactory.GreenSuccess);
                shotsLbl = CyanNeonUiFactory.CreateText("Shots", stageContainer, $"Disparos usados: {mg3.Mission3ShotsUsed} / 6", 15, CyanNeonUiFactory.CyanHighContrast);
                CyanNeonUiFactory.CreateButton("TrapCmd", stageContainer, "\"Corre el cabezal un pelo hacia mí\"", CyanNeonUiFactory.BtnDarkBg, CyanNeonUiFactory.TextLight, () => { mg3.SubmitVerbalOrder(false, false, false); UpdateShots(); }, 46f);
                CyanNeonUiFactory.CreateButton("HalfCmd", stageContainer, "\"Traslación longitudinal hacia cefálico 2 cm\"", CyanNeonUiFactory.BtnDarkBg, CyanNeonUiFactory.TextLight, () => { mg3.SubmitVerbalOrder(true, true, false); UpdateShots(); }, 46f);
                CyanNeonUiFactory.CreateButton("ExactCmd", stageContainer, "\"Traslación longitudinal hacia cefálico 5 cm\"", CyanNeonUiFactory.BtnDarkBg, CyanNeonUiFactory.TextLight, () => { mg3.SubmitVerbalOrder(true, true, true); UpdateShots(); }, 46f);
                CyanNeonUiFactory.ShuffleLastChildren(stageContainer, 3);
            }
        }

        private void UpdateShots()
        {
            if (shotsLbl != null) shotsLbl.text = $"Disparos usados: {mg3.Mission3ShotsUsed} / 6";
        }
    }
}
