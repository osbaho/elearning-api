using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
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
            stageContainer = CyanNeonUiFactory.CreateVerticalSection("StageV", col.transform, 8f).transform;
        }

        private void ClearContainer()
        {
            for (int i = stageContainer.childCount - 1; i >= 0; i--)
                Object.Destroy(stageContainer.GetChild(i).gameObject);
        }

        /// <summary>Caso clínico en juego (lo sorteó la plataforma): número, título y datos.</summary>
        private void CaseHeader(int index, int count, string title, string context)
        {
            CyanNeonUiFactory.CreateText("CaseHdr", stageContainer, $"CASO {index + 1}/{count}: {title}", 15, CyanNeonUiFactory.AmberTutor);
            if (!string.IsNullOrEmpty(context))
                CyanNeonUiFactory.CreateText("CaseCtx", stageContainer, context, 13, CyanNeonUiFactory.TextLight);
        }

        // ── MG1: HardwareOptics ─────────────────────────────────────────────
        private TMP_Text heightLbl;
        private TMP_Text lihStatusLbl;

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
            var opticsCase = mg1.CurrentCase;
            if (opticsCase != null) CaseHeader(mg1.CaseIndex, mg1.CaseCount, opticsCase.title, opticsCase.context);
            if (p == OpticsPhase.Phase1_ReceptorDiagnosis)
            {
                CyanNeonUiFactory.CreateText("Sub", stageContainer, "Fase 1/3: ¿Qué receptor tiene este equipo? Mira cómo se ve un clavo recto:", 15, CyanNeonUiFactory.GreenSuccess);
                if (opticsCase != null)
                    CyanNeonUiFactory.CreateText("ReceptorImg", stageContainer, $"Monitor: {opticsCase.receptorImage}", 14, CyanNeonUiFactory.CyanHighContrast);
                CyanNeonUiFactory.CreateButton("OptA", stageContainer, "Intensificador de Imagen (II)",
                    CyanNeonUiFactory.BtnDarkBg, CyanNeonUiFactory.TextLight, () => mg1.SubmitReceptorComparison(ReceptorType.ImageIntensifier_II), 50f);
                CyanNeonUiFactory.CreateButton("OptB", stageContainer, "Detector Plano Digital (FPD)",
                    CyanNeonUiFactory.BtnDarkBg, CyanNeonUiFactory.TextLight, () => mg1.SubmitReceptorComparison(ReceptorType.FlatPanelDetector_FPD), 50f);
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
                CyanNeonUiFactory.CreateText("Sub", stageContainer, "Fase 3/3: Rotaste el arco 90° a lateral. Centra el hueso en altura (±2 cm) antes de disparar:", 15, CyanNeonUiFactory.GreenSuccess);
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
            var clinical = mg2.CurrentClinicalCase;
            if (clinical != null) CaseHeader(mg2.CaseIndex, mg2.CaseCount, clinical.title, clinical.context);
            string presetName = ConsoleBrandModel.GetRecommendedLowDosePreset(brand);
            string equipment = clinical != null && clinical.miniCArm ? "Mini arco en C" : "Arco en C estándar";
            CyanNeonUiFactory.CreateText("Brand", stageContainer, $"Consola: {brand} ({equipment}) | Modo de baja dosis: {presetName}", 15, CyanNeonUiFactory.CyanHighContrast);

            if (c == ConsoleMasterCase.Case1_MultiBrandAndSsd)
            {
                CyanNeonUiFactory.CreateText("Sub", stageContainer, "Paso 1/3: Configura modo, SSD y zoom para la menor dosis con imagen diagnóstica:", 14, CyanNeonUiFactory.GreenSuccess);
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
                CyanNeonUiFactory.CreateLabeledSlider("SSD", stageContainer, "Distancia Foco-Piel (SSD)", 10f, 50f, mg2.SsdDistanceCm, true, v => $"{v:F0} cm", v => mg2.SetSsdDistanceCm(v));
            }
            else if (c == ConsoleMasterCase.Case2_MetallicRetractorAbc)
            {
                string metal = clinical != null && !clinical.metalRemovable ? "Un implante ya fijado queda en el centro del ABC" : "Un separador de Hohmann entra al centro del ABC";
                CyanNeonUiFactory.CreateText("Sub", stageContainer, $"Paso 2/3: {metal} y la dosis sube al rojo:", 14, CyanNeonUiFactory.GreenSuccess);
                CyanNeonUiFactory.CreateToggle("Metal", stageContainer, "Activar Metal Mode / Bloquear ABC", false, v => mg2.SetMetalMode(v));
                CyanNeonUiFactory.CreateToggle("Retract", stageContainer, "Retirar del centro el metal", false, v => mg2.RepositionMetallicRetractor(v));
            }
            else
            {
                CyanNeonUiFactory.CreateText("Sub", stageContainer, "Paso 3/3: Ajusta rejilla, SSD y tasa pulsada al paciente de este caso:", 14, CyanNeonUiFactory.GreenSuccess);
                CyanNeonUiFactory.CreateToggle("Grid", stageContainer, "Desmontar Rejilla Antidifusora del Detector", false, v => mg2.RemoveAntiScatterGrid(v));
                CyanNeonUiFactory.CreateLabeledSlider("SsdPed", stageContainer, "Distancia Foco-Piel (SSD)", 10f, 40f, mg2.SsdDistanceCm, true, v => $"{v:F0} cm", v => mg2.SetSsdDistanceCm(v));
                CyanNeonUiFactory.CreateLabeledSlider("Pps", stageContainer, "Tasa Pulsada", 1f, 15f, 8f, true, v => $"{v:F0} pps", v => mg2.SetPediatricPulseRate(Mathf.RoundToInt(v)));
            }

            CyanNeonUiFactory.CreateButton("FireConsole", stageContainer, "EXPONER CON CONSOLA CONFIGURADA", new Color(0f, 0.45f, 0.62f, 1f), CyanNeonUiFactory.TextLight, () => mg2.TriggerConsoleExposure(), 48f);
        }

        // ── MG3: KinematicsNavigator ────────────────────────────────────────
        private TMP_Text shotsLbl;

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
            var kinCase = mg3.CurrentCase;
            if (kinCase != null) CaseHeader(mg3.CaseIndex, mg3.CaseCount, kinCase.title, kinCase.context);
            if (m == KinematicsMission.Mission1_ColorBrakesAndClearance)
            {
                string need = kinCase != null ? kinCase.axisNeed : "Maniobra el arco.";
                CyanNeonUiFactory.CreateText("Sub", stageContainer, $"Misión 1/3: {need} Libera el freno de ese movimiento y esquiva la mesa auxiliar:", 14, CyanNeonUiFactory.GreenSuccess);
                var brakeStatus = CyanNeonUiFactory.CreateText("BrStatus", stageContainer, "Freno liberado: Ninguno", 14, CyanNeonUiFactory.AmberTutor);
                var r1 = CyanNeonUiFactory.CreateHorizontalRow("Br1", stageContainer, 42f);
                var brakeButtons = new System.Collections.Generic.Dictionary<BrakeColor, Button>();
                void Unlock(BrakeColor color)
                {
                    mg3.UnlockColorBrake(color);
                    if (mg3.UnlockedBrake.HasValue)
                    {
                        brakeStatus.text = $"Freno liberado: {mg3.UnlockedBrake.Value}";
                        brakeStatus.color = CyanNeonUiFactory.GreenSuccess;
                    }
                    foreach (var kv in brakeButtons) CyanNeonUiFactory.SetButtonSelected(kv.Value, mg3.UnlockedBrake == kv.Key);
                }
                brakeButtons[BrakeColor.Blue_Orbital] = CyanNeonUiFactory.CreateButton("Blue", r1.transform, "Palanca Azul", CyanNeonUiFactory.BtnDarkBg, CyanNeonUiFactory.CyanNeon, () => Unlock(BrakeColor.Blue_Orbital));
                brakeButtons[BrakeColor.Yellow_WigWag] = CyanNeonUiFactory.CreateButton("Yellow", r1.transform, "Palanca Amarilla", CyanNeonUiFactory.BtnDarkBg, CyanNeonUiFactory.AmberTutor, () => Unlock(BrakeColor.Yellow_WigWag));
                var r2 = CyanNeonUiFactory.CreateHorizontalRow("Br2", stageContainer, 42f);
                brakeButtons[BrakeColor.Orange_Horizontal] = CyanNeonUiFactory.CreateButton("Orange", r2.transform, "Palanca Naranja", CyanNeonUiFactory.BtnDarkBg, CyanNeonUiFactory.OrangeWarn, () => Unlock(BrakeColor.Orange_Horizontal));
                brakeButtons[BrakeColor.Green_Vertical] = CyanNeonUiFactory.CreateButton("Green", r2.transform, "Palanca Verde", CyanNeonUiFactory.BtnDarkBg, CyanNeonUiFactory.GreenSuccess, () => Unlock(BrakeColor.Green_Vertical));

                var rMove = CyanNeonUiFactory.CreateHorizontalRow("RMove", stageContainer, 46f);
                CyanNeonUiFactory.CreateButton("Collide", rMove.transform, "Avanzar en Línea Recta", CyanNeonUiFactory.BtnDarkBg, CyanNeonUiFactory.TextLight, () => mg3.MoveArcAroundAuxTable(false));
                CyanNeonUiFactory.CreateButton("Clear", rMove.transform, "Rodear la Mesa Auxiliar", CyanNeonUiFactory.BtnDarkBg, CyanNeonUiFactory.TextLight, () => mg3.MoveArcAroundAuxTable(true));
                CyanNeonUiFactory.ShuffleLastChildren(rMove.transform, 2);
            }
            else if (m == KinematicsMission.Mission2_GeometricHandProtection)
            {
                string side = kinCase != null ? kinCase.handsSide : "derecha";
                CyanNeonUiFactory.CreateText("Sub", stageContainer, $"Misión 2/3: Las manos del cirujano trabajan a la {side} del paciente. Angula el haz >=15° para sacar los dedos del cono primario:", 14, CyanNeonUiFactory.GreenSuccess);
                CyanNeonUiFactory.CreateLabeledSlider("Ang", stageContainer, "Angulación del Haz", -30f, 30f, 0f, true,
                    v => Mathf.Abs(v) < 0.5f ? "0° (vertical)" : v < 0 ? $"{-v:F0}° hacia la izquierda" : $"{v:F0}° hacia la derecha",
                    v => mg3.SetBeamAngulationDeg(v));
                CyanNeonUiFactory.CreateButton("ShootH", stageContainer, "DISPARAR MANTENIENDO FRACTURA CENTRADA", new Color(0f, 0.45f, 0.62f, 1f), CyanNeonUiFactory.TextLight, () => { if (host != null) host.TriggerFluoroPulseVisual(); mg3.ShootWithHandsNearField(); }, 48f);
            }
            else
            {
                CyanNeonUiFactory.CreateText("Sub", stageContainer, "Misión 3/3: Orden en bucle cerrado (Movimiento + Dirección + Magnitud) en <=6 disparos:", 14, CyanNeonUiFactory.GreenSuccess);
                if (kinCase != null)
                    CyanNeonUiFactory.CreateText("Target", stageContainer, $"Imagen: {kinCase.targetOffset}", 14, CyanNeonUiFactory.CyanHighContrast);
                shotsLbl = CyanNeonUiFactory.CreateText("Shots", stageContainer, $"Disparos usados: {mg3.Mission3ShotsUsed} / 6", 15, CyanNeonUiFactory.CyanHighContrast);
                string trap = kinCase != null ? kinCase.colloquialOrder : "Corre el cabezal un pelo hacia mí";
                string near = kinCase != null ? kinCase.nearOrder : "Traslación longitudinal hacia cefálico 2 cm";
                string exact = kinCase != null ? kinCase.exactOrder : "Traslación longitudinal hacia cefálico 5 cm";
                CyanNeonUiFactory.CreateButton("TrapCmd", stageContainer, $"\"{trap}\"", CyanNeonUiFactory.BtnDarkBg, CyanNeonUiFactory.TextLight, () => { if (host != null) host.TriggerFluoroPulseVisual(); mg3.SubmitVerbalOrder(false, false, false); UpdateShots(); }, 46f);
                CyanNeonUiFactory.CreateButton("HalfCmd", stageContainer, $"\"{near}\"", CyanNeonUiFactory.BtnDarkBg, CyanNeonUiFactory.TextLight, () => { if (host != null) host.TriggerFluoroPulseVisual(); mg3.SubmitVerbalOrder(true, true, false); UpdateShots(); }, 46f);
                CyanNeonUiFactory.CreateButton("ExactCmd", stageContainer, $"\"{exact}\"", CyanNeonUiFactory.BtnDarkBg, CyanNeonUiFactory.TextLight, () => { if (host != null) host.TriggerFluoroPulseVisual(); mg3.SubmitVerbalOrder(true, true, true); UpdateShots(); }, 46f);
                CyanNeonUiFactory.ShuffleLastChildren(stageContainer, 3);
            }
        }

        private void UpdateShots()
        {
            if (shotsLbl != null) shotsLbl.text = $"Disparos usados: {mg3.Mission3ShotsUsed} / 6";
        }
    }
}
