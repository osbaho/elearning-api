using System;
using ArcoC.Simulador.Kit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ArcoC.Simulador.Juegos.M1
{
    /// <summary>
    /// Silueta del operador de Sala Segura (F7, docs/rediseno_minijuegos.md, 11.2): de frente, con el delantal, el
    /// protector tiroideo y el dosímetro que lleva puestos. Reemplaza la lista de tres prendas de «Tu equipo».
    ///
    /// Lo que falta no se marca (pilar 4): no se dibuja, y se ve el pijama o el cuello. Cada prenda se toca sobre la
    /// silueta o en su nombre, que no dice si está puesta. Con el tutor activo, el nombre de la que falta se pinta en
    /// rojo, como las fichas de la sala.
    ///
    /// En el teléfono (Kit/Pantalla.cs), cada prenda se toca solo en su nombre, de 44 px o más: sobre la silueta, el
    /// protector y el dosímetro medían menos de 20 px y se tocaban entre sí. El lienzo es más alto (600×360) para que
    /// los nombres midan 110 de alto.
    /// </summary>
    public class VistaOperador
    {
        /// <summary>
        /// Zonas sobre la silueta (en el teléfono, los nombres); el puente de pruebas las pulsa como a los botones de antes.
        /// </summary>
        public Button Delantal { get; private set; }
        public Button Tiroides { get; private set; }
        public Button Dosimetro { get; private set; }

        private GameObject delantal, tiroides, dosimetro;
        private TMP_Text nDelantal, nTiroides, nDosimetro;

        private static readonly Color Pijama = new Color(0.20f, 0.42f, 0.50f, 1f);
        private static readonly Color Piel = new Color(0.86f, 0.70f, 0.58f, 1f);
        private static readonly Color Plomo = new Color(0.33f, 0.36f, 0.40f, 1f);
        private static readonly Color Ribete = new Color(0.55f, 0.60f, 0.66f, 1f);
        private static readonly Color Gorro = new Color(0.30f, 0.62f, 0.70f, 1f);

        // Lienzo de 600×300 (600×360 en el teléfono): la silueta a la izquierda y los nombres a la derecha, cada uno con su
        // línea a la prenda
        public static VistaOperador Crear(Transform padre, Vector2 aMin, Vector2 aMax, Action alDelantal, Action alTiroides, Action alDosimetro,
            Vector2 oMin = default, Vector2 oMax = default)
        {
            var v = new VistaOperador();
            bool c = Pantalla.Compacta;
            var e = Esquema.Crear(padre, "Silueta", aMin, aMax, 600f, c ? 360f : 300f);
            Ui.Anclar((RectTransform)e.transform, aMin, aMax, oMin, oMax);

            // Cuerpo, de pie y de frente: piernas, brazos, tronco con el pijama, cuello y cabeza con el gorro
            e.Caja("PiernaI", new Vector2(148f, 52f), new Vector2(30f, 104f), Pijama);
            e.Caja("PiernaD", new Vector2(184f, 52f), new Vector2(30f, 104f), Pijama);
            e.Caja("BrazoI", new Vector2(104f, 160f), new Vector2(24f, 104f), Pijama, -8f);
            e.Caja("BrazoD", new Vector2(228f, 160f), new Vector2(24f, 104f), Pijama, 8f);
            e.Circulo("ManoI", new Vector2(98f, 104f), 22f, Piel);
            e.Circulo("ManoD", new Vector2(234f, 104f), 22f, Piel);
            e.Caja("Tronco", new Vector2(166f, 158f), new Vector2(104f, 116f), Pijama);
            e.Caja("Cuello", new Vector2(166f, 224f), new Vector2(30f, 22f), Piel);
            e.Circulo("Cabeza", new Vector2(166f, 256f), 50f, Piel);
            e.Caja("Gorro", new Vector2(166f, 274f), new Vector2(52f, 18f), Gorro);

            // Prendas: se dibujan solo si están puestas (Pintar)
            var g = e.Grupo("Delantal", new Vector2(166f, 140f));
            e.Caja("Cuerpo", new Vector2(166f, 140f), new Vector2(112f, 152f), Plomo, 0f, g);
            e.Caja("Ribete", new Vector2(166f, 214f), new Vector2(112f, 6f), Ribete, 0f, g);
            v.delantal = g.gameObject;
            g = e.Grupo("Protector", new Vector2(166f, 226f));
            e.Caja("Banda", new Vector2(166f, 226f), new Vector2(46f, 20f), Plomo, 0f, g);
            e.Caja("Cierre", new Vector2(166f, 233f), new Vector2(46f, 4f), Ribete, 0f, g);
            v.tiroides = g.gameObject;
            // Por fuera del delantal, a la altura del cuello: mide la dosis de la cabeza y el cristalino
            g = e.Grupo("Dosimetro", new Vector2(204f, 196f));
            e.Caja("Placa", new Vector2(204f, 196f), new Vector2(20f, 26f), new Color(0.93f, 0.93f, 0.88f, 1f), 0f, g);
            e.Caja("Clip", new Vector2(204f, 211f), new Vector2(10f, 6f), Ribete, 0f, g);
            v.dosimetro = g.gameObject;

            // Los nombres se tocan: en un teléfono son el único blanco, y miden 110 de alto
            Button bTiroides, bDosimetro, bDelantal;
            float alto = c ? 110f : 66f;
            (v.nTiroides, bTiroides) = Nombre(e, "Tiroides", "PROTECTOR TIROIDEO", new Vector2(190f, 228f), c ? 300f : 262f, alto, alTiroides);
            (v.nDosimetro, bDosimetro) = Nombre(e, "Dosimetro", "DOSÍMETRO", new Vector2(214f, 196f), c ? 180f : 184f, alto, alDosimetro);
            (v.nDelantal, bDelantal) = Nombre(e, "Delantal", "DELANTAL PLOMADO", new Vector2(222f, 120f), c ? 60f : 106f, alto, alDelantal);
            if (c)
            {
                v.Delantal = bDelantal;
                v.Tiroides = bTiroides;
                v.Dosimetro = bDosimetro;
                return v;
            }

            // Zonas que se tocan sobre la silueta (transparentes). La del dosímetro va encima de la del delantal
            v.Delantal = Zona(e, "Delantal", new Vector2(150f, 130f), new Vector2(140f, 150f), alDelantal);
            v.Tiroides = Zona(e, "Tiroides", new Vector2(166f, 228f), new Vector2(110f, 40f), alTiroides);
            v.Dosimetro = Zona(e, "Dosimetro", new Vector2(212f, 190f), new Vector2(56f, 52f), alDosimetro);
            return v;
        }

        private static Button Zona(Esquema e, string nombre, Vector2 centro, Vector2 tam, Action alTocar)
        {
            var img = e.Caja(nombre, centro, tam, new Color(1f, 1f, 1f, 0f));
            img.raycastTarget = true;
            var b = img.gameObject.AddComponent<Button>();
            b.targetGraphic = img;
            var c = b.colors;
            c.highlightedColor = new Color(1f, 1f, 1f, 0.08f);
            c.pressedColor = new Color(1f, 1f, 1f, 0.16f);
            b.colors = c;
            b.onClick.AddListener(() => alTocar?.Invoke());
            return b;
        }

        // Rótulo con fondo de botón entre x = 300 y 590, a la altura y; la línea sale de la prenda. El fondo y el texto
        // van en un grupo: las piezas se ubican respecto de un grupo, que no tiene tamaño, y no de una caja
        private static (TMP_Text texto, Button boton) Nombre(Esquema e, string nombre, string texto, Vector2 desde, float y, float alto, Action alTocar)
        {
            e.Linea("Linea" + nombre, desde, new Vector2(300f, y), 2f, Ui.TextoTenue);
            var centro = new Vector2(445f, y);
            var g = e.Grupo("Nombre" + nombre, centro);
            var fondo = e.Caja("Fondo", centro, new Vector2(290f, alto), Ui.Boton, 0f, g);
            fondo.raycastTarget = true;
            var b = fondo.gameObject.AddComponent<Button>();
            b.targetGraphic = fondo;
            b.onClick.AddListener(() => alTocar?.Invoke());
            var t = e.Rotulo("Texto", texto, centro, new Vector2(270f, alto - 6f), Pantalla.Letra(22, 26), Ui.Claro, TextAlignmentOptions.Center, negrita: true, padre: g);
            return (t, b);
        }

        /// <summary>Lo que lleva puesto el operador. <c>marcar…</c>: la prenda que el tutor señala en rojo.</summary>
        public void Pintar(bool conDelantal, bool conTiroides, bool conDosimetro, bool marcarDelantal, bool marcarTiroides, bool marcarDosimetro)
        {
            delantal.SetActive(conDelantal);
            tiroides.SetActive(conTiroides);
            dosimetro.SetActive(conDosimetro);
            nDelantal.color = marcarDelantal ? Ui.Rojo : Ui.Claro;
            nTiroides.color = marcarTiroides ? Ui.Rojo : Ui.Claro;
            nDosimetro.color = marcarDosimetro ? Ui.Rojo : Ui.Claro;
        }
    }
}
