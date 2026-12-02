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
            var panel = CyanNeonUiFactory.CreatePanel("Container", col.transform, Color.clear, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            panel.AddComponent<LayoutElement>().flexibleHeight = 1f;
            stageContainer = CyanNeonUiFactory.CreateVerticalSection("StageV", panel.transform, 8f).transform;
        }

        private void ClearContainer()
        {
            for (int i = stageContainer.childCount - 1; i >= 0; i--)
                Object.Destroy(stageContainer.GetChild(i).gameObject);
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
            if (c == ShoulderElbowCase.Case1_GrasheyTrueAp)
            {
                CyanNeonUiFactory.CreateText("Sub", stageContainer, "Caso 1/3 (Grashey): Silla de playa; despeja interlínea glenohumeral (30°-45°):", 14, CyanNeonUiFactory.GreenSuccess);
                CyanNeonUiFactory.CreateLabeledSlider("Grashey", stageContainer, "Angulación del Arco", 0f, 60f, mg1.GrasheyAngleDeg, true, v => $"{v:F0}° (Meta 30°-45°)", v => mg1.SetGrasheyObliquity(v));
                CyanNeonUiFactory.CreateButton("ConfirmG", stageContainer, "CONFIRMAR PROYECCIÓN GRASHEY", new Color(0f, 0.45f, 0.62f, 1f), CyanNeonUiFactory.TextLight, () => mg1.ConfirmGrasheyView(), 48f);
            }
            else if (c == ShoulderElbowCase.Case2_CalcarScrewDynamicCheck)
            {
                CyanNeonUiFactory.CreateText("Sub", stageContainer, "Caso 2/3: Control dinámico de tornillos calcar inferomediales:", 14, CyanNeonUiFactory.GreenSuccess);
                Button rotBtn = null;
                rotBtn = CyanNeonUiFactory.CreateButton("RotHum", stageContainer, "1. Rotar Húmero Suavemente bajo Fluoroscopia", CyanNeonUiFactory.BtnDarkBg, CyanNeonUiFactory.CyanNeon, () =>
                {
                    if (host != null) host.TriggerFluoroPulseVisual();
                    mg1.RotateHumerusDynamically();
                    var rt = rotBtn.GetComponentInChildren<Text>();
                    if (rt != null) rt.text = "1. OK: Rotación Dinámica Humeral Ejecutada";
                    CyanNeonUiFactory.SetButtonSelected(rotBtn, true);
                }, 46f);
                CyanNeonUiFactory.CreateButton("ApproveCalcar", stageContainer, "2. Aprobar Tornillos", CyanNeonUiFactory.BtnDarkBg, CyanNeonUiFactory.TextLight, () => mg1.EvaluateCalcarScrew(false), 46f);
                CyanNeonUiFactory.CreateButton("FlagCalcar", stageContainer, "2. Señalar Tornillo Calcar Intraarticular", CyanNeonUiFactory.BtnDarkBg, CyanNeonUiFactory.TextLight, () => mg1.EvaluateCalcarScrew(true), 46f);
                CyanNeonUiFactory.ShuffleLastChildren(stageContainer, 2);
            }
            else
            {
                CyanNeonUiFactory.CreateText("Sub", stageContainer, "Caso 3/3 (Lateral de Codo):", 14, CyanNeonUiFactory.GreenSuccess);
                Button flexBtn = null;
                flexBtn = CyanNeonUiFactory.CreateButton("FlexElbow", stageContainer, "1. Flexionar Codo a 90° (Pulgar Arriba, Haz Vertical)", CyanNeonUiFactory.BtnDarkBg, CyanNeonUiFactory.CyanNeon, () =>
                {
                    mg1.PositionElbow90ThumbUp();
                    var ft = flexBtn.GetComponentInChildren<Text>();
                    if (ft != null) ft.text = "1. OK: Codo a 90° (Pulgar Arriba) Posicionado";
                    CyanNeonUiFactory.SetButtonSelected(flexBtn, true);
                }, 46f);
                CyanNeonUiFactory.CreateButton("RotGantry", stageContainer, "2. Rotar el Arco 90° y Disparar", CyanNeonUiFactory.BtnDarkBg, CyanNeonUiFactory.TextLight, () => mg1.ShootElbowLateral(rotateHeavyGantry90InsteadOfLimb: true), 46f);
                CyanNeonUiFactory.CreateButton("ShootElbow", stageContainer, "2. Disparar con el Haz Vertical", CyanNeonUiFactory.BtnDarkBg, CyanNeonUiFactory.TextLight, () => { if (host != null) host.TriggerFluoroPulseVisual(); mg1.ShootElbowLateral(rotateHeavyGantry90InsteadOfLimb: false); }, 48f);
                CyanNeonUiFactory.ShuffleLastChildren(stageContainer, 2);
            }
        }

        // ── MG2: WristMiniCArmSafety ────────────────────────────────────────
        private float rTilt = 0f, rObl = 0f;
        private bool scaphUlnar = false;
        private float scaphExt = 0f, scaphColl = 1f;
        private bool miniIndepTable = false, miniPpe = false, leadGloveInBeam = false;
        private float forcepsCm = 10f;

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
            forcepsCm = 10f;
            PrepareContainer("MUÑECA Y MANOS FUERA DEL HAZ (MINI C-ARM)");
            mg2.OnStepChanged += RenderMg2Step;
            mg2.OnWristEvaluated += HandleEvaluated;
            RenderMg2Step(mg2.CurrentStep);
        }

        private void RenderMg2Step(WristChallengeStep step)
        {
            ClearContainer();
            if (step == WristChallengeStep.Challenge1_DistalRadiusDrujEpl)
            {
                if (host != null) host.SetCollimationVisual(1f);
                CyanNeonUiFactory.CreateText("Sub", stageContainer, "Reto 1/3 (Radio Distal): Inclinación tangencial 11°-15° y oblicuas 20°-30°:", 14, CyanNeonUiFactory.GreenSuccess);
                CyanNeonUiFactory.CreateLabeledSlider("Tilt", stageContainer, "Inclinación Tangencial", 0f, 30f, 0f, true, v => $"{v:F0}° (Meta 11°-15°)", v => { rTilt = v; mg2.SetDistalRadiusAngles(rTilt, rObl); });
                CyanNeonUiFactory.CreateLabeledSlider("Obl", stageContainer, "Oblicua Pronosupinación", 0f, 45f, 0f, true, v => $"{v:F0}° (Meta 20°-30°)", v => { rObl = v; mg2.SetDistalRadiusAngles(rTilt, rObl); });
                var row = CyanNeonUiFactory.CreateHorizontalRow("RowDruj", stageContainer, 48f);
                CyanNeonUiFactory.CreateButton("NoDruj", row.transform, "Aprobar: Sin Invasión", CyanNeonUiFactory.BtnDarkBg, CyanNeonUiFactory.TextLight, () => mg2.ConfirmDrujAndEplAudit(false), 46f, 14);
                CyanNeonUiFactory.CreateButton("FlagDruj", row.transform, "Señalar Invasión DRUJ + EPL", CyanNeonUiFactory.BtnDarkBg, CyanNeonUiFactory.TextLight, () => mg2.ConfirmDrujAndEplAudit(true), 46f, 14);
                CyanNeonUiFactory.ShuffleLastChildren(row.transform, 2);
            }
            else if (step == WristChallengeStep.Challenge2_ScaphoidView)
            {
                CyanNeonUiFactory.CreateText("Sub", stageContainer, "Reto 2/3 (Escafoides): Desviación cubital máx + 30° extensión + colimación cerrada:", 14, CyanNeonUiFactory.GreenSuccess);
                CyanNeonUiFactory.CreateToggle("Ulnar", stageContainer, "Desviación Cubital Máxima", false, v => { scaphUlnar = v; mg2.ConfigureScaphoidPosition(scaphUlnar, scaphExt, scaphColl); });
                CyanNeonUiFactory.CreateLabeledSlider("Ext", stageContainer, "Extensión Dorsal", 0f, 45f, 0f, true, v => $"{v:F0}° (Meta 30°)", v => { scaphExt = v; mg2.ConfigureScaphoidPosition(scaphUlnar, scaphExt, scaphColl); });
                CyanNeonUiFactory.CreateLabeledSlider("Coll", stageContainer, "Apertura Colimación", 0.15f, 1f, 1f, false, v => $"{v * 100f:F0}% (Meta <=45%)", v => { scaphColl = v; mg2.ConfigureScaphoidPosition(scaphUlnar, scaphExt, scaphColl); if (host != null) host.SetCollimationVisual(v); });
                CyanNeonUiFactory.CreateButton("ShootScaph", stageContainer, "DISPARAR PROYECCIÓN ESCAFOIDES", new Color(0f, 0.45f, 0.62f, 1f), CyanNeonUiFactory.TextLight, () => { if (host != null) host.TriggerFluoroPulseVisual(); mg2.ShootScaphoidView(); }, 48f);
            }
            else
            {
                if (host != null) host.SetCollimationVisual(1f);
                CyanNeonUiFactory.CreateText("Sub", stageContainer, "Reto 3/3 (Mini C-Arm - Vosbikian 2014): Prepara la exposición del paciente y del equipo:", 14, CyanNeonUiFactory.GreenSuccess);
                CyanNeonUiFactory.CreateToggle("IndepTbl", stageContainer, "Apoyar la Mano en Mesa Independiente", false, v => { miniIndepTable = v; mg2.ConfigureMiniCArmSafety(miniIndepTable, miniPpe, forcepsCm); });
                CyanNeonUiFactory.CreateToggle("FullPpe", stageContainer, "EPP Plomado Completo en Todo el Equipo", false, v => { miniPpe = v; mg2.ConfigureMiniCArmSafety(miniIndepTable, miniPpe, forcepsCm); });
                CyanNeonUiFactory.CreateToggle("GloveTrap", stageContainer, "Sostener la Mano con Guante Plomado en el Haz", false, v => leadGloveInBeam = v);
                CyanNeonUiFactory.CreateLabeledSlider("Forceps", stageContainer, "Pinza Kocher Larga (Fuera del Haz)", 8f, 25f, 10f, true, v => $"{v:F0} cm (Meta >15 cm)", v => { forcepsCm = v; mg2.ConfigureMiniCArmSafety(miniIndepTable, miniPpe, forcepsCm); });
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
            if (step == SpineChallengeStep.Step1_ParallaxCorrection)
            {
                CyanNeonUiFactory.CreateText("Sub", stageContainer, "Paso 1/3 (Paralelaje): Centra la vértebra en el monitor para eliminar doble contorno:", 14, CyanNeonUiFactory.GreenSuccess);
                CyanNeonUiFactory.CreateLabeledSlider("Parallax", stageContainer, "Desplazamiento en Pantalla", -1f, 1f, 0.45f, false,
                    v => $"{v:+0.00;-0.00;0.00} (Meta ±0.08)", v => mg3.TranslateLongitudinalToCenterVertebra(v));
                CyanNeonUiFactory.CreateButton("ShootApSp", stageContainer, "DISPARAR AP VERDADERA ESPINAL", new Color(0f, 0.45f, 0.62f, 1f), CyanNeonUiFactory.TextLight, () => mg3.ShootTrueApVertebra(), 48f);
            }
            else if (step == SpineChallengeStep.Step2_Lee2012BehavioralSafety)
            {
                CyanNeonUiFactory.CreateText("Sub", stageContainer, "Paso 2/3 (Lee 2012): Lateral espinal (C7-T1), gafas, manos fuera y giro cefálico 90°:", 14, CyanNeonUiFactory.GreenSuccess);
                CyanNeonUiFactory.CreateToggle("GlassesSp", stageContainer, "Gafas Plomadas puestas", false, v => { spGlasses = v; UpdateLatSp(); });
                CyanNeonUiFactory.CreateToggle("HandsSp", stageContainer, "Manos fuera del haz primario lateral", false, v => { spHandsClear = v; UpdateLatSp(); });
                CyanNeonUiFactory.CreateToggle("TractSp", stageContainer, "Tracción caudal de hombros (despejar C7-T1)", false, v => { spTraction = v; UpdateLatSp(); });
                CyanNeonUiFactory.CreateLabeledSlider("HeadTurn", stageContainer, "Giro de Cabeza Opuesto al Paciente", 0f, 90f, 0f, true, v => $"{v:F0}° (Meta 90°)", v => { spHeadTurn = v; UpdateLatSp(); });
                CyanNeonUiFactory.CreateButton("ShootLatSp", stageContainer, "DISPARAR LATERAL ESPINAL", new Color(0f, 0.45f, 0.62f, 1f), CyanNeonUiFactory.TextLight, () => mg3.ShootLateralSpine(), 48f);
            }
            else
            {
                CyanNeonUiFactory.CreateText("Sub", stageContainer, "Paso 3/3 (CBCT / O-Arm 3D): Audita los cortes axiales de tornillos pediculares:", 14, CyanNeonUiFactory.GreenSuccess);
                CyanNeonUiFactory.CreateButton("ApprovePed", stageContainer, "Aprobar Instrumentación y Cerrar Piel", CyanNeonUiFactory.BtnDarkBg, CyanNeonUiFactory.TextLight, () => mg3.SubmitPedicle3DAudit(false), 52f);
                CyanNeonUiFactory.CreateButton("FlagPed", stageContainer, "Señalar Perforación Medial en el Corte 3D", CyanNeonUiFactory.BtnDarkBg, CyanNeonUiFactory.TextLight, () => mg3.SubmitPedicle3DAudit(true), 52f);
                CyanNeonUiFactory.ShuffleLastChildren(stageContainer, 2);
            }
        }

        private void UpdateLatSp()
        {
            mg3.ConfigureLateralProtection(spGlasses, spHeadTurn, spHandsClear, spTraction);
        }
    }
}
