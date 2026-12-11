using UnityEngine;
using UnityEngine.UI;
using TMPro;
using UnityEngine.Events;

namespace CArmSimulator.UI
{
    /// <summary>
    /// Paleta cian del simulador y fábrica de paneles, textos y botones uGUI + TMP. La usan el Kit
    /// (Simulador/Kit/Ui.cs) y HudJuice. Los ayudantes del HUD 3D antiguo (deslizadores, casillas, filas,
    /// desplazamiento, opciones barajadas) se retiraron el 2026-12-11: ya nadie los usaba.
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
        public static readonly Color OrangeWarn        = new Color(255f / 255f, 159f / 255f, 10f / 255f, 1f);
        public static readonly Color TextLight         = new Color(240f / 255f, 250f / 255f, 255f / 255f, 1f);

        /// <summary>
        /// Escala del texto de los botones (<see cref="CreateButton"/>). Los tamaños están pensados para
        /// 1920×1080; sin escalar, a 1366×768 quedaban en ~10 px reales.
        /// </summary>
        public const float WorkspaceTextScale = 1.2f;

        private static int Scaled(int fontSize) => Mathf.RoundToInt(fontSize * WorkspaceTextScale);

        // El texto del HUD es TextMeshPro (fuente SDF: nítida a cualquier escala y sin regenerar el atlas
        // de la fuente dinámica al cambiar de tamaño). La fuente es la predeterminada de TMP Settings,
        // LiberationSans SDF (métricas de Arial, igual que la fuente heredada), con su respaldo dinámico.

        /// <summary>Alineación de uGUI (TextAnchor) a su equivalente de TextMeshPro.</summary>
        private static TextAlignmentOptions ToTmp(TextAnchor anchor)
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
        private static void ApplyButtonColors(Button btn, Color bgColor)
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
            txt.alignment = ToTmp(alignment);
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
    }
}
