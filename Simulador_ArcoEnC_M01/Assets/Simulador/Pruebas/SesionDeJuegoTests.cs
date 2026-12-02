using System.Collections.Generic;
using ArcoC.Simulador.Logica;
using NUnit.Framework;

namespace ArcoC.Simulador.Pruebas
{
    public class SesionDeJuegoTests
    {
        private static SesionDeJuego ConCaso(int casos = 3, ReferenciaExperta referencia = default)
        {
            var s = new SesionDeJuego(casos);
            s.IniciarCaso("c1", "Caso 1", referencia);
            return s;
        }

        [Test]
        public void CasoResueltoSinReferenciaDa25MasBonoCompleto()
        {
            var s = ConCaso();
            s.ResolverCaso();
            Assert.AreEqual(ReglasDePuntaje.PuntosPorCaso + ReglasDePuntaje.BonoMaximo, s.Puntaje);
        }

        [Test]
        public void TresCasosPerfectosDan100()
        {
            var s = new SesionDeJuego(3);
            for (int i = 0; i < 3; i++)
            {
                s.IniciarCaso("c" + i, "Caso", new ReferenciaExperta(3, 0.02));
                s.RegistrarDisparo();
                s.SumarDosis(0.01, 1);
                s.ResolverCaso();
            }
            s.Terminar();
            Assert.AreEqual(100, s.Puntaje);
            Assert.IsTrue(s.Aprobada);
        }

        [Test]
        public void UnErrorAlPrincipioSiCuesta()
        {
            var s = ConCaso();
            s.AnotarError("X", "error");
            Assert.AreEqual(0, s.Puntaje, "con el puntaje en 0 el descuento queda como deuda");
            s.ResolverCaso();
            Assert.AreEqual(ReglasDePuntaje.PuntosPorCaso + ReglasDePuntaje.BonoMaximo - ReglasDePuntaje.Penalizacion, s.Puntaje);
        }

        [Test]
        public void IntentoConVariosErroresDescuentaUnaVezYLosAnotaTodos()
        {
            var s = ConCaso();
            s.ResolverCaso();
            int antes = s.Puntaje;
            s = ConCaso();
            s.AnotarIntentoFallido(new List<(string, string)> { ("A", "a"), ("B", "b"), ("C", "c") });
            Assert.AreEqual(3, s.Errores.Count);
            Assert.AreEqual(1, s.FallosSeguidos);
            s.ResolverCaso();
            Assert.AreEqual(antes - ReglasDePuntaje.Penalizacion, s.Puntaje);
        }

        [Test]
        public void TutorAlTercerIntentoFallidoUnaSolaVezPorCaso()
        {
            var s = ConCaso();
            int veces = 0;
            s.TutorSolicitado += () => veces++;
            s.AnotarError("X", "1");
            s.AnotarError("X", "2");
            Assert.AreEqual(0, veces);
            s.AnotarError("X", "3");
            Assert.AreEqual(1, veces);
            Assert.IsTrue(s.TutorActivo);
            s.AnotarError("X", "4");
            Assert.AreEqual(1, veces, "no se repite en el mismo caso");

            s.ResolverCaso();
            s.IniciarCaso("c2", "Caso 2", default);
            Assert.IsFalse(s.TutorActivo, "cada caso empieza sin tutor");
            s.AnotarError("X", "1"); s.AnotarError("X", "2"); s.AnotarError("X", "3");
            Assert.AreEqual(2, veces);
        }

        [Test]
        public void ElErrorQueActivaElTutorQuedaAnotado()
        {
            var s = ConCaso();
            s.AnotarError("X", "1"); s.AnotarError("X", "2"); s.AnotarError("X", "3");
            Assert.AreEqual(3, s.Errores.Count);
        }

        [Test]
        public void BonoBajaHastaCeroAlDobleDeLaReferencia()
        {
            var r = new ReferenciaExperta(4, 0);
            Assert.AreEqual(8, ReglasDePuntaje.BonoEficiencia(4, 0, r));
            Assert.AreEqual(4, ReglasDePuntaje.BonoEficiencia(6, 0, r));
            Assert.AreEqual(0, ReglasDePuntaje.BonoEficiencia(8, 0, r));
            Assert.AreEqual(0, ReglasDePuntaje.BonoEficiencia(20, 0, r));
        }

        [Test]
        public void BonoTomaLaPeorMedida()
        {
            var r = new ReferenciaExperta(4, 0.1);
            Assert.AreEqual(0, ReglasDePuntaje.BonoEficiencia(2, 0.2, r), "pocos disparos no compensan el doble de dosis");
        }

        [Test]
        public void SinTodosLosCasosNoAprueba()
        {
            var s = ConCaso(3);
            s.ResolverCaso();
            s.Terminar();
            Assert.IsFalse(s.Aprobada);
        }

        [Test]
        public void ElTiempoCongeladoNoAvanza()
        {
            var s = ConCaso();
            s.Avanzar(2);
            s.CongelarTiempo(true);
            s.Avanzar(15);
            s.CongelarTiempo(false);
            s.Avanzar(1);
            Assert.AreEqual(3, s.Segundos, 1e-9);
        }

        [Test]
        public void ElErrorLlevaElCasoYElSegundo()
        {
            var s = ConCaso();
            s.Avanzar(12.5);
            s.AnotarError("CH_NOISY", "ruido");
            Assert.AreEqual("c1", s.Errores[0].CasoId);
            Assert.AreEqual(12.5, s.Errores[0].Segundo, 1e-9);
        }

        [Test]
        public void NoSePuedeSaltarUnCasoSinResolver()
        {
            var s = ConCaso();
            Assert.Throws<System.InvalidOperationException>(() => s.IniciarCaso("c2", "", default));
        }

        [Test]
        public void InversoDelCuadrado()
        {
            Assert.AreEqual(0.25, FisicaDeDosis.InversoDelCuadrado(1, 1, 2), 1e-9);
            Assert.AreEqual(4, FisicaDeDosis.InversoDelCuadrado(1, 1, 0.5), 1e-9);
        }

        [Test]
        public void ClicsMasSeguidosConMasTasa()
        {
            Assert.Less(FisicaDeDosis.IntervaloEntreClics(2, 1), FisicaDeDosis.IntervaloEntreClics(1, 1));
            Assert.AreEqual(double.PositiveInfinity, FisicaDeDosis.IntervaloEntreClics(0, 1));
        }
    }
}
