using System;
using System.Collections;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using CArmSimulator.Audio;
using CArmSimulator.Core;
using CArmSimulator.Data;
using CArmSimulator.Minigames;
using CArmSimulator.Scorm;
using CArmSimulator.Web;
using CArmSimulator.UI.Binders;

namespace CArmSimulator.UI
{
    public enum NovaCardTone
    {
        CyanInfo,
        RedDanger,
        AmberTutor,
        GreenSuccess
    }

    public interface IModuleHudBinder
    {
        void BuildPhaseWorkspace(ModuleSceneHudController host, Transform workspaceRoot, int phase, MinigameBase controller);
        void Unbind();
    }

    /// <summary>
    /// Unified Cyan-Neon Canvas HUD, WebGL Platform Bridge, and Dra. Nova Clinical Card controller
    /// for Modules 2 through 5 (scenes Modulo02..Modulo05).
    /// </summary>
    public class ModuleSceneHudController : MonoBehaviour
    {
        private const float TUTOR_MANDATORY_READ_SECONDS = 15f;

        [Header("Module Identity")]
        [Range(2, 5)] public int moduleNumber = 2;
        public string moduleTitle = "MÓDULO 2: RIESGOS, DOSIS Y PROTECCIÓN";

        [Header("Single-Phase Web Mode")]
        public bool singlePhaseWebMode = true;
        [Range(1, 3)] public int defaultStartPhase = 1;

        [Header("Controllers (1-3)")]
        [SerializeField] private MinigameBase phase1Controller;
        [SerializeField] private MinigameBase phase2Controller;
        [SerializeField] private MinigameBase phase3Controller;

        [Header("Fluoroscopy Visuals")]
        [SerializeField] private RenderTexture fluoroscopeRenderTexture;

        // UI Elements built at runtime
        private Canvas masterCanvas;
        private TMP_Text topTitleText;
        private TMP_Text scoreValueText;
        private TMP_Text timerValueText;
        private TMP_Text attemptsBadgeText;
        private TMP_Text monitorTelemetryText;
        private Button[] phaseTabButtons = new Button[3];
        private RectTransform shutterTop;
        private RectTransform shutterBottom;
        private RectTransform shutterLeft;
        private RectTransform shutterRight;
        private Image xrayFlashOverlay;
        private Coroutine flashCoroutine;

        private GameObject draNovaCard;
        private Outline draNovaOutline;
        private TMP_Text draNovaTitleText;
        private TMP_Text draNovaBodyText;
        private Button draNovaContinueButton;
        private TMP_Text draNovaContinueButtonText;

        private Transform workspaceRoot;
        private IModuleHudBinder activeBinder;
        private MinigameBase activeMinigame;
        private int currentPhase = 1;

        private bool isTutorCountdownActive = false;
        private Coroutine tutorCountdownCoroutine;
        private bool isPhaseReported = false;
        private int lastDisplayedSecond = -1;
        private int lastAttemptsFails = -1;
        private bool lastTutorActive = false;

        // Respuesta visible y audible a cada acción (HudJuice.cs)
        private HudJuice juice;

        // Diseño adaptable: el simulador vive en un iframe de la plataforma (~1000×625 en escritorio,
        // menos en un celular) y el HUD está pensado para 1920×1080
        private CanvasScaler hudScaler;
        private RectTransform leftPanelRT;
        private RectTransform rightPanelRT;
        private int lastLayoutWidth = -1;
        private int lastLayoutHeight = -1;

        /// <summary>
        /// Corrimiento horizontal de la imagen 3D (lens shift): el arco y la mesa quedaban detrás del
        /// panel izquierdo; así se centran en la columna libre entre los dos paneles.
        /// </summary>
        public float sceneLensShiftX = -0.065f;
        /// <summary>Corrimiento con los paneles laterales anchos (pantallas chicas): la columna libre queda más a la izquierda.</summary>
        public float compactLensShiftX = -0.02f;
        private Camera framedCamera;

        public void ConfigureModule(int modNumber, string title, RenderTexture rt,
            MinigameBase p1, MinigameBase p2, MinigameBase p3)
        {
            moduleNumber = modNumber;
            moduleTitle = title;
            fluoroscopeRenderTexture = rt;
            phase1Controller = p1;
            phase2Controller = p2;
            phase3Controller = p3;
        }

        private void Start()
        {
            AudioSFXManager.EnsureInstance().StartAmbient();
            ResolveControllersIfUnassigned();
            BuildHudCanvas();
            FrameSceneCamera();

            if (ScormBridge.Instance != null)
            {
                ScormBridge.Instance.PhaseAcknowledged -= OnPlatformPhaseAcknowledged;
                ScormBridge.Instance.PhaseAcknowledged += OnPlatformPhaseAcknowledged;
            }

            int targetPhase = ResolveInitialPhase();
            ActivatePhase(targetPhase);
        }

        private void Update()
        {
            UpdateAttemptsBadge();
            if (Screen.width != lastLayoutWidth || Screen.height != lastLayoutHeight) ApplyAdaptiveLayout();
        }

