using System.Linq;
using ArcoC.Simulador.Logica;
using NUnit.Framework;

namespace ArcoC.Simulador.Pruebas
{
    public class DictadoTests
    {
        [Test]
        public void OrdenVagaMuevePocoYAlAzar_ExactaMueveLoPedido()
        {
            var a = new EstadoArcoCinematografico();
            var vaga = new OrdenDictada { Movimiento = MovimientoArco.Vago, Direccion = DireccionAnatomica.Vaga, Magnitud = 0 };
            Assert.IsTrue(vaga.EsVaga);
            a.Aplicar(vaga, 1);
            Assert.AreNotEqual(0d, a.LongitudinalCm);
            Assert.AreNotEqual(0d, a.OrbitalGrados);

            var b = new EstadoArcoCinematografico();
            var exacta = new OrdenDictada
            {
                Movimiento = MovimientoArco.TraslacionLongitudinal,
                Direccion = DireccionAnatomica.Cefalico,
                Magnitud = 5,
            };
            Assert.IsFalse(exacta.EsVaga);
            b.Aplicar(exacta);
            Assert.AreEqual(5d, b.LongitudinalCm, 1e-9);
            StringAssert.Contains("5 cm", exacta.TextoTecnologo());
        }

        [Test]
        public void ComandoIsocentro_OrdenAmbiguaYDireccionErroneaDanSusCodigos()
        {
            var c = new ComandoIsocentro(MovimientoArco.TraslacionLongitudinal, DireccionAnatomica.Cefalico, 5);
            var errVaga = c.DictarYDisparar(new OrdenDictada { Movimiento = MovimientoArco.Vago, Direccion = DireccionAnatomica.Vaga, Magnitud = 0 });
            Assert.AreEqual(new[] { ComandoIsocentro.OrdenAmbigua }, errVaga.Select(x => x.codigo).ToArray());
            Assert.IsFalse(c.Resuelto);

            var errDir = c.DictarYDisparar(new OrdenDictada
            {
                Movimiento = MovimientoArco.TraslacionLongitudinal,
                Direccion = DireccionAnatomica.Caudal,
                Magnitud = 5,
            });
            Assert.AreEqual(new[] { ComandoIsocentro.DireccionErronea }, errDir.Select(x => x.codigo).ToArray());
            Assert.IsFalse(c.Resuelto);
        }

        [Test]
        public void ComandoIsocentro_OrdenExactaResuelveEnUnDisparoYPresupuestoAgotadoMarcaError()
        {
            var c = new ComandoIsocentro(MovimientoArco.RotacionOrbital, DireccionAnatomica.ApALateral, 30, presupuestoDisparos: 2);
            var err = c.DictarYDisparar(new OrdenDictada
            {
                Movimiento = MovimientoArco.RotacionOrbital,
                Direccion = DireccionAnatomica.ApALateral,
                Magnitud = 30,
            });
            Assert.IsEmpty(err);
            Assert.IsTrue(c.Resuelto);
            Assert.AreEqual(1, c.Disparos);

            var c2 = new ComandoIsocentro(MovimientoArco.Angulacion, DireccionAnatomica.Cefalico, 20, presupuestoDisparos: 1);
            var err2 = c2.DictarYDisparar(new OrdenDictada
            {
                Movimiento = MovimientoArco.Angulacion,
                Direccion = DireccionAnatomica.Caudal,
                Magnitud = 10,
            });
            CollectionAssert.AreEquivalent(new[] { ComandoIsocentro.DireccionErronea, ComandoIsocentro.PresupuestoAgotado }, err2.Select(x => x.codigo).ToArray());
        }

        [Test]
        public void NavegadorDelArco_RecorreCuatroEtapasYDetectaErrores()
        {
            var nav = new NavegadorDelArco("HorizontalExtension", manosALaDerecha: true,
                MovimientoArco.TraslacionLongitudinal, DireccionAnatomica.Cefalico, 5);

            var fMal = nav.LiberarFreno("OrbitalRotation");
            Assert.IsFalse(fMal.ok);
            Assert.AreEqual(NavegadorDelArco.FrenoIncorrecto, fMal.codigo);
            Assert.AreEqual(EtapaNavegador.Freno, nav.Etapa);

            var fOk = nav.LiberarFreno("HorizontalExtension");
            Assert.IsTrue(fOk.ok);
            Assert.AreEqual(EtapaNavegador.Rodeo, nav.Etapa);

            var choco = nav.MoverArco(nav.ObstaculoMesa);
            Assert.IsTrue(choco.choco);
            Assert.AreEqual(EtapaNavegador.Rodeo, nav.Etapa);

            var llego = nav.MoverArco(new Pos(0, 0));
            Assert.IsFalse(llego.choco);
            Assert.IsTrue(llego.llego);
            Assert.AreEqual(EtapaNavegador.Manos, nav.Etapa);

            nav.FijarAnguloManos(10);
            var mMal = nav.VerificarManos();
            Assert.IsFalse(mMal.ok);
            Assert.AreEqual(NavegadorDelArco.ManosEnElHaz, mMal.codigo);

            nav.FijarAnguloManos(-16);
            var mOk = nav.VerificarManos();
            Assert.IsTrue(mOk.ok);
            Assert.AreEqual(EtapaNavegador.Dictado, nav.Etapa);

            var errVago = nav.DictarFinal(new OrdenDictada { Movimiento = MovimientoArco.Vago, Direccion = DireccionAnatomica.Vaga });
            Assert.AreEqual(new[] { NavegadorDelArco.OrdenAmbigua }, errVago.Select(x => x.codigo).ToArray());

            var nav2 = new NavegadorDelArco("HorizontalExtension", manosALaDerecha: true,
                MovimientoArco.TraslacionLongitudinal, DireccionAnatomica.Cefalico, 5);
            nav2.LiberarFreno("HorizontalExtension");
            nav2.MoverArco(new Pos(0, 0));
            nav2.FijarAnguloManos(-16);
            nav2.VerificarManos();
            var errOk = nav2.DictarFinal(new OrdenDictada
            {
                Movimiento = MovimientoArco.TraslacionLongitudinal,
                Direccion = DireccionAnatomica.Cefalico,
                Magnitud = 5,
            });
            Assert.IsEmpty(errOk);
            Assert.AreEqual(EtapaNavegador.Completado, nav2.Etapa);
        }
    }
}
