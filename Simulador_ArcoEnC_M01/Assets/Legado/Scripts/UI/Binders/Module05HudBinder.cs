using UnityEngine;
using UnityEngine.UI;
using CArmSimulator.Core;
using CArmSimulator.Minigames.Module05;

namespace CArmSimulator.UI.Binders
{
    public class Module05HudBinder : IModuleHudBinder
    {
        private ModuleSceneHudController host;
        private Transform root;
        private M05_MG1_ShoulderElbowViews mg1;
        private M05_MG2_WristMiniCArmSafety mg2;
        private M05_MG3_SpineParallax3D mg3;
        private Transform stageContainer;

        public void BuildPhaseWorkspace(ModuleSceneHudController hudHost, Transform workspaceRoot, int phase, MinigameBase controller)
        {
            host = hudHost;
            root = workspaceRoot;

            if (phase == 1 && controller is M05_MG1_ShoulderElbowViews s) { mg1 = s; BindMG1(); }
            else if (phase == 2 && controller is M05_MG2_WristMiniCArmSafety w) { mg2 = w; BindMG2(); }
            else if (phase == 3 && controller is M05_MG3_SpineParallax3D sp) { mg3 = sp; BindMG3(); }
        }

        public void Unbind()
        {
            if (mg1 != null) { mg1.OnCaseStarted -= RenderMg1Case; mg1.OnUpperLimbEvaluated -= HandleEvaluated; }
            if (mg2 != null) { mg2.OnStepChanged -= RenderMg2Step; mg2.OnWristEvaluated -= HandleEvaluated; }
            if (mg3 != null) { mg3.OnStepChanged -= RenderMg3Step; mg3.OnSpineEvaluated -= HandleEvaluated; }
        }

        private void HandleEvaluated(bool ok, string msg)
        {
            if (host != null) host.ShowDraNovaDialog(ok ? "QUIRÓFANO // VERIFICADO" : "QUIRÓFANO // ALERTA CLÍNICA", msg,
                ok ? NovaCardTone.GreenSuccess : NovaCardTone.RedDanger);
        }

        private void PrepareContainer(string title)
        {
            var col = CyanNeonUiFactory.CreateVerticalSection("M5_Root", root, 8f);
            CyanNeonUiFactory.CreateText("Title", col.transform, title, 19, CyanNeonUiFactory.CyanNeon);
            stageContainer = CyanNeonUiFactory.CreateVerticalSection("StageV", col.transform, 8f).transform;
        }

        private void ClearContainer()
        {
            for (int i = stageContainer.childCount - 1; i >= 0; i--)
                Object.Destroy(stageContainer.GetChild(i).gameObject);
        }

        /// <summary>Caso clínico en juego (lo sorteó la plataforma): número, título y datos del paciente.</summary>
        private void CaseHeader(int index, int count, string title, string context)
        {
            CyanNeonUiFactory.CreateText("CaseHdr", stageContainer, $"CASO {index + 1}/{count}: {title}", 15, CyanNeonUiFactory.AmberTutor);
            if (!string.IsNullOrEmpty(context))
                CyanNeonUiFactory.CreateText("CaseCtx", stageContainer, context, 13, CyanNeonUiFactory.TextLight);
        }

        // ── MG1: ShoulderElbowViews ─────────────────────────────────────────
        private void BindMG1()
        {
            PrepareContainer("HOMBRO Y CODO ORTOGONAL (AO ESTACIÓN 1)");
            mg1.OnCaseStarted += RenderMg1Case;
            mg1.OnUpperLimbEvaluated += HandleEvaluated;
            RenderMg1Case(mg1.CurrentCase);
        }

