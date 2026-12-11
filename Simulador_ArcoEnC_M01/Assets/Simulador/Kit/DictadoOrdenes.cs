using System;
using ArcoC.Simulador.Logica;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ArcoC.Simulador.Kit
{
    /// <summary>
    /// Kit K4: Dictado de órdenes en bucle cerrado (docs/rediseno_minijuegos.md).
    /// Tres columnas (movimiento, dirección anatómica y magnitud) con opciones reales y trampas coloquiales.
    /// Al dictar, el tecnólogo repite la orden para cerrar el bucle.
    /// </summary>
    public class DictadoOrdenes : MonoBehaviour
    {
        private static readonly (MovimientoArco mov, string etiqueta)[] Movimientos =
        {
            (MovimientoArco.TraslacionLongitudinal, "Traslación longitudinal"),
            (MovimientoArco.TraslacionHorizontal, "Traslación horizontal"),
            (MovimientoArco.ElevacionVertical, "Elevación vertical"),
            (MovimientoArco.RotacionOrbital, "Rotación orbital"),
            (MovimientoArco.Angulacion, "Angulación"),
            (MovimientoArco.WigWag, "Wig-wag"),
            (MovimientoArco.Vago, "«Moverlo un poco»"),
        };

        private static readonly (DireccionAnatomica dir, string etiqueta)[] Direcciones =
        {
            (DireccionAnatomica.Cefalico, "Cefálico (cabeza)"),
            (DireccionAnatomica.Caudal, "Caudal (pies)"),
            (DireccionAnatomica.IzquierdaPaciente, "Izquierda paciente"),
            (DireccionAnatomica.DerechaPaciente, "Derecha paciente"),
            (DireccionAnatomica.Superior, "Arriba (superior)"),
            (DireccionAnatomica.Inferior, "Abajo (inferior)"),
            (DireccionAnatomica.ApALateral, "AP → Lateral"),
            (DireccionAnatomica.LateralAAp, "Lateral → AP"),
            (DireccionAnatomica.Vaga, "«Hacia mí / allá»"),
        };

        private static readonly (double mag, string etiqueta)[] Magnitudes =
        {
            (2, "2 cm"), (3, "3 cm"), (4, "4 cm"), (5, "5 cm"), (8, "8 cm"),
            (15, "15°"), (20, "20°"), (25, "25°"), (30, "30°"), (35, "35°"), (45, "45°"),
            (0, "«Un pelo»"),
        };

        private int iMov, iDir, iMag;
        private TMP_Text txtMov, txtDir, txtMag, txtTecnologo, txtMeta;
        private Button bDictar;
        private Button[] botonesCiclo;

        public event Action<OrdenDictada> AlDictar;

        public OrdenDictada OrdenActual => new OrdenDictada
        {
            Movimiento = Movimientos[iMov].mov,
            Direccion = Direcciones[iDir].dir,
            Magnitud = Magnitudes[iMag].mag,
        };

        public static DictadoOrdenes Crear(Transform padre, string titulo, Vector2 aMin, Vector2 aMax, string textoBoton = "DICTAR Y DISPARAR")
        {
            var caja = Ui.Caja("DictadoK4", padre, Ui.Panel, aMin, aMax);
            var d = caja.gameObject.AddComponent<DictadoOrdenes>();
            d.Armar(caja.transform, titulo, textoBoton);
            return d;
        }

        private void Armar(Transform raiz, string titulo, string textoBoton)
        {
            Ui.Texto("Titulo", raiz, titulo, 17, Ui.Cian, TextAlignmentOptions.TopLeft,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(14f, -30f), new Vector2(-14f, -6f), negrita: true);

            txtMov = FilaSelector(raiz, "1. MOVIMIENTO", 0.72f, 0.90f, -1, () => { iMov = (iMov + Movimientos.Length - 1) % Movimientos.Length; Pintar(); },
                () => { iMov = (iMov + 1) % Movimientos.Length; Pintar(); }, out var bm1, out var bm2);
            txtDir = FilaSelector(raiz, "2. DIRECCIÓN ANATÓMICA", 0.52f, 0.70f, -1, () => { iDir = (iDir + Direcciones.Length - 1) % Direcciones.Length; Pintar(); },
                () => { iDir = (iDir + 1) % Direcciones.Length; Pintar(); }, out var bd1, out var bd2);
            txtMag = FilaSelector(raiz, "3. MAGNITUD", 0.32f, 0.50f, -1, () => { iMag = (iMag + Magnitudes.Length - 1) % Magnitudes.Length; Pintar(); },
                () => { iMag = (iMag + 1) % Magnitudes.Length; Pintar(); }, out var bg1, out var bg2);
            botonesCiclo = new[] { bm1, bm2, bd1, bd2, bg1, bg2 };

            bDictar = Ui.BotonAnclado("Dictar", raiz, textoBoton, Ui.Accion, () => AlDictar?.Invoke(OrdenActual),
                new Vector2(0.04f, 0.16f), new Vector2(0.96f, 0.29f), Vector2.zero, Vector2.zero, 19);

            txtTecnologo = Ui.Texto("Tecnologo", raiz, "Tecnólogo: esperando orden en bucle cerrado…", 15, Ui.TextoTenue, TextAlignmentOptions.MidlineLeft,
                new Vector2(0.04f, 0.02f), new Vector2(0.96f, 0.14f));
            txtMeta = Ui.Texto("MetaTutor", raiz, "", 14, Ui.Verde, TextAlignmentOptions.TopRight,
                new Vector2(0.35f, 0.90f), new Vector2(0.97f, 0.99f));
            txtMeta.gameObject.SetActive(false);

            Reiniciar();
        }

        private static TMP_Text FilaSelector(Transform raiz, string etiqueta, float y0, float y1, int _, UnityEngine.Events.UnityAction ant, UnityEngine.Events.UnityAction sig, out Button bAnt, out Button bSig)
        {
            Ui.Texto("Lbl_" + etiqueta, raiz, etiqueta, 13, Ui.TextoTenue, TextAlignmentOptions.TopLeft,
                new Vector2(0.04f, y0), new Vector2(0.96f, y1), new Vector2(2f, 0f), new Vector2(-2f, -2f), negrita: true);
            bAnt = Ui.BotonAnclado("Ant", raiz, "◄", Ui.Boton, ant,
                new Vector2(0.04f, y0), new Vector2(0.16f, y1 - 0.05f), Vector2.zero, Vector2.zero, 18);
            var valor = Ui.Texto("Val", raiz, "", 17, Ui.Claro, TextAlignmentOptions.Center,
                new Vector2(0.17f, y0), new Vector2(0.83f, y1 - 0.05f), negrita: true);
            bSig = Ui.BotonAnclado("Sig", raiz, "►", Ui.Boton, sig,
                new Vector2(0.84f, y0), new Vector2(0.96f, y1 - 0.05f), Vector2.zero, Vector2.zero, 18);
            return valor;
        }

        /// <summary>
        /// Pruebas automatizadas (PuenteDePruebas): recorre las tres columnas con ◄/► hasta la orden pedida y
        /// la dicta, como lo haría el estudiante.
        /// </summary>
        public System.Collections.IEnumerator SimularDictado(MovimientoArco mov, DireccionAnatomica dir, double mag)
        {
            for (int n = 0; n < Movimientos.Length && Movimientos[iMov].mov != mov; n++) { botonesCiclo[1].onClick.Invoke(); yield return new WaitForSeconds(0.08f); }
            for (int n = 0; n < Direcciones.Length && Direcciones[iDir].dir != dir; n++) { botonesCiclo[3].onClick.Invoke(); yield return new WaitForSeconds(0.08f); }
            int mejor = 0;
            for (int i = 0; i < Magnitudes.Length; i++)
                if (Magnitudes[i].mag > 0 && System.Math.Abs(Magnitudes[i].mag - mag) < System.Math.Abs(Magnitudes[mejor].mag - mag)) mejor = i;
            for (int n = 0; n < Magnitudes.Length && iMag != mejor; n++) { botonesCiclo[5].onClick.Invoke(); yield return new WaitForSeconds(0.08f); }
            yield return new WaitForSeconds(0.3f);
            bDictar.onClick.Invoke();
        }

        public void Reiniciar()
        {
            iMov = 0;
            iDir = 0;
            iMag = 3; // 5 cm
            txtTecnologo.text = "Tecnólogo: esperando orden en bucle cerrado…";
            txtTecnologo.color = Ui.TextoTenue;
            OcultarMeta();
            Pintar();
        }

        public void MostrarRespuestaTecnologo(string texto, bool esVaga)
        {
            txtTecnologo.text = texto;
            txtTecnologo.color = esVaga ? Ui.Ambar : Ui.Verde;
        }

        public void MostrarMeta(string texto)
        {
            txtMeta.text = texto;
            txtMeta.gameObject.SetActive(true);
        }

        public void OcultarMeta() => txtMeta.gameObject.SetActive(false);

        public void Habilitar(bool activo)
        {
            if (bDictar != null) bDictar.interactable = activo;
            if (botonesCiclo != null) foreach (var b in botonesCiclo) if (b != null) b.interactable = activo;
        }

        private void Pintar()
        {
            txtMov.text = Movimientos[iMov].etiqueta;
            txtDir.text = Direcciones[iDir].etiqueta;
            txtMag.text = Magnitudes[iMag].etiqueta;
        }
    }
}
