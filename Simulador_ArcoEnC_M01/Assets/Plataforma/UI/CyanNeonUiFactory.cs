using System;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using UnityEngine.Events;

namespace CArmSimulator.UI
{
    /// <summary>
    /// Shared Cyan-Neon UI factory for runtime HUD construction in Modules 02–05.
    /// Keeps consistent ergonomics, colors, and typography across all simulator scenes.
    /// </summary>
    public static class CyanNeonUiFactory
    {
        public static readonly Color BgDark            = new Color(6f / 255f, 20f / 255f, 27f / 255f, 0.92f);
        public static readonly Color PanelBg           = new Color(10f / 255f, 28f / 255f, 38f / 255f, 0.95f);
        public static readonly Color BtnDarkBg         = new Color(14f / 255f, 34f / 255f, 46f / 255f, 1f);
        public static readonly Color CyanNeon          = new Color(0f, 240f / 255f, 1f, 1f);
        public static readonly Color CyanHighContrast  = new Color(102f / 255f, 247f / 255f, 1f, 1f);
        public static readonly Color GreenSuccess      = new Color(25f / 255f, 225f / 255f, 90f / 255f, 1f);
        public static readonly Color RedDanger         = new Color(255f / 255f, 59f / 255f, 48f / 255f, 1f);
        public static readonly Color AmberTutor        = new Color(255f / 255f, 184f / 255f, 0f, 1f);
        public static readonly Color YellowWarn        = new Color(255f / 255f, 214f / 255f, 10f / 255f, 1f);
        public static readonly Color OrangeWarn        = new Color(255f / 255f, 159f / 255f, 10f / 255f, 1f);
        public static readonly Color TextLight         = new Color(240f / 255f, 250f / 255f, 255f / 255f, 1f);
        public static readonly Color TextDark          = new Color(10f / 255f, 21f / 255f, 30f / 255f, 1f);
        public static readonly Color TrapRedBg         = new Color(75f / 255f, 18f / 255f, 24f / 255f, 1f);

        /// <summary>
        /// Escala del texto del panel de trabajo (textos, botones, casillas y deslizadores). Los tamaños
        /// de los binders están pensados para 1920×1080; a 1366×768 quedaban en ~10 px reales.
        /// </summary>
        public const float WorkspaceTextScale = 1.2f;

        private static int Scaled(int fontSize) => Mathf.RoundToInt(fontSize * WorkspaceTextScale);

        // El texto del HUD es TextMeshPro (fuente SDF: nítida a cualquier escala y sin regenerar el atlas
        // de la fuente dinámica al cambiar de tamaño). La fuente es la predeterminada de TMP Settings,
        // LiberationSans SDF (métricas de Arial, igual que la fuente heredada), con su respaldo dinámico.

        /// <summary>Alineación de uGUI (TextAnchor) a su equivalente de TextMeshPro.</summary>
        public static TextAlignmentOptions ToTmp(TextAnchor anchor)
        {
            switch (anchor)
            {
                case TextAnchor.UpperLeft:    return TextAlignmentOptions.TopLeft;
                case TextAnchor.UpperCenter:  return TextAlignmentOptions.Top;
                case TextAnchor.UpperRight:   return TextAlignmentOptions.TopRight;
                case TextAnchor.MiddleLeft:   return TextAlignmentOptions.Left;
                case TextAnchor.MiddleCenter: return TextAlignmentOptions.Center;
                case TextAnchor.MiddleRight:  return TextAlignmentOptions.Right;
                case TextAnchor.LowerLeft:    return TextAlignmentOptions.BottomLeft;
                case TextAnchor.LowerCenter:  return TextAlignmentOptions.Bottom;
                default:                      return TextAlignmentOptions.BottomRight;
            }
        }

        /// <summary>
        /// Interlineado: el Text heredado usaba un factor (1 = normal) y TMP suma un espaciado extra en
        /// centésimas de em (0 = normal). 1,25 → +25.
        /// </summary>
        public static float ToTmpLineSpacing(float legacyFactor) => (legacyFactor - 1f) * 100f;

