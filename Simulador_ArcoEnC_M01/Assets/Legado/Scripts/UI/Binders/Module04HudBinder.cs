using UnityEngine;
using UnityEngine.UI;
using TMPro;
using CArmSimulator.Core;
using CArmSimulator.Minigames.Module04;

namespace CArmSimulator.UI.Binders
{
    public class Module04HudBinder : IModuleHudBinder
    {
        private ModuleSceneHudController host;
        private Transform root;
        private M04_MG1_HipTractionAO3 mg1;
        private M04_MG2_KneeLaserAlignment mg2;
        private M04_MG3_AnkleMortise3D mg3;
        private Transform stageContainer;

        public void BuildPhaseWorkspace(ModuleSceneHudController hudHost, Transform workspaceRoot, int phase, MinigameBase controller)
        {
            host = hudHost;
            root = workspaceRoot;

            if (phase == 1 && controller is M04_MG1_HipTractionAO3 h) { mg1 = h; BindMG1(); }
            else if (phase == 2 && controller is M04_MG2_KneeLaserAlignment k) { mg2 = k; BindMG2(); }
            else if (phase == 3 && controller is M04_MG3_AnkleMortise3D a) { mg3 = a; BindMG3(); }
        }

        public void Unbind()
        {
            if (mg1 != null) { mg1.OnStepChanged -= RenderMg1Step; mg1.OnHipActionEvaluated -= HandleEvaluated; }
            if (mg2 != null) { mg2.OnPhaseChanged -= RenderMg2Phase; mg2.OnKneeEvaluated -= HandleEvaluated; }
            if (mg3 != null) { mg3.OnStepChanged -= RenderMg3Step; mg3.OnAnkleEvaluated -= HandleEvaluated; }
        }

        private void HandleEvaluated(bool ok, string msg)
        {
            if (host != null) host.ShowDraNovaDialog(ok ? "QUIRÓFANO // VERIFICADO" : "QUIRÓFANO // ALERTA ORTOPÉDICA", msg,
                ok ? NovaCardTone.GreenSuccess : NovaCardTone.RedDanger);
        }

