using System.Linq;
using ArcoC.Simulador.Logica;
using NUnit.Framework;

namespace ArcoC.Simulador.Pruebas
{
    public class ControlDelHazTests
    {
        // Hombro de adulto (banco m1_s2): kVp 65–75, mA 2,0–3,5, colimación hasta 40 %, 14 cm
        private static readonly CasoDeHaz Hombro = new CasoDeHaz(65, 75, 2.0, 3.5, 0.4, 14);

        private static string[] Codigos(TecnicaDisparo t, double segundos = 0.6) =>
            ControlDelHaz.Evaluar(Hombro, t, segundos).Select(e => e.codigo).ToArray();

        [Test]
        public void TecnicaJustaNoTieneErrores()
        {
            Assert.IsEmpty(Codigos(new TecnicaDisparo(70, 2.8, 0.35, true)));
            Assert.IsEmpty(Codigos(ControlDelHaz.TecnicaExperta(Hombro)));
        }

        [Test]
        public void CadaParametroFueraDeRangoTieneSuCodigo()
        {
            CollectionAssert.AreEqual(new[] { ControlDelHaz.Subpenetrada }, Codigos(new TecnicaDisparo(60, 2.8, 0.35, true)));
            CollectionAssert.AreEqual(new[] { ControlDelHaz.Lavada }, Codigos(new TecnicaDisparo(85, 2.8, 0.35, true)));
            CollectionAssert.AreEqual(new[] { ControlDelHaz.Ruidosa }, Codigos(new TecnicaDisparo(70, 1.2, 0.35, true)));
            CollectionAssert.AreEqual(new[] { ControlDelHaz.DosisDeMas }, Codigos(new TecnicaDisparo(70, 4.5, 0.35, true)));
            CollectionAssert.AreEqual(new[] { ControlDelHaz.SinColimar }, Codigos(new TecnicaDisparo(70, 2.8, 1.0, true)));
            CollectionAssert.AreEqual(new[] { ControlDelHaz.SinPasoAtras }, Codigos(new TecnicaDisparo(70, 2.8, 0.35, false)));
            CollectionAssert.AreEqual(new[] { ControlDelHaz.DosisDeMas }, Codigos(new TecnicaDisparo(70, 2.8, 0.35, true), 2.5));
        }

        [Test]
        public void ElPrimerDisparoTipicoJuntaVariosErrores()
        {
            // Valores con que arranca la consola: campo abierto y junto al paciente
            var c = Codigos(new TecnicaDisparo(60, 1.5, 1.0, false));
            CollectionAssert.AreEquivalent(new[] { ControlDelHaz.Subpenetrada, ControlDelHaz.Ruidosa, ControlDelHaz.SinColimar, ControlDelHaz.SinPasoAtras }, c);
        }

        [Test]
        public void PasoAtrasEsUnCuartoYColimarBajaLaDispersion()
        {
            var cerca = new TecnicaDisparo(70, 2.8, 0.35, false);
            var lejos = new TecnicaDisparo(70, 2.8, 0.35, true);
            Assert.AreEqual(0.25, ControlDelHaz.TasaOperadorMsv(Hombro, lejos) / ControlDelHaz.TasaOperadorMsv(Hombro, cerca), 1e-9);

            var abierto = new TecnicaDisparo(70, 2.8, 1.0, true);
            Assert.Greater(ControlDelHaz.TasaOperadorMsv(Hombro, abierto), ControlDelHaz.TasaOperadorMsv(Hombro, lejos) * 1.5);
        }

        [Test]
        public void MasMaYMasKvpEsMasDosisParaElPaciente()
        {
            Assert.AreEqual(2.0, ControlDelHaz.TasaPacienteMGy(new TecnicaDisparo(70, 4, 1, true)) / ControlDelHaz.TasaPacienteMGy(new TecnicaDisparo(70, 2, 1, true)), 1e-9);
            Assert.Greater(ControlDelHaz.TasaPacienteMGy(new TecnicaDisparo(90, 2, 1, true)), ControlDelHaz.TasaPacienteMGy(new TecnicaDisparo(70, 2, 1, true)));
        }

        [Test]
        public void LaReferenciaEsUnDisparoExpertoYElPacienteGruesoDispersaMas()
        {
            var r = ControlDelHaz.Referencia(Hombro);
            Assert.AreEqual(1, r.Disparos);
            Assert.Greater(r.DosisMsv, 0);

            var obeso = new CasoDeHaz(72, 82, 2.5, 4.0, 0.4, 20);
            Assert.Greater(ControlDelHaz.Referencia(obeso).DosisMsv, r.DosisMsv);
        }

        [Test]
        public void ElAnodoSeCalientaConElPedalYSeEnfriaEnReposo()
        {
            var pelvis = new TecnicaDisparo(92, 5.5, 0.35, true);
            double calor = 0;
            for (int i = 0; i < 60; i++) calor = ControlDelHaz.Calentar(calor, pelvis, 0.1); // 6 s de pedal
            Assert.Greater(calor, 100, "6 s seguidos en una pelvis deben bloquear el ánodo");

            double unDisparo = ControlDelHaz.Calentar(0, pelvis, ControlDelHaz.SegundosDeReferencia);
            Assert.Less(unDisparo, 15, "un disparo justo no debe acercarse al bloqueo");

            Assert.AreEqual(0, ControlDelHaz.Enfriar(5, 10));
            Assert.AreEqual(97, ControlDelHaz.Enfriar(100, 1), 1e-9);
        }

        [Test]
        public void LaImagenJustaTieneMasContrasteQueLaSubpenetradaYLaLavada()
        {
            float[] Img(double kvp) => ImagenFluoroscopica.Generar(ImagenFluoroscopica.Hombro, 14,
                ControlDelHaz.Calidad(Hombro, new TecnicaDisparo(kvp, 2.8, 0.9, true)), 64);
            double justa = ImagenFluoroscopica.Contraste(Img(70));
            Assert.Greater(justa, ImagenFluoroscopica.Contraste(Img(55)) * 1.2, "subpenetrada");
            Assert.Greater(justa, ImagenFluoroscopica.Contraste(Img(95)) * 1.2, "lavada");
        }

        [Test]
        public void PocoMaDaRuidoYLaColimacionRecortaElCampo()
        {
            var q = ControlDelHaz.Calidad(Hombro, new TecnicaDisparo(70, 1.0, 0.5, true));
            Assert.Greater(q.Ruido, 0.15);
            var img = ImagenFluoroscopica.Generar(ImagenFluoroscopica.Pelvis, 24, q, 64);
            Assert.AreEqual(0.02f, img[0], 1e-6, "esquina tapada por los obturadores");
            Assert.AreEqual(64 * 64, img.Length);
            foreach (var p in ImagenFluoroscopica.Plantillas)
                Assert.DoesNotThrow(() => ImagenFluoroscopica.Generar(p, 15, q, 32));
        }
    }
}