        private static Material outlineMaterial;

        /// <summary>
        /// Material con contorno de la fuente predeterminada (preset de TMP Essentials). El efecto Outline
        /// de uGUI no actúa sobre TMP; el contorno va en el material, compartido por todos los textos que lo usan.
        /// </summary>
        public static Material OutlineMaterial
        {
            get
            {
                if (outlineMaterial == null)
                {
                    outlineMaterial = Resources.Load<Material>("Fonts & Materials/LiberationSans SDF - Outline");
                }
                return outlineMaterial;
            }
        }

        /// <summary>
        /// Minimum legible size for best-fit text (reference resolution 1920x1080).
        /// Below 14 px the HUD became unreadable on 1280x720 WebGL canvases.
        /// </summary>
        public const int MinReadableFontSize = 14;

        // uGUI multiplies the Button tint by the Image color. Painting the background on both
        // squared it (dark buttons turned almost black and the hover state was invisible), so
        // the Image carries the color and the ColorBlock only scales its brightness.
        private const float TintMultiplier = 1.4f;
        private const float BaseTint = 1f / TintMultiplier;

        /// <summary>
        /// Paints a button background once and gives it visible hover, keyboard-focus,
        /// pressed and disabled states relative to that color.
        /// </summary>
        public static void ApplyButtonColors(Button btn, Color bgColor)
        {
            if (btn == null) return;
            var img = btn.targetGraphic != null ? btn.targetGraphic : btn.GetComponent<Image>();
            if (img != null) img.color = bgColor;

            var colors = btn.colors;
            colors.colorMultiplier = TintMultiplier;
            colors.normalColor = new Color(BaseTint, BaseTint, BaseTint, BaseTint);      // exact bgColor
            colors.highlightedColor = new Color(1f, 1f, 1f, BaseTint);                   // +40 % brightness
            colors.selectedColor = colors.highlightedColor;                              // keyboard/gamepad focus
            colors.pressedColor = new Color(0.55f, 0.55f, 0.55f, BaseTint);
            colors.disabledColor = new Color(0.45f, 0.45f, 0.45f, 0.5f);
            colors.fadeDuration = 0.08f;
            btn.colors = colors;
        }

        public static GameObject CreatePanel(
            string name,
            Transform parent,
            Color bgColor,
            Vector2 anchorMin,
            Vector2 anchorMax,
            Vector2 offsetMin,
            Vector2 offsetMax)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.offsetMin = offsetMin;
            rt.offsetMax = offsetMax;
            go.GetComponent<Image>().color = bgColor;
            return go;
        }

        public static TMP_Text CreateText(
            string name,
            Transform parent,
            string content,
            int fontSize,
            Color color,
            TextAnchor alignment = TextAnchor.MiddleLeft,
            bool bold = true,
            float minHeight = 28f)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            var txt = go.GetComponent<TMP_Text>();
            txt.text = content;
            txt.fontSize = Scaled(fontSize);
            txt.fontStyle = bold ? FontStyles.Bold : FontStyles.Normal;
            txt.color = color;
            txt.alignment = CyanNeonUiFactory.ToTmp(alignment);
            txt.lineSpacing = CyanNeonUiFactory.ToTmpLineSpacing(1.1f);
            // Se envuelve en las líneas que haga falta (altura preferida del propio Text) en vez de
            // achicarse con Best Fit hasta quedar ilegible
            txt.enableAutoSizing = false;
            txt.textWrappingMode = TextWrappingModes.Normal;
            txt.overflowMode = TextOverflowModes.Overflow;

