using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace CArmSimulator.UI
{
    /// <summary>
    /// Responsive HUD Layout Manager for UI_Master_Canvas.
    /// Dynamically optimizes viewport distribution and touch target ergonomics across:
    /// - Desktop / Laptop Widescreen (16:9 / 16:10 Landscape)
    /// - Tablet / Touch Monitors (4:3 / 3:2 Landscape & Portrait)
    /// - Mobile Devices (Portrait and Compact Landscape)
    /// Ensures minimum 64x64px touch target guidelines (WCAG / Mobile Human Interface Guidelines).
    /// </summary>
    [RequireComponent(typeof(Canvas))]
    public class ResponsiveHUDLayout : MonoBehaviour
    {
        [Header("Main Containers")]
        [SerializeField] private RectTransform topBar;
        [SerializeField] private RectTransform panelLeft;
        [SerializeField] private RectTransform panelRight;

        [Header("Minigame Subpanels")]
        [SerializeField] private RectTransform panelMG1;
        [SerializeField] private RectTransform panelMG2;
        [SerializeField] private RectTransform panelMG3;

        [Header("Left Panel Components")]
        [SerializeField] private RectTransform monitorFluoroscopia;
        [SerializeField] private RectTransform cardDraNova;

        [Header("Ergonomics & Touch Minimums")]
        [Tooltip("Minimum touch button height in canvas pixels (WCAG recommended >= 64px).")]
        [SerializeField] private float minTouchTargetHeight = 64f;

        private CanvasScaler canvasScaler;
        private int lastScreenWidth = -1;
        private int lastScreenHeight = -1;
        private bool isCurrentlyPortrait = false;

        private void Awake()
        {
            canvasScaler = GetComponent<CanvasScaler>();
            AutoLocatePanels();
        }

        /// <summary>Resolución de referencia del HUD del módulo 1 según la altura real de la pantalla.</summary>
        public static float ReferenceHeightFor(int screenHeight)
        {
            if (screenHeight < 480) return 700f;
            if (screenHeight < 760) return 860f;
            return 1080f;
        }

        /// <summary>
        /// Los textos de la escena tienen cajas fijas: con la interfaz más grande se desbordaban o se
        /// cortaban. Con Best Fit se achican dentro de su caja, hasta un mínimo legible.
        /// </summary>
        private void FitTextsToBoxes()
        {
            foreach (var t in GetComponentsInChildren<TMP_Text>(true))
            {
                if (t.enableAutoSizing) continue;
                t.enableAutoSizing = true;
                t.fontSizeMax = t.fontSize;
                t.fontSizeMin = Mathf.Min(t.fontSize, 11);
            }
        }

        private void Start()
        {
            FitTextsToBoxes();
            EnforceTouchTargetMinimums();
            ApplyResponsiveLayout();
        }

        private void Update()
        {
            if (Screen.width != lastScreenWidth || Screen.height != lastScreenHeight)
            {
                lastScreenWidth = Screen.width;
                lastScreenHeight = Screen.height;
                ApplyResponsiveLayout();
            }
        }

        private void AutoLocatePanels()
        {
            if (!topBar)
            {
                var tb = transform.Find("Top_Bar_Global");
                if (tb) topBar = tb.GetComponent<RectTransform>();
            }

            if (!panelLeft)
            {
                var pl = transform.Find("Panel_Izquierdo");
                if (pl) panelLeft = pl.GetComponent<RectTransform>();
            }

            if (panelLeft)
            {
                if (!monitorFluoroscopia)
                {
                    var mf = panelLeft.Find("Monitor_Fluoroscopia");
                    if (mf) monitorFluoroscopia = mf.GetComponent<RectTransform>();
                }
                if (!cardDraNova)
                {
                    var cd = panelLeft.Find("Tarjeta_HUD_DraNova");
                    if (cd) cardDraNova = cd.GetComponent<RectTransform>();
                }
            }

            if (!panelRight)
            {
                var pr = transform.Find("Contenedor_Derecho");
                if (pr) panelRight = pr.GetComponent<RectTransform>();
            }

            if (panelRight)
            {
                if (!panelMG1)
                {
                    var p1 = panelRight.Find("Panel_MG1_ProtocolZero");
                    if (p1) panelMG1 = p1.GetComponent<RectTransform>();
                }
                if (!panelMG2)
                {
                    var p2 = panelRight.Find("Panel_MG2_BeamMaster");
                    if (p2) panelMG2 = p2.GetComponent<RectTransform>();
                }
                if (!panelMG3)
                {
                    var p3 = panelRight.Find("Panel_MG3_IsocenterCommand");
                    if (p3) panelMG3 = p3.GetComponent<RectTransform>();
                }
            }
        }

        /// <summary>
        /// Recalculates canvas layout anchors based on aspect ratio and viewport width.
        /// </summary>
        public void ApplyResponsiveLayout()
        {
            AutoLocatePanels();

            float aspect = (float)Screen.width / Mathf.Max(1, Screen.height);
            // Solo por proporción: un celular en horizontal (844×390) es angosto en píxeles pero ancho en
            // proporción, y la distribución apilada (pensada para vertical) le dejaba franjas finísimas
            bool isNarrow = aspect < 1.30f;

            if (canvasScaler != null)
            {
                if (aspect < 1.0f) // Portrait orientation
                {
                    canvasScaler.referenceResolution = new Vector2(1080f, 1920f);
                    canvasScaler.matchWidthOrHeight = 0f; // Scale by width to maintain readability
                }
                else
                {
                    // Con 1920×1080 fijo, en el iframe de la plataforma (~1000×625) el texto del panel
                    // derecho quedaba en unos 7 px. Más suave que los módulos 2–5: aquí las cajas están
                    // fijas en la escena y el texto, con Best Fit (FitTextsToBoxes), se ajusta a ellas
                    float refH = ReferenceHeightFor(Screen.height);
                    canvasScaler.referenceResolution = new Vector2(refH * 16f / 9f, refH);
                    canvasScaler.matchWidthOrHeight = aspect < 1.55f ? 0.35f : 0.5f; // tableta 4:3 o panorámica
                }
            }

            if (panelLeft != null && panelRight != null)
            {
                if (topBar != null)
                {
                    topBar.anchorMin = new Vector2(0f, isNarrow ? 0.93f : 0.91f);
                    topBar.anchorMax = new Vector2(1f, 1f);
                    topBar.offsetMin = Vector2.zero;
                    topBar.offsetMax = Vector2.zero;
                }

                if (isNarrow)
                {
                    // 3 Franjas Horizontales (Móvil Portrait):
                    // Arriba (0.68 - 0.92): Panel_Izquierdo (Monitor y Dra. Nova lado a lado)
                    panelLeft.anchorMin = new Vector2(0.02f, 0.68f);
                    panelLeft.anchorMax = new Vector2(0.98f, 0.92f);
                    panelLeft.offsetMin = Vector2.zero;
                    panelLeft.offsetMax = Vector2.zero;

                    if (monitorFluoroscopia != null && cardDraNova != null)
                    {
                        monitorFluoroscopia.anchorMin = new Vector2(0.02f, 0.05f);
                        monitorFluoroscopia.anchorMax = new Vector2(0.38f, 0.95f);
                        monitorFluoroscopia.offsetMin = Vector2.zero;
                        monitorFluoroscopia.offsetMax = Vector2.zero;

                        cardDraNova.anchorMin = new Vector2(0.40f, 0.05f);
                        cardDraNova.anchorMax = new Vector2(0.98f, 0.95f);
                        cardDraNova.offsetMin = Vector2.zero;
                        cardDraNova.offsetMax = Vector2.zero;
                    }

                    // Abajo (0.01 - 0.38): Controles Táctiles
                    panelRight.anchorMin = new Vector2(0.02f, 0.01f);
                    panelRight.anchorMax = new Vector2(0.98f, 0.38f);
                    panelRight.offsetMin = Vector2.zero;
                    panelRight.offsetMax = Vector2.zero;

                    // Espacio 3D central (0.38 - 0.68) queda 100% libre para ver el Arco en C
                }
                else
                {
                    // 3 Columnas Verticales (PC Landscape):
                    // Izquierda (0.01 - 0.27): Monitor Fluoroscópico y Dra. Nova
                    panelLeft.anchorMin = new Vector2(0.01f, 0.02f);
                    panelLeft.anchorMax = new Vector2(0.27f, 0.90f);
                    panelLeft.offsetMin = Vector2.zero;
                    panelLeft.offsetMax = Vector2.zero;

                    if (monitorFluoroscopia != null && cardDraNova != null)
                    {
                        // El monitor es cuadrado y ocupa la franja entre la tarjeta de la Dra. Nova (hasta 0,44)
                        // y el título (desde 0,93). Con 340 fijos, en pantallas bajas (referencia menor que
                        // 1080) invadía las dos: tapaba el título y su telemetría quedaba bajo la tarjeta
                        float side = MonitorSide(0.26f, 0.88f);
                        monitorFluoroscopia.anchorMin = new Vector2(0.5f, 0.69f);
                        monitorFluoroscopia.anchorMax = new Vector2(0.5f, 0.69f);
                        monitorFluoroscopia.sizeDelta = new Vector2(side, side);

                        cardDraNova.anchorMin = new Vector2(0.04f, 0.03f);
                        cardDraNova.anchorMax = new Vector2(0.96f, 0.44f);
                        cardDraNova.offsetMin = Vector2.zero;
                        cardDraNova.offsetMax = Vector2.zero;
                    }

                    // Derecha (0.63 - 0.99): Pestañas y Consolas de Control
                    panelRight.anchorMin = new Vector2(0.63f, 0.02f);
                    panelRight.anchorMax = new Vector2(0.99f, 0.90f);
                    panelRight.offsetMin = Vector2.zero;
                    panelRight.offsetMax = Vector2.zero;

                    // Espacio central (0.27 - 0.63) queda 100% libre y despejado para el Quirófano 3D
                }
            }

            isCurrentlyPortrait = isNarrow;
        }

        /// <summary>
        /// Enforces minimum touch target dimensions across all interactive console buttons.
        /// </summary>
        /// <summary>
        /// Lado del monitor en unidades del lienzo: el mayor cuadrado que cabe en el 92 % del ancho del panel
        /// izquierdo y en el 44 % de su alto, sin pasar de 340 (su tamaño en 1920×1080).
        /// </summary>
        private float MonitorSide(float panelWidthFraction, float panelHeightFraction)
        {
            Vector2 canvasSize = CanvasSizeInReferenceUnits();
            return Mathf.Min(340f, canvasSize.x * panelWidthFraction * 0.92f, canvasSize.y * panelHeightFraction * 0.44f);
        }

        /// <summary>
        /// Tamaño del lienzo en unidades de referencia, calculado como lo hace CanvasScaler (Scale With Screen
        /// Size): el rect del lienzo todavía no refleja la referencia que se acaba de fijar en este cuadro.
        /// </summary>
        private Vector2 CanvasSizeInReferenceUnits()
        {
            float w = Mathf.Max(1, Screen.width), h = Mathf.Max(1, Screen.height);
            if (canvasScaler == null) return new Vector2(w, h);
            Vector2 reference = canvasScaler.referenceResolution;
            float logW = Mathf.Log(w / reference.x, 2f);
            float logH = Mathf.Log(h / reference.y, 2f);
            float scale = Mathf.Pow(2f, Mathf.Lerp(logW, logH, canvasScaler.matchWidthOrHeight));
            return new Vector2(w / scale, h / scale);
        }

        public void EnforceTouchTargetMinimums()
        {
            var buttons = GetComponentsInChildren<Button>(true);
            foreach (var btn in buttons)
            {
                var rt = btn.GetComponent<RectTransform>();
                if (rt == null) continue;

                // Ensure button is touch-friendly
                var le = btn.GetComponent<LayoutElement>();
                if (le == null)
                {
                    le = btn.gameObject.AddComponent<LayoutElement>();
                }

                le.minHeight = Mathf.Max(le.minHeight, minTouchTargetHeight);
                le.minWidth = Mathf.Max(le.minWidth, 64f);

                // Ensure Text inside doesn't clip on small screens while respecting high-contrast scaling
                var txt = btn.GetComponentInChildren<TMP_Text>();
                if (txt != null)
                {
                    // TMP ajusta entre fontSizeMin y fontSizeMax (por defecto 18 y 72); si el texto no se
                    // ajustaba, el tope es su tamaño actual, como hacía Best Fit
                    if (!txt.enableAutoSizing)
                    {
                        txt.fontSizeMax = txt.fontSize;
                        txt.enableAutoSizing = true;
                    }
                    txt.fontSizeMin = Mathf.Min(Mathf.Max(txt.fontSizeMin, 13f), txt.fontSizeMax);
                }
            }

            // Also ensure sliders in Phase 2 have comfortable grab areas
            var sliders = GetComponentsInChildren<Slider>(true);
            foreach (var s in sliders)
            {
                // Los deslizadores van con anclas estiradas: sizeDelta.y es lo que se SUMA a la altura de las
                // anclas, no la altura. Fijarlo en 38 los agrandaba 38 unidades y tapaban sus etiquetas; solo
                // se agrega lo que falta para llegar a 36 de alto real
                var rt = s.GetComponent<RectTransform>();
                if (rt == null) continue;
                float height = rt.rect.height;
                if (height > 0f && height < 36f)
                {
                    rt.sizeDelta = new Vector2(rt.sizeDelta.x, rt.sizeDelta.y + (36f - height));
                }
            }
        }
    }
}
