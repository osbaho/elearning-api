using System;
using ArcoC.Simulador.Kit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ArcoC.Simulador.Juegos.M5
{
    /// <summary>
    /// Etapa del mini arco de Muñeca y Manos vista desde arriba (F7, docs/rediseno_minijuegos.md, 11.2): la mesa de mano con
    /// la muñeca del paciente, el mini arco en la configuración elegida, el cirujano en su lado y su mano con la pinza
    /// (o con el guante plomado). Muestra lo que el estudiante armó con los cuatro controles y no marca lo que está mal
    /// (pilar 4): el haz no se ve hasta el disparo, como en el quirófano.
    ///
    /// Arriba de la mesa queda el lado del detector y abajo el del tubo. En vertical, el detector está sobre la muñeca y
    /// el tubo debajo de la mesa; en horizontal, uno a cada lado.
    /// </summary>
    public class VistaMiniArco
    {
        public GameObject Raiz => e.gameObject;

        private Esquema e;
        private GameObject vertical, horizontal;
        private RectTransform cirujano, pinza, tallo;
        private Image mano, hazVertical, hazHorizontal;
        private bool esVertical = true;
        private TMP_Text rotuloPinza;

        private static readonly Color Piel = new Color(0.86f, 0.70f, 0.58f, 1f);
        private static readonly Color Guante = new Color(0.40f, 0.44f, 0.48f, 1f);
        private static readonly Color Carcasa = new Color(0.78f, 0.82f, 0.86f, 1f);
        private static readonly Color Mesa = new Color(0.32f, 0.38f, 0.44f, 1f);
        private static readonly Color Bata = new Color(0.30f, 0.55f, 0.62f, 1f);
        private static readonly Color Haz = new Color(0.2f, 0.9f, 1f, 1f);

        private static readonly Vector2 Muneca = new Vector2(300f, 190f);
        private const float RadioHaz = 58f;
        // El borde de la mano (radio 15) queda fuera del haz desde la pinza de 16 cm (PinzaMinimaCm): 16 × 4,7 − 15 > 58
        private const float UnidadesPorCm = 4.7f;

        // Lienzo de 620×380, visto desde arriba
        public static VistaMiniArco Crear(Transform padre, Vector2 aMin, Vector2 aMax)
        {
            var v = new VistaMiniArco();
            v.e = Esquema.Crear(padre, "EsquemaMiniArco", aMin, aMax, 620f, 380f, new Color(0.02f, 0.07f, 0.10f, 1f));
            var e = v.e;
            e.Rotulo("Titulo", "MINI ARCO · VISTA DESDE ARRIBA", new Vector2(310f, 362f), new Vector2(600f, 30f), 20, Ui.Cian, negrita: true);
            e.Rotulo("LadoDet", "lado del detector", new Vector2(100f, 326f), new Vector2(190f, 26f), 16, Ui.TextoTenue);
            e.Rotulo("LadoTubo", "lado del tubo", new Vector2(100f, 54f), new Vector2(190f, 26f), 16, Ui.TextoTenue);

            // Mesa de mano y antebrazo del paciente con la muñeca en el centro
            e.Caja("MesaDeMano", new Vector2(310f, 190f), new Vector2(560f, 110f), Mesa);
            e.Caja("Antebrazo", new Vector2(170f, 190f), new Vector2(240f, 44f), Piel);
            e.Circulo("ManoPaciente", Muneca + new Vector2(24f, 0f), 54f, Piel);
            for (int i = 0; i < 4; i++)
                e.Caja("Dedo" + i, Muneca + new Vector2(70f, -18f + i * 12f), new Vector2(40f, 9f), Piel);

            // Vertical: el detector sobre la muñeca, sostenido por el brazo que sale del carro (abajo)
            var g = e.Grupo("Vertical", Muneca);
            e.Caja("Brazo", new Vector2(300f, 92f), new Vector2(30f, 150f), Carcasa, 0f, g);
            e.Circulo("Detector", Muneca, 120f, new Color(0.78f, 0.82f, 0.86f, 0.55f), g);
            e.Circulo("Centro", Muneca, 16f, Carcasa, g);
            v.vertical = g.gameObject;
            // Horizontal: el tubo abajo y el detector arriba, enfrentados a través de la muñeca
            g = e.Grupo("Horizontal", Muneca);
            e.Caja("Tubo", Muneca + new Vector2(0f, -88f), new Vector2(86f, 34f), Carcasa, 0f, g);
            e.Caja("DetectorH", Muneca + new Vector2(0f, 92f), new Vector2(120f, 26f), Carcasa, 0f, g);
            e.Caja("Lomo", Muneca + new Vector2(-82f, 2f), new Vector2(20f, 190f), new Color(0.78f, 0.82f, 0.86f, 0.6f), 0f, g);
            v.horizontal = g.gameObject;
            e.Caja("Carro", new Vector2(300f, 26f), new Vector2(140f, 34f), Carcasa);

            // El cirujano, a la derecha de la muñeca: hombros y cabeza fuera de la mesa, y su mano con la pinza hacia la
            // muñeca. La pinza va debajo de la mano que la sostiene
            v.cirujano = e.Grupo("Cirujano", new Vector2(420f, 300f));
            e.Circulo("Hombros", new Vector2(420f, 300f), 90f, Bata, v.cirujano);
            e.Circulo("Cabeza", new Vector2(420f, 300f), 44f, new Color(0.30f, 0.62f, 0.70f, 1f), v.cirujano);
            v.pinza = e.Grupo("Pinza", new Vector2(420f, 300f), v.cirujano);
            v.tallo = (RectTransform)e.Caja("Tallo", new Vector2(420f, 300f), new Vector2(8f, 6f), new Color(0.92f, 0.94f, 0.96f, 1f), 0f, v.pinza).transform;
            v.mano = e.Circulo("Mano", new Vector2(420f, 300f), 30f, Piel, v.pinza);
            // En dos líneas: en una, «guante plomado» no cabía antes del lomo del arco horizontal y se cortaba
            v.rotuloPinza = e.Rotulo("RotuloPinza", "", new Vector2(100f, 280f), new Vector2(190f, 46f), 16, Ui.Claro);

            // El haz solo se ve en el disparo, encima de todo: tiñe la mano del cirujano si la alcanza. En vertical cae
            // sobre la muñeca; en horizontal la cruza de lado a lado
            v.hazVertical = e.Circulo("HazVertical", Muneca, RadioHaz * 2f, Haz);
            v.hazHorizontal = e.Caja("HazHorizontal", Muneca + new Vector2(0f, 2f), new Vector2(RadioHaz * 1.5f, 176f), Haz);
            v.hazVertical.enabled = v.hazHorizontal.enabled = false;
            return v;
        }

        /// <summary>Dibuja el armado elegido. La mano del cirujano queda a la distancia de la pinza desde la muñeca.</summary>
        public void Pintar(bool vertical, bool ladoDetector, int pinzaCm, bool guante)
        {
            hazVertical.enabled = hazHorizontal.enabled = false;
            esVertical = vertical;
            this.vertical.SetActive(vertical);
            horizontal.SetActive(!vertical);
            // El cirujano arriba (lado del detector) o abajo (lado del tubo)
            var hombros = new Vector2(420f, ladoDetector ? 300f : 80f);
            cirujano.anchoredPosition = hombros;
            // La punta de la pinza en la muñeca y la mano a la distancia de la pinza, hacia el cirujano
            var punta = Muneca + new Vector2(14f, 0f);
            var posMano = punta + (hombros - punta).normalized * (pinzaCm * UnidadesPorCm);
            pinza.anchoredPosition = posMano - hombros;
            var d = punta - posMano;
            tallo.sizeDelta = new Vector2(d.magnitude, 6f);
            tallo.anchoredPosition = d * 0.5f;
            tallo.localEulerAngles = new Vector3(0f, 0f, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);
            mano.color = guante ? Guante : Piel;
            rotuloPinza.text = guante ? $"pinza de {pinzaCm} cm\nguante plomado" : $"pinza de {pinzaCm} cm";
        }

        /// <summary>
        /// El disparo: el haz aparece sobre el armado y se intensifica. Con <paramref name="manoExpuesta"/> (la tarjeta va a
        /// decir que la mano del cirujano recibe el haz o mucha dispersión) la mano se tiñe del color del haz, aunque el
        /// dibujo del haz no la alcance: en horizontal o del lado del tubo el esquema no muestra la dispersión. Al terminar
        /// llama a <paramref name="alTerminar"/>; con el movimiento reducido, en el acto.
        /// </summary>
        public void Disparar(bool manoExpuesta, Action alTerminar)
        {
            var haz = esVertical ? hazVertical : hazHorizontal;
            haz.enabled = true;
            var color = mano.color;
            e.Animar(0.6f, t =>
            {
                haz.color = new Color(Haz.r, Haz.g, Haz.b, Mathf.Lerp(0.12f, 0.42f, t));
                if (manoExpuesta) mano.color = Color.Lerp(color, Haz, 0.75f * t);
            }, alTerminar);
        }
    }
}
