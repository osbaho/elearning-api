using System.Linq;
using ArcoC.Simulador.Logica;
using NUnit.Framework;

namespace ArcoC.Simulador.Pruebas
{
    public class SalaTests
    {
        private static PersonaEnSala P(string id, double x, double y, bool delantal = true) =>
            new PersonaEnSala { Id = id, Nombre = id, Posicion = new Pos(x, y), Delantal = delantal, Tiroides = true, Dosimetro = true };

        // ── Dispersión ───────────────────────────────────────────────────────

        [Test]
        public void LaDispersionCaeConElCuadradoDeLaDistancia()
        {
            var a = new ArcoEnSala();
            Assert.AreEqual(0.25, Dispersion.Tasa(a, new Pos(0, 2)) / Dispersion.Tasa(a, new Pos(0, 1)), 1e-9);
        }

        [Test]
        public void EnLateralElLadoDelTuboRecibeVariasVecesMas()
        {
            var a = new ArcoEnSala { Lateral = true, LadoTubo = 1 };
            double tubo = Dispersion.Tasa(a, new Pos(0, 1)), detector = Dispersion.Tasa(a, new Pos(0, -1));
            Assert.AreEqual(Dispersion.FactorLadoTubo, tubo / detector, 1e-9);
            Assert.IsTrue(Dispersion.LadoDelTubo(a, new Pos(0.3, 1)));
            Assert.IsFalse(Dispersion.LadoDelTubo(a, new Pos(0.3, -1)));
            Assert.IsFalse(Dispersion.LadoDelTubo(new ArcoEnSala(), new Pos(0, 1)), "en AP no hay lado del tubo");
        }

        [Test]
        public void TuboArribaPulsadoDelantalHazYDetectorCambianLaTasa()
        {
            var b = new ArcoEnSala { Pulsado = false };
            var p = new Pos(0, 1);
            double base_ = Dispersion.Tasa(b, p);
            Assert.AreEqual(Dispersion.FactorTuboArriba, Dispersion.Tasa(new ArcoEnSala { Pulsado = false, TuboArriba = true }, p) / base_, 1e-9);
            Assert.AreEqual(Dispersion.FactorPulsado, Dispersion.Tasa(new ArcoEnSala { Pulsado = true }, p) / base_, 1e-9);
            Assert.AreEqual(Dispersion.FactorDelantal, Dispersion.Tasa(b, p, true) / base_, 1e-9);
            Assert.Greater(Dispersion.Tasa(new ArcoEnSala { Pulsado = false, DetectorCm = 35 }, p), base_ * 1.3);
            Assert.Greater(Dispersion.Tasa(b, new Pos(0, 0.2)), Dispersion.Tasa(b, new Pos(0, 0.4)) * 19, "el haz directo");
        }

        // ── Sala Segura ──────────────────────────────────────────────────────

        private static EstadoSala SalaConPeligros()
        {
            var s = new EstadoSala { Arco = new ArcoEnSala { TuboArriba = true, Pulsado = false } };
            s.Personas.Add(new PersonaEnSala { Id = "op", Nombre = "Tú", Posicion = new Pos(1.2, 1), Delantal = true, Tiroides = false, Dosimetro = true });
            s.Personas.Add(P("ayudante", 0.1, -0.2, delantal: false)); // en el haz y sin delantal: dos toques
            s.Personas.Add(P("circulante", -1.0, 1.0, delantal: false));
            s.Personas.Add(P("anestesia", -2.5, 0, delantal: false)); // distractor: fuera de los 2 m
            return s;
        }

        [Test]
        public void LosPeligrosSalenDeMirarLaSala()
        {
            var peligros = SalaSegura.Peligros(SalaConPeligros()).Select(x => x.elemento).ToArray();
            CollectionAssert.AreEquivalent(new[] { "tubo", "pedal", "op_tiroides", "ayudante", "circulante" }, peligros);
        }

        [Test]
        public void TocarUnDistractorEsFalsaAlarmaYNoCambiaNada()
        {
            var s = SalaConPeligros();
            Assert.IsFalse(SalaSegura.Tocar(s, "anestesia").Corrigio);
            Assert.IsFalse(s.Buscar("anestesia").Delantal);
            Assert.IsFalse(SalaSegura.Tocar(s, "op_delantal").Corrigio);
            SalaSegura.Tocar(s, "tubo");
            Assert.IsFalse(SalaSegura.Tocar(s, "tubo").Corrigio, "el tubo ya bajó: tocarlo otra vez es falsa alarma");
            Assert.IsFalse(s.Arco.TuboArriba);
        }

        [Test]
        public void ConTodoCorregidoYElAvisoElDisparoEsLimpio()
        {
            var s = SalaConPeligros();
            CollectionAssert.Contains(SalaSegura.Disparar(s, aviso: false).Select(e => e.codigo).ToArray(), SalaSegura.DisparoSinAviso);
            Assert.AreEqual(5, SalaSegura.Disparar(s, true).Count);
            foreach (var id in new[] { "tubo", "pedal", "op_tiroides", "ayudante", "ayudante", "circulante" })
                Assert.IsTrue(SalaSegura.Tocar(s, id).Corrigio, id);
            Assert.IsEmpty(SalaSegura.Disparar(s, true));
            Assert.AreEqual(SalaSegura.DistanciaDeTrabajoM, s.Buscar("ayudante").Posicion.Distancia, 1e-9);
            var r = SalaSegura.Referencia(SalaConPeligros());
            Assert.AreEqual(1, r.Disparos);
            Assert.AreEqual(SalaSegura.DosisOperadorMsv(s, 1), r.DosisMsv, 1e-12);
        }