        private void PrepareContainer(string title)
        {
            var col = CyanNeonUiFactory.CreateVerticalSection("M4_Root", root, 8f);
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

        // ── MG1: HipTractionAO3 ─────────────────────────────────────────────
        private float hipAngle = 0f;
        private bool hipTubeUnder = true;
        private float hipSsd = 32f;
        private float axialFloorDeg = 15f;

        private void BindMG1()
        {
            hipAngle = 0f;
            hipTubeUnder = true;
            hipSsd = 32f;
            axialFloorDeg = 15f;
            PrepareContainer("ESTACIÓN CADERA (MESA DE TRACCIÓN AO 3)");
            mg1.OnStepChanged += RenderMg1Step;
            mg1.OnHipActionEvaluated += HandleEvaluated;
            RenderMg1Step(mg1.CurrentStep);
        }

        private void RenderMg1Step(HipTractionStep step)
        {
            ClearContainer();
            var hipCase = mg1.CurrentCase;
            if (hipCase != null) CaseHeader(mg1.CaseIndex, mg1.CaseCount, hipCase.title, hipCase.context);
            if (step == HipTractionStep.Step1_TableAccess45Deg)
            {
                CyanNeonUiFactory.CreateText("Sub", stageContainer, "Paso 1/3: Ingresa entre las piernas a 45° con tubo abajo y SSD >=30 cm:", 14, CyanNeonUiFactory.GreenSuccess);
                CyanNeonUiFactory.CreateLabeledSlider("EntryAng", stageContainer, "Ángulo Entrada Entre Piernas", 0f, 90f, 0f, true, v => $"{v:F0}° (Meta 45°)", v => { hipAngle = v; mg1.SetTableEntryGeometry(hipAngle, hipTubeUnder, hipSsd); });
                CyanNeonUiFactory.CreateToggle("TubeUnder", stageContainer, "Tubo emisor debajo de la mesa", true, v => { hipTubeUnder = v; mg1.SetTableEntryGeometry(hipAngle, hipTubeUnder, hipSsd); });
                CyanNeonUiFactory.CreateLabeledSlider("HipSsd", stageContainer, "Distancia Foco-Piel (SSD)", 20f, 45f, 32f, true, v => $"{v:F0} cm (Mín 30 cm)", v => { hipSsd = v; mg1.SetTableEntryGeometry(hipAngle, hipTubeUnder, hipSsd); });
                CyanNeonUiFactory.CreateButton("ConfirmHip1", stageContainer, "CONFIRMAR ACCESO A MESA DE TRACCIÓN", new Color(0f, 0.45f, 0.62f, 1f), CyanNeonUiFactory.TextLight, () => mg1.ConfirmTableAccess(), 48f);
            }
            else if (step == HipTractionStep.Step2_AxialTranslateralSafety)
            {
                CyanNeonUiFactory.CreateText("Sub", stageContainer, "Paso 2/3: Transición AP -> Axial Translateral (~15° del suelo). ¿De qué lado del paciente se ubica el equipo?", 14, CyanNeonUiFactory.GreenSuccess);
                var sideRow = CyanNeonUiFactory.CreateHorizontalRow("TeamSide", stageContainer, 44f);
                Button left = null, right = null;
                left = CyanNeonUiFactory.CreateButton("SideLeft", sideRow.transform, "Equipo a la izquierda del paciente", CyanNeonUiFactory.BtnDarkBg, CyanNeonUiFactory.TextLight, () =>
                {
                    mg1.SetTeamSide("izquierda");
                    CyanNeonUiFactory.SetButtonSelected(left, true);
                    CyanNeonUiFactory.SetButtonSelected(right, false);
                }, 42f, 13);
                right = CyanNeonUiFactory.CreateButton("SideRight", sideRow.transform, "Equipo a la derecha del paciente", CyanNeonUiFactory.BtnDarkBg, CyanNeonUiFactory.TextLight, () =>
                {
                    mg1.SetTeamSide("derecha");
                    CyanNeonUiFactory.SetButtonSelected(right, true);
                    CyanNeonUiFactory.SetButtonSelected(left, false);
                }, 42f, 13);
                CyanNeonUiFactory.ShuffleLastChildren(sideRow.transform, 2);
                CyanNeonUiFactory.CreateLabeledSlider("AxialAng", stageContainer, "Inclinación Respecto al Suelo", 0f, 30f, 15f, true, v => $"{v:F0}° (~15° ideal)", v => axialFloorDeg = v);
                CyanNeonUiFactory.CreateButton("ShootAx", stageContainer, "DISPARAR AXIAL TRANSLATERAL", new Color(0f, 0.45f, 0.62f, 1f), CyanNeonUiFactory.TextLight, () => mg1.ShootAxialTranslateral(axialFloorDeg), 48f);
            }
            else
            {
                CyanNeonUiFactory.CreateText("Sub", stageContainer, "Paso 3/3: Distancia punta-ápex (TAD) de la guía del tornillo cefálico:", 14, CyanNeonUiFactory.GreenSuccess);
                if (hipCase != null)
                    CyanNeonUiFactory.CreateText("TadData", stageContainer, $"AP: {hipCase.tadApMm:F0} mm  |  Lateral: {hipCase.tadLatMm:F0} mm  (corregidas por magnificación)", 15, CyanNeonUiFactory.CyanHighContrast);
                CyanNeonUiFactory.CreateButton("AcceptTad", stageContainer, "Aceptar la posición y fijar el tornillo", CyanNeonUiFactory.BtnDarkBg, CyanNeonUiFactory.TextLight, () => { if (host != null) host.TriggerFluoroPulseVisual(); mg1.DecideTipApexDistance(true); }, 46f);
                CyanNeonUiFactory.CreateButton("RepositionTad", stageContainer, "Reposicionar la guía antes de fijar", CyanNeonUiFactory.BtnDarkBg, CyanNeonUiFactory.TextLight, () => mg1.DecideTipApexDistance(false), 46f);
                CyanNeonUiFactory.ShuffleLastChildren(stageContainer, 2);
            }
        }

        // ── MG2: KneeLaserAlignment ─────────────────────────────────────────
        private TMP_Text kneeShotsLbl;

        private void BindMG2()
        {
            PrepareContainer("ORTOGONALIDAD Y PUNTERÍA LÁSER");
            mg2.OnPhaseChanged += RenderMg2Phase;
            mg2.OnKneeEvaluated += HandleEvaluated;
            RenderMg2Phase(mg2.CurrentPhase);
        }

        private void RenderMg2Phase(KneeLaserPhase p)
        {
            ClearContainer();
            var kneeCase = mg2.CurrentCase;
            if (kneeCase != null) CaseHeader(mg2.CaseIndex, mg2.CaseCount, kneeCase.title, kneeCase.context);
            if (p == KneeLaserPhase.Phase1_SelectiveLaserDecision)
            {
                CyanNeonUiFactory.CreateText("Sub", stageContainer, "Fase 1/3 (Shuler 2013): Criterio selectivo de puntería láser:", 14, CyanNeonUiFactory.GreenSuccess);
                var laserStatus = CyanNeonUiFactory.CreateText("LaserSt", stageContainer, mg2.KneeLaserCentered ? "1. Rodilla láser: OK: Centrada" : "1. Rodilla láser: Pendiente", 14,
                    mg2.KneeLaserCentered ? CyanNeonUiFactory.GreenSuccess : CyanNeonUiFactory.AmberTutor);
                var rKnee = CyanNeonUiFactory.CreateHorizontalRow("RKnee", stageContainer, 44f);
                CyanNeonUiFactory.CreateButton("BlindKnee", rKnee.transform, "Rodilla: Centrar a Ojo", CyanNeonUiFactory.BtnDarkBg, CyanNeonUiFactory.TextLight, () => mg2.AimKneeWithLaser(false), 42f, 13);
                CyanNeonUiFactory.CreateButton("LaserKnee", rKnee.transform, "Rodilla: Centrar con Cruz Láser", CyanNeonUiFactory.BtnDarkBg, CyanNeonUiFactory.TextLight, () =>
                {
                    mg2.AimKneeWithLaser(true);
                    if (mg2.KneeLaserCentered)
                    {
                        laserStatus.text = "1. Rodilla láser: OK: Centrada";
                        laserStatus.color = CyanNeonUiFactory.GreenSuccess;
                    }
                }, 42f, 13);
                CyanNeonUiFactory.ShuffleLastChildren(rKnee.transform, 2);

                CyanNeonUiFactory.CreateText("Sub2", stageContainer, "Ahora, la cadera de este caso (revisa el IMC del paciente): ¿cómo centras?", 14, CyanNeonUiFactory.AmberTutor);
                CyanNeonUiFactory.CreateButton("TrustLaserHip", stageContainer, "Cadera: Centrar solo con el Puntero Láser", CyanNeonUiFactory.BtnDarkBg, CyanNeonUiFactory.TextLight, () => mg2.EvaluateHipAiming(true), 46f);
                CyanNeonUiFactory.CreateButton("LandmarksHip", stageContainer, "Cadera: Centrar con Reparos Óseos", CyanNeonUiFactory.BtnDarkBg, CyanNeonUiFactory.TextLight, () => mg2.EvaluateHipAiming(false), 46f);
                CyanNeonUiFactory.ShuffleLastChildren(stageContainer, 2);
            }
            else if (p == KneeLaserPhase.Phase2_CondylarSuperposition)
            {
                CyanNeonUiFactory.CreateText("Sub", stageContainer, "Fase 2/3: Corrige la lateral oblicua hasta superponer ambos cóndilos (±3°):", 14, CyanNeonUiFactory.GreenSuccess);
                var condLbl = CyanNeonUiFactory.CreateText("CondLbl", stageContainer, $"Desviación condilar: {mg2.CondylarRotationErrorDeg:+0;-0;0}° (Meta ±3°)", 15, CyanNeonUiFactory.AmberTutor);
                void RefreshCond()
                {
                    float e = mg2.CondylarRotationErrorDeg;
                    condLbl.text = $"Desviación condilar: {e:+0;-0;0}° (Meta ±3°)";
                    condLbl.color = Mathf.Abs(e) <= 3f ? CyanNeonUiFactory.GreenSuccess : CyanNeonUiFactory.AmberTutor;
                }
                var rLimb = CyanNeonUiFactory.CreateHorizontalRow("RLimb", stageContainer, 44f);
                CyanNeonUiFactory.CreateButton("RotMinus", rLimb.transform, "Rotar Extremidad -4°", CyanNeonUiFactory.BtnDarkBg, CyanNeonUiFactory.CyanNeon, () => { mg2.RotatePatientLimbDeg(-4f); RefreshCond(); });
                CyanNeonUiFactory.CreateButton("RotPlus", rLimb.transform, "Rotar Extremidad +4°", CyanNeonUiFactory.BtnDarkBg, CyanNeonUiFactory.CyanNeon, () => { mg2.RotatePatientLimbDeg(4f); RefreshCond(); });
                CyanNeonUiFactory.CreateButton("MoveArc", stageContainer, "Mover Todo el Arco en C", CyanNeonUiFactory.BtnDarkBg, CyanNeonUiFactory.TextLight, () => mg2.AttemptMoveWholeCArmForCondyles(), 44f);
                CyanNeonUiFactory.CreateButton("ShootCond", stageContainer, "DISPARAR LATERAL CONDILAR", new Color(0f, 0.45f, 0.62f, 1f), CyanNeonUiFactory.TextLight, () => { if (host != null) host.TriggerFluoroPulseVisual(); mg2.ShootCondylarLateral(); }, 48f);
            }
            else
            {
                CyanNeonUiFactory.CreateText("Sub", stageContainer, "Fase 3/3: Valida ortogonalidad en <=4 disparos. Corrige solo si la lateral muestra desplazamiento:", 14, CyanNeonUiFactory.GreenSuccess);
                kneeShotsLbl = CyanNeonUiFactory.CreateText("KShots", stageContainer, $"Disparos: {mg2.OrthogonalShotsUsed} / 4 | Lat 90°: Pendiente", 15, CyanNeonUiFactory.CyanHighContrast);
                void RefreshOrthoStatus()
                {
                    if (kneeShotsLbl == null) return;
                    string lat = mg2.LateralViewChecked ? mg2.LateralFinding : "Pendiente";
                    string red = mg2.ReductionCorrected ? " | Corregido" : "";
                    kneeShotsLbl.text = $"Disparos: {mg2.OrthogonalShotsUsed} / 4 | Lat 90°: {lat}{red}";
                }
                var rPlanes = CyanNeonUiFactory.CreateHorizontalRow("RPlanes", stageContainer, 44f);
                CyanNeonUiFactory.CreateButton("ApShot", rPlanes.transform, "Disparo AP", CyanNeonUiFactory.BtnDarkBg, CyanNeonUiFactory.TextLight, () => { if (host != null) host.TriggerFluoroPulseVisual(); mg2.TakeOrthogonalShot(false); RefreshOrthoStatus(); });
                CyanNeonUiFactory.CreateButton("LatShot", rPlanes.transform, "Disparo Lateral 90°", CyanNeonUiFactory.BtnDarkBg, CyanNeonUiFactory.CyanNeon, () => { if (host != null) host.TriggerFluoroPulseVisual(); mg2.TakeOrthogonalShot(true); RefreshOrthoStatus(); });
                CyanNeonUiFactory.CreateButton("FixDisp", stageContainer, "Corregir Desplazamiento", CyanNeonUiFactory.BtnDarkBg, CyanNeonUiFactory.AmberTutor, () => { mg2.CorrectHiddenDisplacement(); RefreshOrthoStatus(); }, 44f);
                CyanNeonUiFactory.CreateButton("Approve", stageContainer, "APROBAR REDUCCIÓN FINAL", new Color(0f, 0.45f, 0.62f, 1f), CyanNeonUiFactory.TextLight, () => { if (host != null) host.TriggerFluoroPulseVisual(); mg2.ApproveFinalReduction(); }, 48f);
            }
        }

        // ── MG3: AnkleMortise3D ─────────────────────────────────────────────
        private void BindMG3()
        {
            PrepareContainer("MORTAJA Y BARRIDO 3D CBCT (TOBILLO AO 4)");
            mg3.OnStepChanged += RenderMg3Step;
            mg3.OnAnkleEvaluated += HandleEvaluated;
            RenderMg3Step(mg3.CurrentStep);
        }

        private void RenderMg3Step(AnkleMortiseStep step)
        {
            ClearContainer();
            var ankleCase = mg3.CurrentCase;
            if (ankleCase != null) CaseHeader(mg3.CaseIndex, mg3.CaseCount, ankleCase.title, ankleCase.context);
            if (step == AnkleMortiseStep.Step1_MortiseRotation)
            {
                CyanNeonUiFactory.CreateText("Sub", stageContainer, "Paso 1/3: Centra láser entre maléolos y rota internamente 15°-20° (Mortaja):", 14, CyanNeonUiFactory.GreenSuccess);
                CyanNeonUiFactory.CreateToggle("LaserMal", stageContainer, "Centrar cruz láser entre maléolos medial y lateral", false, v => { if (v) mg3.CenterLaserBetweenMalleoli(); });
                CyanNeonUiFactory.CreateLabeledSlider("MortAng", stageContainer, "Rotación Interna del Tobillo", 0f, 40f, mg3.AnkleInternalRotationDeg, true,
                    v => $"{v:F0}° (Meta 15°-20°)", v => mg3.SetAnkleInternalRotation(v));
                CyanNeonUiFactory.CreateButton("EvalMort", stageContainer, "EVALUAR PROYECCIÓN DE MORTAJA", new Color(0f, 0.45f, 0.62f, 1f), CyanNeonUiFactory.TextLight, () => mg3.EvaluateSyndesmosisMortise(), 48f);
            }
            else if (step == AnkleMortiseStep.Step2_Cbct3DSweep)
            {
                CyanNeonUiFactory.CreateText("Sub", stageContainer, "Paso 2/3: Calcáneo/pilón tibial luce aceptable en 2D. Decide cómo validar la reducción:", 14, CyanNeonUiFactory.GreenSuccess);
                CyanNeonUiFactory.CreateToggle("Clear3D", stageContainer, "Verificar despeje completo de obstáculos para giro 180°-200°", false, v => mg3.Verify3DObstacleClearance(v));
                CyanNeonUiFactory.CreateButton("Trust2D", stageContainer, "Validar con Control 2D (AP y Lateral)", CyanNeonUiFactory.BtnDarkBg, CyanNeonUiFactory.TextLight, () => mg3.RunCbct3DSweep(trust2DOnlyInstead: true), 46f);
                CyanNeonUiFactory.CreateButton("Run3D", stageContainer, "Validar con Barrido Rotacional CBCT 3D", CyanNeonUiFactory.BtnDarkBg, CyanNeonUiFactory.TextLight, () => mg3.RunCbct3DSweep(trust2DOnlyInstead: false), 48f);
                CyanNeonUiFactory.ShuffleLastChildren(stageContainer, 2);
            }
            else
            {
                CyanNeonUiFactory.CreateText("Sub", stageContainer, "Paso 3/3: Inspecciona los cortes axiales/coronales MPR antes de cerrar piel:", 14, CyanNeonUiFactory.GreenSuccess);
                if (ankleCase != null && !string.IsNullOrEmpty(ankleCase.mprFinding))
                    CyanNeonUiFactory.CreateText("MprFinding", stageContainer, $"Cortes MPR: {ankleCase.mprFinding}", 14, CyanNeonUiFactory.CyanHighContrast);
                CyanNeonUiFactory.CreateButton("CloseClean", stageContainer, "Aprobar Tornillos y Cerrar Piel", CyanNeonUiFactory.BtnDarkBg, CyanNeonUiFactory.TextLight, () => mg3.SubmitMprScrewAudit(M04_MG3_AnkleMortise3D.JointNone), 48f);
                CyanNeonUiFactory.CreateButton("FlagSubtalar", stageContainer, "Retirar Tornillo: Articulación Subastragalina", CyanNeonUiFactory.BtnDarkBg, CyanNeonUiFactory.TextLight, () => mg3.SubmitMprScrewAudit("subastragalina"), 48f);
                CyanNeonUiFactory.CreateButton("FlagTibiotalar", stageContainer, "Retirar Tornillo: Articulación Tibioastragalina", CyanNeonUiFactory.BtnDarkBg, CyanNeonUiFactory.TextLight, () => mg3.SubmitMprScrewAudit("tibioastragalina"), 48f);
                CyanNeonUiFactory.ShuffleLastChildren(stageContainer, 3);
            }
        }
    }
}