        private void RenderMg1Case(ShoulderElbowCase c)
        {
            ClearContainer();
            var clinical = mg1.CurrentClinicalCase;
            if (clinical != null) CaseHeader(mg1.CaseIndex, mg1.CaseCount, clinical.title, clinical.context);
            if (c == ShoulderElbowCase.Case1_GrasheyTrueAp)
            {
                CyanNeonUiFactory.CreateText("Sub", stageContainer, "Paso 1/3 (Grashey): Silla de playa. Angula el arco según la inclinación de la glena de este paciente:", 14, CyanNeonUiFactory.GreenSuccess);
                CyanNeonUiFactory.CreateLabeledSlider("Grashey", stageContainer, "Angulación del Arco", 0f, 60f, mg1.GrasheyAngleDeg, true, v => $"{v:F0}° (rango 30°-45°)", v => mg1.SetGrasheyObliquity(v));
                CyanNeonUiFactory.CreateButton("ConfirmG", stageContainer, "CONFIRMAR PROYECCIÓN GRASHEY", new Color(0f, 0.45f, 0.62f, 1f), CyanNeonUiFactory.TextLight, () => { if (host != null) host.TriggerFluoroPulseVisual(); mg1.ConfirmGrasheyView(); }, 48f);
            }
            else if (c == ShoulderElbowCase.Case2_CalcarScrewDynamicCheck)
            {
                CyanNeonUiFactory.CreateText("Sub", stageContainer, "Paso 2/3: Control dinámico de los tornillos calcar inferomediales:", 14, CyanNeonUiFactory.GreenSuccess);
                var findingLbl = CyanNeonUiFactory.CreateText("RotFinding", stageContainer, "Rotación: pendiente", 14, CyanNeonUiFactory.CyanHighContrast);
                Button rotBtn = null;
                rotBtn = CyanNeonUiFactory.CreateButton("RotHum", stageContainer, "1. Rotar Húmero Suavemente bajo Fluoroscopia", CyanNeonUiFactory.BtnDarkBg, CyanNeonUiFactory.CyanNeon, () =>
                {
                    if (host != null) host.TriggerFluoroPulseVisual();
                    mg1.RotateHumerusDynamically();
                    if (clinical != null) findingLbl.text = $"Rotación: {clinical.rotationFinding}";
                    CyanNeonUiFactory.SetButtonSelected(rotBtn, true);
                }, 46f);
                CyanNeonUiFactory.CreateButton("ApproveCalcar", stageContainer, "2. Aprobar Tornillos", CyanNeonUiFactory.BtnDarkBg, CyanNeonUiFactory.TextLight, () => mg1.EvaluateCalcarScrew(false), 46f);
                CyanNeonUiFactory.CreateButton("FlagCalcar", stageContainer, "2. Señalar Tornillo Calcar Intraarticular", CyanNeonUiFactory.BtnDarkBg, CyanNeonUiFactory.TextLight, () => mg1.EvaluateCalcarScrew(true), 46f);
                CyanNeonUiFactory.ShuffleLastChildren(stageContainer, 2);
            }
            else
            {
                CyanNeonUiFactory.CreateText("Sub", stageContainer, "Paso 3/3 (Lateral de Codo): según el caso, mueve la extremidad o el arco:", 14, CyanNeonUiFactory.GreenSuccess);
                Button flexBtn = null, tableBtn = null;
                flexBtn = CyanNeonUiFactory.CreateButton("FlexElbow", stageContainer, "Flexionar Codo a 90° (Pulgar Arriba)", CyanNeonUiFactory.BtnDarkBg, CyanNeonUiFactory.CyanNeon, () =>
                {
                    mg1.PositionElbow90ThumbUp();
                    CyanNeonUiFactory.SetButtonSelected(flexBtn, true);
                }, 44f);
                tableBtn = CyanNeonUiFactory.CreateButton("ClearTable", stageContainer, "Retirar la Mesa Auxiliar", CyanNeonUiFactory.BtnDarkBg, CyanNeonUiFactory.CyanNeon, () =>
                {
                    mg1.ClearAuxiliaryTable();
                    CyanNeonUiFactory.SetButtonSelected(tableBtn, true);
                }, 44f);
                CyanNeonUiFactory.ShuffleLastChildren(stageContainer, 2);
                CyanNeonUiFactory.CreateButton("RotGantry", stageContainer, "Rotar el Arco 90° y Disparar", CyanNeonUiFactory.BtnDarkBg, CyanNeonUiFactory.TextLight, () => { if (host != null) host.TriggerFluoroPulseVisual(); mg1.ShootElbowLateral(rotateHeavyGantry90InsteadOfLimb: true); }, 46f);
                CyanNeonUiFactory.CreateButton("ShootElbow", stageContainer, "Disparar con el Haz Vertical", CyanNeonUiFactory.BtnDarkBg, CyanNeonUiFactory.TextLight, () => { if (host != null) host.TriggerFluoroPulseVisual(); mg1.ShootElbowLateral(rotateHeavyGantry90InsteadOfLimb: false); }, 46f);
                CyanNeonUiFactory.ShuffleLastChildren(stageContainer, 2);
            }
        }