        /// <summary>
        /// Resolución de referencia según la altura real del lienzo: cuanto más chica la pantalla, más
        /// chica la referencia y más grande la interfaz. Con 1920×1080 fijo, en el iframe de escritorio
        /// (~625 px de alto) el texto del panel derecho quedaba en ~10 px y en un celular era ilegible.
        /// En pantallas bajas o angostas los paneles laterales además ganan ancho a costa de la vista 3D.
        /// </summary>
        public static float ReferenceHeightFor(int screenHeight)
        {
            if (screenHeight < 480) return 540f;   // celular en horizontal
            if (screenHeight < 760) return 700f;   // iframe de escritorio, tableta
            if (screenHeight < 1000) return 860f;  // ventana mediana
            return 1080f;                          // pantalla completa grande
        }

        private void ApplyAdaptiveLayout()
        {
            lastLayoutWidth = Screen.width;
            lastLayoutHeight = Screen.height;
            if (hudScaler != null)
            {
                float refH = ReferenceHeightFor(Screen.height);
                hudScaler.referenceResolution = new Vector2(refH * 16f / 9f, refH);
            }

            bool compact = Screen.height < 760 || Screen.width < 1100;
            if (framedCamera != null) framedCamera.lensShift = new Vector2(compact ? compactLensShiftX : sceneLensShiftX, framedCamera.lensShift.y);
            if (leftPanelRT != null)
            {
                leftPanelRT.anchorMin = new Vector2(0.005f, 0.015f);
                leftPanelRT.anchorMax = new Vector2(compact ? 0.255f : 0.29f, 0.895f);
            }
            if (rightPanelRT != null)
            {
                rightPanelRT.anchorMin = new Vector2(compact ? 0.55f : 0.62f, 0.015f);
                rightPanelRT.anchorMax = new Vector2(0.995f, 0.895f);
            }
        }

        private void OnDestroy()
        {
            UnhookActiveMinigame();
            activeBinder?.Unbind();
            if (ScormBridge.Instance != null)
            {
                ScormBridge.Instance.PhaseAcknowledged -= OnPlatformPhaseAcknowledged;
            }
            if (tutorCountdownCoroutine != null)
            {
                StopCoroutine(tutorCountdownCoroutine);
                tutorCountdownCoroutine = null;
            }
            if (flashCoroutine != null)
            {
                StopCoroutine(flashCoroutine);
                flashCoroutine = null;
            }
        }

        private void ResolveControllersIfUnassigned()
        {
            if (phase1Controller != null && phase2Controller != null && phase3Controller != null) return;

            var local = GetComponents<MinigameBase>();
            if (local.Length < 3)
            {
                var sceneOnly = new System.Collections.Generic.List<MinigameBase>();
                foreach (var m in FindObjectsByType<MinigameBase>())
                {
                    if (m.gameObject.scene == gameObject.scene) sceneOnly.Add(m);
                }
                local = sceneOnly.ToArray();
            }

            Array.Sort(local, (a, b) => string.CompareOrdinal(a.GetType().Name, b.GetType().Name));
            if (local.Length > 0 && phase1Controller == null) phase1Controller = local[0];
            if (local.Length > 1 && phase2Controller == null) phase2Controller = local[1];
            if (local.Length > 2 && phase3Controller == null) phase3Controller = local[2];
        }

        private int ResolveInitialPhase()
        {
            if (WebLaunchContext.Phase >= 1 && WebLaunchContext.Phase <= 3)
            {
                return WebLaunchContext.Phase;
            }

            string url = Application.absoluteURL;
            if (!string.IsNullOrEmpty(url))
            {
                var match = Regex.Match(url, @"[?&]phase=([1-3])", RegexOptions.IgnoreCase);
                if (match.Success && int.TryParse(match.Groups[1].Value, out int parsed))
                {
                    return parsed;
                }
            }

            return Mathf.Clamp(defaultStartPhase, 1, 3);
        }

        public void LaunchSinglePhaseFromWeb(string phaseStr)
        {
            if (int.TryParse(phaseStr, out int phase))
            {
                LaunchSinglePhaseFromWeb(phase);
            }
        }

        public void LaunchSinglePhaseFromWeb(int phaseIndex)
        {
            if (phaseIndex < 1 || phaseIndex > 3) return;
            singlePhaseWebMode = true;
            ActivatePhase(phaseIndex);
        }

