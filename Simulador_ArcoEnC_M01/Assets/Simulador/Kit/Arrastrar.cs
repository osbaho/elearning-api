using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ArcoC.Simulador.Kit
{
    /// <summary>
    /// Zona donde se puede soltar una pieza (una parte del cuerpo, un lado del paciente). Tiene nombre visible
    /// y no juzga: el juego decide si lo que cayó ahí está bien.
    /// </summary>
    public class ZonaDeSoltar : MonoBehaviour
    {
        public string Id { get; private set; }
        public RectTransform Rect { get; private set; }
        private Image fondo;
        private Color colorBase;

        public static ZonaDeSoltar Crear(Transform padre, string id, string rotulo, Color color, Vector2 aMin, Vector2 aMax)
        {
            var img = Ui.Caja("Zona_" + id, padre, color, aMin, aMax);
            var z = img.gameObject.AddComponent<ZonaDeSoltar>();
            z.Id = id;
            z.Rect = img.rectTransform;
            z.fondo = img;
            z.colorBase = color;
            var borde = img.gameObject.AddComponent<Outline>();
            borde.effectColor = new Color(Ui.Cian.r, Ui.Cian.g, Ui.Cian.b, 0.45f);
            borde.effectDistance = new Vector2(1.5f, -1.5f);
            Ui.Texto("Rotulo", img.transform, rotulo, Pantalla.Letra(15, 20), Ui.TextoTenue, TextAlignmentOptions.Top,
                Vector2.zero, Vector2.one, new Vector2(4f, 4f), new Vector2(-4f, -4f), negrita: true);
            return z;
        }

        public bool Contiene(Vector2 pantalla, Camera cam) => RectTransformUtility.RectangleContainsScreenPoint(Rect, pantalla, cam);

        public void Iluminar(bool si) => fondo.color = si ? Color.Lerp(colorBase, Ui.Cian, 0.35f) : colorBase;
    }

    /// <summary>
    /// Pieza que se arrastra y se suelta sobre una <see cref="ZonaDeSoltar"/> (kit, F6). Si cae fuera de toda
    /// zona vuelve a su bandeja. El rótulo nombra el objeto ("Collar tiroideo"), nunca dónde va.
    /// </summary>
    public class PiezaArrastrable : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        public string Id { get; private set; }
        /// <summary>Zona donde quedó (null = en la bandeja).</summary>
        public string ZonaActual { get; private set; }
        public bool Habilitada = true;

        /// <summary>(pieza, zona o null si volvió a la bandeja)</summary>
        public event Action<PiezaArrastrable, string> AlSoltar;

        private RectTransform rt, capa;
        private Vector2 aMinBandeja, aMaxBandeja, oMinBandeja, oMaxBandeja;
        private List<ZonaDeSoltar> zonas;
        private ZonaDeSoltar sobre;
        private int indiceEnZona;

        public static PiezaArrastrable Crear(Transform bandeja, RectTransform capaArrastre, List<ZonaDeSoltar> zonas, string id, string rotulo,
            Vector2 aMin, Vector2 aMax)
        {
            var img = Ui.Caja("Pieza_" + id, bandeja, Ui.Boton, aMin, aMax, recibeToques: true);
            var p = img.gameObject.AddComponent<PiezaArrastrable>();
            p.Id = id;
            p.rt = img.rectTransform;
            p.capa = capaArrastre;
            p.zonas = zonas;
            p.aMinBandeja = aMin;
            p.aMaxBandeja = aMax;
            var borde = img.gameObject.AddComponent<Outline>();
            borde.effectColor = Ui.Cian;
            borde.effectDistance = new Vector2(2f, -2f);
            Ui.Texto("Rotulo", img.transform, rotulo, Pantalla.Letra(16, 24), Ui.Claro, TextAlignmentOptions.Center,
                Vector2.zero, Vector2.one, new Vector2(6f, 2f), new Vector2(-6f, -2f), negrita: true);
            return p;
        }

        /// <summary>
        /// Teléfono (Kit/Pantalla.cs): la pieza en un renglón de alto fijo de la bandeja, a <paramref name="arriba"/>
        /// unidades de su borde superior y entre las fracciones <paramref name="x0"/> y <paramref name="x1"/> de su ancho.
        /// Mide lo mismo en cualquier teléfono, aunque cambie el alto de la bandeja.
        /// </summary>
        public static PiezaArrastrable Crear(Transform bandeja, RectTransform capaArrastre, List<ZonaDeSoltar> zonas, string id, string rotulo,
            float x0, float x1, float arriba, float alto)
        {
            var p = Crear(bandeja, capaArrastre, zonas, id, rotulo, new Vector2(x0, 1f), new Vector2(x1, 1f));
            p.oMinBandeja = new Vector2(0f, -arriba - alto);
            p.oMaxBandeja = new Vector2(0f, -arriba);
            Ui.Anclar(p.rt, p.aMinBandeja, p.aMaxBandeja, p.oMinBandeja, p.oMaxBandeja);
            return p;
        }

        /// <summary>Devuelve la pieza a la bandeja (al empezar un caso).</summary>
        public void VolverABandeja(Transform bandeja)
        {
            ZonaActual = null;
            rt.SetParent(bandeja, false);
            Ui.Anclar(rt, aMinBandeja, aMaxBandeja, oMinBandeja, oMaxBandeja);
        }

        public void OnBeginDrag(PointerEventData e)
        {
            if (!Habilitada) return;
            var antes = rt.parent;
            rt.SetParent(capa, true);
            rt.SetAsLastSibling();
            // En el teléfono, las que quedan en la zona se vuelven a apilar: si no, quedaba el hueco de esta y las demás
            // seguían del alto que tenían con ella
            if (Pantalla.Compacta && antes != null && antes.GetComponent<ZonaDeSoltar>() != null) Apilar((RectTransform)antes);
        }

        public void OnDrag(PointerEventData e)
        {
            if (!Habilitada) return;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(capa, e.position, e.pressEventCamera, out var local);
            var r = capa.rect;
            var n = new Vector2((local.x - r.xMin) / r.width, (local.y - r.yMin) / r.height);
            var tam = rt.rect.size;
            rt.anchorMin = rt.anchorMax = n;
            rt.sizeDelta = tam;
            rt.anchoredPosition = Vector2.zero;
            var nueva = Buscar(e.position, e.pressEventCamera);
            if (nueva != sobre)
            {
                sobre?.Iluminar(false);
                sobre = nueva;
                sobre?.Iluminar(true);
            }
        }

        public void OnEndDrag(PointerEventData e)
        {
            if (!Habilitada) return;
            sobre?.Iluminar(false);
            sobre = null;
            var z = Buscar(e.position, e.pressEventCamera);
            ZonaActual = z?.Id;
            if (z != null)
            {
                // Se apila dentro de la zona, en la parte baja (el rótulo de la zona queda arriba)
                rt.SetParent(z.Rect, false);
                indiceEnZona = 0;
                foreach (Transform h in z.Rect) if (h != rt && h.GetComponent<PiezaArrastrable>() != null) indiceEnZona++;
                if (Pantalla.Compacta) Apilar(z.Rect);
                else
                {
                    float y0 = 0.05f + 0.22f * indiceEnZona;
                    Ui.Anclar(rt, new Vector2(0.06f, y0), new Vector2(0.94f, Mathf.Min(0.95f, y0 + 0.2f)));
                }
            }
            else
            {
                rt.SetParent(transformBandeja != null ? transformBandeja : capa, false);
                Ui.Anclar(rt, aMinBandeja, aMaxBandeja, oMinBandeja, oMaxBandeja);
            }
            AlSoltar?.Invoke(this, ZonaActual);
        }

        /// <summary>
        /// Teléfono: las piezas de una zona, de abajo arriba, de 120 de alto (44 px o más) si caben; si no, más bajas, hasta
        /// la mitad, para que quepan todas, y si ni así caben, las últimas se apilan arriba, dentro de la zona. Un quinto
        /// de la zona, como en el diseño normal, quedaba de unos 10 px y no se podía volver a tomar.
        /// </summary>
        private static void Apilar(RectTransform zona)
        {
            int n = 0;
            foreach (Transform h in zona) if (h.GetComponent<PiezaArrastrable>() != null) n++;
            float alto = Mathf.Clamp((zona.rect.height - 10f - 4f * (n - 1)) / n, Pantalla.Tactil / 2f, Pantalla.Tactil);
            int k = 0;
            foreach (Transform h in zona)
            {
                if (h.GetComponent<PiezaArrastrable>() == null) continue;
                float abajo = Mathf.Min(6f + (alto + 4f) * k++, Mathf.Max(6f, zona.rect.height - alto - 4f));
                Ui.Anclar((RectTransform)h, new Vector2(0.06f, 0f), new Vector2(0.94f, 0f), new Vector2(0f, abajo), new Vector2(0f, abajo + alto));
            }
        }

        private Transform transformBandeja;
        /// <summary>La bandeja a la que vuelve si se suelta fuera de las zonas.</summary>
        public void FijarBandeja(Transform t) => transformBandeja = t;

        private ZonaDeSoltar Buscar(Vector2 pantalla, Camera cam)
        {
            foreach (var z in zonas) if (z != null && z.isActiveAndEnabled && z.Contiene(pantalla, cam)) return z;
            return null;
        }
    }

    /// <summary>
    /// Botón que se mantiene presionado durante un tiempo para completar un gesto (frotar el collar, sostener
    /// el giro de cabeza). Muestra el avance; soltar antes deja el gesto incompleto.
    /// </summary>
    public class BotonSostenido : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        public float SegundosNecesarios = 2f;
        public bool Presionado { get; private set; }
        public bool Completo { get; private set; }
        public bool Habilitado = true;

        public event Action AlCompletar;
        public event Action AlEmpezar;
        public event Action AlSoltar;

        private float avance;
        private RectTransform barra;
        private TMP_Text texto;
        private string rotulo;

        public static BotonSostenido Crear(Transform padre, string rotulo, float segundos, Vector2 aMin, Vector2 aMax, int tamano = 18)
        {
            var img = Ui.Caja("Sostener_" + rotulo, padre, Ui.Boton, aMin, aMax, recibeToques: true);
            var b = img.gameObject.AddComponent<BotonSostenido>();
            b.SegundosNecesarios = segundos;
            b.rotulo = rotulo;
            var relleno = Ui.Caja("Avance", img.transform, new Color(Ui.Cian.r, Ui.Cian.g, Ui.Cian.b, 0.35f), Vector2.zero, new Vector2(0f, 1f));
            Ui.LienzoPropio(relleno); // avanza en cada cuadro mientras se sostiene; el botón queda en el lienzo principal
            b.barra = relleno.rectTransform;
            var borde = img.gameObject.AddComponent<Outline>();
            borde.effectColor = Ui.Cian;
            borde.effectDistance = new Vector2(2f, -2f);
            b.texto = Ui.Texto("Rotulo", img.transform, rotulo, tamano, Ui.Claro, TextAlignmentOptions.Center,
                Vector2.zero, Vector2.one, new Vector2(8f, 2f), new Vector2(-8f, -2f), negrita: true);
            return b;
        }

        public void Reiniciar()
        {
            avance = 0f;
            Completo = false;
            Presionado = false;
            Pintar();
        }

        public void Rotular(string t) { rotulo = t; Pintar(); }

        public void OnPointerDown(PointerEventData e)
        {
            if (!Habilitado) return;
            Presionado = true;
            AlEmpezar?.Invoke();
        }

        public void OnPointerUp(PointerEventData e) => Soltar();
        public void OnPointerExit(PointerEventData e) { if (Presionado) Soltar(); }

        private void Soltar()
        {
            if (!Presionado) return;
            Presionado = false;
            if (!Completo) avance = 0f;
            Pintar();
            AlSoltar?.Invoke();
        }

        private void Update()
        {
            if (!Presionado || Completo) return;
            avance += Time.deltaTime;
            if (avance >= SegundosNecesarios)
            {
                avance = SegundosNecesarios;
                Completo = true;
                AlCompletar?.Invoke();
            }
            Pintar();
        }

        private void Pintar()
        {
            float f = SegundosNecesarios > 0 ? Mathf.Clamp01(avance / SegundosNecesarios) : 1f;
            barra.anchorMax = new Vector2(f, 1f);
            texto.text = rotulo;
        }
    }
}
