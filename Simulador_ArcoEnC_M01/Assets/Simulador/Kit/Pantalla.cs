using CArmSimulator.Web;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace ArcoC.Simulador.Kit
{
    /// <summary>
    /// Diseño compacto para teléfono (F7, decisión D1; ArcoC/DOCUMENTATION.md, secciones 15.3.25 y 15.3.26).
    ///
    /// La plataforma lo pide con <c>layout=compact</c> en la URL cuando el lado corto de la pantalla mide menos de
    /// 500 px, el mismo criterio de su aviso de pantalla chica. El lienzo sigue siendo de 1920×1080 con match 0,5: en un
    /// teléfono horizontal de 844×390 queda a escala 0,398, así que 44 px son 110 unidades y una letra de 24 pt mide
    /// unos 10 px. En el diseño compacto cada control mide al menos <see cref="Tactil"/> por lado.
    ///
    /// Se adaptan solos la barra, la Dra. Nova, el cierre, las fichas de la sala y el dosímetro. Además, cada juego tiene
    /// su disposición compacta, con la perilla y el dictado compactos (<see cref="Perilla.CrearCompacta"/>,
    /// <see cref="DictadoOrdenes.Crear"/>), que necesitan más alto (unos 180 y 650): una perilla compacta no cabría en el
    /// lugar de la de siempre. La etapa 1 del rediseño hizo la de los 5 juegos con los controles más chicos (Centinela,
    /// Ortogonalidad y Láser, Navegador, Comando Isocentro y Muñeca y Manos), y la etapa 2, la de los otros 10.
    /// </summary>
    public static class Pantalla
    {
        /// <summary>
        /// Lado mínimo de un control en el diseño compacto, en unidades del lienzo. Los px dependen del tamaño del lienzo:
        /// 48 px en 844×390, 46 px en 792×390 (la pantalla completa de la plataforma en un teléfono de 844×390, sin la
        /// franja del botón de salir) y 43 px en 792×334 (lo mismo en Safari de un iPhone, con su barra) y en 740×360.
        /// </summary>
        public const float Tactil = 120f;

        /// <summary>Alto de la barra superior en el diseño compacto: cabe el botón de sonido de <see cref="Tactil"/>.</summary>
        public const float AltoBarraCompacta = 124f;

        /// <summary>El diseño compacto está activo: lo pidió la plataforma o, en el editor, el medidor táctil.</summary>
        public static bool Compacta => WebLaunchContext.CompactLayout || pedidaEnEditor;

        private const string ClaveEditor = "ArcoC.Pantalla.Compacta";
        private static bool pedidaEnEditor;

        // Al entrar en Play, antes que la escena: el lienzo se arma una vez, al empezar
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void LeerPedidoDelEditor()
        {
#if UNITY_EDITOR
            pedidaEnEditor = UnityEditor.SessionState.GetBool(ClaveEditor, false);
#else
            pedidaEnEditor = false;
#endif
        }

#if UNITY_EDITOR
        /// <summary>
        /// Solo en el editor (Editor/MedidorTactil.cs): pide el diseño compacto sin la plataforma. Vale desde la próxima
        /// vez que se entra en Play y dura la sesión del editor.
        /// </summary>
        public static void PedirEnEditor(bool si) => UnityEditor.SessionState.SetBool(ClaveEditor, si);

        public static bool PedidaEnEditor => UnityEditor.SessionState.GetBool(ClaveEditor, false);
#endif

        /// <summary>El tamaño de letra normal o, en el diseño compacto, el compacto.</summary>
        public static int Letra(int normal, int compacta) => Compacta ? compacta : normal;

        // Renglones: a «arriba» unidades del borde superior del padre y de «alto» unidades, entre las fracciones x0 y x1
        // del ancho. Así un renglón mide lo mismo en cualquier teléfono, aunque cambie el alto del panel

        public static void Renglon(RectTransform rt, float x0, float x1, float arriba, float alto) =>
            Ui.Anclar(rt, new Vector2(x0, 1f), new Vector2(x1, 1f), new Vector2(0f, -arriba - alto), new Vector2(0f, -arriba));

        public static Button Boton(string nombre, Transform padre, string etiqueta, Color fondo, UnityAction alPulsar,
            float x0, float x1, float arriba, float alto = Tactil, int tamano = 24)
        {
            var b = Ui.BotonAnclado(nombre, padre, etiqueta, fondo, alPulsar, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, tamano);
            Renglon((RectTransform)b.transform, x0, x1, arriba, alto);
            return b;
        }

        public static TMP_Text Texto(string nombre, Transform padre, string contenido, int tamano, Color color,
            TextAlignmentOptions alineacion, float x0, float x1, float arriba, float alto, bool negrita = false)
        {
            var t = Ui.Texto(nombre, padre, contenido, tamano, color, alineacion, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, negrita);
            Renglon(t.rectTransform, x0, x1, arriba, alto);
            return t;
        }

        /// <summary>Un botón pegado al borde inferior del padre, a «abajo» unidades de él.</summary>
        public static Button BotonAbajo(string nombre, Transform padre, string etiqueta, Color fondo, UnityAction alPulsar,
            float x0, float x1, float abajo = 12f, float alto = Tactil, int tamano = 24) =>
            Ui.BotonAnclado(nombre, padre, etiqueta, fondo, alPulsar, new Vector2(x0, 0f), new Vector2(x1, 0f),
                new Vector2(0f, abajo), new Vector2(0f, abajo + alto), tamano);
    }
}
