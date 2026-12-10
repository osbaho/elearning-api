using System.Linq;
using ArcoC.Simulador.Logica;
using NUnit.Framework;

namespace ArcoC.Simulador.Pruebas
{
    public class MunecaTests
    {
        private static string[] C(System.Collections.Generic.List<(string codigo, string mensaje)> l) => l.Select(e => e.codigo).ToArray();

        [Test]
        public void CadaPreguntaSeRespondeSoloConSuProyeccion()
        {
            var w = new MunecaMiniArco(protrusionEpl: true, invasionDruj: false, pinzasCm: new[] { 12, 18 });
            CollectionAssert.AreEqual(new[] { MunecaMiniArco.VistaIncorrecta }, C(w.Responder(PreguntaMuneca.TornilloDorsal, false)), "sin imagen");
            w.Disparar(VistaMuneca.PaInclinada11);
            Assert.IsFalse(w.MuestraTornilloDorsal, "la PA no muestra la cortical dorsal");
            CollectionAssert.AreEqual(new[] { MunecaMiniArco.VistaIncorrecta }, C(w.Responder(PreguntaMuneca.TornilloDorsal, false)));
            Assert.IsFalse(w.DorsalRespondida);

            w.Disparar(VistaMuneca.TangencialDorsal);
            Assert.IsTrue(w.MuestraTornilloDorsal);
            CollectionAssert.AreEqual(new[] { MunecaMiniArco.TornilloDorsalOmitido }, C(w.Responder(PreguntaMuneca.TornilloDorsal, false)));
            Assert.IsEmpty(w.Responder(PreguntaMuneca.TornilloDorsal, true));
            Assert.IsTrue(w.DorsalRespondida);

            CollectionAssert.AreEqual(new[] { MunecaMiniArco.VistaIncorrecta }, C(w.Responder(PreguntaMuneca.RadiocubitalDistal, false)), "la tangencial no abre la DRUJ");
            w.Disparar(VistaMuneca.Oblicua45);
            CollectionAssert.AreEqual(new[] { MunecaMiniArco.TornilloDrujOmitido }, C(w.Responder(PreguntaMuneca.RadiocubitalDistal, true)), "señalar algo que no está");
            Assert.IsEmpty(w.Responder(PreguntaMuneca.RadiocubitalDistal, false));
            Assert.IsTrue(w.PlacaTerminada);
        }

        [Test]
        public void ElToqueTieneToleranciaAlrededorDelTornillo()
        {
            var t = MunecaMiniArco.PosTornilloDorsal;
            Assert.IsTrue(MunecaMiniArco.TocaTornillo((t.x + 0.1f, t.y), t));
            Assert.IsFalse(MunecaMiniArco.TocaTornillo((t.x + 0.3f, t.y), t));
        }

        [Test]
        public void ElEscafoidesSeAlargaConCubitalYExtension()
        {
            var w = new MunecaMiniArco(false, false, null);
            Assert.IsFalse(w.UsarProyeccionEscafoides().ok, "sin disparo");
            w.DesviacionDeg = 20; w.ExtensionDeg = 0; w.DispararEscafoides();
            Assert.AreEqual(MunecaMiniArco.VistaIncorrecta, w.UsarProyeccionEscafoides().codigo);
            w.ExtensionDeg = 15; w.DispararEscafoides();
            Assert.IsTrue(w.UsarProyeccionEscafoides().ok);
        }

        [Test]
        public void ElMiniArcoMalArmadoMeteLaManoYSubeLaDosis()
        {
            var w = new MunecaMiniArco(false, false, new[] { 12, 18 }) { MiniArcoVertical = false, CirujanoLadoDetector = false, GuantePlomado = true };
            Assert.AreEqual(12, w.PinzaCm, "arranca con la primera pinza de la mesa");
            Assert.AreEqual(4, w.DispararMiniArco().Count);
            Assert.IsTrue(w.DedosEnElHaz);
            double mal = w.DosisManoRelativa;
            w.MiniArcoVertical = true; w.CirujanoLadoDetector = true; w.PinzaCm = 18; w.GuantePlomado = false;
            Assert.IsEmpty(w.DispararMiniArco());
            Assert.IsFalse(w.DedosEnElHaz);
            Assert.AreEqual(1d, w.DosisManoRelativa);
            Assert.Greater(mal, 100d);
        }
    }
}
