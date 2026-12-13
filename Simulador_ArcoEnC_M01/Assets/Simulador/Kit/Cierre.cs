using System;
using System.Collections.Generic;
using System.Text;
using ArcoC.Simulador.Logica;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ArcoC.Simulador.Kit
{
    /// <summary>
    /// Cierre de la partida (kit K6): resultado, cada caso comparado con la referencia del experto
    /// (disparos y dosis) y los conceptos a repasar, agrupados por código de error. Abajo, el estado del
    /// registro en la plataforma, que llega después (phase-ack).
    /// </summary>
    public class Cierre : MonoBehaviour
    {
        private GameObject raiz;
        private TMP_Text titulo, puntaje, tabla, repasar, plataforma;
        private Image franja;
        private Button volver;
        private Action alVolver;

        public static Cierre Crear(RectTransform padre)
        {
            var go = new GameObject("Cierre", typeof(RectTransform));
            go.transform.SetParent(padre, false);
            Ui.Anclar((RectTransform)go.transform, Vector2.zero, Vector2.one);
            var c = go.AddComponent<Cierre>();
            c.Construir();
            return c;
        }

        private void Construir()
        {
            raiz = gameObject;
            Ui.Velo("Velo", transform, 0.86f);
            // En el teléfono (Kit/Pantalla.cs) la caja ocupa casi toda la pantalla, con letras y botón más grandes
            bool c = Pantalla.Compacta;
            var caja = Ui.Caja("Caja", transform, new Color(0.03f, 0.10f, 0.14f, 0.99f),
                c ? new Vector2(0.03f, 0.03f) : new Vector2(0.12f, 0.08f), c ? new Vector2(0.97f, 0.97f) : new Vector2(0.88f, 0.92f), recibeToques: true);
            franja = Ui.Caja("Franja", caja.transform, Ui.Verde, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -8f), Vector2.zero);
            // Título y puntaje tienen dos líneas (40 y 24 pt): en 60 de alto no cabían, y el tamaño automático probaba
            // 10 tamaños de cada uno en el cuadro en que aparece el cierre (52 ms en el celular emulado, 2026-12-12).
            // Con 88 de alto caben enteros a 40 y se arman de una vez
            titulo = Ui.Texto("Titulo", caja.transform, "", 40, Ui.Verde, TextAlignmentOptions.TopLeft,
                new Vector2(0f, 1f), new Vector2(0.7f, 1f), new Vector2(40f, -112f), new Vector2(0f, -24f), negrita: true);
            puntaje = Ui.Texto("Puntaje", caja.transform, "", 40, Ui.Claro, TextAlignmentOptions.TopRight,
                new Vector2(0.7f, 1f), new Vector2(1f, 1f), new Vector2(0f, -112f), new Vector2(-40f, -24f), negrita: true);
            tabla = Ui.Texto("Casos", caja.transform, "", c ? 26 : 22, Ui.Claro, TextAlignmentOptions.TopLeft,
                new Vector2(0f, c ? 0.40f : 0.38f), new Vector2(1f, 1f), new Vector2(40f, 0f), new Vector2(-40f, -124f));
            tabla.richText = true;
            repasar = Ui.Texto("Repasar", caja.transform, "", c ? 26 : 21, Ui.Ambar, TextAlignmentOptions.TopLeft,
                new Vector2(0f, c ? 0.18f : 0.14f), new Vector2(1f, c ? 0.40f : 0.38f), new Vector2(40f, 0f), new Vector2(-40f, -8f));
            plataforma = Ui.Texto("Plataforma", caja.transform, "", c ? 24 : 20, Ui.TextoTenue, TextAlignmentOptions.MidlineLeft,
                new Vector2(0f, 0f), c ? new Vector2(0.60f, 0.18f) : new Vector2(0.62f, 0.14f), new Vector2(40f, 14f), new Vector2(0f, -6f));
            volver = c
                ? Ui.BotonAnclado("Volver", caja.transform, "VOLVER AL MENÚ", Ui.Accion, () => alVolver?.Invoke(),
                    new Vector2(0.62f, 0f), new Vector2(1f, 0f), new Vector2(0f, 18f), new Vector2(-40f, 18f + Pantalla.Tactil + 4f), 28)
                : Ui.BotonAnclado("Volver", caja.transform, "VOLVER AL MENÚ", Ui.Accion, () => alVolver?.Invoke(),
                    new Vector2(0.64f, 0f), new Vector2(1f, 0.14f), new Vector2(0f, 20f), new Vector2(-40f, -14f), 22);
            raiz.SetActive(false);
        }

        public void Mostrar(SesionDeJuego s, string nombreJuego, Func<string, string> concepto, Action alVolverAlMenu)
        {
            bool aprobo = s.Aprobada;
            Color c = aprobo ? Ui.Verde : Ui.Ambar;
            franja.color = c;
            titulo.color = c;
            titulo.text = (aprobo ? "PARTIDA SUPERADA" : "PARTIDA NO SUPERADA") + "\n<size=60%><color=#B8D0DC>" + nombreJuego + "</color></size>";
            titulo.richText = true;
            puntaje.text = $"{s.Puntaje}/{ReglasDePuntaje.PuntajeMaximo} pts\n<size=55%><color=#B8D0DC>aprueba con {ReglasDePuntaje.PuntajeAprobacion} · {Ui.Tiempo(s.Segundos)}</color></size>";
            puntaje.richText = true;

            var sb = new StringBuilder();
            // Columnas medidas en el iframe de la plataforma (~530 px de tabla): la dosis con su referencia
            // necesita ~30 % y «INTENTOS FALLIDOS» no cabía al final (se partía en dos líneas)
            sb.Append("<b>CASO</b><pos=44%><b>DISPAROS</b><pos=58%><b>TU DOSIS</b><pos=90%><b>FALLOS</b>\n");
            foreach (var r in s.Resultados)
            {
                string marca = r.Resuelto ? "<color=#19E15A>●</color>" : "<color=#FF3B30>■</color>";
                string disparos = r.Referencia.Disparos > 0 ? $"{r.Disparos} <color=#B8D0DC>(ref. {r.Referencia.Disparos})</color>" : $"{r.Disparos}";
                string dosis = r.Referencia.DosisMsv > 0 ? $"{Msv(r.DosisOperadorMsv)} <color=#B8D0DC>(ref. {Msv(r.Referencia.DosisMsv)})</color>" : Msv(r.DosisOperadorMsv);
                string tutor = r.UsoTutor ? " <color=#FFB800>· tutor</color>" : "";
                sb.Append($"{marca} {Recortar(r.Titulo, 38)}{tutor}<pos=44%>{disparos}<pos=58%>{dosis}<pos=90%>{r.IntentosFallidos}\n");
            }
            tabla.text = sb.ToString();

            var conceptos = new List<string>();
            foreach (var e in s.Errores)
            {
                string k = concepto != null ? concepto(e.Codigo) : e.Codigo;
                if (!conceptos.Contains(k)) conceptos.Add(k);
            }
            repasar.text = conceptos.Count == 0
                ? "<color=#19E15A>Sin errores: ningún concepto pendiente.</color>"
                : "PARA REPASAR\n• " + string.Join("\n• ", conceptos);
            repasar.richText = true;

            alVolver = alVolverAlMenu;
            volver.gameObject.SetActive(alVolverAlMenu != null);
            raiz.SetActive(true);
            transform.SetAsLastSibling();
        }

        public void EstadoPlataforma(string texto, Tono tono)
        {
            plataforma.text = texto;
            plataforma.color = tono == Tono.Info ? Ui.TextoTenue : TarjetaNova.ColorDe(tono);
        }

        /// <summary>Dosis con la unidad que mejor se lee (µSv o mSv); también la usa la barra superior.</summary>
        public static string FormatoDosis(double msv) => Msv(msv);

        private static string Msv(double v)
        {
            double usv = v * 1000d;
            return usv < 1d ? $"{usv:0.00} µSv" : usv < 1000d ? $"{usv:0.#} µSv" : $"{v:0.00} mSv";
        }

        // Sin dejar una coma o un espacio antes de los puntos suspensivos («AO 31-A3, …»)
        private static string Recortar(string s, int max) =>
            string.IsNullOrEmpty(s) || s.Length <= max ? s : s.Substring(0, max - 1).TrimEnd(' ', ',', ';', ':', '-') + "…";
    }
}
