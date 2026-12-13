using CArmSimulator.UI;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace ArcoC.Simulador.Kit
{
    /// <summary>
    /// Atajos de interfaz anclada para el simulador. Usa la paleta y la fábrica TMP de CyanNeonUiFactory
    /// (mismo estilo cian de los videos) pero coloca cada elemento por anclas, sin grupos de layout.
    /// </summary>
    public static class Ui
    {
        public static Color Fondo => CyanNeonUiFactory.BgDark;
        public static Color Panel => CyanNeonUiFactory.PanelBg;
        public static Color Boton => CyanNeonUiFactory.BtnDarkBg;
        public static Color Cian => CyanNeonUiFactory.CyanNeon;
        public static Color CianClaro => CyanNeonUiFactory.CyanHighContrast;
        public static Color Verde => CyanNeonUiFactory.GreenSuccess;
        public static Color Rojo => CyanNeonUiFactory.RedDanger;
        public static Color Ambar => CyanNeonUiFactory.AmberTutor;
        public static Color Claro => CyanNeonUiFactory.TextLight;
        public static readonly Color TextoTenue = new Color(0.72f, 0.82f, 0.88f, 1f);
        public static readonly Color Accion = new Color(0f, 0.45f, 0.62f, 1f);

        public static RectTransform Rect(string nombre, Transform padre, Vector2 aMin, Vector2 aMax, Vector2 oMin = default, Vector2 oMax = default)
        {
            var go = new GameObject(nombre, typeof(RectTransform));
            go.transform.SetParent(padre, false);
            var rt = (RectTransform)go.transform;
            Anclar(rt, aMin, aMax, oMin, oMax);
            return rt;
        }

        public static void Anclar(RectTransform rt, Vector2 aMin, Vector2 aMax, Vector2 oMin = default, Vector2 oMax = default)
        {
            rt.anchorMin = aMin;
            rt.anchorMax = aMax;
            rt.offsetMin = oMin;
            rt.offsetMax = oMax;
        }

        public static Image Caja(string nombre, Transform padre, Color color, Vector2 aMin, Vector2 aMax, Vector2 oMin = default, Vector2 oMax = default, bool recibeToques = false)
        {
            var img = CyanNeonUiFactory.CreatePanel(nombre, padre, color, aMin, aMax, oMin, oMax).GetComponent<Image>();
            img.raycastTarget = recibeToques;
            return img;
        }

        public static TMP_Text Texto(string nombre, Transform padre, string contenido, int tamano, Color color,
            TextAlignmentOptions alineacion, Vector2 aMin, Vector2 aMax, Vector2 oMin = default, Vector2 oMax = default, bool negrita = false)
        {
            var go = new GameObject(nombre, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            go.transform.SetParent(padre, false);
            Anclar((RectTransform)go.transform, aMin, aMax, oMin, oMax);
            var t = go.GetComponent<TMP_Text>();
            t.text = contenido;
            t.fontSize = tamano;
            t.color = color;
            t.alignment = alineacion;
            t.fontStyle = negrita ? FontStyles.Bold : FontStyles.Normal;
            t.textWrappingMode = TextWrappingModes.Normal;
            t.overflowMode = TextOverflowModes.Truncate; // LiberationSans no trae «…»
            t.enableAutoSizing = true;
            t.fontSizeMax = tamano;
            t.fontSizeMin = Mathf.Max(14, tamano - 8);
            t.raycastTarget = false;
            return t;
        }

        /// <summary>
        /// Pone <paramref name="texto"/> en una línea al tamaño más grande que cabe, entre <c>fontSizeMin</c> y
        /// <paramref name="maximo"/>, con una sola medida. El ancho de una línea crece en proporción al tamaño, así que no
        /// hace falta que el tamaño automático pruebe uno por uno: con los casos de títulos largos probaba 10 en el cuadro
        /// en que se presenta el caso (2026-12-12). Queda el tamaño automático con ese máximo, por si cambia el ancho.
        /// </summary>
        public static void EnUnaLinea(TMP_Text t, string texto, float maximo)
        {
            t.enableAutoSizing = false;
            t.fontSize = maximo;
            float ancho = t.GetPreferredValues(texto, float.PositiveInfinity, float.PositiveInfinity).x;
            var m = t.margin;
            float caja = t.rectTransform.rect.width - m.x - m.z;
            float cabe = ancho > caja && ancho > 0f && caja > 0f ? Mathf.Floor(maximo * caja / ancho * 10f) / 10f : maximo;
            t.fontSizeMax = Mathf.Max(t.fontSizeMin, cabe);
            t.enableAutoSizing = true;
            t.text = texto;
        }

        public static Button BotonAnclado(string nombre, Transform padre, string etiqueta, Color fondo, UnityAction alPulsar,
            Vector2 aMin, Vector2 aMax, Vector2 oMin = default, Vector2 oMax = default, int tamano = 24)
        {
            var b = CyanNeonUiFactory.CreateButton(nombre, padre, etiqueta, fondo, Claro, alPulsar, 46f, tamano);
            var le = b.GetComponent<LayoutElement>();
            if (le != null) le.ignoreLayout = true;
            Anclar((RectTransform)b.transform, aMin, aMax, oMin, oMax);
            return b;
        }

        public static void EtiquetaDe(Button b, string texto)
        {
            var t = b != null ? b.GetComponentInChildren<TMP_Text>() : null;
            if (t != null) t.text = texto;
        }

        /// <summary>
        /// Lienzo propio, anidado en el principal, para lo que cambia en casi todos los cuadros: una barra que avanza,
        /// partículas. uGUI rehace la geometría de un lienzo entero cuando cambia cualquiera de sus elementos, así que
        /// una barra de 3 elementos obligaba a rehacer la pantalla completa en cada cuadro; con su lienzo, solo se rehace
        /// lo de adentro. Se sigue dibujando en su lugar del orden de la jerarquía. Lleva su GraphicRaycaster: el del
        /// lienzo principal no ve los gráficos de un lienzo anidado, y sin el suyo un botón de adentro no recibiría
        /// toques.
        /// </summary>
        public static Canvas LienzoPropio(Component elemento)
        {
            var go = elemento.gameObject;
            var lienzo = go.GetComponent<Canvas>();
            if (lienzo == null) lienzo = go.AddComponent<Canvas>();
            if (go.GetComponent<GraphicRaycaster>() == null) go.AddComponent<GraphicRaycaster>();
            return lienzo;
        }

        /// <summary>Bloquea los toques detrás de una capa modal y la oscurece.</summary>
        public static Image Velo(string nombre, Transform padre, float opacidad = 0.72f)
        {
            var img = Caja(nombre, padre, new Color(0.01f, 0.04f, 0.06f, opacidad), Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, recibeToques: true);
            return img;
        }

        public static string Tiempo(double segundos)
        {
            int s = Mathf.Max(0, Mathf.FloorToInt((float)segundos));
            return $"{s / 60:00}:{s % 60:00}";
        }
    }
}
