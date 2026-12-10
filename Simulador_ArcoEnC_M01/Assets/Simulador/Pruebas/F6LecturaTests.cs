using System.Collections.Generic;
using System.Linq;
using ArcoC.Simulador.Logica;
using NUnit.Framework;

namespace ArcoC.Simulador.Pruebas
{
    /// <summary>Reglas de los juegos de lectura de imagen rehechos en F6 (Arquitecto y Mortaja).</summary>
    public class F6LecturaTests
    {
        [Test]
        public void ElCaminoDelHazVaDelTuboAlReceptorYElMonitorSobra()
        {
            var a = new ArquitectoDelHaz("FPD");
            var mal = new Dictionary<string, string> { ["pos0"] = "tubo", ["pos1"] = "monitor", ["pos2"] = "paciente", ["pos3"] = "receptor" };
            Assert.AreEqual(ArquitectoDelHaz.ComponenteIncorrecto, a.EvaluarBloques(mal).Single().codigo);
            Assert.IsFalse(a.Etapa1Completa);
            var bien = new Dictionary<string, string> { ["pos0"] = "tubo", ["pos1"] = "colimador", ["pos2"] = "paciente", ["pos3"] = "receptor" };
            Assert.IsEmpty(a.EvaluarBloques(bien));
            Assert.IsTrue(a.Etapa1Completa);
        }

        [Test]
        public void ElLadoDelIntensificadorCambiaConElCaso()
        {
            Assert.IsTrue(new ArquitectoDelHaz("II").IntensificadorALaIzquierda);
            var fpd = new ArquitectoDelHaz("FPD");
            Assert.AreEqual(ArquitectoDelHaz.ReceptorIncorrecto, fpd.ElegirIntensificador(izquierda: true).codigo);
            Assert.IsTrue(fpd.ElegirIntensificador(izquierda: false).ok);
        }

        [Test]
        public void SobreLaLihSeColimaYSeMideSinPisarElPedal()
        {
            var a = new ArquitectoDelHaz("II");
            CollectionAssert.AreEquivalent(new[] { ArquitectoDelHaz.DisparoSinColimar, ArquitectoDelHaz.ComponenteIncorrecto }, a.EvaluarLih(false).Select(e => e.codigo).ToArray());
            a.ColimacionLih = 0.5; a.PedalPisadoEnLih = true;
            CollectionAssert.AreEqual(new[] { ArquitectoDelHaz.FluoroInnecesaria }, a.EvaluarLih(true).Select(e => e.codigo).ToArray());
            a.PedalPisadoEnLih = false;
            Assert.IsEmpty(a.EvaluarLih(true));
        }

        [Test]
        public void ElCorteDelTornilloCambiaConElCasoYHayQueVerTodos()
        {
            var cortes = new[] { "m4s3_c1", "m4s3_c2", "m4s3_c3", "m4s3_c4", "m4s3_c5", "m4s3_c6" }.Select(MortajaBarrido3D.CorteDelCaso).ToArray();
            Assert.That(cortes.All(c => c >= 2 && c <= 5));
            Assert.GreaterOrEqual(cortes.Distinct().Count(), 2, "no siempre el mismo corte");
            var m = new MortajaBarrido3D("tibioperonea", MortajaBarrido3D.CorteDelCaso("m4s3_c2"));
            for (int i = 1; i < MortajaBarrido3D.Cortes; i++) m.VerCorte(i);
            Assert.IsFalse(m.TodosLosCortesVistos);
            m.VerCorte(MortajaBarrido3D.Cortes);
            Assert.IsTrue(m.TodosLosCortesVistos);
            Assert.AreEqual(-1, new MortajaBarrido3D("ninguna", 3).CorteConTornillo);
        }
    }
}
