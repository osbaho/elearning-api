using System.Linq;
using System.Collections;
using System;
using System.Collections.Generic;
using ArcoC.Simulador.Kit;
using ArcoC.Simulador.Logica;
using ArcoC.Simulador.Nucleo;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ArcoC.Simulador.Juegos.M2
{
    /// <summary>
    /// M2 MG1 «Centinela Dosimétrico» (paso m2_s1; docs/rediseno_minijuegos.md).
    ///
    /// Verbo: arrastrar al equipo y alternar pulsado/continuo mientras la cirugía corre sola. El cirujano
    /// virtual pisa el pedal a su ritmo y las barras del dosímetro activo suben. El ayudante tiene que
    /// alcanzar el campo cuando la cirugía lo pide: alejar a todos no sirve. Al terminar el tramo se juzga;
    /// si falla, el tramo se repite.
    ///
    /// Casos: banco del servidor ArcoC/server/config/simulatorCases/m2_s1.json.
    /// </summary>
    public class JuegoCentinelaDosimetrico : JuegoBase, IJugableEnPruebas
    {
        [Serializable]
        private class Caso : CasoBase
        {
            public float duracionSegundos = 36;
            public bool pacienteGrueso;
            public bool empiezaContinuo = true;
            public float lenteInicialMsv = 14;
            public float lentePorSegundoMsv = 0.4f;
            public float umbralPersonaUSv = 20;
            public RafagaJson[] rafagas;
            public TareaJson[] tareas;
            public PersonaJson[] personas;

            public TramoDeCirugia Tramo() => BancoSala.Tramo(duracionSegundos, pacienteGrueso, empiezaContinuo, lenteInicialMsv,
                lentePorSegundoMsv, umbralPersonaUSv, rafagas, tareas);

            public EstadoSala Sala() => BancoSala.Sala(new ArcoEnSala { Colimacion = 0.6 }, personas);
        }

        [Serializable] private class Lista { public Caso[] cases; }

        private const float SegundosAntesDeRepetir = 4f;
        private const string Lente = "lente";

        private Caso[] casos;
        private Caso caso;
        private CentinelaDosimetrico centinela;

        private SalaVista sala;
        private Dosimetro dosimetro;
        private Button bModo;
        private TMP_Text textoModo, textoTarea, textoReloj;
        // Lo que dicen ahora los textos de Pintar(), que corre en cada cuadro: se rehacen solo si cambia
        private int modoMostrado = -1, relojMostrado = int.MinValue, tareaMostrada = int.MinValue;
        private RectTransform barraReloj;
        private Image rellenoReloj;

        private bool pausa = true;
        private bool hazAntes;
        private float emitir;
        private float esperaRepetir = -1f;
        private bool mapaSucio = true;
        private string escuchando = CentinelaDosimetrico.Ayudante;

        public override string Titulo => "Centinela Dosimétrico";

        public override string Mision =>
            "La cirugía corre sola: el cirujano pisa el pedal a su ritmo y tu dosímetro activo muestra la dosis de cada persona.\n\n" +
            "Corrige en vivo: arrastra al equipo (distancia) y cambia el modo (tiempo). El ayudante tiene que alcanzar " +
            "el campo cuando la cirugía lo pide; no sirve mandar a todos lejos.";

        public override int CargarCasos(string json)
        {
            var todos = JsonUtility.FromJson<Lista>(json)?.cases ?? Array.Empty<Caso>();
            var validos = new List<Caso>();
            foreach (var c in todos)
                if (c != null && c.rafagas != null && c.rafagas.Length > 0 && c.personas != null &&
                    Array.Exists(c.personas, p => p != null && p.id == CentinelaDosimetrico.Cirujano) &&
                    Array.Exists(c.personas, p => p != null && p.id == CentinelaDosimetrico.Ayudante)) validos.Add(c);
            casos = validos.ToArray();
            return Mathf.Min(casos.Length, 3);
        }

        public override (string titulo, string contexto) DescribirCaso(int i) => (casos[i].title, casos[i].context);

        // ── Pantalla ─────────────────────────────────────────────────────────

        public override void Construir(RectTransform area)
        {
            // En el teléfono (Kit/Pantalla.cs), el botón del modo mide 44 px o más y las letras son más grandes. Las fichas
            // se tocan en 44 px o más por SalaVista
            bool c = Pantalla.Compacta;
            sala = SalaVista.Crear(area, new Vector2(0.02f, 0.13f), new Vector2(0.62f, 0.98f));
            // Con el haz, una tanda de intensidad 0,7 cada 0,35 s, y cada partícula vive hasta 1,3 s: hasta 4 tandas a la vez
            sala.PrepararParticulas(4 * SalaVista.ParticulasDeTanda(0.7f));
            sala.PrepararFichas(SalaComun.FichasPorCaso);

            var fondo = Ui.Caja("Reloj", area, new Color(1f, 1f, 1f, 0.08f), new Vector2(0.02f, 0.03f), new Vector2(0.62f, 0.10f));
            Ui.LienzoPropio(fondo); // la barra avanza en cada cuadro de la cirugía
            rellenoReloj = Ui.Caja("Avance", fondo.transform, Ui.Cian, Vector2.zero, new Vector2(0f, 1f));
            barraReloj = rellenoReloj.rectTransform;
            textoReloj = Ui.Texto("TextoReloj", fondo.transform, "", c ? 24 : 18, Ui.Claro, TextAlignmentOptions.Center,
                Vector2.zero, Vector2.one, new Vector2(10f, 0f), new Vector2(-10f, 0f), negrita: true);

            dosimetro = Dosimetro.Crear(area, "DOSÍMETRO ACTIVO DEL EQUIPO", new Vector2(0.65f, c ? 0.48f : 0.47f), new Vector2(0.98f, c ? 0.99f : 0.98f));

            // En el teléfono, «Modo» mide lo que un botón (Kit/Pantalla.cs) y cuelga del dosímetro: con una fracción del alto,
            // en una pantalla más baja que 844×390 quedaba por debajo de 44 px
            bModo = c
                ? Ui.BotonAnclado("Modo", area, "", Ui.Boton, CambiarModo,
                    new Vector2(0.65f, 0.47f), new Vector2(0.98f, 0.47f), new Vector2(0f, -Pantalla.Tactil - 8f), Vector2.zero, 24)
                : Ui.BotonAnclado("Modo", area, "", Ui.Boton, CambiarModo,
                    new Vector2(0.65f, 0.35f), new Vector2(0.98f, 0.45f), Vector2.zero, Vector2.zero, 20);
            textoModo = bModo.GetComponentInChildren<TMP_Text>();

            var tarea = Ui.Caja("Tarea", area, new Color(0.03f, 0.10f, 0.14f, 0.95f),
                new Vector2(0.65f, c ? 0.02f : 0.03f), new Vector2(0.98f, c ? 0.29f : 0.33f));
            textoTarea = Ui.Texto("TextoTarea", tarea.transform, "", c ? 24 : 19, Ui.Claro, TextAlignmentOptions.TopLeft,
                Vector2.zero, Vector2.one, new Vector2(14f, 10f), new Vector2(-14f, -10f));
        }

        private bool filasCreadas;

        public override void EmpezarCaso(int indice)
        {
            caso = casos[indice];
            var tramo = caso.Tramo();
            Sesion.IniciarCaso(caso.id, caso.title, CentinelaDosimetrico.Referencia(tramo, caso.Sala()));
            ReiniciarTramo();
        }

        private void ReiniciarTramo()
        {
            centinela = new CentinelaDosimetrico(caso.Tramo(), caso.Sala());
            tareaMostrada = int.MinValue; // otro caso trae otras tareas con los mismos índices
            SalaComun.ArmarFichas(sala, centinela.Sala, p => p.Id != CentinelaDosimetrico.Cirujano);
            foreach (var f in sala.Fichas)
            {
                f.AlMover += Arrastrar;
                f.AlSoltar += Arrastrar;
            }
            if (!filasCreadas)
            {
                filasCreadas = true;
                foreach (var p in centinela.Sala.Personas)
                    if (p.Id != CentinelaDosimetrico.Cirujano)
                        dosimetro.AgregarPersona(p.Id, p.Nombre, centinela.Tramo.UmbralPersonaUSv, "µSv", p.Id == CentinelaDosimetrico.Ayudante, 0.5);
                dosimetro.AgregarPersona(Lente, "Cristalino Cx", CentinelaDosimetrico.LimiteCristalinoMsv, "mSv/año");
            }
            foreach (var p in centinela.Sala.Personas)
                if (p.Id != CentinelaDosimetrico.Cirujano) dosimetro.FijarUmbral(p.Id, centinela.Tramo.UmbralPersonaUSv);
            dosimetro.Reiniciar();
            escuchando = CentinelaDosimetrico.Ayudante;
            dosimetro.Escuchar(escuchando, 0.5);
            hazAntes = false;
            esperaRepetir = -1f;
            sala.MostrarAlcance(true);
            mapaSucio = true;
            Pintar();
        }

        public override void Pausar(bool p)
        {
            pausa = p;
            if (p && hazAntes) Ctx.Audio.TerminarExposicion();
            if (!p && hazAntes) Ctx.Audio.EmpezarExposicion(centinela.Sala.Arco.Pulsado);
        }

        // ── Tutor y cierre ───────────────────────────────────────────────────

        public override string TextoTutor()
        {
            var t = centinela.Tramo;
            var texto = $"{caso.title}.\n" +
                        "1. Cambia a PULSADO apenas empiece: es lo único que protege al cirujano, que no se puede mover.\n" +
                        $"2. El ayudante entra al círculo verde ({CentinelaDosimetrico.AlcanceAyudanteM:0.0} m) solo durante sus tareas:\n";
            foreach (var x in t.Tareas) texto += $"   • {x.Texto} (segundos {x.Desde:0} a {x.Hasta:0})\n";
            texto += $"   y el resto del tiempo sale a 2 m.\n3. Instrumentador y circulante, fuera del círculo de 2 m: cada persona tiene {t.UmbralPersonaUSv:0} µSv.";
            return texto;
        }

        public override string ConceptoDe(string codigo) => codigo switch
        {
            CentinelaDosimetrico.ExposicionContinua => "Tiempo: el pulsado da la misma guía con mucha menos dosis. El dosímetro activo sirve para corregir en vivo.",
            CentinelaDosimetrico.DemasiadoCerca => "Distancia: la dosis cae con 1/d². Quien no necesita estar junto al campo, se aleja.",
            CentinelaDosimetrico.TareaAbandonada => "ALARA no es alejar a todos: el ayudante alcanza el campo cuando la cirugía lo pide y luego se retira.",
            CentinelaDosimetrico.UmbralCristalino => "Cristalino: límite de 20 mSv/año (ICRP 118). El cirujano no se mueve: lo protegen el pulsado y menos tiempo de haz.",
            _ => codigo,
        };

        // ── Mecánica ─────────────────────────────────────────────────────────

        private void Arrastrar(Ficha f, Pos p)
        {
            var persona = centinela?.Sala.Buscar(f.Id);
            if (persona == null) return;
            persona.Posicion = p;
            SalaComun.Rotular(f, persona);
            if (escuchando != f.Id)
            {
                escuchando = f.Id;
                dosimetro.Escuchar(f.Id, 0.5);
            }
        }

        private void CambiarModo()
        {
            if (pausa || centinela == null) return;
            centinela.Sala.Arco.Pulsado = !centinela.Sala.Arco.Pulsado;
            Ctx.Audio.Toque();
            if (centinela.HazActivo) Ctx.Audio.EmpezarExposicion(centinela.Sala.Arco.Pulsado);
            mapaSucio = true;
            Pintar();
        }

        private void Update()
        {
            if (pausa || centinela == null) return;
            if (esperaRepetir >= 0f)
            {
                esperaRepetir -= Time.deltaTime;
                if (esperaRepetir < 0f) ReiniciarTramo();
                return;
            }

            double antes = centinela.DosisEquipoMsv;
            centinela.Avanzar(Time.deltaTime);
            bool haz = centinela.HazActivo;
            if (haz)
                Sesion.SumarDosis(Math.Max(0d, centinela.DosisEquipoMsv - antes), SalaComun.TasaPacienteMGy(centinela.Sala.Arco) * Time.deltaTime);

            if (haz != hazAntes) mapaSucio = true;
            if (haz && !hazAntes) Ctx.Audio.EmpezarExposicion(centinela.Sala.Arco.Pulsado);
            if (!haz && hazAntes)
            {
                Ctx.Audio.TerminarExposicion();
                Ctx.Disparo();
            }
            hazAntes = haz;

            if (haz && (emitir -= Time.deltaTime) <= 0f)
            {
                emitir = 0.35f;
                sala.EmitirDispersion(centinela.Sala.Arco, centinela.Sala.Arco.Pulsado ? 0.2f : 0.7f);
                foreach (var p in centinela.Sala.Personas)
                    if (p.Id != CentinelaDosimetrico.Cirujano && centinela.TasaDe(p) > 2.5) sala.FichaDe(p.Id)?.Golpe();
            }

            foreach (var p in centinela.Sala.Personas)
            {
                if (p.Id == CentinelaDosimetrico.Cirujano) continue;
                dosimetro.FijarDosis(p.Id, centinela.DosisUSv[p.Id]);
                dosimetro.FijarTasa(p.Id, centinela.TasaDe(p));
            }
            dosimetro.FijarDosis(Lente, centinela.LenteProyectadaMsv);
            Pintar();

            if (centinela.Terminado) Terminar();
        }

        private void Terminar()
        {
            if (hazAntes) { Ctx.Audio.TerminarExposicion(); hazAntes = false; }
            var errores = centinela.Evaluar();
            if (errores.Count == 0)
            {
                Ctx.Audio.Acierto();
                Ctx.Nova.Consecuencia("Tramo terminado sin sobredosis", new[] { "Pulsado, distancia y el ayudante cumplió sus tareas: el dosímetro activo hizo su trabajo." }, Tono.Exito, 2.5f);
                centinela = null;
                Ctx.ResolverCaso();
                return;
            }
            Sesion.AnotarIntentoFallido(errores);
            var lineas = new List<string>();
            foreach (var (_, m) in errores) lineas.Add(m);
            lineas.Add("Repetimos el tramo.");
            Ctx.Nova.Consecuencia(errores.Count > 1 ? "El tramo terminó con varios problemas" : "El tramo terminó con un problema", lineas, Tono.Peligro, SegundosAntesDeRepetir + 4f);
            esperaRepetir = SegundosAntesDeRepetir;
        }

        private void PintarMapa() =>
            sala.PintarDispersion(centinela.Sala.Arco, SalaComun.TasaCaliente, centinela.HazActivo ? 0.85f : 0.25f);

        private void Pintar()
        {
            if (centinela == null) return;
            var a = centinela.Sala.Arco;
            sala.PintarArco(a);
            if (mapaSucio)
            {
                mapaSucio = false;
                PintarMapa();
            }
            int modo = a.Pulsado ? 1 : 0;
            if (modo != modoMostrado && textoModo != null)
            {
                modoMostrado = modo;
                textoModo.text = a.Pulsado ? "MODO: PULSADO (tocar para continuo)" : "MODO: CONTINUO (tocar para pulsado)";
                textoModo.color = a.Pulsado ? Ui.Claro : Ui.Ambar;
            }

            float f = (float)(centinela.Reloj / centinela.Tramo.Duracion);
            barraReloj.anchorMax = new Vector2(Mathf.Clamp01(f), 1f);
            bool haz = centinela.HazActivo;
            rellenoReloj.color = haz ? Ui.Rojo : Ui.Cian;
            double restante = centinela.Tramo.Duracion - centinela.Reloj;
            // Los mismos segundos que escribe Ui.Tiempo
            int reloj = Mathf.Max(0, Mathf.FloorToInt((float)restante)) * 4 + (haz ? 2 : 0) + modo;
            if (reloj != relojMostrado)
            {
                relojMostrado = reloj;
                textoReloj.text = haz
                    ? $"● RAYOS · {(a.Pulsado ? "PULSADO" : "CONTINUO")} · {Ui.Tiempo(restante)}"
                    : $"CIRUGÍA EN CURSO · {Ui.Tiempo(restante)}";
            }

            int t = centinela.TareaEnCurso;
            var ayudante = centinela.Sala.Buscar(CentinelaDosimetrico.Ayudante);
            bool alcanza = ayudante != null && ayudante.Posicion.Distancia <= CentinelaDosimetrico.AlcanceAyudanteM;
            sala.MostrarAlcance(true, t >= 0);
            int proxima = -1, segundosHasta = 0;
            if (t < 0)
            {
                for (int i = 0; i < centinela.Tramo.Tareas.Count; i++)
                    if (centinela.Tramo.Tareas[i].Desde > centinela.Reloj) { proxima = i; break; }
                if (proxima >= 0)
                    segundosHasta = (int)Math.Round(centinela.Tramo.Tareas[proxima].Desde - centinela.Reloj, MidpointRounding.AwayFromZero);
            }
            int tarea = t >= 0 ? t * 2 + (alcanza ? 1 : 0) : proxima >= 0 ? -2 - (proxima * 100000 + segundosHasta) : -1;
            if (tarea == tareaMostrada) return;
            tareaMostrada = tarea;
            if (t >= 0)
            {
                textoTarea.text = $"LA CIRUGÍA PIDE AL AYUDANTE:\n{centinela.Tramo.Tareas[t].Texto}\n\n" +
                                  (alcanza ? "● El ayudante alcanza el campo." : "■ El ayudante NO alcanza el campo: llévalo al círculo verde.");
                textoTarea.color = alcanza ? Ui.Verde : Ui.Ambar;
            }
            else
            {
                textoTarea.text = proxima >= 0
                    ? $"Sin tareas para el ayudante ahora.\nPróxima: «{centinela.Tramo.Tareas[proxima].Texto}» en {segundosHasta} s."
                    : "Sin tareas para el ayudante hasta el final del tramo.";
                textoTarea.color = Ui.Claro;
            }
        }

        // ── Pruebas automatizadas (PuenteDePruebas; solo editor y builds de desarrollo) ──

        public IEnumerator JugarCaso(PuenteDePruebas p)
        {
            CentinelaDosimetrico preparado = null;
            while (Sesion.CasoEnCurso != null && !Sesion.CasoEnCurso.Resuelto)
            {
                var c = centinela;
                if (c == null || pausa) { yield return null; continue; }
                if (c != preparado)
                {
                    // Tramo nuevo (o repetido): pulsado y todos los que no operan, a 2,3 m
                    preparado = c;
                    if (!c.Sala.Arco.Pulsado) yield return p.Clic(bModo);
                    foreach (var per in c.Sala.Personas.ToArray())
                        if (per.Id != CentinelaDosimetrico.Cirujano && per.Id != CentinelaDosimetrico.Ayudante)
                            yield return p.Arrastre(sala.FichaDe(per.Id), Dispersion.AlejarA(per.Posicion, 2.3));
                }
                var a = c.Sala.Buscar(CentinelaDosimetrico.Ayudante);
                bool tarea = false;
                foreach (var t in c.Tramo.Tareas) if (c.Reloj >= t.Desde - 0.8 && c.Reloj < t.Hasta) tarea = true;
                double objetivo = tarea ? 0.6 : 2.3;
                if (a != null && System.Math.Abs(a.Posicion.Distancia - objetivo) > 0.05)
                    yield return p.Arrastre(sala.FichaDe(a.Id), Dispersion.AlejarA(a.Posicion, objetivo));
                else yield return null;
            }
        }
    }
}
