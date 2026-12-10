using System.Linq;
using ArcoC.Simulador.Logica;
using NUnit.Framework;

namespace ArcoC.Simulador.Pruebas
{
    public class OrtogonalidadTests
    {
        private static string[] Codigos(OrtogonalidadLaser o, bool aprobar) => o.Decidir(aprobar).Select(e => e.codigo).ToArray();

        [Test]
        public void EnRodillaElLaserAhorraDisparosYEnCaderaObesaDesvia()
        {
            var o = new OrtogonalidadLaser(caderaObesa: true, errorCondilarInicialDeg: 12, desplazamientoOcultoMm: 4);
            Assert.Less(o.CentrarRodilla(MetodoDeCentrado.Laser).disparos, o.CentrarRodilla(MetodoDeCentrado.ReparosOseos).disparos);
            var laser = o.CentrarCadera(MetodoDeCentrado.Laser);
            Assert.AreEqual(OrtogonalidadLaser.LaserEnCadera, laser.codigo);
            Assert.IsFalse(o.CaderaCentrada);
            Assert.IsNull(o.CentrarCadera(MetodoDeCentrado.ReparosOseos).codigo);
            Assert.IsTrue(o.CentradoCompleto);

            var delgada = new OrtogonalidadLaser(caderaObesa: false, errorCondilarInicialDeg: 8, desplazamientoOcultoMm: 0);
            Assert.IsNull(delgada.CentrarCadera(MetodoDeCentrado.Laser).codigo, "en paciente delgado el láser no es error, solo no ayuda");
        }

        [Test]
        public void AprobarConLaAPSolaOConDobleContornoEsError()
        {
            var o = new OrtogonalidadLaser(false, 12, 4);
            CollectionAssert.AreEqual(new[] { OrtogonalidadLaser.UnSoloPlano }, Codigos(o, true), "sin imagen");
            o.Disparar(); // AP
            CollectionAssert.AreEqual(new[] { OrtogonalidadLaser.UnSoloPlano }, Codigos(o, true));
            o.Vista = VistaRodilla.Lateral;
            o.Disparar(); // lateral con 12° de error
            CollectionAssert.AreEqual(new[] { OrtogonalidadLaser.DisparoCiego }, Codigos(o, true));
        }

        [Test]
        public void ConLateralVerdaderaSeDecidePorElDesplazamiento()
        {
            var o = new OrtogonalidadLaser(false, 12, 4);
            o.Vista = VistaRodilla.Lateral;
            for (int i = 0; i < 3; i++) o.RotarPierna(-1);
            Assert.IsTrue(o.CondilosSuperpuestos);
            Assert.IsNull(o.UltimaVista, "rotar invalida la última imagen");
            o.Disparar();
            Assert.IsTrue(o.HuboLateralVerdadera);
            CollectionAssert.AreEqual(new[] { OrtogonalidadLaser.UnSoloPlano }, Codigos(o, true));
            Assert.IsEmpty(Codigos(o, false));

            var alineada = new OrtogonalidadLaser(false, -8, 0) { Vista = VistaRodilla.Lateral };
            alineada.RotarPierna(1); alineada.RotarPierna(1);
            alineada.Disparar();
            Assert.IsEmpty(Codigos(alineada, true));
            CollectionAssert.AreEqual(new[] { OrtogonalidadLaser.CorreccionInnecesaria }, Codigos(alineada, false));
        }

        [Test]
        public void RotarElArcoPierdeElCentradoYEsError()
        {
            var o = new OrtogonalidadLaser(false, 8, 0);
            o.CentrarRodilla(MetodoDeCentrado.Laser);
            Assert.AreEqual(OrtogonalidadLaser.MovioTodoElArco, o.RotarArco().codigo);
            Assert.IsFalse(o.RodillaCentrada);
            Assert.AreEqual(4, OrtogonalidadLaser.Referencia().Disparos);
        }
    }
}
