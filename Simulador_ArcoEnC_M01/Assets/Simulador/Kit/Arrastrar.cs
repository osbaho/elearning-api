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
            Ui.Texto("Rotulo", img.transform, rotulo, 15, Ui.TextoTenue, TextAlignmentOptions.Top,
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
        private Vector2 aMinBandeja, aMaxBandeja;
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
            Ui.Texto("Rotulo", img.transform, rotulo, 16, Ui.Claro, TextAlignmentOptions.Center,
                Vector2.zero, Vector2.one, new Vector2(6f, 2f), new Vector2(-6f, -2f), negrita: true);
            return p;
        }

        /// <summary>Devuelve la pieza a la bandeja (al empezar un caso).</summary>
        public void VolverABandeja(Transform bandeja)
        {
            ZonaActual = null;
            rt.SetParent(bandeja, false);
            Ui.Anclar(rt, aMinBandeja, aMaxBandeja);
        }

        public void OnBeginDrag(PointerEventData e)
        {
            if (!Habilitada) return;
            rt.SetParent(capa, true);
            rt.SetAsLastSibling();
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
                float y0 = 0.05f + 0.22f * indiceEnZona;
                Ui.Anclar(rt, new Vector2(0.06f, y0), new Vector2(0.94f, Mathf.Min(0.95f, y0 + 0.2f)));
            }
            else
            {
                rt.SetParent(transformBandeja != null ? transformBandeja : capa, false);
                Ui.Anclar(rt, aMinBandeja, aMaxBandeja);
            }
            AlSoltar?.Invoke(this, ZonaActual);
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
