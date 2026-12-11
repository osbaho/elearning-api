using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ArcoC.Simulador.Kit
{
    /// <summary>
    /// Monitor fluoroscópico (kit K1). Muestra la imagen que calcula Logica.ImagenFluoroscopica, una vez por
    /// disparo, y la deja retenida (LIH, última imagen retenida) hasta el siguiente.
    ///
    /// - <see cref="Exponer"/>: carga la imagen del disparo; mientras dura el haz se "revela" (sube su brillo).
    /// - Marco de colimación: líneas tenues que muestran el campo que dejará el colimador. Es lo que se ve en
    ///   la consola real (la luz del colimador); no es una meta.
    /// </summary>
    public class MonitorFluoroscopico : MonoBehaviour
    {
        public const int Resolucion = 256;

        private Texture2D textura;
        private Color32[] pixeles;
        private RawImage imagen;
        private TMP_Text rotulo;
        private RectTransform marco;
        private RectTransform cuadroRect;
        private float revelado;

        /// <summary>Se tocó el monitor; entrega coordenadas normalizadas [-1, 1] respecto al centro de la imagen.</summary>
        public event Action<Vector2> AlTocar;

        /// <summary>Pruebas automatizadas (PuenteDePruebas): un toque en la imagen, en coordenadas −1..1.</summary>
        public void SimularToque(Vector2 p) => AlTocar?.Invoke(p);

        public static MonitorFluoroscopico Crear(Transform padre, Vector2 aMin, Vector2 aMax, Vector2 oMin = default, Vector2 oMax = default)
        {
            var fondo = Ui.Caja("Monitor", padre, Color.black, aMin, aMax, oMin, oMax);
            var m = fondo.gameObject.AddComponent<MonitorFluoroscopico>();
            m.Armar(fondo.rectTransform);
            return m;
        }

        private void Armar(RectTransform raiz)
        {
            // Área cuadrada centrada: la imagen fluoroscópica es redonda/cuadrada, no se estira
            var cuadro = new GameObject("Imagen", typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage), typeof(AspectRatioFitter));
            cuadro.transform.SetParent(raiz, false);
            var rt = (RectTransform)cuadro.transform;
            cuadroRect = rt;
            Ui.Anclar(rt, Vector2.zero, Vector2.one, new Vector2(8f, 8f), new Vector2(-8f, -8f));
            var ajuste = cuadro.GetComponent<AspectRatioFitter>();
            ajuste.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            ajuste.aspectRatio = 1f;

            textura = new Texture2D(Resolucion, Resolucion, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                name = "MonitorFluoroscopico",
            };
            pixeles = new Color32[Resolucion * Resolucion];
            imagen = cuadro.GetComponent<RawImage>();
            imagen.texture = textura;
            imagen.raycastTarget = true;
            var toque = cuadro.AddComponent<ToqueMonitor>();
            toque.AlClic += pos => AlTocar?.Invoke(pos);
            Limpiar();

            marco = Ui.Rect("MarcoColimacion", rt, Vector2.zero, Vector2.one);
            foreach (var (aMin, aMax) in new[]
            {
                (new Vector2(0, 1), new Vector2(1, 1)), (new Vector2(0, 0), new Vector2(1, 0)),
                (new Vector2(0, 0), new Vector2(0, 1)), (new Vector2(1, 0), new Vector2(1, 1)),
            })
            {
                var linea = Ui.Caja("Linea", marco, new Color(Ui.Cian.r, Ui.Cian.g, Ui.Cian.b, 0.55f), aMin, aMax,
                    new Vector2(-1.5f, -1.5f), new Vector2(1.5f, 1.5f));
                linea.raycastTarget = false;
            }

            rotulo = Ui.Texto("Rotulo", raiz, "SIN IMAGEN", 18, Ui.TextoTenue, TextAlignmentOptions.TopLeft,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(14f, -36f), new Vector2(-14f, -8f), negrita: true);
        }

        /// <summary>Fracción del campo abierta por el colimador (1 = todo el campo).</summary>
        public void MarcoColimacion(float fraccion)
        {
            float m = (1f - Mathf.Clamp01(fraccion)) / 2f;
            marco.anchorMin = new Vector2(m, m);
            marco.anchorMax = new Vector2(1f - m, 1f - m);
        }

        public void Limpiar()
        {
            for (int i = 0; i < pixeles.Length; i++) pixeles[i] = new Color32(3, 3, 3, 255);
            textura.SetPixels32(pixeles);
            textura.Apply(false);
            revelado = 0f;
            imagen.color = Color.white;
            if (rotulo != null) rotulo.text = "SIN IMAGEN";
        }

        /// <summary>Carga la imagen de un disparo (valores 0–1, filas desde abajo). Empieza sin revelar.</summary>
        public void Exponer(float[] valores)
        {
            for (int i = 0; i < pixeles.Length && i < valores.Length; i++)
            {
                byte g = (byte)(Mathf.Clamp01(valores[i]) * 255f);
                pixeles[i] = new Color32(g, g, g, 255);
            }
            textura.SetPixels32(pixeles);
            textura.Apply(false);
            Revelar(0f);
            rotulo.text = "● EN VIVO";
            rotulo.color = Ui.Rojo;
        }

        /// <summary>0 = negro, 1 = imagen completa. El haz la va revelando mientras dura el disparo.</summary>
        public void Revelar(float fraccion)
        {
            revelado = Mathf.Clamp01(fraccion);
            float b = Mathf.SmoothStep(0f, 1f, revelado);
            imagen.color = new Color(b, b, b, 1f);
        }

        /// <summary>Terminó el disparo: la imagen queda retenida (LIH).</summary>
        public void Retener(string texto = "LIH · ÚLTIMA IMAGEN")
        {
            rotulo.text = texto;
            rotulo.color = Ui.TextoTenue;
        }

        private void OnDestroy()
        {
            if (textura != null) Destroy(textura);
        }

        private sealed class ToqueMonitor : MonoBehaviour, IPointerClickHandler
        {
            public event Action<Vector2> AlClic;

            public void OnPointerClick(PointerEventData eventData)
            {
                var rt = (RectTransform)transform;
                if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rt, eventData.position, eventData.pressEventCamera, out var local))
                    return;
                var r = rt.rect;
                if (r.width <= 0f || r.height <= 0f) return;
                float nx = (local.x - r.center.x) / (r.width * 0.5f);
                float ny = (local.y - r.center.y) / (r.height * 0.5f);
                AlClic?.Invoke(new Vector2(Mathf.Clamp(nx, -1f, 1f), Mathf.Clamp(ny, -1f, 1f)));
            }
        }
    }
}