        public void ActivatePhase(int phase)
        {
            currentPhase = Mathf.Clamp(phase, 1, 3);
            isPhaseReported = false;
            lastDisplayedSecond = -1;
            lastAttemptsFails = -1;
            lastTutorActive = false;

            if (tutorCountdownCoroutine != null)
            {
                StopCoroutine(tutorCountdownCoroutine);
                tutorCountdownCoroutine = null;
            }
            isTutorCountdownActive = false;
            if (draNovaContinueButton != null) draNovaContinueButton.interactable = true;

            UnhookActiveMinigame();
            activeBinder?.Unbind();

            // Stop inactive minigames
            if (phase1Controller != null && currentPhase != 1) phase1Controller.StopMinigame();
            if (phase2Controller != null && currentPhase != 2) phase2Controller.StopMinigame();
            if (phase3Controller != null && currentPhase != 3) phase3Controller.StopMinigame();

            activeMinigame = currentPhase == 1 ? phase1Controller
                           : currentPhase == 2 ? phase2Controller
                           : phase3Controller;

            UpdateTabStates();
            SetCollimationVisual(1f);

            if (activeMinigame == null)
            {
                ShowDraNovaDialog("ERROR DE CONFIGURACIÓN", "No se encontró el controlador del minijuego para esta fase.", NovaCardTone.RedDanger);
                return;
            }

            HookActiveMinigame();
            ClearWorkspace();

            // El marcador arranca en el puntaje de esta fase sin animar: si no, al cambiar de fase
            // contaría hacia abajo como si fuera un error
            if (juice != null) juice.ResetScore(activeMinigame.IsActive ? activeMinigame.CurrentScore : 0, activeMinigame.MaxScore);

            activeBinder = CreateBinderForModule(moduleNumber);

            // Casos clínicos de la partida: sin ellos la fase no empieza (los sortea la plataforma)
            if (!activeMinigame.HasCases && !activeMinigame.IsActive)
            {
                var waitingFor = activeMinigame;
                ShowDraNovaDialog("QUIRÓFANO // PREPARANDO CASOS",
                    "Dra. Nova: Preparando los casos clínicos de esta partida...", NovaCardTone.CyanInfo);
                CaseSession.Require($"m{moduleNumber}_s{currentPhase}",
                    json =>
                    {
                        if (activeMinigame != waitingFor) return;
                        waitingFor.SetCases(json);
                        StartActivePhase();
                    },
                    message => ShowDraNovaDialog("SIMULADOR // SIN CASOS CLÍNICOS", message, NovaCardTone.RedDanger));
                return;
            }
            StartActivePhase();
        }

        /// <summary>Arranca (o reanuda) el minijuego de la fase activa y arma su espacio de trabajo.</summary>
        private void StartActivePhase()
        {
            if (!activeMinigame.IsActive) activeMinigame.StartMinigame();
            else activeMinigame.ResumeMinigame();

            SyncSceneAnatomy();
            activeBinder.BuildPhaseWorkspace(this, workspaceRoot, currentPhase, activeMinigame);

            UpdateTimer(activeMinigame.RemainingTime);
            UpdateTelemetryBanner($"MOD 0{moduleNumber} | FASE {currentPhase}/3");

            ShowDraNovaDialog(
                $"QUIRÓFANO // {activeMinigame.DisplayName.ToUpperInvariant()}",
                $"Dra. Nova: Fase {currentPhase} activa. Completa los objetivos clínicos aplicando criterios ALARA y técnica ortopédica segura.",
                NovaCardTone.CyanInfo);
        }

        private void SyncSceneAnatomy()
        {
            var mgr = AnatomicalTargetManager.Instance != null ? AnatomicalTargetManager.Instance : FindAnyObjectByType<AnatomicalTargetManager>();
            if (mgr == null) return;
            AnatomyType target = AnatomyType.Femur;
            if (moduleNumber == 4 && currentPhase == 1) target = AnatomyType.Pelvis;
            else if (moduleNumber == 5 && currentPhase <= 2) target = AnatomyType.Shoulder;
            else if (moduleNumber == 5 && currentPhase == 3) target = AnatomyType.Pelvis;
            mgr.SetAnatomy(target, animate: false);
        }

        private static IModuleHudBinder CreateBinderForModule(int mod)
        {
            switch (mod)
            {
                case 2: return new Module02HudBinder();
                case 3: return new Module03HudBinder();
                case 4: return new Module04HudBinder();
                case 5: return new Module05HudBinder();
                default: return new Module02HudBinder();
            }
        }

        private void HookActiveMinigame()
        {
            if (activeMinigame == null) return;
            activeMinigame.OnScoreChanged += UpdateScore;
            activeMinigame.OnErrorRecorded += HandleErrorRecorded;
            activeMinigame.OnTimeUpdated += UpdateTimer;
            activeMinigame.OnTutorRescueTriggered += ShowTutorRescueDialog;
            activeMinigame.OnMinigameEnded += HandleMinigameEnded;
        }

        private void UnhookActiveMinigame()
        {
            if (activeMinigame == null) return;
            activeMinigame.OnScoreChanged -= UpdateScore;
            activeMinigame.OnErrorRecorded -= HandleErrorRecorded;
            activeMinigame.OnTimeUpdated -= UpdateTimer;
            activeMinigame.OnTutorRescueTriggered -= ShowTutorRescueDialog;
            activeMinigame.OnMinigameEnded -= HandleMinigameEnded;
        }

        private void HandleMinigameEnded(MinigameResult result)
        {
            if (isPhaseReported) return;
            if (juice != null) juice.PhaseCompleted(result.passed, result.score, result.maxScore);
            string title = result.passed ? "QUIRÓFANO // FASE SUPERADA" : "QUIRÓFANO // FASE NO SUPERADA";
            NovaCardTone tone = result.passed ? NovaCardTone.GreenSuccess : NovaCardTone.RedDanger;
            ShowDraNovaDialog(title,
                $"Dra. Nova: {result.feedback}\n\nPuntaje: {result.score}/{result.maxScore} pts | Errores: {result.errorCount}. Pulsa CONTINUAR para registrar tu resultado.",
                tone);
        }

