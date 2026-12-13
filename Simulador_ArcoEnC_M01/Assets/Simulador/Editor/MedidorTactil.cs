using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using ArcoC.Simulador.Kit;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ArcoC.Simulador.EditorTools
{
    /// <summary>
    /// Mide en pantalla los controles que se tocan (etapa F7, punto 1 de la sección 11.2 de
    /// ArcoC/docs/rediseno_minijuegos.md). La cifra anterior era una estimación hecha con las anclas de cada control;
    /// esta herramienta mide la escena real, en Play.
    ///
    /// Con la CLI de Unity (ArcoC/DOCUMENTATION.md, sección 15.3.22):
    ///   1. <see cref="PonerPantalla"/>(844, 390) en modo edición: la vista del juego a ese tamaño. Un píxel de la
    ///      vista vale un píxel CSS, así que las medidas salen en px CSS, la unidad de la guía de 44 px.
    ///   2. Play, abrir un minijuego y su primer caso.
    ///   3. <see cref="Medir"/>: un renglón por control, con su tamaño en px CSS; los de menos de 44 px por lado van
    ///      marcados.
    ///   4. <see cref="RestaurarPantalla"/> al terminar.
    ///
    /// Cuenta como control todo lo que recibe un toque, un arrastre o una suelta: botones, perillas (la barra y sus
    /// botones − y +), fichas, piezas, zonas donde se suelta algo, el pedal, el botón sostenido y el monitor. Mide
    /// también los controles de etapas que todavía no se ven (inactivos), porque su tamaño sale de las anclas.
    /// </summary>
    public static class MedidorTactil
    {
        public const float MinimoPx = 44f;
        private const string ClaveResolucion = "ArcoC.MedidorTactil.ResolucionAnterior";

        [MenuItem("ArcoC/Simulador/Medidor táctil: pantalla de teléfono (844×390)")]
        public static void PonerTelefono() => PonerPantalla(844, 390);

        [MenuItem("ArcoC/Simulador/Medidor táctil: restaurar la pantalla")]
        public static void RestaurarDesdeMenu() => RestaurarPantalla();

        /// <summary>Fija la resolución de la vista del juego y recuerda la anterior para restaurarla.</summary>
        public static string PonerPantalla(int ancho, int alto)
        {
            PlayModeWindow.GetRenderingResolution(out uint w, out uint h);
            if (!SessionState.GetString(ClaveResolucion, "").Contains("x")) SessionState.SetString(ClaveResolucion, $"{w}x{h}");
            PlayModeWindow.SetCustomRenderingResolution((uint)ancho, (uint)alto, "Medidor táctil");
            return $"vista del juego en {ancho}×{alto} (antes {w}×{h})";
        }

        /// <summary>Vuelve a la resolución que tenía la vista del juego antes de <see cref="PonerPantalla"/>.</summary>
        public static string RestaurarPantalla()
        {
            string antes = SessionState.GetString(ClaveResolucion, "");
            SessionState.EraseString(ClaveResolucion);
            var partes = antes.Split('x');
            if (partes.Length != 2 || !uint.TryParse(partes[0], out uint w) || !uint.TryParse(partes[1], out uint h))
                return "no había una resolución guardada";
            PlayModeWindow.SetCustomRenderingResolution(w, h, "Vista anterior");
            return $"vista del juego en {w}×{h}";
        }

        /// <summary>Un control que se toca y su tamaño en pantalla.</summary>
        public struct Control
        {
            public string Ruta, Tipo;
            public float Ancho, Alto;
            public bool Visible;
            public bool Chico => Mathf.Min(Ancho, Alto) < MinimoPx;
        }

        /// <summary>Los controles del lienzo del simulador, de menor a mayor lado corto.</summary>
        public static List<Control> Controles()
        {
            var lista = new List<Control>();
            Canvas.ForceUpdateCanvases();
            var vistos = new HashSet<GameObject>();
            foreach (var lienzo in Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include))
            {
                if (!lienzo.isRootCanvas || lienzo.renderMode != RenderMode.ScreenSpaceOverlay) continue;
                foreach (var c in lienzo.GetComponentsInChildren<Component>(true))
                {
                    string tipo = TipoDeControl(c);
                    if (tipo == null || !vistos.Add(c.gameObject)) continue;
                    var rt = c.transform as RectTransform;
                    if (rt == null) continue;
                    var esquinas = new Vector3[4];
                    rt.GetWorldCorners(esquinas);
                    lista.Add(new Control
                    {
                        Ruta = Ruta(rt, lienzo.transform),
                        Tipo = tipo,
                        Ancho = Vector3.Distance(esquinas[0], esquinas[3]),
                        Alto = Vector3.Distance(esquinas[0], esquinas[1]),
                        Visible = c.gameObject.activeInHierarchy,
                    });
                }
            }
            return lista.OrderBy(x => Mathf.Min(x.Ancho, x.Alto)).ToList();
        }

        /// <summary>
        /// Informe de la escena actual: resumen y un renglón por control chico (<paramref name="todos"/>: también los
        /// que pasan). Las medidas son píxeles de la vista del juego, que son px CSS si se fijó con <see cref="PonerPantalla"/>.
        /// </summary>
        public static string Medir(bool todos = false)
        {
            var controles = Controles();
            int chicos = controles.Count(x => x.Chico);
            var sb = new StringBuilder();
            sb.Append($"pantalla {Screen.width}×{Screen.height} · {controles.Count} controles · {chicos} de menos de {MinimoPx:0} px\n");
            foreach (var x in controles)
            {
                if (!todos && !x.Chico) continue;
                sb.Append(string.Format(CultureInfo.InvariantCulture, "{0}\t{1}\t{2:0}×{3:0}\t{4}\n",
                    x.Chico ? "CHICO" : "ok", x.Tipo, x.Ancho, x.Alto, x.Visible ? x.Ruta : x.Ruta + " (oculto)"));
            }
            return sb.ToString();
        }

        private static string TipoDeControl(Component c)
        {
            switch (c)
            {
                case Slider _: return "Perilla (barra)";
                case Button _: return "Botón";
                case Toggle _: return "Casilla";
                case Selectable s when !(s is Scrollbar): return s.GetType().Name;
                case PiezaArrastrable _: return "Pieza";
                case ZonaDeSoltar _: return "Zona de soltar";
                case BotonSostenido _: return "Botón sostenido";
                case PedalDeExposicion _: return "Pedal";
                case Ficha _: return "Ficha";
            }
            // El área de toque del monitor (MonitorFluoroscopico.ToqueMonitor, privada) y cualquier otro receptor de
            // toques que no esté en la lista
            if (c is IPointerClickHandler && c.GetType().Name == "ToqueMonitor") return "Monitor";
            return null;
        }

        private static string Ruta(Transform t, Transform raiz)
        {
            var partes = new List<string>();
            for (var x = t; x != null && x != raiz; x = x.parent) partes.Add(x.name);
            partes.Reverse();
            return string.Join("/", partes);
        }
    }
}
