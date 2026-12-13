using System.Collections.Generic;
using ArcoC.Simulador.Logica;
using NUnit.Framework;
using E = ArcoC.Simulador.Logica.MezclaDeEfectos.Efecto;

namespace ArcoC.Simulador.Pruebas
{
    public class MezclaDeEfectosTests
    {
        private MezclaDeEfectos mezcla;
        private readonly List<MezclaDeEfectos.Sonido> salida = new List<MezclaDeEfectos.Sonido>();

        [SetUp]
        public void Preparar()
        {
            mezcla = new MezclaDeEfectos();
            salida.Clear();
        }

        /// <summary>Un cuadro: pide los efectos y los resuelve en el instante <paramref name="t"/>.</summary>
        private List<E> Cuadro(float t, params E[] efectos)
        {
            foreach (var e in efectos) mezcla.Pedir(e, 1f);
            salida.Clear();
            mezcla.Vencidos(t, salida);
            mezcla.Resolver(t, salida);
            return salida.ConvertAll(s => s.Efecto);
        }

        [Test]
        public void ElErrorPedidoPorElJuegoYPorElCascaronSuenaUnaVez()
        {
            CollectionAssert.AreEqual(new[] { E.Error }, Cuadro(1f, E.Error, E.Error));
        }

        [Test]
        public void UnVeredictoRepetidoEnMenosDe012SegundosNoVuelveASonar()
        {
            Cuadro(1f, E.Error);
            CollectionAssert.IsEmpty(Cuadro(1.05f, E.Error));
            CollectionAssert.AreEqual(new[] { E.Error }, Cuadro(1.2f, E.Error));
        }

        [Test]
        public void ConLaCampanaDelCasoElAciertoNoSuena()
        {
            CollectionAssert.AreEqual(new[] { E.CasoResuelto }, Cuadro(1f, E.Acierto, E.CasoResuelto));
        }

        [Test]
        public void UnAciertoSoloSiSuena()
        {
            CollectionAssert.AreEqual(new[] { E.Acierto }, Cuadro(1f, E.Acierto));
        }

        [Test]
        public void ElToqueNoSuenaEnElCuadroDeUnVeredicto()
        {
            CollectionAssert.AreEqual(new[] { E.Error }, Cuadro(1f, E.Toque, E.Error));
        }

        [Test]
        public void ElToqueSuenaComoMuchoCada45Milisegundos()
        {
            Cuadro(1f, E.Toque);
            CollectionAssert.IsEmpty(Cuadro(1.03f, E.Toque));
            CollectionAssert.AreEqual(new[] { E.Toque }, Cuadro(1.05f, E.Toque));
        }

        [Test]
        public void UnVeredictoDescartadoPorRepetidoNoTapaElToque()
        {
            Cuadro(1f, E.Error);
            CollectionAssert.AreEqual(new[] { E.Toque }, Cuadro(1.05f, E.Error, E.Toque));
        }

        [Test]
        public void UnaCampanaRepetidaNoCallaElAcierto()
        {
            Cuadro(1f, E.CasoResuelto);
            CollectionAssert.AreEqual(new[] { E.Acierto }, Cuadro(1.05f, E.Acierto, E.CasoResuelto));
        }

        [Test]
        public void ElVeredictoConElDisparoSuena012SegundosDespues()
        {
            CollectionAssert.AreEqual(new[] { E.DisparoCorto }, Cuadro(1f, E.DisparoCorto, E.Error));
            Assert.AreEqual(1, mezcla.Diferidos);
            CollectionAssert.IsEmpty(Cuadro(1.11f));
            CollectionAssert.AreEqual(new[] { E.Error }, Cuadro(1.121f));
            Assert.AreEqual(0, mezcla.Diferidos);
        }

        [Test]
        public void ElRetrasoSeCuentaDesdeElPitidoDelDisparo()
        {
            Cuadro(1f, E.DisparoCorto);
            CollectionAssert.IsEmpty(Cuadro(1.1f, E.Error));
            salida.Clear();
            mezcla.Vencidos(1.121f, salida);
            Assert.AreEqual(1, salida.Count);
            Assert.AreEqual(1.12f, salida[0].Cuando, 1e-5f, "0,02 s después del pedido, no 0,12 s");
        }

        [Test]
        public void UnVeredictoLejosDelDisparoSuenaEnSeguida()
        {
            Cuadro(1f, E.DisparoCorto);
            CollectionAssert.AreEqual(new[] { E.Error }, Cuadro(1.2f, E.Error));
        }

        [Test]
        public void DosDisparosSeguidosSuenanLosDos()
        {
            CollectionAssert.AreEqual(new[] { E.DisparoCorto }, Cuadro(1f, E.DisparoCorto));
            CollectionAssert.AreEqual(new[] { E.DisparoCorto }, Cuadro(1.05f, E.DisparoCorto));
        }

        [Test]
        public void ElCasoResueltoConDisparoEsperaYElAciertoNoSuena()
        {
            CollectionAssert.AreEqual(new[] { E.DisparoCorto }, Cuadro(1f, E.DisparoCorto, E.Acierto, E.CasoResuelto));
            CollectionAssert.AreEqual(new[] { E.CasoResuelto }, Cuadro(1.121f));
        }

        [Test]
        public void PerillaRedondeaAlPasoYQuedaDentroDelRango()
        {
            // Hombro y Codo: 10–50 en pasos de 3
            Assert.AreEqual(10f, PasoDePerilla.Ajustar(10.4f, 3f, 10f, 50f), 1e-4f, "9 queda en 10");
            Assert.AreEqual(50f, PasoDePerilla.Ajustar(49.9f, 3f, 10f, 50f), 1e-4f, "51 queda en 50");
            Assert.AreEqual(30f, PasoDePerilla.Ajustar(29.2f, 3f, 10f, 50f), 1e-4f);
            // Desafío Espinal: ±0,7 en pasos de 0,08
            Assert.AreEqual(0.7f, PasoDePerilla.Ajustar(0.69f, 0.08f, -0.7f, 0.7f), 1e-4f, "0,72 queda en 0,7");
            Assert.AreEqual(-0.7f, PasoDePerilla.Ajustar(-0.69f, 0.08f, -0.7f, 0.7f), 1e-4f);
        }
    }
}