        public void ShowDraNovaDialog(string title, string body, NovaCardTone? toneOverride = null)
        {
            if (draNovaCard == null) return;

            draNovaTitleText.text = title;
            draNovaBodyText.text = body;
            draNovaContinueButtonText.text = "CONTINUAR";

            NovaCardTone tone = toneOverride ?? InferTone(title);
            Color toneColor = tone switch
            {
                NovaCardTone.RedDanger => CyanNeonUiFactory.RedDanger,
                NovaCardTone.AmberTutor => CyanNeonUiFactory.AmberTutor,
                NovaCardTone.GreenSuccess => CyanNeonUiFactory.GreenSuccess,
                _ => CyanNeonUiFactory.CyanNeon
            };

            draNovaTitleText.color = toneColor;
            if (draNovaOutline != null) draNovaOutline.effectColor = toneColor;

            draNovaCard.SetActive(true);
        }

        public void ShowTutorRescueDialog(string title, string explanation)
        {
            string finalTitle = string.IsNullOrEmpty(title)
                ? "ASISTENCIA DEL TUTOR - LECTURA OBLIGATORIA (15s)"
                : title;

            ShowDraNovaDialog(finalTitle, explanation, NovaCardTone.AmberTutor);

            if (tutorCountdownCoroutine != null) StopCoroutine(tutorCountdownCoroutine);
            tutorCountdownCoroutine = StartCoroutine(TutorCountdownRoutine(TUTOR_MANDATORY_READ_SECONDS));
        }

        private IEnumerator TutorCountdownRoutine(float seconds)
        {
            isTutorCountdownActive = true;
            if (draNovaContinueButton != null) draNovaContinueButton.interactable = false;

            float remaining = seconds;
            while (remaining > 0f)
            {
                int sec = Mathf.CeilToInt(remaining);
                if (draNovaContinueButtonText != null)
                    draNovaContinueButtonText.text = $"CONTINUAR ({sec}s)";
                yield return new WaitForSeconds(1f);
                remaining -= 1f;
            }

            if (draNovaContinueButtonText != null) draNovaContinueButtonText.text = "CONTINUAR";
            if (draNovaContinueButton != null) draNovaContinueButton.interactable = true;

            isTutorCountdownActive = false;
            tutorCountdownCoroutine = null;
            if (activeMinigame != null) activeMinigame.UnfreezeTimerAfterTutor();
        }

        private void OnDraNovaContinueClicked()
        {
            if (isTutorCountdownActive) return;
            if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayUIClick();

            if (activeMinigame != null) activeMinigame.ResetFailedAttempts();
            UpdateAttemptsBadge();

            if (activeMinigame != null && activeMinigame.IsCompleted && !isPhaseReported)
            {
                ReportPhaseResultToPlatform();
                return;
            }

            if (!isPhaseReported && draNovaCard != null)
            {
                draNovaCard.SetActive(false);
            }
        }

        private void ReportPhaseResultToPlatform()
        {
            isPhaseReported = true;
            if (activeMinigame != null) activeMinigame.PauseMinigame();

            bool sent = false;
            var bridge = ScormBridge.Instance;
            if (bridge != null && activeMinigame != null)
            {
                bridge.NotifyPhaseResult(new PhaseResultMessage
                {
                    attemptId = WebLaunchContext.AttemptId ?? string.Empty,
                    stepId = WebLaunchContext.StepId ?? string.Empty,
                    phase = currentPhase,
                    score = activeMinigame.CurrentScore,
                    maxScore = activeMinigame.MaxScore,
                    passed = activeMinigame.Passed,
                    errorCount = activeMinigame.ErrorCount,
                    doseMsv = 0f,
                    timeSeconds = activeMinigame.ElapsedTime,
                    errors = activeMinigame.GetErrorLog()
                });
                sent = true;
            }

            string body = !sent
                ? "Dra. Nova: Fase finalizada. No se pudo contactar a la plataforma; el resultado no se registró."
                : WebLaunchContext.IsPlatformLaunch
                    ? "Dra. Nova: Fase finalizada. Enviando tu resultado a la plataforma..."
                    : "Dra. Nova: Fase finalizada en modo local (sin plataforma). El resultado no se registra.";

            ShowDraNovaDialog("QUIRÓFANO // FASE FINALIZADA", body, NovaCardTone.GreenSuccess);
            if (draNovaContinueButton != null) draNovaContinueButton.interactable = false;
            if (draNovaContinueButtonText != null) draNovaContinueButtonText.text = "OK: FASE COMPLETADA";
        }