        // ── MG2: WristMiniCArmSafety ────────────────────────────────────────
        private float rTilt = 0f, rObl = 0f;
        private bool scaphUlnar = false;
        private float scaphExt = 0f, scaphColl = 1f;
        private bool miniIndepTable = false, miniPpe = false, leadGloveInBeam = false;
        private float forcepsCm = 0f;
        private bool flagDruj = false, flagEpl = false;

        private void BindMG2()
        {
            rTilt = 0f;
            rObl = 0f;
            scaphUlnar = false;
            scaphExt = 0f;
            scaphColl = 1f;
            miniIndepTable = false;
            miniPpe = false;
            leadGloveInBeam = false;
            forcepsCm = 0f;
            PrepareContainer("MUÑECA Y MANOS FUERA DEL HAZ (MINI C-ARM)");
            mg2.OnStepChanged += RenderMg2Step;
            mg2.OnWristEvaluated += HandleEvaluated;
            RenderMg2Step(mg2.CurrentStep);
        }

        private void RenderMg2Step(WristChallengeStep step)
        {
            ClearContainer();
            var wristCase = mg2.CurrentCase;
            if (wristCase != null) CaseHeader(mg2.CaseIndex, mg2.CaseCount, wristCase.title, wristCase.context);
            if (step == WristChallengeStep.Challenge1_DistalRadiusDrujEpl)
            {
                rTilt = 0f;
                rObl = 0f;
                flagDruj = false;
                flagEpl = false;
                if (host != null) host.SetCollimationVisual(1f);
                CyanNeonUiFactory.CreateText("Sub", stageContainer, "Reto 1/3 (Radio Distal): tangencial 11°-15° y oblicuas 20°-30°, luego audita los tornillos:", 14, CyanNeonUiFactory.GreenSuccess);
                CyanNeonUiFactory.CreateLabeledSlider("Tilt", stageContainer, "Inclinación Tangencial", 0f, 30f, 0f, true, v => $"{v:F0}° (Meta 11°-15°)", v => { rTilt = v; mg2.SetDistalRadiusAngles(rTilt, rObl); });
                CyanNeonUiFactory.CreateLabeledSlider("Obl", stageContainer, "Oblicua Pronosupinación", 0f, 45f, 0f, true, v => $"{v:F0}° (Meta 20°-30°)", v => { rObl = v; mg2.SetDistalRadiusAngles(rTilt, rObl); });
                var findings = CyanNeonUiFactory.CreateText("Findings", stageContainer, "Proyecciones: pendientes", 13, CyanNeonUiFactory.CyanHighContrast);
                CyanNeonUiFactory.CreateButton("TakeViews", stageContainer, "TOMAR TANGENCIAL Y OBLICUAS", new Color(0f, 0.45f, 0.62f, 1f), CyanNeonUiFactory.TextLight, () =>
                {
                    if (host != null) host.TriggerFluoroPulseVisual();
                    findings.text = mg2.TakeAuditViews();
                }, 44f);
                CyanNeonUiFactory.CreateToggle("FlagDruj", stageContainer, "Señalar tornillo dentro de la DRUJ", false, v => flagDruj = v);
                CyanNeonUiFactory.CreateToggle("FlagEpl", stageContainer, "Señalar tornillo dorsal que amenaza el EPL", false, v => flagEpl = v);
                CyanNeonUiFactory.CreateButton("ConfirmAudit", stageContainer, "CONFIRMAR AUDITORÍA DE TORNILLOS", new Color(0f, 0.45f, 0.62f, 1f), CyanNeonUiFactory.TextLight, () => mg2.ConfirmDrujAndEplAudit(flagDruj, flagEpl), 46f);
            }
            else if (step == WristChallengeStep.Challenge2_ScaphoidView)
            {
                scaphUlnar = false;
                scaphExt = 0f;
                scaphColl = 1f;
                CyanNeonUiFactory.CreateText("Sub", stageContainer, "Reto 2/3 (Escafoides): Desviación cubital máx + 30° extensión + colimación cerrada:", 14, CyanNeonUiFactory.GreenSuccess);
                CyanNeonUiFactory.CreateToggle("Ulnar", stageContainer, "Desviación Cubital Máxima", false, v => { scaphUlnar = v; mg2.ConfigureScaphoidPosition(scaphUlnar, scaphExt, scaphColl); });
                CyanNeonUiFactory.CreateLabeledSlider("Ext", stageContainer, "Extensión Dorsal", 0f, 45f, 0f, true, v => $"{v:F0}° (Meta 30°)", v => { scaphExt = v; mg2.ConfigureScaphoidPosition(scaphUlnar, scaphExt, scaphColl); });
                CyanNeonUiFactory.CreateLabeledSlider("Coll", stageContainer, "Apertura Colimación", 0.15f, 1f, 1f, false, v => $"{v * 100f:F0}% (Meta <=45%)", v => { scaphColl = v; mg2.ConfigureScaphoidPosition(scaphUlnar, scaphExt, scaphColl); if (host != null) host.SetCollimationVisual(v); });
                CyanNeonUiFactory.CreateButton("ShootScaph", stageContainer, "DISPARAR PROYECCIÓN ESCAFOIDES", new Color(0f, 0.45f, 0.62f, 1f), CyanNeonUiFactory.TextLight, () => { if (host != null) host.TriggerFluoroPulseVisual(); mg2.ShootScaphoidView(); }, 48f);
            }
            else
            {
                miniIndepTable = false;
                miniPpe = false;
                leadGloveInBeam = false;
                forcepsCm = 0f;
                if (host != null) host.SetCollimationVisual(1f);
                CyanNeonUiFactory.CreateText("Sub", stageContainer, "Reto 3/3 (Mini C-Arm - Vosbikian 2014): Prepara la exposición del paciente y del equipo:", 14, CyanNeonUiFactory.GreenSuccess);
                CyanNeonUiFactory.CreateToggle("IndepTbl", stageContainer, "Apoyar la Mano en Mesa Independiente", false, v => { miniIndepTable = v; mg2.ConfigureMiniCArmSafety(miniIndepTable, miniPpe, forcepsCm); });
                CyanNeonUiFactory.CreateToggle("FullPpe", stageContainer, "EPP Plomado Completo en Todo el Equipo", false, v => { miniPpe = v; mg2.ConfigureMiniCArmSafety(miniIndepTable, miniPpe, forcepsCm); });
                CyanNeonUiFactory.CreateToggle("GloveTrap", stageContainer, "Sostener la Mano con Guante Plomado en el Haz", false, v => leadGloveInBeam = v);
                CyanNeonUiFactory.CreateText("ForcepsLbl", stageContainer, "Pinza para sostener la mano fuera del haz (las que hay en la mesa):", 13, CyanNeonUiFactory.TextLight);
                var forcepsRow = CyanNeonUiFactory.CreateHorizontalRow("ForcepsRow", stageContainer, 42f);
                var options = wristCase != null && wristCase.forcepsOptionsCm != null ? wristCase.forcepsOptionsCm : new float[0];
                var buttons = new Button[options.Length];
                for (int i = 0; i < options.Length; i++)
                {
                    int idx = i;
                    float cm = options[i];
                    buttons[i] = CyanNeonUiFactory.CreateButton($"Forceps{i}", forcepsRow.transform, $"Pinza de {cm:F0} cm", CyanNeonUiFactory.BtnDarkBg, CyanNeonUiFactory.TextLight, () =>
                    {
                        forcepsCm = cm;
                        mg2.ConfigureMiniCArmSafety(miniIndepTable, miniPpe, forcepsCm);
                        for (int k = 0; k < buttons.Length; k++) CyanNeonUiFactory.SetButtonSelected(buttons[k], k == idx);
                    }, 40f, 13);
                }
                CyanNeonUiFactory.ShuffleLastChildren(forcepsRow.transform, options.Length);
                CyanNeonUiFactory.CreateButton("ShootMini", stageContainer, "EXPONER CON MINI C-ARM", new Color(0f, 0.45f, 0.62f, 1f), CyanNeonUiFactory.TextLight, () => { if (host != null) host.TriggerFluoroPulseVisual(); mg2.ShootMiniCArm(!miniIndepTable, leadGloveInBeam); }, 48f);
            }
        }

