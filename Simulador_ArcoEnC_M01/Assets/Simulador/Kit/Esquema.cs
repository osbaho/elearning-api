using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ArcoC.Simulador.Kit
{
    /// <summary>
    /// Dibujo esquemático hecho con piezas de uGUI: cajas, círculos y rótulos sobre un lienzo de tamaño fijo
    /// (<see cref="Ancho"/>×<see cref="Alto"/> unidades, origen abajo a la izquierda) que se escala entero para caber en
    /// su recuadro sin deformarse, como el viewBox de un SVG. Lo usan las vistas de la etapa F7: la silueta del operador,
    /// el arco con sus frenos, el choque del codo y el mini arco visto desde arriba (docs/rediseno_minijuegos.md, 11.2).
    ///
    /// Las piezas que se mueven juntas van en un <see cref="Grupo"/>, que gira sobre su pivote. <see cref="Animar"/>
    /// respeta el movimiento reducido: salta al estado final.
    /// </summary>
    public class Esquema : MonoBehaviour
    {
        public float Ancho { get; private set; }
        public float Alto { get; private set; }
        public RectTransform Lienzo { get; private set; }

        private RectTransform marco;

        public static Esquema Crear(Transform padre, string nombre, Vector2 aMin, Vector2 aMax, float ancho, float alto, Color? fondo = null)
        {
            var rt = fondo.HasValue
                ? (RectTransform)Ui.Caja(nombre, padre, fondo.Value, aMin, aMax).transform
                : Ui.Rect(nombre, padre, aMin, aMax);
            var e = rt.gameObject.AddComponent<Esquema>();
            e.marco = rt;
            e.Ancho = ancho;
            e.Alto = alto;
            e.Lienzo = Ui.Rect("Lienzo", rt, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
            e.Lienzo.sizeDelta = new Vector2(ancho, alto);
            e.Ajustar();
            return e;
        }

        private void OnRectTransformDimensionsChange() => Ajustar();

        private void Ajustar()
        {
            if (marco == null || Lienzo == null) return;
            var r = marco.rect;
            if (r.width <= 0f || r.height <= 0f) return;
            float k = Mathf.Min(r.width / Ancho, r.height / Alto);
            Lienzo.localScale = new Vector3(k, k, 1f);
        }

        /// <summary>Grupo de piezas que se mueven o giran juntas; <paramref name="pivote"/> en unidades del lienzo.</summary>
        public RectTransform Grupo(string nombre, Vector2 pivote, Transform padre = null)
        {
            var go = new GameObject(nombre, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(padre != null ? padre : Lienzo, false);
            rt.anchorMin = rt.anchorMax = Vector2.zero;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = Vector2.zero;
            rt.anchoredPosition = EnPadre(pivote, padre);
            return rt;
        }

        /// <summary>Caja de <paramref name="tam"/> centrada en <paramref name="centro"/> (unidades del lienzo), girada en grados.</summary>
        public Image Caja(string nombre, Vector2 centro, Vector2 tam, Color color, float grados = 0f, Transform padre = null)
        {
            var go = new GameObject(nombre, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            var rt = (RectTransform)go.transform;
            rt.SetParent(padre != null ? padre : Lienzo, false);
            rt.anchorMin = rt.anchorMax = Vector2.zero;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = tam;
            rt.anchoredPosition = EnPadre(centro, padre);
            rt.localEulerAngles = new Vector3(0f, 0f, grados);
            var img = go.GetComponent<Image>();
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        /// <summary>Segmento de <paramref name="desde"/> a <paramref name="hasta"/> con su grosor.</summary>
        public Image Linea(string nombre, Vector2 desde, Vector2 hasta, float grosor, Color color, Transform padre = null)
        {
            var d = hasta - desde;
            return Caja(nombre, (desde + hasta) * 0.5f, new Vector2(d.magnitude, grosor), color, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg, padre);
        }

        public Image Circulo(string nombre, Vector2 centro, float diametro, Color color, Transform padre = null)
        {
            var img = Caja(nombre, centro, new Vector2(diametro, diametro), color, 0f, padre);
            img.sprite = SalaVista.Circulo;
            return img;
        }

        public TMP_Text Rotulo(string nombre, string texto, Vector2 centro, Vector2 tam, int tamano, Color color,
            TextAlignmentOptions alineacion = TextAlignmentOptions.Center, bool negrita = false, Transform padre = null)
        {
            var t = Ui.Texto(nombre, padre != null ? padre : Lienzo, texto, tamano, color, alineacion, Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero, negrita);
            var rt = (RectTransform)t.transform;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = tam;
            rt.anchoredPosition = EnPadre(centro, padre);
            return t;
        }

        /// <summary>
        /// Pasa de 0 a 1 en <paramref name="segundos"/> (suavizado) llamando a <paramref name="paso"/> en cada cuadro, y al final
        /// a <paramref name="alTerminar"/>. Con el movimiento reducido salta a 1 en el acto.
        /// </summary>
        public Coroutine Animar(float segundos, Action<float> paso, Action alTerminar = null)
        {
            if (CArmSimulator.Web.WebLaunchContext.ReducedMotion || segundos <= 0f || !isActiveAndEnabled)
            {
                paso?.Invoke(1f);
                alTerminar?.Invoke();
                return null;
            }
            return StartCoroutine(Correr(segundos, paso, alTerminar));
        }

        private static IEnumerator Correr(float segundos, Action<float> paso, Action alTerminar)
        {
            float t0 = Time.unscaledTime;
            while (true)
            {
                float t = Mathf.Clamp01((Time.unscaledTime - t0) / segundos);
                paso?.Invoke(t * t * (3f - 2f * t));
                if (t >= 1f) break;
                yield return null;
            }
            alTerminar?.Invoke();
        }

        /// <summary>Temblor corto de <paramref name="rt"/> (un choque). Con el movimiento reducido no tiembla.</summary>
        public Coroutine Temblar(RectTransform rt, float segundos = 0.35f, float amplitud = 8f)
        {
            if (CArmSimulator.Web.WebLaunchContext.ReducedMotion || !isActiveAndEnabled) return null;
            var origen = rt.anchoredPosition;
            return StartCoroutine(Correr(segundos, t =>
            {
                float a = amplitud * (1f - t);
                rt.anchoredPosition = origen + new Vector2(Mathf.Sin(t * 60f) * a, Mathf.Cos(t * 47f) * a * 0.5f);
            }, () => rt.anchoredPosition = origen));
        }

        // Las piezas dentro de un grupo se ubican respecto del pivote del grupo, no del lienzo
        private Vector2 EnPadre(Vector2 p, Transform padre)
        {
            if (padre == null || padre == Lienzo) return p;
            var g = (RectTransform)padre;
            return p - Origen(g);
        }

        private Vector2 Origen(RectTransform g)
        {
            var o = g.anchoredPosition;
            var t = g.parent as RectTransform;
            while (t != null && t != Lienzo)
            {
                o += t.anchoredPosition;
                t = t.parent as RectTransform;
            }
            return o;
        }
    }
}