        private void OnPlatformPhaseAcknowledged(HostMessage ack)
        {
            if (ack == null || ack.attemptId != WebLaunchContext.AttemptId) return;

            NovaCardTone ackTone = NovaCardTone.GreenSuccess;
            string btnLabel = "OK: FASE COMPLETADA";
            string body;
            if (ack.type == "phase-ack")
            {
                string tierLabel = ack.tier == "perfect" ? "fase perfecta"
                    : ack.tier == "intermediate" ? "fase aprobada con errores"
                    : "fase no aprobada";
                if (ack.tier == "failed")
                {
                    ackTone = NovaCardTone.RedDanger;
                    btnLabel = "RESULTADO REGISTRADO (NO APROBADO)";
                }
                else if (ack.tier == "intermediate")
                {
                    ackTone = NovaCardTone.AmberTutor;
                }
                body = ack.pointsAwarded > 0
                    ? $"Dra. Nova: Resultado registrado ({tierLabel}). Ganaste +{ack.pointsAwarded} Puntos de Reserva."
                    : $"Dra. Nova: Resultado registrado ({tierLabel}). Puedes volver a intentarlo.";
            }
            else
            {
                ackTone = NovaCardTone.RedDanger;
                btnLabel = "ERROR AL REGISTRAR";
                body = "Dra. Nova: La plataforma no pudo registrar el resultado. " + (ack.error ?? string.Empty);
            }

            ShowDraNovaDialog("QUIRÓFANO // FASE FINALIZADA", body, ackTone);
            if (draNovaContinueButton != null) draNovaContinueButton.interactable = false;
            if (draNovaContinueButtonText != null) draNovaContinueButtonText.text = btnLabel;
        }

        private void UpdateScore(float normalizedScore)
        {
            if (scoreValueText == null || activeMinigame == null) return;
            if (juice != null) juice.ScoreChanged(activeMinigame.CurrentScore, activeMinigame.MaxScore);
            else scoreValueText.text = $"{activeMinigame.CurrentScore}/{activeMinigame.MaxScore} pts";
        }

        private void HandleErrorRecorded(int penalty)
        {
            if (juice != null) juice.ErrorRecorded(penalty);
        }

        private void UpdateTimer(float remainingSeconds)
        {
            if (timerValueText == null) return;
            int totalSec = Mathf.Max(0, Mathf.FloorToInt(remainingSeconds));
            if (totalSec == lastDisplayedSecond) return;
            lastDisplayedSecond = totalSec;
            timerValueText.text = $"{totalSec / 60:00}:{totalSec % 60:00}";
        }

        private void UpdateAttemptsBadge()
        {
            if (attemptsBadgeText == null || activeMinigame == null) return;
            int fails = activeMinigame.FailedAttemptsCount;
            bool tutor = activeMinigame.IsTutorRescueActive;
            if (fails == lastAttemptsFails && tutor == lastTutorActive) return;
            lastAttemptsFails = fails;
            lastTutorActive = tutor;

            if (tutor || fails >= 3)
            {
                attemptsBadgeText.text = "MODO TUTOR ACTIVO";
                attemptsBadgeText.color = CyanNeonUiFactory.AmberTutor;
            }
            else if (fails == 2)
            {
                attemptsBadgeText.text = "INTENTOS: 1/3";
                attemptsBadgeText.color = CyanNeonUiFactory.OrangeWarn;
            }
            else if (fails == 1)
            {
                attemptsBadgeText.text = "INTENTOS: 2/3";
                attemptsBadgeText.color = CyanNeonUiFactory.YellowWarn;
            }
            else
            {
                attemptsBadgeText.text = "INTENTOS: 3/3";
                attemptsBadgeText.color = CyanNeonUiFactory.CyanNeon;
            }
        }

        public void UpdateTelemetryBanner(string text)
        {
            if (monitorTelemetryText != null) monitorTelemetryText.text = text;
        }

        public void SetCollimationVisual(float opennessNormalized)
        {
            float closedRatio = 1f - Mathf.Clamp(opennessNormalized, 0.15f, 1f);
            float inset = Mathf.Clamp(closedRatio * 0.40f, 0f, 0.34f);

            if (shutterTop != null) { shutterTop.anchorMin = new Vector2(0f, 1f - inset); shutterTop.anchorMax = new Vector2(1f, 1f); }
            if (shutterBottom != null) { shutterBottom.anchorMin = new Vector2(0f, 0f); shutterBottom.anchorMax = new Vector2(1f, inset); }
            if (shutterLeft != null) { shutterLeft.anchorMin = new Vector2(0f, inset); shutterLeft.anchorMax = new Vector2(inset, 1f - inset); }
            if (shutterRight != null) { shutterRight.anchorMin = new Vector2(1f - inset, inset); shutterRight.anchorMax = new Vector2(1f, 1f - inset); }
        }

        public void TriggerFluoroPulseVisual()
        {
            if (xrayFlashOverlay == null || !gameObject.activeInHierarchy) return;
            if (juice != null) juice.XRayShot();
            if (flashCoroutine != null) StopCoroutine(flashCoroutine);
            flashCoroutine = StartCoroutine(FlashMonitorRoutine());
        }

