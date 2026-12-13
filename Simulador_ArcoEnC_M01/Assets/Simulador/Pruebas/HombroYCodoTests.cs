using ArcoC.Simulador.Logica;
using NUnit.Framework;
using Toque = ArcoC.Simulador.Logica.HombroYCodo.Toque;

namespace ArcoC.Simulador.Pruebas
{
    /// <summary>Falsa alarma de Hombro y Codo (F7, decisión D2 del 2026-12-12) y las tres opciones de la lateral del codo (F7).</summary>
    public class HombroYCodoTests
    {
        private static readonly (float x, float y) Punta = HombroYCodo.PosPuntaCalcar;

        private static HombroYCodo ConTornilloQueAsoma(int rotacion = 30) =>
            new HombroYCodo(35, perforacionCalcar: true, codoPuedeFlexionar: true) { RotacionHumeroDeg = rotacion };

        [Test]
        public void UnCasoBienResueltoSeñalaLaPuntaSinFalsasAlarmas()
        {
            var hc = ConTornilloQueAsoma();
            hc.AnguloGrasheyDeg = 35;
            Assert.IsTrue(hc.VerificarGrashey().ok);
            Assert.AreEqual(Toque.SobreLaPunta, hc.ClasificarToque(Punta.x, Punta.y));
            Assert.IsTrue(hc.EvaluarCalcar(true, true).ok);
            Assert.IsTrue(hc.EvaluarLateralCodo(LateralCodo.FlexionarCodo).ok);
        }

        [Test]
        public void LaLateralDelCodoTieneTresOpciones()
        {
            var flexiona = new HombroYCodo(35, perforacionCalcar: false, codoPuedeFlexionar: true);
            var noFlexiona = new HombroYCodo(35, perforacionCalcar: false, codoPuedeFlexionar: false);
            // Rotar el arco con la mesa puesta choca siempre, se pueda flexionar el codo o no
            foreach (var h in new[] { flexiona, noFlexiona })
            {
                var r = h.EvaluarLateralCodo(LateralCodo.RotarArco);
                Assert.IsFalse(r.ok);
                Assert.AreEqual(HombroYCodo.ColisionCodo, r.codigo);
            }
            Assert.IsTrue(flexiona.EvaluarLateralCodo(LateralCodo.FlexionarCodo).ok);
            Assert.AreEqual(HombroYCodo.ColisionCodo, flexiona.EvaluarLateralCodo(LateralCodo.RetirarMesaYRotar).codigo);
            Assert.AreEqual(HombroYCodo.ColisionCodo, noFlexiona.EvaluarLateralCodo(LateralCodo.FlexionarCodo).codigo);
            Assert.IsTrue(noFlexiona.EvaluarLateralCodo(LateralCodo.RetirarMesaYRotar).ok);
        }

        [Test]
        public void TocarDondeNoAsomaNingunTornilloEsFalsaAlarma()
        {
            var sinPerforacion = new HombroYCodo(35, perforacionCalcar: false, codoPuedeFlexionar: true) { RotacionHumeroDeg = 30 };
            Assert.AreEqual(Toque.FalsaAlarma, sinPerforacion.ClasificarToque(Punta.x, Punta.y), "sin tornillo que asome");

            var sinRotar = ConTornilloQueAsoma(rotacion: 10);
            Assert.AreEqual(Toque.FalsaAlarma, sinRotar.ClasificarToque(Punta.x, Punta.y), "con poca rotación todavía no asoma");

            var hc = ConTornilloQueAsoma();
            Assert.AreEqual(Toque.FalsaAlarma, hc.ClasificarToque(0.45f, -0.2f), "un tornillo de la placa, dentro del hueso");

            var r = HombroYCodo.EvaluarFalsaAlarma();
            Assert.IsFalse(r.ok);
            Assert.AreEqual(HombroYCodo.FalsaAlarma, r.codigo);
            StringAssert.DoesNotContain("rota", r.mensaje.ToLowerInvariant(), "el mensaje no insinúa que haya un tornillo en otro ángulo");
        }

        [Test]
        public void CercaDeLaPuntaVisibleSoloSePidePrecisionYFueraDelCampoNoCuenta()
        {
            var hc = ConTornilloQueAsoma();
            Assert.AreEqual(Toque.CercaDeLaPunta, hc.ClasificarToque(Punta.x + 0.2f, Punta.y));
            var b = HombroYCodo.PosBaseCalcar;
            Assert.AreEqual(Toque.CercaDeLaPunta, hc.ClasificarToque(b.x, b.y), "sobre el tornillo que asoma, cerca de su base");
            Assert.AreEqual(Toque.FalsaAlarma, ConTornilloQueAsoma(rotacion: 10).ClasificarToque(b.x, b.y), "ahí no se ve ningún tornillo");
            Assert.AreEqual(Toque.FueraDelCampo, hc.ClasificarToque(0.95f, 0.6f), "el anillo negro alrededor de la imagen");
        }

        [Test]
        public void TresFalsasAlarmasLlamanAlTutorYDescuentan()
        {
            var s = new SesionDeJuego(3);
            s.IniciarCaso("c1", "Caso 1", HombroYCodo.Referencia());
            int tutor = 0;
            s.TutorSolicitado += () => tutor++;
            var r = HombroYCodo.EvaluarFalsaAlarma();
            for (int i = 0; i < 3; i++) s.AnotarIntentoFallido(new[] { (r.codigo, r.mensaje) });
            Assert.AreEqual(1, tutor, "al tercer intento fallido");
            Assert.AreEqual(3, s.Errores.Count);
            s.ResolverCaso();
            Assert.Less(s.Puntaje, ReglasDePuntaje.PuntosPorCaso, "cada falsa alarma descuenta");
        }
    }
}