            var le = go.AddComponent<LayoutElement>();
            le.minHeight = minHeight;
            return txt;
        }

        public static TMP_Text CreateAnchoredText(
            string name,
            Transform parent,
            string content,
            int fontSize,
            Color color,
            TextAnchor alignment,
            Vector2 anchorMin,
            Vector2 anchorMax,
            Vector2 offsetMin,
            Vector2 offsetMax,
            bool bold = true)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.offsetMin = offsetMin;
            rt.offsetMax = offsetMax;

            var txt = go.GetComponent<TMP_Text>();
            txt.text = content;
            txt.fontSize = fontSize;
            txt.fontStyle = bold ? FontStyles.Bold : FontStyles.Normal;
            txt.color = color;
            txt.alignment = CyanNeonUiFactory.ToTmp(alignment);
            txt.enableAutoSizing = true;
            txt.fontSizeMin = Mathf.Min(fontSize, Mathf.Max(MinReadableFontSize, fontSize - 6));
            txt.fontSizeMax = fontSize;
            return txt;
        }

        public static Button CreateButton(
            string name,
            Transform parent,
            string label,
            Color bgColor,
            Color txtColor,
            UnityAction onClick,
            float height = 46f,
            int fontSize = 16)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            var btn = go.GetComponent<Button>();
            btn.targetGraphic = go.GetComponent<Image>();
            ApplyButtonColors(btn, bgColor);

            var outline = go.AddComponent<Outline>();
            outline.effectColor = new Color(CyanNeon.r, CyanNeon.g, CyanNeon.b, 0.35f);
            outline.effectDistance = new Vector2(1.5f, -1.5f);

            var le = go.AddComponent<LayoutElement>();
            le.minHeight = height * 1.1f;
            le.preferredHeight = height * 1.1f;
            le.flexibleWidth = 1f;

            go.AddComponent<ButtonPunch>();

            var txt = CreateAnchoredText(
                "Text", go.transform, label, Scaled(fontSize), txtColor, TextAnchor.MiddleCenter,
                Vector2.zero, Vector2.one, new Vector2(8f, 2f), new Vector2(-8f, -2f), bold: true);
            txt.raycastTarget = false;

            if (onClick != null) btn.onClick.AddListener(onClick);
            return btn;
        }

        public static Slider CreateLabeledSlider(
            string name,
            Transform parent,
            string title,
            float minVal,
            float maxVal,
            float defaultVal,
            bool wholeNumbers,
            Func<float, string> formatValue,
            Action<float> onChanged)
        {
            var container = new GameObject(name + "_Row", typeof(RectTransform), typeof(VerticalLayoutGroup));
            container.transform.SetParent(parent, false);
            var vlg = container.GetComponent<VerticalLayoutGroup>();
            vlg.spacing = 4f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            var le = container.AddComponent<LayoutElement>();
            le.minHeight = 72f;
            le.preferredHeight = 72f;

            var valueLabel = CreateText(
                name + "_Label", container.transform, $"{title}: {formatValue(defaultVal)}",
                15, CyanHighContrast, TextAnchor.MiddleLeft, bold: true, minHeight: 30f);

            var sliderGO = CreatePanel(name + "_Slider", container.transform, new Color(0.08f, 0.14f, 0.18f, 1f),
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            var sLe = sliderGO.AddComponent<LayoutElement>();
            sLe.minHeight = 28f;
            sLe.preferredHeight = 28f;

            var slider = sliderGO.AddComponent<Slider>();
            slider.minValue = minVal;
            slider.maxValue = maxVal;
            slider.wholeNumbers = wholeNumbers;
            slider.value = defaultVal;

            var fillArea = new GameObject("Fill Area", typeof(RectTransform));
            fillArea.transform.SetParent(sliderGO.transform, false);
            var fillAreaRT = fillArea.GetComponent<RectTransform>();
            fillAreaRT.anchorMin = new Vector2(0.02f, 0.25f);
            fillAreaRT.anchorMax = new Vector2(0.98f, 0.75f);
            fillAreaRT.offsetMin = Vector2.zero;
            fillAreaRT.offsetMax = Vector2.zero;

            var fill = CreatePanel("Fill", fillArea.transform, CyanNeon, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            slider.fillRect = fill.GetComponent<RectTransform>();

            var handleArea = new GameObject("Handle Slide Area", typeof(RectTransform));
            handleArea.transform.SetParent(sliderGO.transform, false);
            var haRT = handleArea.GetComponent<RectTransform>();
            haRT.anchorMin = new Vector2(0.02f, 0f);
            haRT.anchorMax = new Vector2(0.98f, 1f);
            haRT.offsetMin = Vector2.zero;
            haRT.offsetMax = Vector2.zero;

            var handle = CreatePanel("Handle", handleArea.transform, TextLight, Vector2.zero, Vector2.one, new Vector2(-10f, 0f), new Vector2(10f, 0f));
            slider.handleRect = handle.GetComponent<RectTransform>();
            slider.targetGraphic = handle.GetComponent<Image>();

            slider.onValueChanged.AddListener(v =>
            {
                valueLabel.text = $"{title}: {formatValue(v)}";
                onChanged?.Invoke(v);
            });

            return slider;
        }

        public static Toggle CreateToggle(
            string name,
            Transform parent,
            string label,
            bool defaultVal,
            Action<bool> onChanged)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Toggle));
            go.transform.SetParent(parent, false);
            go.GetComponent<Image>().color = new Color(0.07f, 0.14f, 0.19f, 0.9f);

            var le = go.AddComponent<LayoutElement>();
            le.minHeight = 48f;
            le.preferredHeight = 48f;

            var toggle = go.GetComponent<Toggle>();
            toggle.isOn = defaultVal;

            var checkBg = CreatePanel("Background", go.transform, new Color(0.04f, 0.08f, 0.12f, 1f),
                new Vector2(0.02f, 0.2f), new Vector2(0.09f, 0.8f), Vector2.zero, Vector2.zero);
            var checkmark = CreatePanel("Checkmark", checkBg.transform, GreenSuccess,
                new Vector2(0.18f, 0.18f), new Vector2(0.82f, 0.82f), Vector2.zero, Vector2.zero);

            toggle.graphic = checkmark.GetComponent<Image>();
            toggle.targetGraphic = checkBg.GetComponent<Image>();

            var txt = CreateAnchoredText("Label", go.transform, label, Scaled(15), TextLight, TextAnchor.MiddleLeft,
                new Vector2(0.11f, 0f), new Vector2(0.98f, 1f), Vector2.zero, Vector2.zero, bold: true);
            txt.raycastTarget = false;

            if (onChanged != null) toggle.onValueChanged.AddListener(val => onChanged(val));
            return toggle;
        }

        public static GameObject CreateVerticalSection(string name, Transform parent, float spacing = 8f)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(VerticalLayoutGroup));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            var vlg = go.GetComponent<VerticalLayoutGroup>();
            vlg.spacing = spacing;
            vlg.padding = new RectOffset(6, 6, 6, 6);
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;
            return go;
        }

        public static GameObject CreateHorizontalRow(string name, Transform parent, float height = 46f, float spacing = 8f)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(HorizontalLayoutGroup));
            go.transform.SetParent(parent, false);
            var hlg = go.GetComponent<HorizontalLayoutGroup>();
            hlg.spacing = spacing;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = true;
            hlg.childForceExpandHeight = true;

            var le = go.AddComponent<LayoutElement>();
            le.minHeight = height * 1.1f;
            le.preferredHeight = height * 1.1f;
            // childForceExpandHeight hace que la fila informe flexibleHeight = 1 a su padre, que le daba
            // toda la altura sobrante del panel: los botones de opción ocupaban media pantalla
            le.flexibleHeight = 0f;
            return go;
        }

        /// <summary>
        /// Convierte <paramref name="panel"/> en una zona con desplazamiento vertical y devuelve el
        /// contenedor donde va el contenido: crece con lo que tenga (ContentSizeFitter) y, si no cabe,
        /// se desplaza con la rueda, arrastrando o con la barra delgada de la derecha.
        /// </summary>
        public static Transform MakeVerticalScroll(GameObject panel)
        {
            panel.AddComponent<RectMask2D>();
            var scroll = panel.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 28f;
            scroll.inertia = true;

            var content = new GameObject("Content", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            content.transform.SetParent(panel.transform, false);
            var crt = content.GetComponent<RectTransform>();
            crt.anchorMin = new Vector2(0f, 1f);
            crt.anchorMax = new Vector2(1f, 1f);
            crt.pivot = new Vector2(0.5f, 1f);
            crt.offsetMin = new Vector2(0f, 0f);
            crt.offsetMax = new Vector2(-10f, 0f);
            var vlg = content.GetComponent<VerticalLayoutGroup>();
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;
            content.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            scroll.content = crt;
            scroll.viewport = panel.GetComponent<RectTransform>();

            var barGO = new GameObject("Scrollbar", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Scrollbar));
            barGO.transform.SetParent(panel.transform, false);
            var brt = barGO.GetComponent<RectTransform>();
            brt.anchorMin = new Vector2(1f, 0f);
            brt.anchorMax = new Vector2(1f, 1f);
            brt.pivot = new Vector2(1f, 0.5f);
            brt.sizeDelta = new Vector2(6f, 0f);
            barGO.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0.05f);
            var handle = CreatePanel("Handle", barGO.transform, new Color(CyanNeon.r, CyanNeon.g, CyanNeon.b, 0.55f),
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            var bar = barGO.GetComponent<Scrollbar>();
            bar.direction = Scrollbar.Direction.BottomToTop;
            bar.handleRect = handle.GetComponent<RectTransform>();
            bar.targetGraphic = handle.GetComponent<Image>();
            scroll.verticalScrollbar = bar;
            scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
            return content.transform;
        }

        /// <summary>
        /// Desordena los últimos <paramref name="count"/> hijos de <paramref name="parent"/> (las opciones
        /// recién creadas), para que la respuesta correcta no esté siempre en el mismo lugar.
        /// </summary>
        public static void ShuffleLastChildren(Transform parent, int count)
        {
            if (parent == null) return;
            int n = Mathf.Min(count, parent.childCount);
            int first = parent.childCount - n;
            var items = new Transform[n];
            for (int i = 0; i < n; i++) items[i] = parent.GetChild(first + i);
            for (int i = n - 1; i > 0; i--)
            {
                int j = UnityEngine.Random.Range(0, i + 1);
                (items[i], items[j]) = (items[j], items[i]);
            }
            for (int i = 0; i < n; i++) items[i].SetSiblingIndex(first + i);
        }

        public static void SetButtonSelected(Button btn, bool selected, Color? activeBg = null, Color? idleBg = null)
        {
            if (btn == null) return;
            Color targetBg = selected
                ? (activeBg ?? new Color(0f, 0.50f, 0.68f, 1f))
                : (idleBg ?? BtnDarkBg);

            ApplyButtonColors(btn, targetBg);

            var outline = btn.GetComponent<Outline>();
            if (outline != null)
            {
                outline.effectColor = selected
                    ? CyanNeon
                    : new Color(CyanNeon.r, CyanNeon.g, CyanNeon.b, 0.35f);
            }
        }

        public static void SyncSliderWithoutNotify(Slider slider, string title, Func<float, string> formatValue, float value)
        {
            if (slider == null) return;
            slider.SetValueWithoutNotify(value);
            if (slider.transform.parent != null)
            {
                foreach (Transform sibling in slider.transform.parent)
                {
                    if (sibling.name.EndsWith("_Label"))
                    {
                        var txt = sibling.GetComponent<TMP_Text>();
                        if (txt != null && formatValue != null)
                        {
                            txt.text = $"{title}: {formatValue(value)}";
                        }
                        break;
                    }
                }
            }
        }
    }
}