        private IEnumerator FlashMonitorRoutine()
        {
            xrayFlashOverlay.color = new Color(0.8f, 0.98f, 1f, 0.28f);
            float elapsed = 0f;
            while (elapsed < 0.22f)
            {
                elapsed += Time.deltaTime;
                float a = Mathf.Lerp(0.28f, 0f, elapsed / 0.22f);
                xrayFlashOverlay.color = new Color(0.8f, 0.98f, 1f, a);
                yield return null;
            }
            xrayFlashOverlay.color = new Color(0.8f, 0.98f, 1f, 0f);
            flashCoroutine = null;
        }

        private static NovaCardTone InferTone(string title)
        {
            if (string.IsNullOrEmpty(title)) return NovaCardTone.CyanInfo;
            string up = title.ToUpperInvariant();
            if (up.Contains("TUTOR") || up.Contains("RESCATE")) return NovaCardTone.AmberTutor;
            if (up.Contains("ALERTA") || up.Contains("ERROR") || up.Contains("NO SUPERADA")) return NovaCardTone.RedDanger;
            if (up.Contains("SUPERADA") || up.Contains("COMPLET") || up.Contains("VERIFIC")) return NovaCardTone.GreenSuccess;
            return NovaCardTone.CyanInfo;
        }

        private void ClearWorkspace()
        {
            if (workspaceRoot == null) return;
            for (int i = workspaceRoot.childCount - 1; i >= 0; i--)
            {
                Destroy(workspaceRoot.GetChild(i).gameObject);
            }
            // Fase nueva: el panel vuelve arriba
            if (workspaceRoot is RectTransform content) content.anchoredPosition = Vector2.zero;
        }

        private void UpdateTabStates()
        {
            bool allowEditorQaTabs = Application.isEditor && !WebLaunchContext.IsPlatformLaunch && WebLaunchContext.Phase < 1
                && (string.IsNullOrEmpty(Application.absoluteURL) || !Regex.IsMatch(Application.absoluteURL, @"[?&]phase=[1-3]", RegexOptions.IgnoreCase));

            for (int i = 0; i < 3; i++)
            {
                int tabPhase = i + 1;
                var btn = phaseTabButtons[i];
                if (btn == null) continue;

                bool isCurrent = (tabPhase == currentPhase);
                bool canClick = !singlePhaseWebMode || isCurrent || allowEditorQaTabs;
                btn.interactable = canClick;

                var img = btn.GetComponent<Image>();
                if (img != null)
                {
                    img.color = isCurrent ? new Color(0f, 0.55f, 0.72f, 1f) : CyanNeonUiFactory.BtnDarkBg;
                }

                var cg = btn.TryGetComponent(out CanvasGroup existingCanvasGroup) ? existingCanvasGroup : btn.gameObject.AddComponent<CanvasGroup>();
                cg.alpha = canClick ? 1f : 0.35f;
                cg.blocksRaycasts = canClick;
            }
        }

