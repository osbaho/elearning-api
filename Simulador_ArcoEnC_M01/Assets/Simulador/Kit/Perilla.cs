using System;
using ArcoC.Simulador.Logica;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ArcoC.Simulador.Kit
{
    /// <summary>
    /// Control de consola (kVp, mA, colimación…): barra deslizable con botones − y + de 46 px para ajuste fino.
    /// Muestra el valor elegido y **nunca** la meta: la franja de la meta solo aparece si el tutor la pide
    /// (<see cref="MostrarMeta"/>).
    /// </summary>
    public class Perilla : MonoBehaviour
    {
        public event Action<float> AlCambiar;

        private Slider barra;
        private TMP_Text valorTexto;
        private Image banda;
        private Func<float, string> formato;
        private float paso;
        // Último valor avisado: el Slider avisa en cada cuadro del arrastre aunque el paso no cambie. NaN tras Fijar: el
        // primer movimiento siempre avisa, aunque caiga en el mismo paso, como antes
        private float avisado = float.NaN;
        private bool habilitada = true;
        private Button menos, mas;

        public float Valor => barra.value;

        /// <summary>Pruebas automatizadas (PuenteDePruebas): mueve la barra como el estudiante, disparando AlCambiar.</summary>
        public void SimularValor(float v) => barra.value = Mathf.Clamp(v, barra.minValue, barra.maxValue);

        public static Perilla Crear(Transform padre, string nombre, float min, float max, float inicial, float paso,
            Func<float, string> formato, Vector2 aMin, Vector2 aMax)
        {
            var raiz = Ui.Rect("Perilla_" + nombre, padre, aMin, aMax);
            var p = raiz.gameObject.AddComponent<Perilla>();
            p.Armar(raiz, nombre, min, max, inicial, paso, formato);
            return p;
        }

        private void Armar(RectTransform raiz, string nombre, float min, float max, float inicial, float pasoFino, Func<float, string> fmt)
        {
            formato = fmt;
            paso = pasoFino;
            Ui.Texto("Nombre", raiz, nombre, 20, Ui.TextoTenue, TextAlignmentOptions.Left,
                new Vector2(0f, 0.55f), new Vector2(0.6f, 1f), negrita: true);
            valorTexto = Ui.Texto("Valor", raiz, "", 26, Ui.Claro, TextAlignmentOptions.Right,
                new Vector2(0.4f, 0.55f), new Vector2(1f, 1f), negrita: true);

            menos = Ui.BotonAnclado("Menos", raiz, "−", Ui.Boton, () => Mover(-paso),
                new Vector2(0f, 0f), new Vector2(0f, 0.5f), new Vector2(0f, 0f), new Vector2(56f, 0f), 30);
            mas = Ui.BotonAnclado("Mas", raiz, "+", Ui.Boton, () => Mover(paso),
                new Vector2(1f, 0f), new Vector2(1f, 0.5f), new Vector2(-56f, 0f), new Vector2(0f, 0f), 30);

            // Barra: fondo, franja de meta (oculta), relleno y manija
            var zona = Ui.Rect("Barra", raiz, new Vector2(0f, 0f), new Vector2(1f, 0.5f), new Vector2(72f, 10f), new Vector2(-72f, -10f));
            var fondo = Ui.Caja("Fondo", zona, new Color(1f, 1f, 1f, 0.10f), Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, recibeToques: true);
            banda = Ui.Caja("Meta", zona, new Color(Ui.Verde.r, Ui.Verde.g, Ui.Verde.b, 0.45f), Vector2.zero, Vector2.one);
            banda.gameObject.SetActive(false);
            var areaRelleno = Ui.Rect("AreaRelleno", zona, Vector2.zero, Vector2.one);
            var relleno = Ui.Caja("Relleno", areaRelleno, new Color(Ui.Cian.r, Ui.Cian.g, Ui.Cian.b, 0.55f), Vector2.zero, new Vector2(0f, 1f));
            banda.transform.SetAsLastSibling(); // la franja de meta va sobre el relleno (si no, el cian la tapa)
            var areaManija = Ui.Rect("AreaManija", zona, Vector2.zero, Vector2.one, new Vector2(12f, 0f), new Vector2(-12f, 0f));
            var manija = Ui.Caja("Manija", areaManija, Ui.CianClaro, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(-12f, -8f), new Vector2(12f, 8f), recibeToques: true);

            barra = raiz.gameObject.AddComponent<Slider>();
            barra.targetGraphic = manija;
            barra.fillRect = relleno.rectTransform;
            barra.handleRect = manija.rectTransform;
            barra.direction = Slider.Direction.LeftToRight;
            barra.minValue = min;
            barra.maxValue = max;
            barra.wholeNumbers = false;
            barra.SetValueWithoutNotify(inicial);
            barra.onValueChanged.AddListener(v =>
            {
                // Dentro del rango: con un mínimo o un máximo fuera de la cuadrícula del paso (Hombro y Codo: 10–50 en
                // pasos de 3), el redondeo daba 9 o 51, la barra se quedaba en 10 o 50 y el juego recibía 9 o 51
                float ajustado = PasoDePerilla.Ajustar(v, paso, barra.minValue, barra.maxValue);
                if (!Mathf.Approximately(ajustado, v)) { barra.SetValueWithoutNotify(ajustado); v = ajustado; }
                // Arrastrando, la barra se mueve en cada cuadro dentro del mismo paso: solo cuenta un paso nuevo. Antes
                // cada cuadro avisaba, y los juegos que suenan al cambiar (Control del Haz) daban un zumbido continuo
                if (!float.IsNaN(avisado) && Mathf.Approximately(v, avisado)) return;
                avisado = v;
                Pintar();
                AlCambiar?.Invoke(v);
            });
            _ = fondo;
            Pintar();
        }

        private void Mover(float delta)
        {
            if (!habilitada) return;
            barra.value = Mathf.Clamp(barra.value + delta, barra.minValue, barra.maxValue);
        }

        public void Fijar(float valor)
        {
            barra.SetValueWithoutNotify(Mathf.Clamp(valor, barra.minValue, barra.maxValue));
            avisado = float.NaN;
            Pintar();
        }

        public void Habilitar(bool si)
        {
            habilitada = si;
            barra.interactable = si;
            menos.interactable = si;
            mas.interactable = si;
        }

        /// <summary>Solo con el tutor: pinta la franja correcta sobre la barra.</summary>
        public void MostrarMeta(float desde, float hasta)
        {
            float rango = barra.maxValue - barra.minValue;
            banda.rectTransform.anchorMin = new Vector2(Mathf.Clamp01((desde - barra.minValue) / rango), 0f);
            banda.rectTransform.anchorMax = new Vector2(Mathf.Clamp01((hasta - barra.minValue) / rango), 1f);
            banda.gameObject.SetActive(true);
        }

        public void OcultarMeta() => banda.gameObject.SetActive(false);

        private void Pintar() => valorTexto.text = formato != null ? formato(barra.value) : barra.value.ToString("0");
    }
}
