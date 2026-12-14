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
    /// también los controles de etapas que todavía no se ven (inactivos), porque su tamaño sale de las anclas. No cuenta
    /// el menú de juegos, que solo existe en el editor y en el build de desarrollo.
    ///
    /// Mide lo que se toca: la unión de los gráficos que reciben toques y los llevan al control, como el
    /// <see cref="AreaDeToque"/> que agranda una ficha en el teléfono (sección 15.3.25).
    ///
    /// <see cref="Compacto"/> pide el diseño compacto para teléfono (Kit/Pantalla.cs) sin la plataforma, antes de Play.
    /// <see cref="Solapes"/> busca controles encimados o fuera de la vista: así se prueba un diseño en pantallas más bajas.
    /// </summary>
    public static class MedidorTactil
    {
        public const float MinimoPx = 44f;
        private const string ClaveResolucion = "ArcoC.MedidorTactil.ResolucionAnterior";

        [MenuItem("ArcoC/Simulador/Medidor táctil: pantalla de teléfono (844×390)")]
        public static void PonerTelefono() => PonerPantalla(844, 390);

        [MenuItem("ArcoC/Simulador/Medidor táctil: restaurar la pantalla")]
        public static void RestaurarDesdeMenu() => RestaurarPantalla();

        [MenuItem("ArcoC/Simulador/Diseño compacto de teléfono: pedirlo en Play")]
        public static void CompactoDesdeMenu() => Debug.Log(Compacto(true));

        [MenuItem("ArcoC/Simulador/Diseño compacto de teléfono: quitarlo")]
        public static void SinCompactoDesdeMenu() => Debug.Log(Compacto(false));

        /// <summary>
        /// Pide o quita el diseño compacto para teléfono (Kit/Pantalla.cs), como lo pide la plataforma en un teléfono. Vale
        /// desde la próxima vez que se entra en Play, porque el lienzo se arma al empezar, y dura la sesión del editor.
        /// </summary>
        public static string Compacto(bool si)
        {
            Pantalla.PedirEnEditor(si);
            return si ? "diseño compacto pedido: se aplica al entrar en Play" : "diseño compacto quitado";
        }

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
            public GameObject Objeto;
            public string Ruta, Tipo;
            public float Ancho, Alto;
            public bool Visible;
            public Rect Zona;   // lo que se toca, en px de la vista
            public string Capa; // la capa oculta del control (CapaOculta); vacía si se ve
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
                    string ruta = Ruta(rt, lienzo.transform);
                    if (ruta.StartsWith("Menu/")) continue;
                    var area = AreaTocable(c, rt);
                    lista.Add(new Control
                    {
                        Objeto = c.gameObject,
                        Ruta = ruta,
                        Tipo = tipo,
                        Ancho = area.width,
                        Alto = area.height,
                        Visible = c.gameObject.activeInHierarchy,
                        Zona = area,
                        Capa = CapaOculta(rt, lienzo.transform),
                    });
                }
            }
            return lista.OrderBy(x => Mathf.Min(x.Ancho, x.Alto)).ToList();
        }

        /// <summary>
        /// Lo que se toca de un control, en px de la vista: la unión de los gráficos que reciben toques y los llevan a él
        /// (el suyo y los de adentro que no son de otro control). Un control sin ninguno se mide por su rectángulo.
        /// </summary>
        private static Rect AreaTocable(Component control, RectTransform rt)
        {
            var esquinas = new Vector3[4];
            float xMin = float.MaxValue, yMin = float.MaxValue, xMax = float.MinValue, yMax = float.MinValue;
            void Sumar(RectTransform r)
            {
                r.GetWorldCorners(esquinas);
                foreach (var e in esquinas)
                {
                    xMin = Mathf.Min(xMin, e.x); xMax = Mathf.Max(xMax, e.x);
                    yMin = Mathf.Min(yMin, e.y); yMax = Mathf.Max(yMax, e.y);
                }
            }
            foreach (var g in control.GetComponentsInChildren<Graphic>(true))
                if (g.raycastTarget && DuenoDelToque(g.transform) == control.gameObject) Sumar(g.rectTransform);
            if (xMin > xMax) Sumar(rt);
            return Rect.MinMaxRect(xMin, yMin, xMax, yMax);
        }

        /// <summary>El control que recibe los toques de <paramref name="t"/>: el primero al subir por la jerarquía.</summary>
        private static GameObject DuenoDelToque(Transform t)
        {
            for (var x = t; x != null; x = x.parent)
                foreach (var c in x.GetComponents<Component>())
                    if (TipoDeControl(c) != null) return x.gameObject;
            return null;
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
            string diseno = Pantalla.Compacta ? " · diseño compacto" : "";
            sb.Append($"pantalla {Screen.width}×{Screen.height}{diseno} · {controles.Count} controles · {chicos} de menos de {MinimoPx:0} px\n");
            foreach (var x in controles)
            {
                if (!todos && !x.Chico) continue;
                sb.Append(string.Format(CultureInfo.InvariantCulture, "{0}\t{1}\t{2:0}×{3:0}\t{4}\n",
                    x.Chico ? "CHICO" : "ok", x.Tipo, x.Ancho, x.Alto, x.Visible ? x.Ruta : x.Ruta + " (oculto)"));
            }
            return sb.ToString();
        }

        /// <summary>
        /// Controles que se enciman o se salen de la vista del juego, en px. Compara los que se ven juntos: los visibles
        /// entre sí y los de cada capa oculta entre sí (una etapa que todavía no se ve, la tarjeta, el cierre). No cuenta dos
        /// fichas, ni una pieza con una zona de soltar: se enciman al jugar. Dos que se reparten los toques donde se montan
        /// (<see cref="IReparteToques"/>: una ficha y la zona del arco, en el teléfono) van aparte, como «repartidos».
        /// </summary>
        public static string Solapes()
        {
            var controles = Controles();
            var vista = new Rect(0f, 0f, Screen.width, Screen.height);
            var sb = new StringBuilder();
            int encimados = 0, repartidos = 0, fuera = 0;
            for (int i = 0; i < controles.Count; i++)
            {
                var a = controles[i];
                if (a.Zona.xMin < vista.xMin - 1f || a.Zona.yMin < vista.yMin - 1f || a.Zona.xMax > vista.xMax + 1f || a.Zona.yMax > vista.yMax + 1f)
                {
                    fuera++;
                    sb.Append($"FUERA\t{a.Tipo}\t{a.Ruta}\n");
                }
                for (int j = i + 1; j < controles.Count; j++)
                {
                    var b = controles[j];
                    if (a.Capa != b.Capa || SeEncimanAlJugar(a.Tipo, b.Tipo)) continue;
                    float ancho = Mathf.Min(a.Zona.xMax, b.Zona.xMax) - Mathf.Max(a.Zona.xMin, b.Zona.xMin);
                    float alto = Mathf.Min(a.Zona.yMax, b.Zona.yMax) - Mathf.Max(a.Zona.yMin, b.Zona.yMin);
                    if (ancho <= 1f || alto <= 1f) continue;
                    if (SeReparten(a.Objeto, b.Objeto))
                    {
                        repartidos++;
                        sb.Append(string.Format(CultureInfo.InvariantCulture, "REPARTE\t{0:0}×{1:0}\t{2}\t{3}\n", ancho, alto, a.Ruta, b.Ruta));
                        continue;
                    }
                    encimados++;
                    sb.Append(string.Format(CultureInfo.InvariantCulture, "ENCIMA\t{0:0}×{1:0}\t{2}\t{3}\n", ancho, alto, a.Ruta, b.Ruta));
                }
            }
            string diseno = Pantalla.Compacta ? " · diseño compacto" : "";
            return $"pantalla {Screen.width}×{Screen.height}{diseno} · {controles.Count} controles · {encimados} encimados · {repartidos} repartidos · {fuera} fuera de la vista\n" + sb;
        }

        private static bool SeReparten(GameObject a, GameObject b) =>
            (a.TryGetComponent<IReparteToques>(out var ra) && ra.ReparteCon(b)) || (b.TryGetComponent<IReparteToques>(out var rb) && rb.ReparteCon(a));

        private static bool SeEncimanAlJugar(string a, string b) =>
            (a == "Ficha" && b == "Ficha") || (a == "Pieza" && b == "Zona de soltar") || (a == "Zona de soltar" && b == "Pieza");

        /// <summary>
        /// La ruta del ancestro inactivo más alto: una etapa que todavía no se ve, la tarjeta o el cierre. Vacía si el control
        /// se ve. Los controles de una misma capa aparecen juntos.
        /// </summary>
        private static string CapaOculta(Transform t, Transform raiz)
        {
            Transform capa = null;
            for (var x = t; x != null && x != raiz; x = x.parent)
                if (!x.gameObject.activeSelf) capa = x;
            return capa == null ? "" : Ruta(capa, raiz);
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
