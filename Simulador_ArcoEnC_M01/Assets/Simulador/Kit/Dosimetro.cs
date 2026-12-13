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
            // El número que muestra «valor», redondeado como se lee: el texto se rehace solo si cambia
            public long valorMostrado = long.MinValue;
            public float proximoValor;
            public bool valorPendiente;
        }

        public const double FraccionAlerta = 0.5d;
        public const double FraccionAlta = 0.8d;

        /// <summary>
        /// Con el haz abierto la dosis cambia en cada cuadro. La barra la sigue cada cuadro; el número se rehace a
        /// lo sumo cada 0,1 s y solo si cambia lo que se lee. Antes cada cuadro creaba dos textos nuevos por fila
        /// (2026-12-11, medición de la memoria por cuadro en el editor).
        /// </summary>
        public const float IntervaloValor = 0.1f;

        private readonly List<Fila> filas = new List<Fila>();
        private RectTransform contenedor;
        private string idPropio;
        private double tasaReferenciaClics = 1d;
        private double proximoClic;
        private bool hayValoresPendientes;

        public static Dosimetro Crear(Transform padre, string titulo, Vector2 aMin, Vector2 aMax, Vector2 oMin = default, Vector2 oMax = default)
        {
            var caja = Ui.Caja("Dosimetro", padre, Ui.Panel, aMin, aMax, oMin, oMax);
            var d = caja.gameObject.AddComponent<Dosimetro>();
            // En el teléfono (Kit/Pantalla.cs), letras y filas más grandes
            bool c = Pantalla.Compacta;
            Ui.Texto("Titulo", caja.transform, titulo, c ? 26 : 20, Ui.Cian, TextAlignmentOptions.MidlineLeft,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(14f, c ? -50f : -38f), new Vector2(-14f, -6f), negrita: true);
            d.contenedor = Ui.Rect("Filas", caja.transform, Vector2.zero, Vector2.one, new Vector2(14f, 10f), new Vector2(-14f, c ? -54f : -42f));
            Ui.LienzoPropio(d.contenedor); // las barras crecen en cada cuadro con rayos
            return d;
        }

        /// <summary>Agrega una fila. <paramref name="propia"/>: sus clics suenan (el operador).</summary>
        public void AgregarPersona(string id, string nombre, double umbral, string unidad, bool propia = false, double tasaReferenciaClics = 1d)
        {
            int i = filas.Count;
            // 46 también en el teléfono: el dosímetro de Control del Haz tiene dos filas en una caja más baja
            const float alto = 46f;
            var fila = Ui.Rect("Fila_" + id, contenedor, new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(0f, -(i + 1) * alto), new Vector2(0f, -i * alto));
            // En el teléfono la barra es más corta y el valor y el estado tienen más ancho: en las cajas angostas de Comando
            // Isocentro y Centinela, «0,00 mGy», «16 mSv/año» y «▲ ALERTA» se achicaban a la mitad para caber
            bool c = Pantalla.Compacta;
            float finNombre = c ? 0.27f : 0.26f, inicioBarra = c ? 0.28f : 0.27f, inicioValor = c ? 0.46f : 0.66f, inicioEstado = c ? 0.75f : 0.86f;
            Ui.Texto("Nombre", fila, nombre, Pantalla.Letra(18, 24), Ui.Claro, TextAlignmentOptions.MidlineLeft,
                new Vector2(0f, 0f), new Vector2(finNombre, 1f), Vector2.zero, Vector2.zero);
            var barra = Ui.Caja("Barra", fila, new Color(1f, 1f, 1f, 0.08f), new Vector2(inicioBarra, 0.25f), new Vector2(inicioValor, 0.75f));
            var relleno = Ui.Caja("Relleno", barra.transform, Ui.Verde, Vector2.zero, new Vector2(0f, 1f));
            var marca = Ui.Caja("Umbral", barra.transform, Ui.Rojo, new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-2f, -4f), new Vector2(0f, 4f));
            marca.raycastTarget = false;
            var valor = Ui.Texto("Valor", fila, "", Pantalla.Letra(17, 22), Ui.Claro, TextAlignmentOptions.MidlineRight,
                new Vector2(inicioValor, 0f), new Vector2(inicioEstado, 1f), Vector2.zero, new Vector2(-6f, 0f));
            // En una línea: en una caja angosta, «● BAJO» o «271,5 µSv» se partían en dos; así el tamaño automático los achica
            valor.textWrappingMode = TextWrappingModes.NoWrap;
            var estado = Ui.Texto("Estado", fila, "", Pantalla.Letra(16, 22), Ui.Verde, TextAlignmentOptions.MidlineRight,
                new Vector2(inicioEstado, 0f), new Vector2(1f, 1f), Vector2.zero, Vector2.zero, negrita: true);
            estado.textWrappingMode = TextWrappingModes.NoWrap;
            var f = new Fila { id = id, umbral = umbral, relleno = (RectTransform)relleno.transform, rellenoImg = relleno, valor = valor, estado = estado, unidad = unidad };
            filas.Add(f);
            if (propia)
            {
                idPropio = id;
                this.tasaReferenciaClics = tasaReferenciaClics;
            }
            Pintar(f, valorAhora: true);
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
            foreach (var f in filas) { f.dosis = 0; f.tasa = 0; Pintar(f, valorAhora: true); }
        }

        private void Update()
        {
            if (hayValoresPendientes)
            {
                hayValoresPendientes = false;
                foreach (var f in filas) if (f.valorPendiente) PintarValor(f, false);
            }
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

        private void Pintar(Fila f, bool valorAhora = false)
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
            PintarValor(f, valorAhora);
        }

        private void PintarValor(Fila f, bool ahora)
        {
            // Dosis pequeñas en mSv se leen mejor en µSv (0,0033 mSv → 3,3 µSv)
            bool enMicro = f.unidad == "mSv" && f.dosis < 0.1;
            double v = enMicro ? f.dosis * 1000d : f.dosis;
            int decimales = v >= 10 ? 0 : v >= 1 ? 1 : 2;
            double escala = decimales == 0 ? 1d : decimales == 1 ? 10d : 100d;
            double redondeado = System.Math.Round(v * escala, System.MidpointRounding.AwayFromZero);
            long mostrado = (long)redondeado * 8 + decimales * 2 + (enMicro ? 1 : 0);
            if (mostrado == f.valorMostrado) { f.valorPendiente = false; return; }
            float ahoraT = Time.unscaledTime;
            if (!ahora && ahoraT < f.proximoValor)
            {
                f.valorPendiente = true;
                hayValoresPendientes = true;
                return;
            }
            f.valorMostrado = mostrado;
            f.valorPendiente = false;
            f.proximoValor = ahoraT + IntervaloValor;
            // Se escribe el valor ya redondeado: así el texto cambia justo cuando cambia «mostrado»
            double r = redondeado / escala;
            string numero = decimales == 0 ? r.ToString("0") : decimales == 1 ? r.ToString("0.0") : r.ToString("0.00");
            f.valor.text = numero + " " + (enMicro ? "µSv" : f.unidad);
        }
    }
}