        // ── MG3: SpineParallax3D ────────────────────────────────────────────
        private bool spGlasses = false, spHandsClear = false, spTraction = false;
        private float spHeadTurn = 0f;

        private void BindMG3()
        {
            spGlasses = false;
            spHandsClear = false;
            spTraction = false;
            spHeadTurn = 0f;
            PrepareContainer("DESAFÍO ESPINAL 3D (PARALELAJE, LEE 2012 Y O-ARM)");
            mg3.OnStepChanged += RenderMg3Step;
            mg3.OnSpineEvaluated += HandleEvaluated;
            RenderMg3Step(mg3.CurrentStep);
        }

        private void RenderMg3Step(SpineChallengeStep step)
        {
            ClearContainer();
            var spineCase = mg3.CurrentCase;
            if (spineCase != null) CaseHeader(mg3.CaseIndex, mg3.CaseCount, spineCase.title, spineCase.context);
            if (step == SpineChallengeStep.Step1_ParallaxCorrection)
            {
                CyanNeonUiFactory.CreateText("Sub", stageContainer, "Paso 1/3 (Paralelaje): Centra la vértebra en el monitor para eliminar doble contorno:", 14, CyanNeonUiFactory.GreenSuccess);
                CyanNeonUiFactory.CreateLabeledSlider("Parallax", stageContainer, "Desplazamiento en Pantalla", -1f, 1f, mg3.VertebraNormalizedOffset, false,
                    v => $"{v:+0.00;-0.00;0.00} (Meta ±0.08)", v => mg3.TranslateLongitudinalToCenterVertebra(v));
                CyanNeonUiFactory.CreateButton("ShootApSp", stageContainer, "DISPARAR AP VERDADERA ESPINAL", new Color(0f, 0.45f, 0.62f, 1f), CyanNeonUiFactory.TextLight, () => { if (host != null) host.TriggerFluoroPulseVisual(); mg3.ShootTrueApVertebra(); }, 48f);
            }
            else if (step == SpineChallengeStep.Step2_Lee2012BehavioralSafety)
            {
                spGlasses = false;
                spHandsClear = false;
                spTraction = false;
                spHeadTurn = 0f;
                UpdateLatSp();
                CyanNeonUiFactory.CreateText("Sub", stageContainer, "Paso 2/3 (Lee 2012): Lateral espinal. Protege al equipo y despeja el nivel del caso:", 14, CyanNeonUiFactory.GreenSuccess);
                CyanNeonUiFactory.CreateToggle("GlassesSp", stageContainer, "Gafas Plomadas puestas", false, v => { spGlasses = v; UpdateLatSp(); });
                CyanNeonUiFactory.CreateToggle("HandsSp", stageContainer, "Manos fuera del haz primario lateral", false, v => { spHandsClear = v; UpdateLatSp(); });
                CyanNeonUiFactory.CreateToggle("TractSp", stageContainer, "Tracción caudal de hombros", false, v => { spTraction = v; UpdateLatSp(); });
                CyanNeonUiFactory.CreateLabeledSlider("HeadTurn", stageContainer, "Giro de Cabeza Opuesto al Paciente", 0f, 90f, 0f, true, v => $"{v:F0}° (Meta 90°)", v => { spHeadTurn = v; UpdateLatSp(); });
                CyanNeonUiFactory.CreateButton("ShootLatSp", stageContainer, "DISPARAR LATERAL ESPINAL", new Color(0f, 0.45f, 0.62f, 1f), CyanNeonUiFactory.TextLight, () => { if (host != null) host.TriggerFluoroPulseVisual(); mg3.ShootLateralSpine(); }, 48f);
            }
            else
            {
                CyanNeonUiFactory.CreateText("Sub", stageContainer, "Paso 3/3 (CBCT / O-Arm 3D): Audita el corte axial de los tornillos pediculares:", 14, CyanNeonUiFactory.GreenSuccess);
                if (spineCase != null && !string.IsNullOrEmpty(spineCase.axialFinding))
                    CyanNeonUiFactory.CreateText("AxialFinding", stageContainer, $"Corte axial: {spineCase.axialFinding}", 14, CyanNeonUiFactory.CyanHighContrast);
                CyanNeonUiFactory.CreateButton("ApprovePed", stageContainer, "Aprobar Instrumentación y Cerrar Piel", CyanNeonUiFactory.BtnDarkBg, CyanNeonUiFactory.TextLight, () => mg3.SubmitPedicle3DAudit(false), 48f);
                CyanNeonUiFactory.CreateButton("FlagPed", stageContainer, "Revisar el Tornillo antes de Cerrar", CyanNeonUiFactory.BtnDarkBg, CyanNeonUiFactory.TextLight, () => mg3.SubmitPedicle3DAudit(true), 48f);
                CyanNeonUiFactory.ShuffleLastChildren(stageContainer, 2);
            }
        }

        private void UpdateLatSp()
        {
            mg3.ConfigureLateralProtection(spGlasses, spHeadTurn, spHandsClear, spTraction);
        }
    }
}
