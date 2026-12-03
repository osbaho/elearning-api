using System.Collections.Generic;
using ArcoC.Simulador.Logica;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ArcoC.Simulador.Kit
{
    /// <summary>
    /// Dosímetro activo en pantalla (kit K2): una barra por persona con su dosis acumulada frente a un umbral.
    ///
    /// El estado no depende solo del color: cada fila dice BAJO, ALERTA o ALTO y lleva una marca distinta
    /// (● ▲ ■). La persona marcada como «propia» suena: sus clics siguen la tasa de dosis del momento, así
    /// que alejarse o pasar a pulsado se oye en el acto.
    /// </summary>
    public class Dosimetro : MonoBehaviour
    {
        private class Fila
        {
            public string id;
            public double umbral;
            public double dosis;
            public double tasa;
            public RectTransform relleno;
            public Image rellenoImg;
            public TMP_Text valor;
            public TMP_Text estado;
            public string unidad;
        }

        public const double FraccionAlerta = 0.5d;
        public const double FraccionAlta = 0.8d;

        private readonly List<Fila> filas = new List<Fila>();
        private RectTransform contenedor;
        private string idPropio;
        private double tasaReferenciaClics = 1d;
        private double proximoClic;

        public static Dosimetro Crear(Transform padre, string titulo, Vector2 aMin, Vector2 aMax, Vector2 oMin = default, Vector2 oMax = default)
        {
            var caja = Ui.Caja("Dosimetro", padre, Ui.Panel, aMin, aMax, oMin, oMax);
            var d = caja.gameObject.AddComponent<Dosimetro>();
            Ui.Texto("Titulo", caja.transform, titulo, 20, Ui.Cian, TextAlignmentOptions.MidlineLeft,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(14f, -38f), new Vector2(-14f, -6f), negrita: true);
            d.contenedor = Ui.Rect("Filas", caja.transform, Vector2.zero, Vector2.one, new Vector2(14f, 10f), new Vector2(-14f, -42f));
            return d;
        }

        /// <summary>Agrega una fila. <paramref name="propia"/>: sus clics suenan (el operador).</summary>
        public void AgregarPersona(string id, string nombre, double umbral, string unidad, bool propia = false, double tasaReferenciaClics = 1d)
        {
            int i = filas.Count;
            const float alto = 46f;
            var fila = Ui.Rect("Fila_" + id, contenedor, new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(0f, -(i + 1) * alto), new Vector2(0f, -i * alto));
            Ui.Texto("Nombre", fila, nombre, 18, Ui.Claro, TextAlignmentOptions.MidlineLeft,
                new Vector2(0f, 0f), new Vector2(0.26f, 1f), Vector2.zero, Vector2.zero);
            var barra = Ui.Caja("Barra", fila, new Color(1f, 1f, 1f, 0.08f), new Vector2(0.27f, 0.25f), new Vector2(0.66f, 0.75f));
            var relleno = Ui.Caja("Relleno", barra.transform, Ui.Verde, Vector2.zero, new Vector2(0f, 1f));
            var marca = Ui.Caja("Umbral", barra.transform, Ui.Rojo, new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-2f, -4f), new Vector2(0f, 4f));
            marca.raycastTarget = false;
            var valor = Ui.Texto("Valor", fila, "", 17, Ui.Claro, TextAlignmentOptions.MidlineRight,
                new Vector2(0.66f, 0f), new Vector2(0.86f, 1f), Vector2.zero, new Vector2(-6f, 0f));
            var estado = Ui.Texto("Estado", fila, "", 16, Ui.Verde, TextAlignmentOptions.MidlineRight,
                new Vector2(0.86f, 0f), new Vector2(1f, 1f), Vector2.zero, Vector2.zero, negrita: true);
            var f = new Fila { id = id, umbral = umbral, relleno = (RectTransform)relleno.transform, rellenoImg = relleno, valor = valor, estado = estado, unidad = unidad };
            filas.Add(f);
            if (propia)
            {
                idPropio = id;
                this.tasaReferenciaClics = tasaReferenciaClics;
            }
            Pintar(f);
        }

        /// <summary>Cambia de quién son los clics que suenan (p. ej., la ficha que se está arrastrando).</summary>
        public void Escuchar(string id, double tasaReferenciaClics)
        {
            idPropio = id;
            this.tasaReferenciaClics = tasaReferenciaClics;
        }

        /// <summary>Cambia el umbral de una fila (cada caso puede traer el suyo).</summary>
        public void FijarUmbral(string id, double umbral)
        {
            var f = Buscar(id);
            if (f == null) return;
            f.umbral = umbral;
            Pintar(f);
        }

        public void FijarDosis(string id, double dosis)
        {
            var f = Buscar(id);
            if (f == null) return;
            f.dosis = dosis;
            Pintar(f);
        }

        /// <summary>Tasa del momento (0 cuando no hay haz): decide el ritmo de los clics de la fila propia.</summary>
        public void FijarTasa(string id, double tasa)
        {
            var f = Buscar(id);
            if (f != null) f.tasa = tasa;
        }

        public void Reiniciar()
        {
            foreach (var f in filas) { f.dosis = 0; f.tasa = 0; Pintar(f); }
        }

        private void Update()
        {
            var propia = idPropio != null ? Buscar(idPropio) : null;
            if (propia == null || propia.tasa <= 0d || AudioSimulador.Instancia == null) return;
            if (Time.unscaledTimeAsDouble < proximoClic) return;
            AudioSimulador.Instancia.Clic();
            double intervalo = FisicaDeDosis.IntervaloEntreClics(propia.tasa, tasaReferenciaClics);
            // Un poco de azar: un dosímetro real no suena como un metrónomo
            proximoClic = Time.unscaledTimeAsDouble + intervalo * Random.Range(0.5f, 1.5f);
        }

        private Fila Buscar(string id)
        {
            foreach (var f in filas) if (f.id == id) return f;
            return null;
        }

        private static void Pintar(Fila f)
        {
            double frac = f.umbral > 0 ? f.dosis / f.umbral : 0d;
            f.relleno.anchorMax = new Vector2(Mathf.Clamp01((float)frac), 1f);
            Color c; string estado;
            if (frac >= FraccionAlta) { c = Ui.Rojo; estado = "■ ALTO"; }
            else if (frac >= FraccionAlerta) { c = Ui.Ambar; estado = "▲ ALERTA"; }
            else { c = Ui.Verde; estado = "● BAJO"; }
            f.rellenoImg.color = c;
            f.estado.color = c;
            f.estado.text = estado;
            // Dosis pequeñas en mSv se leen mejor en µSv (0,0033 mSv → 3,3 µSv)
            f.valor.text = f.unidad == "mSv" && f.dosis < 0.1 ? $"{Formato(f.dosis * 1000d)} µSv" : $"{Formato(f.dosis)} {f.unidad}";
        }

        private static string Formato(double v) => v >= 10 ? v.ToString("0") : v >= 1 ? v.ToString("0.0") : v.ToString("0.00");
    }
}
