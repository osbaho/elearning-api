using System;
using System.Collections.Generic;
using ArcoC.Simulador.Logica;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ArcoC.Simulador.Kit
{
    /// <summary>
    /// Sala vista desde arriba (kit K3): plano del quirófano con la mesa, el paciente, el arco, el perímetro
    /// de 2 m, el mapa de dispersión y las fichas del equipo (que se tocan o se arrastran).
    ///
    /// El plano mide 6 × 4 m con el centro del haz en (0, 0); el paciente va a lo largo del eje X, con la
    /// cabeza hacia la izquierda. Todo se dibuja con uGUI: sin 3D y barato en un teléfono.
    ///
    /// El nombre de cada ficha va debajo o arriba de su disco, donde menos se monte, y el rótulo del arco elige su esquina
    /// (<see cref="AcomodarRotulos"/>). En el teléfono, cada toque va a la ficha o al arco más cercano
    /// (<see cref="EsDeLaFicha"/>).
    /// </summary>
    public class SalaVista : MonoBehaviour
    {
        public const float AnchoM = 6f, AltoM = 4f;

        private RectTransform plano;
        private RawImage mapa;
        private Texture2D texturaMapa;
        private Color32[] pixelesMapa;
        private const int MapaAncho = 96, MapaAlto = 64;
        private RectTransform capaFichas, capaParticulas, capaArco;
        private RectTransform perimetro, alcance;
        private Image tubo, detector, haz;
        private TMP_Text rotuloArco;
        // La placa del rótulo del arco: roja con el tubo arriba, oscura si no. El rótulo era rojo sobre el mapa de
        // dispersión, rojo en el centro, y no se leía
        private Image placaArco;
        private Button botonArco;
        private readonly Dictionary<string, Ficha> fichas = new Dictionary<string, Ficha>();
        // Fichas ocultas para el caso siguiente. Antes cada caso destruía sus fichas y creaba otras: cada una es un objeto
        // con su círculo, su contorno y dos textos TMP, y crear las de un caso era el 83 % de EmpezarCaso en el cuadro en
        // que empieza (35–38 ms en el celular emulado; perfil de CPU del 2026-12-12)
        private readonly Stack<Ficha> fichasLibres = new Stack<Ficha>();
        // Cuántas dejar creadas antes del primer caso (PrepararFichas) y cuántas van creadas
        private int fichasPedidas, fichasCreadas;
        // Lo último que se pintó en el mapa de dispersión. Zona Segura lo pinta al pisar el pedal y otra vez al soltarlo
        // con el mismo arco, y Sala Segura en cada toque: si el arco no cambió, solo cambia la opacidad. Pintarlo son
        // 6144 tasas con su logaritmo (2026-12-12)
        private (bool lateral, bool tuboArriba, int ladoTubo, double detectorCm, double colimacion, bool pulsado, bool grueso, double referencia)? mapaPintado;
        private Pos[] puntosMapa;
        private readonly List<Particula> particulas = new List<Particula>();
        // Partículas ocultas para reusar: antes cada disparo creaba y destruía hasta 70 objetos
        private readonly Stack<Particula> particulasLibres = new Stack<Particula>();
        // Cuántas dejar creadas antes del primer disparo (PrepararParticulas) y cuántas van creadas
        private int particulasPedidas, particulasCreadas;
        // Se crean de a pocas por cuadro: crear una tanda entera al disparar (hasta 70 objetos en un cuadro) daba los
        // cuadros más largos de Centinela en el celular emulado, de hasta 116 ms
        private const int ParticulasPorCuadro = 6;
        /// <summary>Partículas de una tanda con la intensidad más alta.</summary>
        public const int MaxParticulasPorTanda = 70;
        // Lo último que se dibujó (Centinela pinta en cada cuadro y el arco casi nunca cambia)
        private (bool lateral, bool tuboPositivo, double detectorCm, double colimacion, bool tuboArriba)? arcoDibujado;
        private Image alcanceImagen;
        private int alcanceDibujado = -1;
        // Los nombres de las fichas se acomodan al final del cuadro en que una se movió o cambió su texto
        private bool rotulosSucios;
        private readonly List<Ficha> rotulosOrden = new List<Ficha>();
        // Las cajas de cada nombre, debajo y arriba de su disco, y lo que pisa en cada lugar sin contar los otros nombres
        private readonly List<Rect> cajasAbajo = new List<Rect>(), cajasArriba = new List<Rect>();
        private readonly List<float> costoAbajo = new List<float>(), costoArriba = new List<float>();
        // Los rótulos de la sala («2 m», «CABEZA» y el del arco, que elige su esquina): los nombres los esquivan igual que a
        // los demás. En Zona Segura, el del estudiante tapaba «CABEZA» y se leía un solo texto revuelto (2026-12-13)
        private readonly List<TMP_Text> rotulosFijos = new List<TMP_Text>();
        private readonly List<Rect> fijosEnPlano = new List<Rect>();
        private static readonly Vector3[] esquinas = new Vector3[4];

        private static Sprite circulo, anillo;
        // Los nombres y los rótulos de la sala llevan borde negro: en rojo o en ámbar, sobre el mapa de dispersión y el
        // tubo rojo, no se leían (2026-12-13). Es el material «Outline» de LiberationSans, que está en Resources: entra en
        // el build con su variante (OUTLINE_ON), cosa que no pasaría con un material armado en el momento
        private static Material conBorde;
        private static bool conBordeBuscado;

        /// <summary>Se tocó el arco (para voltear el tubo).</summary>
        public event Action AlTocarArco;

        public RectTransform Plano => plano;

        public static SalaVista Crear(Transform padre, Vector2 aMin, Vector2 aMax)
        {
            var marco = Ui.Caja("Sala", padre, new Color(0.02f, 0.07f, 0.10f, 1f), aMin, aMax);
            var v = marco.gameObject.AddComponent<SalaVista>();
            v.Armar(marco.rectTransform);
            return v;
        }

        // ── Construcción ─────────────────────────────────────────────────────

        private void Armar(RectTransform raiz)
        {
            plano = Ui.Rect("Plano", raiz, Vector2.zero, Vector2.one, new Vector2(6f, 6f), new Vector2(-6f, -6f));
            var ajuste = plano.gameObject.AddComponent<AspectRatioFitter>();
            ajuste.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            ajuste.aspectRatio = AnchoM / AltoM;
            Ui.Caja("Piso", plano, new Color(0.05f, 0.13f, 0.17f, 1f), Vector2.zero, Vector2.one);

            // Mapa de dispersión (debajo de todo)
            var goMapa = new GameObject("MapaDispersion", typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage));
            goMapa.transform.SetParent(plano, false);
            Ui.Anclar((RectTransform)goMapa.transform, Vector2.zero, Vector2.one);
            mapa = goMapa.GetComponent<RawImage>();
            mapa.raycastTarget = false;
            texturaMapa = new Texture2D(MapaAncho, MapaAlto, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, name = "MapaDispersion" };
            pixelesMapa = new Color32[MapaAncho * MapaAlto];
            mapa.texture = texturaMapa;
            mapa.color = new Color(1, 1, 1, 0);

            // Cuadrícula de 1 m
            for (int x = 1; x < AnchoM; x++) Linea(new Vector2(x / AnchoM, 0f), new Vector2(x / AnchoM, 1f), 0.05f);
            for (int y = 1; y < AltoM; y++) Linea(new Vector2(0f, y / AltoM), new Vector2(1f, y / AltoM), 0.05f);

            perimetro = Anillo("Perimetro2m", Dispersion.PerimetroSeguroM, new Color(Ui.Ambar.r, Ui.Ambar.g, Ui.Ambar.b, 0.7f));
            // En el teléfono, los rótulos fijos de la sala van más grandes: a 14–16 pt quedaban de unos 6 px
            bool c = Pantalla.Compacta;
            rotulosFijos.Add(Ui.Texto("RotuloPerimetro", perimetro, "2 m", Pantalla.Letra(16, 22), Ui.Ambar, TextAlignmentOptions.Top,
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), c ? new Vector2(-40f, -30f) : new Vector2(-30f, -22f), c ? new Vector2(40f, 0f) : new Vector2(30f, 0f), negrita: true));
            alcance = Anillo("Alcance", CentinelaDosimetrico.AlcanceAyudanteM, new Color(Ui.Verde.r, Ui.Verde.g, Ui.Verde.b, 0.8f));
            alcance.gameObject.SetActive(false);

            // Mesa y paciente
            Rectangulo("Mesa", new Pos(-0.2, 0), 2.4f, 0.75f, new Color(0.30f, 0.38f, 0.42f, 1f));
            Rectangulo("Paciente", new Pos(-0.1, 0), 1.75f, 0.42f, new Color(0.55f, 0.66f, 0.70f, 1f));
            var cabeza = Rectangulo("Cabeza", new Pos(-1.12, 0), 0.24f, 0.24f, new Color(0.55f, 0.66f, 0.70f, 1f));
            cabeza.sprite = Circulo;
            rotulosFijos.Add(Ui.Texto("Cabecera", plano, "CABEZA", Pantalla.Letra(14, 20), Ui.TextoTenue, TextAlignmentOptions.Center,
                AUi(new Pos(-1.45, 0.55)), AUi(new Pos(-1.45, 0.55)), c ? new Vector2(-60f, -14f) : new Vector2(-40f, -10f), c ? new Vector2(60f, 14f) : new Vector2(40f, 10f)));

            // Arco
            capaArco = Ui.Rect("Arco", plano, Vector2.zero, Vector2.one);
            haz = Rectangulo("Haz", new Pos(0, 0), 0.35f, 0.35f, new Color(Ui.Cian.r, Ui.Cian.g, Ui.Cian.b, 0.18f), capaArco);
            tubo = Rectangulo("Tubo", new Pos(0, 0.6), 0.34f, 0.22f, new Color(0.85f, 0.55f, 0.20f, 1f), capaArco);
            detector = Rectangulo("Detector", new Pos(0, -0.45), 0.42f, 0.14f, new Color(0.35f, 0.75f, 0.90f, 1f), capaArco);
            var lugarArco = AUi(LugaresRotuloArco[0]);
            placaArco = Ui.Caja("PlacaArco", capaArco, new Color(0f, 0f, 0f, 0.6f), lugarArco, lugarArco,
                c ? new Vector2(-130f, -20f) : new Vector2(-90f, -14f), c ? new Vector2(130f, 20f) : new Vector2(90f, 14f));
            rotuloArco = Ui.Texto("RotuloArco", placaArco.transform, "", Pantalla.Letra(15, 20), Ui.Claro, TextAlignmentOptions.Center,
                Vector2.zero, Vector2.one, new Vector2(6f, 2f), new Vector2(-6f, -2f), negrita: true);
            placaArco.gameObject.SetActive(false); // hasta que se pinte el arco
            rotulosFijos.Add(rotuloArco);
            foreach (var t in rotulosFijos) ConBorde(t);

            capaParticulas = Ui.Rect("Particulas", plano, Vector2.zero, Vector2.one);
            Ui.LienzoPropio(capaParticulas); // se mueven en cada cuadro mientras hay rayos
            capaFichas = Ui.Rect("Fichas", plano, Vector2.zero, Vector2.one);
        }

        private void Linea(Vector2 aMin, Vector2 aMax, float alfa)
        {
            var l = Ui.Caja("Linea", plano, new Color(1f, 1f, 1f, alfa), aMin, aMax, new Vector2(-0.5f, -0.5f), new Vector2(0.5f, 0.5f));
            l.raycastTarget = false;
        }

        private RectTransform Anillo(string nombre, double radioM, Color color)
        {
            var go = new GameObject(nombre, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            go.transform.SetParent(plano, false);
            var rt = (RectTransform)go.transform;
            float rx = (float)radioM / AnchoM, ry = (float)radioM / AltoM;
            Ui.Anclar(rt, new Vector2(0.5f - rx, 0.5f - ry), new Vector2(0.5f + rx, 0.5f + ry));
            var img = go.GetComponent<Image>();
            img.sprite = Anillo32;
            img.color = color;
            img.raycastTarget = false;
            return rt;
        }

        private Image Rectangulo(string nombre, Pos centro, float anchoM, float altoM, Color color, RectTransform padre = null)
        {
            var c = AUi(centro);
            float ax = anchoM / AnchoM / 2f, ay = altoM / AltoM / 2f;
            var img = Ui.Caja(nombre, padre != null ? padre : plano, color, new Vector2(c.x - ax, c.y - ay), new Vector2(c.x + ax, c.y + ay));
            img.raycastTarget = false;
            return img;
        }

        private static void Colocar(Image img, Pos centro, float anchoM, float altoM)
        {
            var c = AUi(centro);
            float ax = anchoM / AnchoM / 2f, ay = altoM / AltoM / 2f;
            Ui.Anclar(img.rectTransform, new Vector2(c.x - ax, c.y - ay), new Vector2(c.x + ax, c.y + ay));
        }

        // ── Coordenadas ──────────────────────────────────────────────────────

        /// <summary>Metros del plano → ancla normalizada (0–1) dentro del plano.</summary>
        public static Vector2 AUi(Pos p) => new Vector2((float)(p.X / AnchoM + 0.5), (float)(p.Y / AltoM + 0.5));

        public static Pos DeUi(Vector2 normalizado) =>
            new Pos((normalizado.x - 0.5f) * AnchoM, (normalizado.y - 0.5f) * AltoM);

        /// <summary>Posición de pantalla → metros del plano (limitado a la sala).</summary>
        public Pos DePantalla(Vector2 pantalla, Camera cam)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(plano, pantalla, cam, out var local);
            var r = plano.rect;
            var n = new Vector2(Mathf.Clamp01((local.x - r.xMin) / r.width), Mathf.Clamp01((local.y - r.yMin) / r.height));
            n.x = Mathf.Clamp(n.x, 0.03f, 0.97f);
            n.y = Mathf.Clamp(n.y, 0.05f, 0.95f);
            return DeUi(n);
        }

        // ── Arco ─────────────────────────────────────────────────────────────

        /// <summary>Dibuja el arco según su estado: en AP el tubo va bajo la mesa (o sobre ella); en lateral, a un lado.</summary>
        public void PintarArco(ArcoEnSala a)
        {
            var estado = (a.Lateral, a.LadoTubo >= 0, a.DetectorCm, a.Colimacion, a.TuboArriba);
            if (arcoDibujado.HasValue && arcoDibujado.Value.Equals(estado)) return;
            arcoDibujado = estado;
            if (a.Lateral)
            {
                int lado = a.LadoTubo >= 0 ? 1 : -1;
                float detM = 0.30f + (float)a.DetectorCm / 100f;
                Colocar(tubo, new Pos(0, 0.62 * lado), 0.34f, 0.22f);
                Colocar(detector, new Pos(0, -detM * lado), 0.42f, 0.14f);
                Colocar(haz, new Pos(0, 0), 0.06f + 0.30f * (float)a.Colimacion, 1.0f);
                tubo.color = new Color(0.85f, 0.55f, 0.20f, 1f);
                rotuloArco.text = lado > 0 ? "LATERAL · TUBO ARRIBA EN EL PLANO" : "LATERAL · TUBO ABAJO EN EL PLANO";
            }
            else
            {
                // Desde arriba el tubo y el detector se superponen: el que queda arriba se ve
                Colocar(tubo, new Pos(0, 0), 0.34f, 0.34f);
                Colocar(detector, new Pos(0, 0), 0.40f + (float)(a.DetectorCm / 200d), 0.40f + (float)(a.DetectorCm / 200d));
                Colocar(haz, new Pos(0, 0), 0.10f + 0.30f * (float)a.Colimacion, 0.10f + 0.30f * (float)a.Colimacion);
                // Orden de dibujo: lo de abajo primero; el haz siempre encima de lo que está bajo la mesa
                (a.TuboArriba ? detector : tubo).transform.SetSiblingIndex(0);
                (a.TuboArriba ? haz : detector).transform.SetSiblingIndex(1);
                (a.TuboArriba ? tubo : haz).transform.SetSiblingIndex(2);
                tubo.color = a.TuboArriba ? Ui.Rojo : new Color(0.85f, 0.55f, 0.20f, 0.35f);
                rotuloArco.text = a.TuboArriba ? "AP · TUBO ARRIBA" : "AP · TUBO ABAJO";
            }
            placaArco.color = !a.Lateral && a.TuboArriba ? new Color(Ui.Rojo.r, Ui.Rojo.g, Ui.Rojo.b, 0.9f) : new Color(0f, 0f, 0f, 0.6f);
            placaArco.gameObject.SetActive(true);
            AjustarPlaca();
            rotulosSucios = true; // el rótulo del arco pudo aparecer (empieza vacío)
        }

        /// <summary>Hace tocable el arco (para voltear el tubo).</summary>
        public void ArcoTocable(bool si)
        {
            if (botonArco == null && si)
            {
                var c = AUi(new Pos(0, 0));
                var zona = Ui.Caja("ZonaArco", capaArco, new Color(0, 0, 0, 0), c - new Vector2(0.07f, 0.11f), c + new Vector2(0.07f, 0.11f), recibeToques: true);
                botonArco = zona.gameObject.AddComponent<Button>();
                botonArco.transition = Selectable.Transition.None;
                botonArco.onClick.AddListener(() => AlTocarArco?.Invoke());
            }
            if (botonArco != null) botonArco.gameObject.SetActive(si);
        }

        // ── Reparto de toques (teléfono) ─────────────────────────────────────

        /// <summary>
        /// En el teléfono, el área de toque de una ficha (120×120, Kit/AreaDeToque.cs) se monta sobre la de otra ficha o
        /// sobre la zona del arco cuando están cerca. Cada toque va al más cercano por su centro, entre los que lo tienen en
        /// su área y reciben algo (un toque o un arrastre); antes iba al de arriba. Una ficha que no recibe nada (la meta de
        /// Navegador) cede siempre. El disco de una ficha, que se ve, no cede.
        /// </summary>
        internal bool EsDeLaFicha(Ficha f, Vector2 sp, Camera cam)
        {
            bool recibe = f.Recibe;
            float propia = (sp - CentroEnPantalla(f.Rt, cam)).sqrMagnitude;
            foreach (var otra in fichas.Values)
            {
                if (otra == f || otra.Area == null || !otra.Recibe || !otra.isActiveAndEnabled) continue;
                if (RectTransformUtility.RectangleContainsScreenPoint(otra.Area.rectTransform, sp, cam)
                    && (!recibe || (sp - CentroEnPantalla(otra.Rt, cam)).sqrMagnitude < propia)) return false;
            }
            if (botonArco != null && botonArco.isActiveAndEnabled)
            {
                var zona = (RectTransform)botonArco.transform;
                if (RectTransformUtility.RectangleContainsScreenPoint(zona, sp, cam)
                    && (!recibe || (sp - CentroEnPantalla(zona, cam)).sqrMagnitude < propia)) return false;
            }
            return true;
        }

        internal bool EsZonaDelArco(GameObject go) => botonArco != null && go == botonArco.gameObject;

        private static Vector2 CentroEnPantalla(RectTransform rt, Camera cam) =>
            RectTransformUtility.WorldToScreenPoint(cam, rt.TransformPoint(rt.rect.center));

        // ── Nombres de las fichas ────────────────────────────────────────────

        /// <summary>Pone el borde negro a un texto de la sala, si usa la fuente del material con borde.</summary>
        internal static void ConBorde(TMP_Text t)
        {
            if (!conBordeBuscado)
            {
                conBordeBuscado = true;
                conBorde = Resources.Load<Material>("Fonts & Materials/LiberationSans SDF - Outline");
            }
            if (conBorde != null && t.font != null && conBorde.mainTexture == t.font.atlasTexture) t.fontSharedMaterial = conBorde;
        }

        /// <summary>Una ficha se movió o cambió su texto: los nombres se acomodan al final del cuadro.</summary>
        internal void RotulosCambiaron() => rotulosSucios = true;

        private void LateUpdate()
        {
            if (!rotulosSucios) return;
            rotulosSucios = false;
            AcomodarRotulos();
        }

        // El tamaño de la sala en el lienzo cambió (otra pantalla): las fichas, que no cambian de tamaño, quedan más
        // juntas o más separadas
        private void OnRectTransformDimensionsChange() => rotulosSucios = true;

        /// <summary>
        /// Primero el rótulo del arco elige su esquina (<see cref="AcomodarRotuloArco"/>). Después, el nombre de cada ficha
        /// va debajo o arriba de su disco: de todas las combinaciones, la que menos se monta sobre otros nombres, otras
        /// fichas, los rótulos de la sala y el borde; si nada estorba, debajo. Antes, el Cirujano y el Instrumentador,
        /// juntos a un lado de la mesa, encimaban sus nombres.
        /// </summary>
        private void AcomodarRotulos()
        {
            rotulosOrden.Clear();
            foreach (var f in fichas.Values)
                if (f.gameObject.activeSelf) rotulosOrden.Add(f);
            rotulosOrden.Sort(DeArribaAAbajo.Comparador);
            var tam = plano.rect.size;
            fijosEnPlano.Clear();
            foreach (var t in rotulosFijos)
                if (t != rotuloArco && t.isActiveAndEnabled && t.text.Length > 0) fijosEnPlano.Add(EnPlano(t.rectTransform));
            if (rotuloArco.isActiveAndEnabled && rotuloArco.text.Length > 0) fijosEnPlano.Add(AcomodarRotuloArco(tam));

            int n = Mathf.Min(rotulosOrden.Count, MaxNombresCombinados);
            cajasAbajo.Clear(); cajasArriba.Clear(); costoAbajo.Clear(); costoArriba.Clear();
            for (int i = 0; i < n; i++)
            {
                var f = rotulosOrden[i];
                Rect abajo = f.RotuloEn(false, tam), arriba = f.RotuloEn(true, tam);
                cajasAbajo.Add(abajo);
                cajasArriba.Add(arriba);
                costoAbajo.Add(Encima(abajo, f, tam));
                costoArriba.Add(Encima(arriba, f, tam) + PreferirAbajo);
            }
            // De todas las combinaciones (2^n; en las salas hay a lo sumo 5 fichas, 32), la que menos se monta en total.
            // Antes se ponían de a uno, de arriba abajo, y dos nombres podían quedar encimados aunque otra combinación los
            // separara (Cirujano y Ayudante junto al arco, en Zona Segura)
            int mejor = 0;
            float costoMejor = float.MaxValue;
            for (int m = 0; m < 1 << n; m++)
            {
                float costo = 0f;
                for (int i = 0; i < n && costo < costoMejor; i++)
                {
                    bool arriba = (m & (1 << i)) != 0;
                    costo += arriba ? costoArriba[i] : costoAbajo[i];
                    var caja = arriba ? cajasArriba[i] : cajasAbajo[i];
                    for (int j = 0; j < i; j++)
                        costo += Interseccion(caja, (m & (1 << j)) != 0 ? cajasArriba[j] : cajasAbajo[j]);
                }
                if (costo < costoMejor) { costoMejor = costo; mejor = m; }
            }
            for (int i = 0; i < rotulosOrden.Count; i++) rotulosOrden[i].PonerRotulo(i < n && (mejor & (1 << i)) != 0);
        }

        // Más fichas que estas no hay en ninguna sala; si las hubiera, los nombres de las demás irían debajo
        private const int MaxNombresCombinados = 10;
        // Desempate (en unidades²): si nada estorba, el nombre va debajo del disco
        private const float PreferirAbajo = 1f;

        // Cuánto se monta un nombre (en unidades²) sin contar los otros nombres: lo que sale de la sala, más lo que pisa de
        // los rótulos fijos y de los discos de las otras fichas
        private float Encima(Rect r, Ficha propia, Vector2 tam)
        {
            float total = r.width * r.height - Interseccion(r, new Rect(Vector2.zero, tam));
            foreach (var p in fijosEnPlano) total += Interseccion(r, p);
            foreach (var f in rotulosOrden)
                if (f != propia) total += Interseccion(r, f.DiscoEn(tam));
            return total;
        }

        // El rótulo del arco va en la esquina del arco que menos pisa: las fichas (se dibujan encima y lo tapaban), sus
        // nombres debajo del disco (donde van casi siempre), los otros rótulos fijos y el borde de la sala. Si nada
        // estorba, queda arriba a la derecha, donde iba siempre
        private static readonly Pos[] LugaresRotuloArco = { new Pos(0.62, 0.95), new Pos(-0.62, 0.95), new Pos(0.62, -0.95), new Pos(-0.62, -0.95) };

        // La placa toma el tamaño de su texto, de un renglón («AP · TUBO ARRIBA») o de dos (los del lateral), con 6 de
        // margen a los lados y 2 arriba y abajo. Con un tamaño fijo, el lateral se cortaba en el diseño de siempre
        private void AjustarPlaca()
        {
            float maximo = Pantalla.Compacta ? 280f : 210f;
            var medida = rotuloArco.GetPreferredValues(rotuloArco.text, maximo - 12f, 1000f);
            float ancho = Mathf.Min(maximo, medida.x + 12f), alto = medida.y + 4f;
            var rt = placaArco.rectTransform;
            rt.offsetMin = new Vector2(-ancho / 2f, -alto / 2f);
            rt.offsetMax = new Vector2(ancho / 2f, alto / 2f);
        }

        private Rect AcomodarRotuloArco(Vector2 tam)
        {
            var rt = placaArco.rectTransform;
            Vector2 dMin = rt.offsetMin, dMax = rt.offsetMax;
            Rect mejor = default;
            Vector2 anclaMejor = rt.anchorMin;
            float costoMejor = float.MaxValue;
            foreach (var lugar in LugaresRotuloArco)
            {
                var ancla = AUi(lugar);
                var c = Vector2.Scale(ancla, tam);
                var r = Rect.MinMaxRect(c.x + dMin.x, c.y + dMin.y, c.x + dMax.x, c.y + dMax.y);
                float costo = r.width * r.height - Interseccion(r, new Rect(Vector2.zero, tam));
                foreach (var p in fijosEnPlano) costo += Interseccion(r, p);
                foreach (var f in rotulosOrden) costo += 2f * Interseccion(r, f.DiscoEn(tam)) + Interseccion(r, f.RotuloEn(false, tam));
                if (costo < costoMejor) { costoMejor = costo; mejor = r; anclaMejor = ancla; }
            }
            if (rt.anchorMin != anclaMejor) rt.anchorMin = rt.anchorMax = anclaMejor;
            return mejor;
        }

        // La caja de un rótulo en las coordenadas en que se acomodan los nombres: desde la esquina de abajo a la izquierda
        // del plano
        private Rect EnPlano(RectTransform r)
        {
            r.GetWorldCorners(esquinas);
            Vector2 min = plano.InverseTransformPoint(esquinas[0]), max = plano.InverseTransformPoint(esquinas[2]);
            var origen = plano.rect.min;
            return Rect.MinMaxRect(min.x - origen.x, min.y - origen.y, max.x - origen.x, max.y - origen.y);
        }

        private static float Interseccion(Rect a, Rect b)
        {
            float w = Mathf.Min(a.xMax, b.xMax) - Mathf.Max(a.xMin, b.xMin);
            float h = Mathf.Min(a.yMax, b.yMax) - Mathf.Max(a.yMin, b.yMin);
            return w > 0f && h > 0f ? w * h : 0f;
        }

        private sealed class DeArribaAAbajo : IComparer<Ficha>
        {
            public static readonly DeArribaAAbajo Comparador = new DeArribaAAbajo();
            public int Compare(Ficha a, Ficha b) => b.Rt.anchorMin.y.CompareTo(a.Rt.anchorMin.y);
        }

        public void MostrarAlcance(bool si, bool resaltado = false)
        {
            int estado = (si ? 2 : 0) + (resaltado ? 1 : 0);
            if (estado == alcanceDibujado) return;
            alcanceDibujado = estado;
            alcance.gameObject.SetActive(si);
            if (alcanceImagen == null) alcanceImagen = alcance.GetComponent<Image>();
            alcanceImagen.color = resaltado ? Ui.Verde : new Color(Ui.Verde.r, Ui.Verde.g, Ui.Verde.b, 0.35f);
        }

        // ── Mapa de dispersión ───────────────────────────────────────────────

        /// <summary>
        /// Mapa de calor de la dispersión del arco <paramref name="a"/> (<see cref="Dispersion.Tasa(ArcoEnSala, Pos, bool)"/>),
        /// relativo a <paramref name="tasaDeReferencia"/>, la tasa que se ve "caliente" (escala logarítmica: cada color es un
        /// factor 4, como un paso atrás). Si el arco y la referencia son los de la última vez, solo cambia la opacidad.
        /// </summary>
        public void PintarDispersion(ArcoEnSala a, double tasaDeReferencia, float opacidad = 0.55f)
        {
            var clave = (a.Lateral, a.TuboArriba, a.LadoTubo, a.DetectorCm, a.Colimacion, a.Pulsado, a.PacienteGrueso, tasaDeReferencia);
            if (!mapaPintado.HasValue || !mapaPintado.Value.Equals(clave))
            {
                if (puntosMapa == null)
                {
                    puntosMapa = new Pos[MapaAncho * MapaAlto];
                    for (int j = 0; j < MapaAlto; j++)
                        for (int i = 0; i < MapaAncho; i++)
                            puntosMapa[j * MapaAncho + i] = DeUi(new Vector2((i + 0.5f) / MapaAncho, (j + 0.5f) / MapaAlto));
                }
                for (int k = 0; k < puntosMapa.Length; k++)
                {
                    double r = Dispersion.Tasa(a, puntosMapa[k]) / tasaDeReferencia;
                    // 1 = caliente, 1/64 = frío
                    float t = Mathf.Clamp01((float)(Math.Log(Math.Max(r, 1e-6), 4d) + 3d) / 3f);
                    Color c = t < 0.5f ? Color.Lerp(new Color(0.05f, 0.25f, 0.45f, 0f), Ui.Ambar, t * 2f) : Color.Lerp(Ui.Ambar, Ui.Rojo, (t - 0.5f) * 2f);
                    c.a = Mathf.Clamp01(t * 1.2f);
                    pixelesMapa[k] = c;
                }
                texturaMapa.SetPixels32(pixelesMapa);
                texturaMapa.Apply(false);
                mapaPintado = clave;
            }
            mapa.color = new Color(1, 1, 1, opacidad);
        }

        // ── Fichas ───────────────────────────────────────────────────────────

        /// <summary>
        /// Deja creadas <paramref name="cuantas"/> fichas ocultas, una por cuadro, para que el primer caso no cree todas las
        /// suyas en el cuadro en que empieza. Se llama al construir el juego, mientras el estudiante lee la misión.
        /// </summary>
        public void PrepararFichas(int cuantas) => fichasPedidas = Mathf.Max(fichasPedidas, cuantas);

        private Ficha NuevaFicha(string id, string iniciales, string nombre, Color color, bool arrastrable)
        {
            fichasCreadas++;
            return Ficha.Crear(this, capaFichas, id, iniciales, nombre, color, arrastrable);
        }

        public Ficha AgregarFicha(string id, string iniciales, string nombre, Pos posicion, Color color, bool arrastrable)
        {
            Ficha f;
            if (fichasLibres.Count > 0)
            {
                f = fichasLibres.Pop();
                f.Reutilizar(id, iniciales, nombre, color, arrastrable);
            }
            else f = NuevaFicha(id, iniciales, nombre, color, arrastrable);
            f.Mover(posicion);
            fichas[id] = f;
            return f;
        }

        public Ficha FichaDe(string id) => fichas.TryGetValue(id, out var f) ? f : null;

        public IEnumerable<Ficha> Fichas => fichas.Values;

        /// <summary>Oculta las fichas del caso y las guarda para el siguiente (<see cref="AgregarFicha"/>).</summary>
        public void QuitarFichas()
        {
            foreach (var f in fichas.Values)
            {
                f.gameObject.SetActive(false);
                fichasLibres.Push(f);
            }
            fichas.Clear();
        }

        // ── Nube de dispersión ───────────────────────────────────────────────

        private class Particula
        {
            public RectTransform rt;
            public Image img;
            public Vector2 posM, velM;
            public float vida, total;
        }

        /// <summary>
        /// Nube de partículas al disparar: salen del paciente, más hacia el lado del tubo en lateral. La
        /// cantidad sigue a <paramref name="intensidad"/> (0–1).
        /// </summary>
        public void EmitirDispersion(ArcoEnSala a, float intensidad)
        {
            if (CArmSimulator.Web.WebLaunchContext.ReducedMotion) return; // el mapa de dispersión ya lo muestra
            int n = ParticulasDeTanda(intensidad);
            Color color = !a.Lateral && a.TuboArriba ? Ui.Rojo : Ui.Ambar;
            var escala = EscalaParticulas();
            for (int i = 0; i < n; i++)
            {
                float ang = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
                var dir = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
                if (a.Lateral && UnityEngine.Random.value < 0.6f) dir.y = Mathf.Abs(dir.y) * (a.LadoTubo >= 0 ? 1f : -1f);
                float vel = UnityEngine.Random.Range(1.2f, 2.6f);
                var p = particulasLibres.Count > 0 ? particulasLibres.Pop() : CrearParticula();
                p.posM = dir * 0.2f;
                p.velM = dir * vel;
                p.vida = 0f;
                p.total = UnityEngine.Random.Range(0.7f, 1.3f);
                p.img.color = color; // rehace la malla solo si el color cambia
                p.img.canvasRenderer.SetAlpha(1f);
                Ubicar(p, escala); // una reutilizada no debe verse un cuadro donde quedó la vez anterior
                // Antes de que el lienzo reconstruya los gráficos al final del cuadro: Graphic.Rebuild salta los ocultos
                p.img.canvasRenderer.cull = false;
                particulas.Add(p);
            }
        }

        /// <summary>Cuántas partículas salen en una tanda con esa intensidad (0–1).</summary>
        public static int ParticulasDeTanda(float intensidad) =>
            Mathf.RoundToInt(Mathf.Lerp(18f, MaxParticulasPorTanda, Mathf.Clamp01(intensidad)));

        /// <summary>
        /// Deja creadas <paramref name="cuantas"/> partículas antes del primer disparo, unas pocas en cada cuadro. Si un
        /// disparo pide más de las que hay, las que faltan se crean en ese momento.
        /// </summary>
        public void PrepararParticulas(int cuantas)
        {
            if (CArmSimulator.Web.WebLaunchContext.ReducedMotion) return; // sin nube de partículas
            particulasPedidas = Mathf.Max(particulasPedidas, cuantas);
        }

        // Una partícula se oculta con CanvasRenderer.cull y no apagando la Image: apagarla y prenderla en cada tanda
        // marcaba el diseño y la malla para reconstruir
        private Particula CrearParticula()
        {
            var go = new GameObject("Particula", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            go.transform.SetParent(capaParticulas, false);
            var img = go.GetComponent<Image>();
            img.sprite = Circulo;
            img.raycastTarget = false;
            img.canvasRenderer.cull = true;
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f); // fijas en el centro de la capa (Ubicar)
            rt.sizeDelta = new Vector2(7f, 7f);
            particulasCreadas++;
            return new Particula { rt = rt, img = img };
        }

        // Unidades de la capa por metro del plano. Las partículas se mueven por su posición, con las anclas fijas: mover
        // las anclas rehacía la malla de cada partícula en cada cuadro, y la posición solo la vuelve a ubicar en el lienzo
        private Vector2 EscalaParticulas()
        {
            var r = capaParticulas.rect;
            return new Vector2(r.width / AnchoM, r.height / AltoM);
        }

        private static void Ubicar(Particula p, Vector2 escala) => p.rt.anchoredPosition = Vector2.Scale(p.posM, escala);

        private void Update()
        {
            if (fichasCreadas < fichasPedidas)
            {
                var libre = NuevaFicha("libre", "", "", Color.white, false);
                libre.gameObject.SetActive(false);
                fichasLibres.Push(libre);
            }
            for (int k = 0; k < ParticulasPorCuadro && particulasCreadas < particulasPedidas; k++)
                particulasLibres.Push(CrearParticula());
            if (particulas.Count == 0) return;
            var escala = EscalaParticulas();
            for (int i = particulas.Count - 1; i >= 0; i--)
            {
                var p = particulas[i];
                p.vida += Time.unscaledDeltaTime;
                if (p.vida >= p.total)
                {
                    // Se oculta y queda para el próximo disparo; la última ocupa su lugar (el orden no importa y
                    // ya se recorrió en este cuadro)
                    p.img.canvasRenderer.cull = true;
                    particulasLibres.Push(p);
                    int ultima = particulas.Count - 1;
                    particulas[i] = particulas[ultima];
                    particulas.RemoveAt(ultima);
                    continue;
                }
                p.posM += p.velM * Time.unscaledDeltaTime;
                Ubicar(p, escala);
                // Con el alfa del CanvasRenderer: cambiar Image.color rehacía la malla de cada partícula en cada cuadro
                p.img.canvasRenderer.SetAlpha(1f - p.vida / p.total);
            }
        }

        private void OnDestroy()
        {
            if (texturaMapa != null) Destroy(texturaMapa);
        }

        // ── Sprites procedurales ─────────────────────────────────────────────

        public static Sprite Circulo => circulo != null ? circulo : (circulo = CrearCirculo(64, 0f));
        private static Sprite Anillo32 => anillo != null ? anillo : (anillo = CrearCirculo(256, 0.985f));

        /// <summary>Círculo lleno (<paramref name="hueco"/> = 0) o anillo (hueco = radio interior relativo).</summary>
        private static Sprite CrearCirculo(int tam, float hueco)
        {
            var t = new Texture2D(tam, tam, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[tam * tam];
            float r = tam / 2f, borde = 1.5f;
            for (int y = 0; y < tam; y++)
                for (int x = 0; x < tam; x++)
                {
                    float d = Mathf.Sqrt((x + 0.5f - r) * (x + 0.5f - r) + (y + 0.5f - r) * (y + 0.5f - r));
                    float a = Mathf.Clamp01(r - d);
                    if (hueco > 0f) a = Mathf.Min(a, Mathf.Clamp01((d - r * hueco + borde) / borde));
                    px[y * tam + x] = new Color32(255, 255, 255, (byte)(a * 255f));
                }
            t.SetPixels32(px);
            t.Apply(false);
            return Sprite.Create(t, new Rect(0, 0, tam, tam), new Vector2(0.5f, 0.5f), 100f);
        }
    }

    /// <summary>
    /// Ficha de una persona en la sala: un círculo con sus iniciales, su nombre y su protección escrita (no
    /// solo de color). Se toca (Sala Segura) o se arrastra (Centinela, Zona Segura).
    /// </summary>
    public class Ficha : MonoBehaviour, IPointerClickHandler, IBeginDragHandler, IDragHandler, IEndDragHandler, IReparteToques
    {
        public const float Diametro = 56f;

        public string Id { get; private set; }
        public Pos Posicion { get; private set; }
        public bool Arrastrable;

        public event Action<Ficha> AlTocar;
        public event Action<Ficha, Pos> AlMover;

        /// <summary>Pruebas automatizadas (PuenteDePruebas): arrastrar la ficha hasta <paramref name="p"/> y soltarla.</summary>
        public void SimularArrastre(Pos p)
        {
            Mover(p);
            AlMover?.Invoke(this, p);
            AlSoltar?.Invoke(this, Posicion);
        }
        public event Action<Ficha, Pos> AlSoltar;

        private SalaVista sala;
        private RectTransform rt;
        private Image disco;
        private Outline contorno;
        private TMP_Text etiqueta, iniciales;
        private Color colorBase;
        private bool arrastrando;
        private float golpe;
        private AreaDeToque area; // solo en el teléfono
        private bool rotuloArriba;
        // El nombre va en una caja de este ancho y alto, a 2 unidades del disco. En el teléfono, de 24 pt y con lugar para
        // sus dos renglones («Circulante» y «SIN DELANTAL»): en 220×42 y a 20 pt, se achicaban a unos 17 pt (7 px)
        private static float AnchoRotulo => Pantalla.Compacta ? 240f : 160f;
        private static float AltoRotulo => Pantalla.Compacta ? 58f : 38f;

        internal RectTransform Rt => rt;
        internal AreaDeToque Area => area;
        /// <summary>Recibe algo al tocarla: se arrastra o alguien escucha su toque.</summary>
        internal bool Recibe => Arrastrable || AlTocar != null;

        public static Ficha Crear(SalaVista sala, RectTransform capa, string id, string iniciales, string nombre, Color color, bool arrastrable)
        {
            var go = new GameObject("Ficha_" + id, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            go.transform.SetParent(capa, false);
            var f = go.AddComponent<Ficha>();
            f.Id = id;
            f.sala = sala;
            f.Arrastrable = arrastrable;
            f.rt = (RectTransform)go.transform;
            f.rt.sizeDelta = new Vector2(Diametro, Diametro);
            f.disco = go.GetComponent<Image>();
            f.disco.sprite = SalaVista.Circulo;
            f.disco.color = color;
            f.disco.raycastTarget = true;
            // En el teléfono (Kit/Pantalla.cs) se toca en 44 px o más, aunque el disco se vea del mismo tamaño. Donde el área
            // se monta sobre la de otra ficha o la del arco, el toque va al más cercano (SalaVista.EsDeLaFicha)
            if (Pantalla.Compacta)
            {
                f.area = AreaDeToque.Crear(go.transform, new Vector2(Pantalla.Tactil, Pantalla.Tactil));
                f.area.Acepta = f.EsMioElToque;
            }
            f.colorBase = color;
            f.contorno = go.AddComponent<Outline>();
            f.contorno.effectDistance = new Vector2(3f, -3f);
            f.contorno.effectColor = new Color(0, 0, 0, 0);
            f.iniciales = Ui.Texto("Iniciales", go.transform, iniciales, Pantalla.Letra(20, 24), Color.black, TextAlignmentOptions.Center,
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, negrita: true);
            // En un renglón: «POSTE» y «ENTRE» (Estación Cadera) se partían en dos dentro del disco
            f.iniciales.textWrappingMode = TextWrappingModes.NoWrap;
            f.etiqueta = Ui.Texto("Nombre", go.transform, nombre, Pantalla.Letra(15, 24), Ui.Claro, TextAlignmentOptions.Top,
                new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(-AnchoRotulo / 2f, -2f - AltoRotulo), new Vector2(AnchoRotulo / 2f, -2f), negrita: true);
            f.etiqueta.textWrappingMode = TextWrappingModes.NoWrap;
            SalaVista.ConBorde(f.etiqueta);
            return f;
        }

        /// <summary>
        /// Vuelve a usar una ficha oculta para otra persona (<see cref="SalaVista.QuitarFichas"/>): sin los suscriptores del
        /// caso anterior, sin resaltado ni destello, con su texto y su color.
        /// </summary>
        public void Reutilizar(string id, string textoIniciales, string nombre, Color color, bool arrastrable)
        {
            AlTocar = null;
            AlMover = null;
            AlSoltar = null;
            Id = id;
            gameObject.name = "Ficha_" + id;
            Arrastrable = arrastrable;
            arrastrando = false;
            golpe = 0f;
            colorBase = color;
            disco.color = color;
            contorno.effectColor = new Color(0, 0, 0, 0);
            iniciales.text = textoIniciales;
            etiqueta.text = nombre;
            etiqueta.color = Ui.Claro;
            transform.SetAsLastSibling(); // encima de las anteriores, como una ficha nueva
            gameObject.SetActive(true);
            sala.RotulosCambiaron();
        }

        public void Mover(Pos p)
        {
            Posicion = p;
            var a = SalaVista.AUi(p);
            rt.anchorMin = rt.anchorMax = a;
            rt.anchoredPosition = Vector2.zero;
            sala.RotulosCambiaron();
        }

        /// <summary>Texto bajo la ficha (nombre y protección) y color del contorno (resaltado o no).</summary>
        public void Rotular(string texto, Color colorTexto)
        {
            if (etiqueta.text != texto) sala.RotulosCambiaron();
            etiqueta.text = texto;
            etiqueta.color = colorTexto;
        }

        // ── Nombre debajo o arriba (SalaVista.AcomodarRotulos) ───────────────

        /// <summary>El disco, en unidades del plano desde su esquina de abajo a la izquierda (<paramref name="tam"/>: su tamaño).</summary>
        internal Rect DiscoEn(Vector2 tam)
        {
            var c = Vector2.Scale(rt.anchorMin, tam);
            return new Rect(c.x - Diametro / 2f, c.y - Diametro / 2f, Diametro, Diametro);
        }

        /// <summary>El nombre, debajo o arriba del disco, en unidades del plano; tan ancho como su texto.</summary>
        internal Rect RotuloEn(bool arriba, Vector2 tam)
        {
            float ancho = Mathf.Min(AnchoRotulo, etiqueta.preferredWidth), alto = AltoRotulo;
            var centro = Vector2.Scale(rt.anchorMin, tam);
            float abajo = arriba ? centro.y + Diametro / 2f + 2f : centro.y - Diametro / 2f - 2f - alto;
            return new Rect(centro.x - ancho / 2f, abajo, ancho, alto);
        }

        internal void PonerRotulo(bool arriba)
        {
            if (arriba == rotuloArriba) return;
            rotuloArriba = arriba;
            float medio = AnchoRotulo / 2f, alto = AltoRotulo;
            if (arriba) Ui.Anclar(etiqueta.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(-medio, 2f), new Vector2(medio, 2f + alto));
            else Ui.Anclar(etiqueta.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(-medio, -2f - alto), new Vector2(medio, -2f));
            etiqueta.alignment = arriba ? TextAlignmentOptions.Bottom : TextAlignmentOptions.Top;
        }

        // ── Reparto de toques (SalaVista.EsDeLaFicha) ────────────────────────

        private bool EsMioElToque(Vector2 sp, Camera cam) => sala.EsDeLaFicha(this, sp, cam);

        /// <summary>Con otra ficha o con la zona del arco de su sala, en el teléfono.</summary>
        public bool ReparteCon(GameObject otro) => area != null && (otro.GetComponent<Ficha>() != null || sala.EsZonaDelArco(otro));

        public void Resaltar(bool si, Color color = default)
        {
            contorno.effectColor = si ? (color == default ? Ui.Cian : color) : new Color(0, 0, 0, 0);
        }

        /// <summary>Lo alcanzó la dispersión: destello rojo.</summary>
        public void Golpe() => golpe = 0.6f;

        private void Update()
        {
            if (golpe <= 0f) return;
            golpe -= Time.unscaledDeltaTime;
            bool parpadeo = !CArmSimulator.Web.WebLaunchContext.ReducedMotion;
            disco.color = golpe > 0f && (!parpadeo || Mathf.Repeat(golpe, 0.2f) > 0.1f) ? Ui.Rojo : colorBase;
        }

        public void OnPointerClick(PointerEventData e)
        {
            if (arrastrando) return;
            AlTocar?.Invoke(this);
        }

        public void OnBeginDrag(PointerEventData e)
        {
            if (!Arrastrable) return;
            arrastrando = true;
            transform.SetAsLastSibling();
        }

        public void OnDrag(PointerEventData e)
        {
            if (!Arrastrable || !arrastrando) return;
            var p = sala.DePantalla(e.position, e.pressEventCamera);
            Mover(p);
            AlMover?.Invoke(this, p);
        }

        public void OnEndDrag(PointerEventData e)
        {
            if (!arrastrando) return;
            arrastrando = false;
            AlSoltar?.Invoke(this, Posicion);
        }
    }
}
