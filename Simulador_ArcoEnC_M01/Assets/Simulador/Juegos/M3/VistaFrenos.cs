using System;
using ArcoC.Simulador.Kit;
using ArcoC.Simulador.Logica;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ArcoC.Simulador.Juegos.M3
{
    /// <summary>
    /// El arco en C visto de lado para la etapa de frenos del Navegador del Arco (F7, docs/rediseno_minijuegos.md, 11.2):
    /// las cuatro palancas en su lugar del equipo, con los colores de la leyenda del caso. Al liberar un freno se mueve el
    /// eje de esa palanca, el correcto o el equivocado, antes de la tarjeta (regla R4).
    ///
    /// No nombra los ejes (pilar 4): la leyenda dice qué color libera qué movimiento y el esquema muestra dónde está cada
    /// palanca, como en el equipo real.
    /// </summary>
    public class VistaFrenos
    {
        public const string Elevacion = "VerticalElevation";
        public const string Extension = "HorizontalExtension";
        public const string Pivote = "WigWagSwivel";
        public const string Orbital = "OrbitalRotation";

        public GameObject Raiz => e.gameObject;

        private Esquema e;
        private RectTransform elevable, extensible, pivote, orbita;
        private readonly Image[] palancas = new Image[4];
        private readonly Image[] aros = new Image[4];
        private TMP_Text estado;
        private Vector2 elevableBase, extensibleBase;

        private static readonly Color Carcasa = new Color(0.78f, 0.82f, 0.86f, 1f);
        private static readonly Color Sombra = new Color(0.45f, 0.50f, 0.56f, 1f);
        private static readonly Color Aro = new Color(0.92f, 0.95f, 0.97f, 1f);

        // Lienzo de 620×380: el carro a la izquierda con la columna, el brazo horizontal y el arco al final, abierto hacia
        // la mesa del paciente, que entra por la derecha entre el tubo y el detector
        public static VistaFrenos Crear(Transform padre, Vector2 aMin, Vector2 aMax)
        {
            var v = new VistaFrenos();
            v.e = Esquema.Crear(padre, "EsquemaFrenos", aMin, aMax, 620f, 380f, Ui.Panel);
            var e = v.e;
            e.Rotulo("Titulo", "ARCO EN C · VISTA LATERAL", new Vector2(310f, 360f), new Vector2(600f, 32f), 20, Ui.Cian, negrita: true);

            e.Caja("Mesa", new Vector2(520f, 190f), new Vector2(200f, 14f), Sombra);
            e.Caja("PataMesa", new Vector2(560f, 96f), new Vector2(20f, 176f), Sombra);
            e.Caja("Carro", new Vector2(110f, 54f), new Vector2(170f, 56f), Carcasa);
            e.Circulo("RuedaA", new Vector2(50f, 22f), 26f, Sombra);
            e.Circulo("RuedaB", new Vector2(170f, 22f), 26f, Sombra);
            e.Caja("Columna", new Vector2(120f, 150f), new Vector2(34f, 140f), Carcasa);

            // Lo que sube con la columna: el brazo horizontal y todo lo que cuelga de él
            v.elevable = e.Grupo("Elevable", new Vector2(120f, 226f));
            // El tramo de columna que sale al subir: quieto, queda dentro de la columna y no se ve
            e.Caja("Mastil", new Vector2(120f, 198f), new Vector2(34f, 56f), Carcasa, 0f, v.elevable);
            e.Caja("Brazo", new Vector2(200f, 226f), new Vector2(180f, 26f), Carcasa, 0f, v.elevable);
            // Lo que sale con el brazo: la articulación del pivote y el arco
            v.extensible = e.Grupo("Extensible", new Vector2(300f, 226f), v.elevable);
            e.Caja("BrazoInterior", new Vector2(276f, 226f), new Vector2(60f, 18f), Sombra, 0f, v.extensible);
            e.Circulo("Articulacion", new Vector2(310f, 226f), 34f, Carcasa, v.extensible);
            // El pivote gira el arco sobre el eje vertical de la articulación: de lado se ve como el arco que se angosta
            v.pivote = e.Grupo("Pivote", new Vector2(310f, 200f), v.extensible);
            e.Caja("Carrito", new Vector2(340f, 214f), new Vector2(40f, 40f), Carcasa, 0f, v.pivote);
            // La órbita: el arco corre por su propia curva, alrededor de su centro
            v.orbita = e.Grupo("Orbita", new Vector2(420f, 200f), v.pivote);
            const float radio = 92f;
            var centro = new Vector2(420f, 200f);
            for (int i = 0; i < 12; i++)
            {
                float a0 = Mathf.Lerp(100f, 260f, i / 12f) * Mathf.Deg2Rad, a1 = Mathf.Lerp(100f, 260f, (i + 1) / 12f) * Mathf.Deg2Rad;
                e.Linea("C" + i, centro + radio * new Vector2(Mathf.Cos(a0), Mathf.Sin(a0)), centro + radio * new Vector2(Mathf.Cos(a1), Mathf.Sin(a1)), 18f, Carcasa, v.orbita);
            }
            // El detector arriba y el tubo abajo, enfrentados a través de la mesa
            var arriba = centro + radio * new Vector2(Mathf.Cos(100f * Mathf.Deg2Rad), Mathf.Sin(100f * Mathf.Deg2Rad));
            var abajo = centro + radio * new Vector2(Mathf.Cos(260f * Mathf.Deg2Rad), Mathf.Sin(260f * Mathf.Deg2Rad));
            e.Caja("Detector", arriba + new Vector2(30f, -6f), new Vector2(76f, 26f), Carcasa, 0f, v.orbita);
            e.Caja("Tubo", abajo + new Vector2(26f, 8f), new Vector2(56f, 30f), Carcasa, 0f, v.orbita);

            // Una palanca en cada articulación, en el orden de Orden(): columna, brazo, pivote y órbita (en el carrito)
            v.Palanca(0, new Vector2(146f, 170f), null);
            v.Palanca(1, new Vector2(214f, 250f), v.elevable);
            v.Palanca(2, new Vector2(312f, 258f), v.extensible);
            v.Palanca(3, new Vector2(362f, 196f), v.pivote);
            // Debajo del arco, entre el carro y la pata de la mesa: arriba lo tapaba el detector con la columna subida
            v.estado = e.Rotulo("Estado", "", new Vector2(390f, 44f), new Vector2(300f, 28f), 18, Ui.TextoTenue);
            v.elevableBase = v.elevable.anchoredPosition;
            v.extensibleBase = v.extensible.anchoredPosition;
            v.Quieto();
            return v;
        }

        private void Palanca(int i, Vector2 centro, Transform padre)
        {
            aros[i] = e.Circulo("Aro" + i, centro, 34f, Aro, padre);
            palancas[i] = e.Circulo("Palanca" + i, centro, 26f, Color.gray, padre);
        }

        /// <summary>
        /// Lugar de la palanca de ese eje en el equipo, de 0 a 3 (columna, brazo, pivote y órbita); 4 si no es un eje
        /// conocido.
        /// </summary>
        public static int Orden(string ejeId) => ejeId switch { Elevacion => 0, Extension => 1, Pivote => 2, Orbital => 3, _ => 4 };

        /// <summary>Pinta cada palanca con el color que le da la leyenda del caso y deja el arco quieto.</summary>
        public void Leyenda(FrenoLeyenda[] frenos)
        {
            foreach (var p in palancas) p.color = Color.gray;
            if (frenos != null)
                foreach (var f in frenos)
                {
                    int i = Orden(f.ejeId);
                    if (i < 4) palancas[i].color = ColorDe(f.colorNombre);
                }
            Quieto();
        }

        /// <summary>Todos los frenos puestos: el arco en su posición de partida.</summary>
        public void Quieto()
        {
            elevable.anchoredPosition = elevableBase;
            extensible.anchoredPosition = extensibleBase;
            pivote.localScale = Vector3.one;
            orbita.localEulerAngles = Vector3.zero;
            foreach (var a in aros) a.color = Aro;
            estado.text = "Todos los frenos puestos";
        }

        /// <summary>Libera ese freno: se mueve su eje y al terminar llama a <paramref name="alTerminar"/>.</summary>
        public void Liberar(string ejeId, string colorNombre, Action alTerminar)
        {
            Quieto();
            int i = Orden(ejeId);
            if (i < 4) aros[i].color = Ui.Cian;
            estado.text = $"Freno {(colorNombre ?? "").ToLowerInvariant()} liberado";
            Action<float> paso = null;
            switch (i)
            {
                case 0: paso = t => elevable.anchoredPosition = elevableBase + new Vector2(0f, 34f * t); break;
                case 1: paso = t => extensible.anchoredPosition = extensibleBase + new Vector2(46f * t, 0f); break;
                case 2: paso = t => pivote.localScale = new Vector3(Mathf.Lerp(1f, 0.55f, t), 1f, 1f); break;
                case 3: paso = t => orbita.localEulerAngles = new Vector3(0f, 0f, -28f * t); break;
            }
            e.Animar(0.7f, paso, alTerminar);
        }

        public static Color ColorDe(string nombre) => (nombre ?? "").ToLowerInvariant() switch
        {
            "rojo" => new Color(0.90f, 0.18f, 0.16f),
            "azul" => new Color(0.16f, 0.42f, 0.95f),
            "verde" => new Color(0.18f, 0.72f, 0.30f),
            "amarillo" => new Color(0.98f, 0.84f, 0.12f),
            "naranja" => new Color(0.98f, 0.55f, 0.10f),
            "blanco" => new Color(0.97f, 0.97f, 0.97f),
            "gris" => new Color(0.55f, 0.57f, 0.60f),
            "negro" => new Color(0.06f, 0.06f, 0.07f),
            _ => Color.gray,
        };
    }
}