        private void BuildHudCanvas()
        {
            var existing = GameObject.Find("Module_Master_Canvas");
            if (existing != null) Destroy(existing);

            var canvasGO = new GameObject("Module_Master_Canvas",
                typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            masterCanvas = canvasGO.GetComponent<Canvas>();
            masterCanvas.renderMode = RenderMode.ScreenSpaceOverlay;

            var scaler = canvasGO.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            hudScaler = scaler;

            // ── Top Bar ─────────────────────────────────────────────────────
            var topBar = CyanNeonUiFactory.CreatePanel("Top_Bar_Global", canvasGO.transform, CyanNeonUiFactory.BgDark,
                new Vector2(0f, 0.91f), new Vector2(1f, 1f), Vector2.zero, Vector2.zero);

            topTitleText = CyanNeonUiFactory.CreateAnchoredText("ModuleTitle", topBar.transform,
                $"ARCO EN C // {moduleTitle}", 22, CyanNeonUiFactory.CyanNeon, TextAnchor.MiddleLeft,
                new Vector2(0.015f, 0f), new Vector2(0.45f, 1f), Vector2.zero, Vector2.zero);

            CyanNeonUiFactory.CreateAnchoredText("LblScore", topBar.transform, "PUNTAJE", 13, CyanNeonUiFactory.CyanHighContrast, TextAnchor.UpperCenter,
                new Vector2(0.46f, 0.55f), new Vector2(0.58f, 0.94f), Vector2.zero, Vector2.zero);
            scoreValueText = CyanNeonUiFactory.CreateAnchoredText("ValScore", topBar.transform, "0/100 pts", 24, CyanNeonUiFactory.GreenSuccess, TextAnchor.LowerCenter,
                new Vector2(0.46f, 0.08f), new Vector2(0.58f, 0.62f), Vector2.zero, Vector2.zero);

            CyanNeonUiFactory.CreateAnchoredText("LblTime", topBar.transform, "TIEMPO", 13, CyanNeonUiFactory.CyanHighContrast, TextAnchor.UpperCenter,
                new Vector2(0.59f, 0.55f), new Vector2(0.69f, 0.94f), Vector2.zero, Vector2.zero);
            timerValueText = CyanNeonUiFactory.CreateAnchoredText("ValTime", topBar.transform, "05:00", 24, CyanNeonUiFactory.TextLight, TextAnchor.LowerCenter,
                new Vector2(0.59f, 0.08f), new Vector2(0.69f, 0.62f), Vector2.zero, Vector2.zero);

            attemptsBadgeText = CyanNeonUiFactory.CreateAnchoredText("AttemptsBadge", topBar.transform, "INTENTOS: 3/3", 18, CyanNeonUiFactory.CyanNeon, TextAnchor.MiddleRight,
                new Vector2(0.70f, 0.1f), new Vector2(0.985f, 0.9f), Vector2.zero, Vector2.zero);

            // ── Left Panel (Fluoroscopy + Dra. Nova Card) ───────────────────
            var leftPanel = CyanNeonUiFactory.CreatePanel("Left_Clinical_Panel", canvasGO.transform, CyanNeonUiFactory.PanelBg,
                new Vector2(0.01f, 0.02f), new Vector2(0.29f, 0.895f), Vector2.zero, Vector2.zero);
            leftPanelRT = leftPanel.GetComponent<RectTransform>();

            var fluoroFrame = CyanNeonUiFactory.CreatePanel("Fluoro_Monitor", leftPanel.transform, Color.black,
                new Vector2(0.04f, 0.56f), new Vector2(0.96f, 0.97f), Vector2.zero, Vector2.zero);
            var rawImgGO = new GameObject("Fluoro_RawImage", typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage));
            rawImgGO.transform.SetParent(fluoroFrame.transform, false);
            var rawRT = rawImgGO.GetComponent<RectTransform>();
            rawRT.anchorMin = Vector2.zero;
            rawRT.anchorMax = Vector2.one;
            rawRT.offsetMin = Vector2.zero;
            rawRT.offsetMax = Vector2.zero;
            var rawImg = rawImgGO.GetComponent<RawImage>();
            rawImg.texture = fluoroscopeRenderTexture;
            rawImg.color = fluoroscopeRenderTexture != null ? Color.white : new Color(0.05f, 0.10f, 0.14f, 1f);

            var flashGO = CyanNeonUiFactory.CreatePanel("Fluoro_Flash", fluoroFrame.transform, new Color(0.8f, 0.98f, 1f, 0f),
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            xrayFlashOverlay = flashGO.GetComponent<Image>();
            xrayFlashOverlay.raycastTarget = false;

            shutterTop = CyanNeonUiFactory.CreatePanel("Shutter_Top", fluoroFrame.transform, Color.black, new Vector2(0f, 1f), Vector2.one, Vector2.zero, Vector2.zero).GetComponent<RectTransform>();
            shutterBottom = CyanNeonUiFactory.CreatePanel("Shutter_Bottom", fluoroFrame.transform, Color.black, Vector2.zero, new Vector2(1f, 0f), Vector2.zero, Vector2.zero).GetComponent<RectTransform>();
            shutterLeft = CyanNeonUiFactory.CreatePanel("Shutter_Left", fluoroFrame.transform, Color.black, Vector2.zero, new Vector2(0f, 1f), Vector2.zero, Vector2.zero).GetComponent<RectTransform>();
            shutterRight = CyanNeonUiFactory.CreatePanel("Shutter_Right", fluoroFrame.transform, Color.black, new Vector2(1f, 0f), Vector2.one, Vector2.zero, Vector2.zero).GetComponent<RectTransform>();
            shutterTop.GetComponent<Image>().raycastTarget = false;
            shutterBottom.GetComponent<Image>().raycastTarget = false;
            shutterLeft.GetComponent<Image>().raycastTarget = false;
            shutterRight.GetComponent<Image>().raycastTarget = false;

            // Franja oscura bajo la telemetría: el cian sobre el hueso blanco de la imagen no se leía
            var telemetryBg = CyanNeonUiFactory.CreatePanel("Telemetry_Bg", fluoroFrame.transform, new Color(0f, 0f, 0f, 0.72f),
                new Vector2(0f, 0f), new Vector2(1f, 0.15f), Vector2.zero, Vector2.zero);
            telemetryBg.GetComponent<Image>().raycastTarget = false;

            monitorTelemetryText = CyanNeonUiFactory.CreateAnchoredText("Telemetry", fluoroFrame.transform,
                $"MOD 0{moduleNumber} | EN VIVO", 14, CyanNeonUiFactory.CyanNeon, TextAnchor.LowerLeft,
                new Vector2(0.03f, 0.02f), new Vector2(0.97f, 0.14f), Vector2.zero, Vector2.zero);
            // Una línea que se achica al ancho: envuelta, la segunda línea subía sobre la imagen del monitor
            monitorTelemetryText.textWrappingMode = TextWrappingModes.NoWrap;
            monitorTelemetryText.fontSizeMin = 10;
            monitorTelemetryText.raycastTarget = false;

            // Dra. Nova Card
            draNovaCard = CyanNeonUiFactory.CreatePanel("DraNova_Card", leftPanel.transform, CyanNeonUiFactory.BgDark,
                new Vector2(0.04f, 0.03f), new Vector2(0.96f, 0.53f), Vector2.zero, Vector2.zero);
            draNovaOutline = draNovaCard.AddComponent<Outline>();
            draNovaOutline.effectColor = CyanNeonUiFactory.CyanNeon;
            draNovaOutline.effectDistance = new Vector2(2f, -2f);

            draNovaTitleText = CyanNeonUiFactory.CreateAnchoredText("Title", draNovaCard.transform,
                "QUIRÓFANO // DRA. NOVA", 18, CyanNeonUiFactory.CyanNeon, TextAnchor.MiddleLeft,
                new Vector2(0.05f, 0.66f), new Vector2(0.95f, 0.97f), Vector2.zero, Vector2.zero);
            // Los títulos de fase ocupan hasta tres líneas en el panel angosto; si aun así no caben, «…»
            // en vez de montarse sobre el cuerpo
            draNovaTitleText.overflowMode = TextOverflowModes.Truncate;

            draNovaBodyText = CyanNeonUiFactory.CreateAnchoredText("Body", draNovaCard.transform,
                "Iniciando simulador quirúrgico...", 18, CyanNeonUiFactory.TextLight, TextAnchor.UpperLeft,
                new Vector2(0.05f, 0.22f), new Vector2(0.95f, 0.64f), Vector2.zero, Vector2.zero, bold: false);
            draNovaBodyText.overflowMode = TextOverflowModes.Truncate;

            var btnPanel = CyanNeonUiFactory.CreatePanel("BtnContinue", draNovaCard.transform, CyanNeonUiFactory.BtnDarkBg,
                new Vector2(0.08f, 0.04f), new Vector2(0.92f, 0.19f), Vector2.zero, Vector2.zero);
            draNovaContinueButton = btnPanel.AddComponent<Button>();
            draNovaContinueButton.onClick.AddListener(OnDraNovaContinueClicked);
            draNovaContinueButtonText = CyanNeonUiFactory.CreateAnchoredText("Text", btnPanel.transform,
                "CONTINUAR", 18, CyanNeonUiFactory.CyanNeon, TextAnchor.MiddleCenter,
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            draNovaContinueButtonText.raycastTarget = false;

            // ── Right Panel (Phase Tabs + Interactive Workspace) ────────────
            var rightPanel = CyanNeonUiFactory.CreatePanel("Right_Workspace_Panel", canvasGO.transform, CyanNeonUiFactory.PanelBg,
                new Vector2(0.62f, 0.02f), new Vector2(0.99f, 0.895f), Vector2.zero, Vector2.zero);
            rightPanelRT = rightPanel.GetComponent<RectTransform>();

            var tabsRow = CyanNeonUiFactory.CreatePanel("Phase_Tabs_Row", rightPanel.transform, Color.clear,
                new Vector2(0.03f, 0.91f), new Vector2(0.97f, 0.98f), Vector2.zero, Vector2.zero);
            var hlg = tabsRow.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 8f;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = true;
            hlg.childForceExpandHeight = true;

            for (int i = 0; i < 3; i++)
            {
                int p = i + 1;
                phaseTabButtons[i] = CyanNeonUiFactory.CreateButton($"BtnTab_{p}", tabsRow.transform,
                    $"FASE {p}", CyanNeonUiFactory.BtnDarkBg, CyanNeonUiFactory.TextLight,
                    () =>
                    {
                        if (AudioSFXManager.Instance != null) AudioSFXManager.Instance.PlayUIClick();
                        ActivatePhase(p);
                    }, height: 42f, fontSize: 15);
            }

            var workspacePanel = CyanNeonUiFactory.CreatePanel("Workspace_Root", rightPanel.transform, new Color(0.03f, 0.08f, 0.11f, 0.85f),
                new Vector2(0.03f, 0.02f), new Vector2(0.97f, 0.89f), Vector2.zero, Vector2.zero);
            // Con la interfaz más grande en pantallas chicas el contenido puede no caber: se desplaza
            workspaceRoot = CyanNeonUiFactory.MakeVerticalScroll(workspacePanel);

            juice = canvasGO.AddComponent<HudJuice>();
            juice.Setup(canvasGO.GetComponent<RectTransform>(), scoreValueText,
                rightPanel.GetComponent<RectTransform>(), fluoroFrame.GetComponent<RectTransform>());

            ApplyAdaptiveLayout();
        }

        /// <summary>Centra la escena 3D en la columna libre entre los paneles (ver sceneLensShiftX).</summary>
        private void FrameSceneCamera()
        {
            var cam = Camera.main;
            if (cam == null || Mathf.Approximately(sceneLensShiftX, 0f)) return;
            // El lens shift exige cámara física, que recalcula el campo visual desde un lente de 50 mm:
            // la escena salía muy acercada. Se conserva el campo visual vertical que tenía.
            float verticalFov = cam.fieldOfView;
            cam.usePhysicalProperties = true;
            cam.gateFit = Camera.GateFitMode.Vertical;
            cam.fieldOfView = verticalFov;
            cam.lensShift = new Vector2(sceneLensShiftX, cam.lensShift.y);
            framedCamera = cam;
            lastLayoutWidth = -1; // el próximo Update aplica el corrimiento según el tamaño
        }
    }
}
