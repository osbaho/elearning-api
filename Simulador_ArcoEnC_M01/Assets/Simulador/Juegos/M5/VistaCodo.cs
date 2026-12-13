using System;
using ArcoC.Simulador.Kit;
using ArcoC.Simulador.Logica;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ArcoC.Simulador.Juegos.M5
{
    /// <summary>
    /// Etapa del codo de Hombro y Codo vista desde los pies de la camilla (F7, docs/rediseno_minijuegos.md, 11.2): el brazo
    /// sobre la mesa auxiliar radiolúcida y el arco alrededor del codo, con el haz vertical. Muestra lo que pasa con cada
    /// elección antes de la tarjeta (regla R4), como cuenta la escena 4 del video m5_v1:
    /// * flexionar el codo: el antebrazo gira hacia los pies y queda apoyado en su borde interno, con el pulgar hacia el
    ///   techo; si la lesión no lo permite, se detiene y se marca el codo;
    /// * rotar el arco 90° con la mesa puesta: el tubo baja y gira hasta chocar con la mesa;
    /// * retirar la mesa y rotar: la mesa sale y el arco gira libre hasta dejar el haz horizontal.
    /// La vista no muestra si el codo se puede flexionar (pilar 4): eso lo dice el caso.
    /// </summary>
    public class VistaCodo
    {
        public GameObject Raiz => e.gameObject;

        private Esquema e;
        private RectTransform antebrazo, mano, arco;
        private CanvasGroup mesa;
        private Image lesion, choque;
        private TMP_Text estado;

        private static readonly Color Piel = new Color(0.86f, 0.70f, 0.58f, 1f);
        private static readonly Color Carcasa = new Color(0.78f, 0.82f, 0.86f, 1f);
        private static readonly Color Mesa = new Color(0.50f, 0.56f, 0.62f, 1f);
        private static readonly Vector2 Codo = new Vector2(300f, 170f);
        private const float Radio = 120f;
        // Girando hacia la camilla, a este ángulo el tubo llega a la pata de la mesa auxiliar
        private const float GiroHastaLaMesa = -78f;

        // Lienzo de 620×380: el paciente a la izquierda y el brazo abducido hacia la derecha, sobre la mesa auxiliar
        public static VistaCodo Crear(Transform padre, Vector2 aMin, Vector2 aMax)
        {
            var v = new VistaCodo();
            v.e = Esquema.Crear(padre, "EsquemaCodo", aMin, aMax, 620f, 380f, new Color(0.02f, 0.07f, 0.10f, 1f));
            var e = v.e;
            e.Rotulo("Titulo", "LATERAL DE CODO · VISTA DESDE LOS PIES", new Vector2(310f, 360f), new Vector2(600f, 32f), 20, Ui.Cian, negrita: true);

            e.Caja("Camilla", new Vector2(80f, 150f), new Vector2(150f, 20f), Mesa);
            e.Caja("Tronco", new Vector2(80f, 186f), new Vector2(140f, 52f), new Color(0.20f, 0.42f, 0.50f, 1f));
            // La mesa auxiliar sale de la camilla bajo el brazo y termina dentro del arco; su pata queda junto al hombro
            var g = e.Grupo("MesaAuxiliar", new Vector2(280f, 150f));
            e.Caja("Tablero", new Vector2(280f, 150f), new Vector2(240f, 14f), Mesa, 0f, g);
            // La pata termina en y = 45: debajo va el texto del estado, que antes la cruzaba
            e.Caja("Pata", new Vector2(180f, 99f), new Vector2(16f, 90f), Mesa, 0f, g);
            e.Caja("Base", new Vector2(180f, 50f), new Vector2(70f, 10f), Mesa, 0f, g);
            v.mesa = g.gameObject.AddComponent<CanvasGroup>();

            e.Caja("Brazo", new Vector2(228f, 170f), new Vector2(146f, 22f), Piel);
            v.antebrazo = e.Grupo("Antebrazo", Codo);
            e.Caja("Antebrazo", new Vector2(360f, 170f), new Vector2(124f, 20f), Piel, 0f, v.antebrazo);
            v.mano = e.Grupo("Mano", new Vector2(428f, 170f), v.antebrazo);
            e.Circulo("Mano", new Vector2(428f, 170f), 26f, Piel, v.mano);
            e.Circulo("Codo", Codo, 26f, Piel);
            v.lesion = e.Circulo("Lesion", Codo, 46f, new Color(1f, 0.23f, 0.19f, 0.75f));

            // El arco rodea el codo con el lomo a la derecha: el tubo abajo, bajo la mesa, y el detector arriba
            v.arco = e.Grupo("Arco", Codo);
            for (int i = 0; i < 12; i++)
            {
                float a0 = Mathf.Lerp(-80f, 80f, i / 12f) * Mathf.Deg2Rad, a1 = Mathf.Lerp(-80f, 80f, (i + 1) / 12f) * Mathf.Deg2Rad;
                e.Linea("C" + i, Codo + Radio * new Vector2(Mathf.Cos(a0), Mathf.Sin(a0)), Codo + Radio * new Vector2(Mathf.Cos(a1), Mathf.Sin(a1)), 16f, Carcasa, v.arco);
            }
            var arriba = Codo + Radio * new Vector2(Mathf.Cos(80f * Mathf.Deg2Rad), Mathf.Sin(80f * Mathf.Deg2Rad));
            var abajo = Codo + Radio * new Vector2(Mathf.Cos(-80f * Mathf.Deg2Rad), Mathf.Sin(-80f * Mathf.Deg2Rad));
            e.Caja("Detector", arriba + new Vector2(-24f, -10f), new Vector2(74f, 24f), Carcasa, 0f, v.arco);
            e.Caja("Tubo", abajo + new Vector2(-20f, 10f), new Vector2(54f, 26f), Carcasa, 0f, v.arco);

            v.choque = e.Circulo("Choque", new Vector2(192f, 132f), 64f, new Color(1f, 0.23f, 0.19f, 0.85f));
            v.estado = e.Rotulo("Estado", "", new Vector2(310f, 24f), new Vector2(600f, 30f), 18, Ui.Claro, negrita: true);
            v.Reiniciar();
            return v;
        }

        /// <summary>El brazo extendido sobre la mesa y el arco con el haz vertical, como al empezar la etapa.</summary>
        public void Reiniciar()
        {
            Antebrazo(1f, 1f);
            arco.localEulerAngles = Vector3.zero;
            mesa.alpha = 1f;
            lesion.enabled = false;
            choque.enabled = false;
            estado.text = "";
        }

        // De lado, el antebrazo que gira hacia los pies se ve más corto; la mano no se deforma y crece un poco (más cerca)
        private void Antebrazo(float largo, float tamanoMano)
        {
            antebrazo.localScale = new Vector3(largo, 1f, 1f);
            mano.localScale = new Vector3(tamanoMano / largo, tamanoMano, 1f);
        }

        /// <summary>Muestra la elección y al terminar llama a <paramref name="alTerminar"/> (la tarjeta va después).</summary>
        public void Mostrar(LateralCodo eleccion, bool codoPuedeFlexionar, Action alTerminar)
        {
            Reiniciar();
            switch (eleccion)
            {
                case LateralCodo.FlexionarCodo when codoPuedeFlexionar:
                    Estado("Codo a 90°, pulgar hacia el techo: el arco no se mueve", Ui.Verde);
                    e.Animar(0.8f, t => Antebrazo(Mathf.Lerp(1f, 0.15f, t), Mathf.Lerp(1f, 1.3f, t)), alTerminar);
                    break;
                case LateralCodo.FlexionarCodo:
                    Estado("El codo no se flexiona: la lesión no lo permite", Ui.Rojo);
                    e.Animar(0.5f, t => Antebrazo(Mathf.Lerp(1f, 0.8f, t), 1f), () =>
                    {
                        lesion.enabled = true;
                        e.Temblar(antebrazo, 0.3f, 4f);
                        alTerminar?.Invoke();
                    });
                    break;
                case LateralCodo.RotarArco:
                    Estado("El arco gira 90° con la mesa auxiliar puesta…", Ui.Claro);
                    e.Animar(0.8f, t => arco.localEulerAngles = new Vector3(0f, 0f, GiroHastaLaMesa * t), () =>
                    {
                        choque.enabled = true;
                        Estado("¡Choque con la mesa auxiliar!", Ui.Rojo);
                        e.Temblar(arco, 0.35f, 7f);
                        alTerminar?.Invoke();
                    });
                    break;
                default:
                    Estado("Se retira la mesa auxiliar y el arco gira 90°", codoPuedeFlexionar ? Ui.Ambar : Ui.Verde);
                    e.Animar(0.5f, t => mesa.alpha = 1f - 0.85f * t, () =>
                        e.Animar(0.8f, t => arco.localEulerAngles = new Vector3(0f, 0f, -90f * t), alTerminar));
                    break;
            }
        }

        private void Estado(string texto, Color color)
        {
            estado.text = texto;
            estado.color = color;
        }
    }
}
