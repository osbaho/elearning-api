using System.Linq;
using ArcoC.Simulador.Logica;
using NUnit.Framework;

namespace ArcoC.Simulador.Pruebas
{
    public class LecturaImagenTests
    {
        [Test]
        public void EscannerBlindaje_ValidaDelantalesGestanteYDrf()
        {
            var e = new EscannerBlindaje(new[] { false, true }, hayGestante: true);
            Assert.IsFalse(e.EvaluarDelantal(retirar: true).ok);
            Assert.IsTrue(e.EvaluarDelantal(retirar: false).ok);
            Assert.IsFalse(e.EvaluarDelantal(retirar: false).ok);
            Assert.IsTrue(e.EvaluarDelantal(retirar: true).ok);
            Assert.IsTrue(e.ControlCalidadTerminado);

            Assert.AreEqual(3, e.EvaluarProteccionYDrf().Count);
            e.CollarDesinfectado = true;
            e.DobleDelantal = true;
            e.DosimetroEnAbdomenBajoDelantal = true;
            e.DrfDetrasRoi = true;
            e.DrfFueraRoiAmbasCaras = true;
            Assert.IsEmpty(e.EvaluarProteccionYDrf());
        }

        [Test]
        public void ArquitectoDelHaz_ValidaReceptorYPlanificacionLih()
        {
            var a = new ArquitectoDelHaz("II", 12);
            Assert.IsFalse(a.VerificarReceptor("FPD").ok);
            Assert.IsTrue(a.VerificarReceptor("II").ok);
            Assert.IsNotEmpty(a.EvaluarLih(disparoVivoInnecesario: true));
            a.ColimacionLih = 0.5;
            a.AlturaActualCm = 0;
            Assert.IsEmpty(a.EvaluarLih(disparoVivoInnecesario: false));
        }

        [Test]
        public void MaestroDeConsola_ValidaSsdRejillaYMetalMode()
        {
            var m = new MaestroDeConsola(miniArco: false, metalRemovible: false, pediatrico: true);
            m.ModoCine = true;
            m.ZoomActivo = true;
            Assert.GreaterOrEqual(m.EvaluarDisparo().Count, 4);

            m.ModoCine = false;
            m.ZoomActivo = false;
            m.PulsosPorSegundo = 4;
            m.SsdCm = 32;
            m.MetalMode = true;
            m.RejillaPuestaEstado = false;
            Assert.IsEmpty(m.EvaluarDisparo());
        }

        [Test]
        public void EstacionCadera_ValidaPostesLadoYTad()
        {
            var c = new EstacionCadera(caderaDerecha: true, tadApMm: 14, tadLatMm: 15); // TAD 29 >= 25
            Assert.IsTrue(c.MoverArco(c.PosteTraccion).choco);
            Assert.IsTrue(c.MoverArco(new Pos(0, 0)).llego);
            Assert.IsNotEmpty(c.EvaluarDecision(aceptarGuia: true));
            c.EquipoLadoDetector = true;
            c.MedicionHecha = true;
            Assert.IsNotEmpty(c.EvaluarDecision(aceptarGuia: true));
            Assert.IsEmpty(c.EvaluarDecision(aceptarGuia: false));
        }

        [Test]
        public void OrtogonalidadLaser_ValidaLaserCondilosYPlanoLateral()
        {
            var o = new OrtogonalidadLaser(caderaObesa: true, errorCondilarInicialDeg: 12, desplazamientoOcultoMm: 4);
            Assert.IsFalse(o.DecidirMetodo(usarLaserEnRodilla: true, usarLaserEnCadera: true).ok);
            Assert.IsTrue(o.DecidirMetodo(usarLaserEnRodilla: true, usarLaserEnCadera: false).ok);
            o.RotarPierna(-12);
            Assert.IsTrue(o.CondilosSuperpuestos);
            o.LateralTomada = true;
            Assert.IsNotEmpty(o.EvaluarCierre(aprobarSinCorregir: true, intentoMoverArco: false));
            Assert.IsEmpty(o.EvaluarCierre(aprobarSinCorregir: false, intentoMoverArco: false));
        }

        [Test]
        public void MortajaBarrido3D_ValidaMortajaBarridoYMpr()
        {
            var m = new MortajaBarrido3D("subastragalina");
            Assert.IsFalse(m.VerificarMortaja().ok);
            m.RotacionInternaDeg = 18;
            Assert.IsTrue(m.VerificarMortaja().ok);
            Assert.IsFalse(m.IniciarBarrido3D().ok);
            m.ObstaculoDespejado = true;
            Assert.IsTrue(m.IniciarBarrido3D().ok);
            Assert.IsFalse(m.EvaluarMpr(reportaInvasion: true, tocoTornillo: false).ok);
            Assert.IsTrue(m.EvaluarMpr(reportaInvasion: true, tocoTornillo: true).ok);
        }

        [Test]
        public void HombroYCodo_ValidaGrasheyCalcarYFlexionCodo()
        {
            var h = new HombroYCodo(inclinacionGlenaDeg: 40, perforacionCalcar: true, codoPuedeFlexionar: false);
            Assert.IsFalse(h.VerificarGrashey().ok);
            h.AnguloGrasheyDeg = 40;
            Assert.IsTrue(h.VerificarGrashey().ok);
            h.RotacionHumeroDeg = 30;
            Assert.IsTrue(h.TornilloVisible);
            Assert.IsTrue(h.EvaluarCalcar(reportaBreach: true, tocoTornillo: true).ok);
            Assert.IsFalse(h.EvaluarLateralCodo(flexionoCodo: true).ok);
            Assert.IsTrue(h.EvaluarLateralCodo(flexionoCodo: false).ok);
        }

        [Test]
        public void MunecaMiniArco_ValidaVistasPinzaYGuantePlomado()
        {
            var w = new MunecaMiniArco(protrusionEpl: true, invasionDruj: false, pinzasCm: new[] { 12, 18 });
            Assert.IsNotEmpty(w.Evaluar("pa_11", "oblicua_45", true, false, true, true, true, 12, true));
            Assert.IsEmpty(w.Evaluar("tangencial_dorsal", "oblicua_45", true, false, true, true, true, 18, false));
        }

        [Test]
        public void DesafioEspinal_ValidaParalelajeGiroCabezaYCbct()
        {
            var s = new DesafioEspinal(desfaseInicial: 0.45, cervicotoracica: true, perforacion: "medial");
            Assert.IsFalse(s.VerificarParalelaje().ok);
            s.DesfaseActual = 0.0;
            Assert.IsTrue(s.VerificarParalelaje().ok);
            Assert.IsNotEmpty(s.EvaluarLateral(giroCabezaSostenido: false, gafasPuestas: true, manosFuera: true, traccionHombros: false));
            Assert.IsEmpty(s.EvaluarLateral(giroCabezaSostenido: true, gafasPuestas: true, manosFuera: true, traccionHombros: true));
            Assert.IsFalse(s.EvaluarCbct(reportaMedial: false, tocoTornillo: false).ok);
            Assert.IsTrue(s.EvaluarCbct(reportaMedial: true, tocoTornillo: true).ok);
        }
    }
}