        // ── Centinela Dosimétrico ───────────────────────────────────────────

        private static TramoDeCirugia Tramo()
        {
            var t = new TramoDeCirugia { Duracion = 30, LenteInicialMsv = 16, LentePorSegundoMsv = 0.5, UmbralPersonaUSv = 20 };
            foreach (var d in new[] { 2.0, 7, 12, 17, 22, 26 }) t.Rafagas.Add(new Rafaga(d, 2));
            t.Tareas.Add(new TareaAyudante(10, 16, "sostener la pierna"));
            return t;
        }

        private static EstadoSala Equipo()
        {
            var s = new EstadoSala();
            s.Personas.Add(P(CentinelaDosimetrico.Cirujano, 0.2, -0.6));
            s.Personas.Add(P(CentinelaDosimetrico.Ayudante, -0.2, 0.5));
            s.Personas.Add(P("instrumentador", 0.6, -0.5));
            return s;
        }

        private static CentinelaDosimetrico Jugar(System.Action<CentinelaDosimetrico> cadaPaso)
        {
            var c = new CentinelaDosimetrico(Tramo(), Equipo());
            while (!c.Terminado) { cadaPaso(c); c.Avanzar(0.05); }
            return c;
        }

        [Test]
        public void SinHacerNadaFallanContinuoDistanciaYCristalino()
        {
            var c = Jugar(_ => { });
            CollectionAssert.AreEquivalent(
                new[] { CentinelaDosimetrico.ExposicionContinua, CentinelaDosimetrico.DemasiadoCerca, CentinelaDosimetrico.DemasiadoCerca, CentinelaDosimetrico.UmbralCristalino },
                c.Evaluar().Select(e => e.codigo).ToArray());
        }

        [Test]
        public void MandarATodosLejosAbandonaLaTareaDelAyudante()
        {
            var c = Jugar(x =>
            {
                x.Sala.Arco.Pulsado = true;
                foreach (var p in x.Sala.Personas)
                    if (p.Id != CentinelaDosimetrico.Cirujano) p.Posicion = Dispersion.AlejarA(p.Posicion, 2.5);
            });
            CollectionAssert.AreEqual(new[] { CentinelaDosimetrico.TareaAbandonada }, c.Evaluar().Select(e => e.codigo).ToArray());
        }

        [Test]
        public void PulsadoYAcercarseSoloParaLaTareaResuelveElCaso()
        {
            var c = Jugar(x =>
            {
                x.Sala.Arco.Pulsado = true;
                x.Sala.Buscar("instrumentador").Posicion = new Pos(1.5, -1.5);
                var a = x.Sala.Buscar(CentinelaDosimetrico.Ayudante);
                a.Posicion = Dispersion.AlejarA(a.Posicion, x.TareaEnCurso >= 0 ? 0.6 : 2.0);
            });
            Assert.IsEmpty(c.Evaluar());
            var r = CentinelaDosimetrico.Referencia(Tramo(), Equipo());
            Assert.AreEqual(6, r.Disparos);
            Assert.Greater(r.DosisMsv, 0);
        }

        // ── Zona Segura 5-P ─────────────────────────────────────────────────

        private static EstadoSala Lateral()
        {
            var s = new EstadoSala { Arco = new ArcoEnSala { Lateral = true, LadoTubo = 1, DetectorCm = 30, Colimacion = 1, Pulsado = false } };
            s.Personas.Add(P("cirujano", 0.3, 0.7));             // del lado del tubo
            s.Personas.Add(P("op", 1.2, -1.2));
            s.Personas.Add(P("circulante", -1.2, -1.0, false));  // sin delantal dentro de los 2 m
            return s;
        }

        [Test]
        public void CadaPSinCumplirTieneSuCodigo()
        {
            var codigos = ZonaSegura.Disparar(Lateral(), aviso: false).Select(e => e.codigo).ToArray();
            CollectionAssert.AreEquivalent(new[]
            {
                ZonaSegura.LadoDelTubo, ZonaSegura.Perimetro, ZonaSegura.DetectorLejos,
                ZonaSegura.SinColimar, ZonaSegura.Continuo, ZonaSegura.SinAviso,
            }, codigos);
            var ap = new EstadoSala { Arco = new ArcoEnSala { TuboArriba = true } };
            CollectionAssert.AreEqual(new[] { ZonaSegura.TuboArriba }, ZonaSegura.Disparar(ap, true).Select(e => e.codigo).ToArray());
        }

        [Test]
        public void GirarElTuboOMoverAlEquipoArreglaLaPosicion()
        {
            var s = Lateral();
            s.Arco.LadoTubo = -1; // ahora el operador queda del lado del tubo
            Assert.IsFalse(ZonaSegura.Cumple(s, CincoP.Posicion, true));
            s.Buscar("op").Posicion = new Pos(1.2, 1.2);
            s.Buscar("circulante").Posicion = new Pos(-2.2, 0.5);
            Assert.IsTrue(ZonaSegura.Cumple(s, CincoP.Posicion, true));
            s.Arco.DetectorCm = 5; s.Arco.Colimacion = 0.5; s.Arco.Pulsado = true;
            foreach (CincoP p in System.Enum.GetValues(typeof(CincoP))) Assert.IsTrue(ZonaSegura.Cumple(s, p, true), p.ToString());
            Assert.IsFalse(ZonaSegura.Cumple(s, CincoP.Proclamacion, false));
            Assert.IsEmpty(ZonaSegura.Disparar(s, true));
            Assert.Less(ZonaSegura.Referencia(s).DosisMsv, ZonaSegura.DosisOperadorMsv(Lateral(), 1));
        }
    }
}
