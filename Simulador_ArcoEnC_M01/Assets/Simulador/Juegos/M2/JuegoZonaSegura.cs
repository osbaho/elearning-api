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
    /// M2 MG3 «Zona Segura 5-P» (paso m2_s3; docs/rediseno_minijuegos.md).
    ///
    /// Verbo: arrastrar y ajustar en la sala. Cada P se cumple haciéndola: Posición (tubo abajo; en lateral,
    /// el equipo del lado del detector; nadie sin delantal en 2 m), Proximidad (detector pegado), Precisión
    /// (colimar), Pulsado y Proclamación («¡Disparo!» justo antes del pedal). La lista solo nombra las cinco P
    /// (las marca el tutor, al tercer intento fallido); no hay un orden que memorizar.
    ///
    /// Casos: banco del servidor ArcoC/server/config/simulatorCases/m2_s3.json.
    /// </summary>
    public class JuegoZonaSegura : JuegoBase, IJugableEnPruebas
    {
        [Serializable]
        private class Caso : CasoBase
        {
            public bool isLateralView;
            public bool isHighTissueVolume;
            public bool tubeStartsAbove;
            public int ladoTubo = 1;
            public float detectorCm = 30;
            public PersonaJson[] personas;

            public EstadoSala Sala() => BancoSala.Sala(new ArcoEnSala
            {
                Lateral = isLateralView,
                TuboArriba = !isLateralView && tubeStartsAbove,
                LadoTubo = ladoTubo >= 0 ? 1 : -1,
                DetectorCm = detectorCm,
                Colimacion = 1,
                Pulsado = false,
                PacienteGrueso = isHighTissueVolume,
            }, personas);
        }

        [Serializable] private class Lista { public Caso[] cases; }

        private const float SegundosDeAviso = 6f;
        private const float SegundosMinimosDeDisparo = 0.5f;

        private static readonly (CincoP p, string nombre)[] Lista5P =
        {
            (CincoP.Posicion, "POSICIÓN"), (CincoP.Proximidad, "PROXIMIDAD"), (CincoP.Precision, "PRECISIÓN"),
            (CincoP.Pulsado, "PULSADO"), (CincoP.Proclamacion, "PROCLAMACIÓN"),
        };

        private Caso[] casos;
        private Caso caso;
        private EstadoSala estado;

        private SalaVista sala;
        private PedalDeExposicion pedal;
        private Perilla detector, campo;
        private Button bModo, bAviso;
        private Dosimetro dosimetro;
        private readonly TMP_Text[] filas5P = new TMP_Text[5];

        private bool pausa = true;
        private float avisoRestante;
        private int avisoMostrado; // segundos de la cuenta que dice la lista 5-P (0 = sin aviso)
        private double tasaOperador;

        public override string Titulo => "Zona Segura 5-P";

        public override string Mision =>
            "Arma la sala con el protocolo 5-P antes de disparar: Posición, Proximidad, Precisión, Pulsado y Proclamación.\n\n" +
            "Toca el arco para girar el tubo, arrastra a las personas, ajusta el detector y el campo, elige el modo y " +
            "avisa «¡Disparo!» justo antes del pedal. La lista te recuerda las cinco P; comprobar que la sala las cumple es tu trabajo.";

        public override int CargarCasos(string json)
        {
            var todos = JsonUtility.FromJson<Lista>(json)?.cases ?? Array.Empty<Caso>();
            var validos = new List<Caso>();
            foreach (var c in todos)
                if (c != null && c.personas != null && Array.Exists(c.personas, p => p != null && p.id == ZonaSegura.Operador)) validos.Add(c);
            casos = validos.ToArray();
            return Mathf.Min(casos.Length, 3);
        }

        public override (string titulo, string contexto) DescribirCaso(int i) =>
            (casos[i].title, $"{casos[i].context}\n\nProyección: {(casos[i].isLateralView ? "lateral (haz horizontal)" : "AP (haz vertical)")}.");

        // ── Pantalla ─────────────────────────────────────────────────────────

        public override void Construir(RectTransform area)
        {
            // Teléfono (Kit/Pantalla.cs): tres columnas. A la izquierda, la sala con el pedal y el aviso debajo; al centro,
            // la consola con sus perillas compactas y el modo, y a la derecha, el protocolo 5-P y el dosímetro. Renglones de
            // alto fijo, con controles de 44 px o más. La sala se ve algo más chica (unos 847×565 en vez de 1000×667 en un
            // teléfono de 844×390), pero las fichas se siguen tocando en 120×120.
            bool c = Pantalla.Compacta;
            const float T = Pantalla.Tactil;
            sala = SalaVista.Crear(area, new Vector2(0.02f, 0.20f), new Vector2(c ? 0.42f : 0.62f, 0.98f));
            if (c) Ui.Anclar((RectTransform)sala.transform, new Vector2(0.02f, 0f), new Vector2(0.42f, 0.98f), new Vector2(0f, 24f + T), Vector2.zero);
            sala.PrepararParticulas(SalaVista.MaxParticulasPorTanda); // una tanda por disparo
            sala.PrepararFichas(SalaComun.FichasPorCaso);
            sala.ArcoTocable(true);
            sala.AlTocarArco += GirarTubo;

            pedal = c
                ? PedalDeExposicion.Crear(area, new Vector2(0.02f, 0f), new Vector2(0.26f, 0f), new Vector2(0f, 12f), new Vector2(0f, 12f + T))
                : PedalDeExposicion.Crear(area, new Vector2(0.02f, 0.03f), new Vector2(0.40f, 0.17f));
            pedal.AlPresionar += Presionar;
            pedal.AlMantener += Mantener;
            pedal.AlSoltar += Soltar;
            bAviso = c
                ? Ui.BotonAnclado("Aviso", area, "AVISAR «¡DISPARO!»", Ui.Accion, Avisar,
                    new Vector2(0.27f, 0f), new Vector2(0.42f, 0f), new Vector2(0f, 12f), new Vector2(0f, 12f + T), 22)
                : Ui.BotonAnclado("Aviso", area, "AVISAR «¡DISPARO!»", Ui.Accion, Avisar,
                    new Vector2(0.42f, 0.03f), new Vector2(0.62f, 0.17f), Vector2.zero, Vector2.zero, 20);

            var fondoConsola = new Color(0.03f, 0.10f, 0.14f, 0.95f);
            var consola = c
                ? Ui.Caja("Consola", area, fondoConsola, new Vector2(0.44f, 0.02f), new Vector2(0.72f, 0.98f))
                : Ui.Caja("Consola", area, fondoConsola, new Vector2(0.65f, 0.55f), new Vector2(0.98f, 0.98f));
            Ui.Texto("Titulo", consola.transform, "CONSOLA DEL ARCO", Pantalla.Letra(18, 24), Ui.Cian, TextAlignmentOptions.TopLeft,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(16f, c ? -46f : -34f), new Vector2(-16f, -6f), negrita: true);
            Func<float, string> fDetector = v => $"{v:0} cm", fCampo = v => $"{v * 100f:0} %";
            if (c)
            {
                // Debajo del título: terminan a 564 del borde, y la consola mide unas 710 aun con el iframe en la página
                detector = Perilla.CrearCompacta(consola.transform, "Detector · distancia a la piel", 5f, 40f, 30f, 1f, fDetector, 0.04f, 0.96f, 60f, 180f);
                campo = Perilla.CrearCompacta(consola.transform, "Campo · colimación", 0.3f, 1f, 1f, 0.05f, fCampo, 0.04f, 0.96f, 252f, 180f);
                bModo = Pantalla.Boton("Modo", consola.transform, "", Ui.Boton, CambiarModo, 0.04f, 0.96f, 444f, T, 22);
            }
            else
            {
                detector = Perilla.Crear(consola.transform, "Detector · distancia a la piel", 5f, 40f, 30f, 1f, fDetector,
                    new Vector2(0.03f, 0.56f), new Vector2(0.97f, 0.86f));
                campo = Perilla.Crear(consola.transform, "Campo · colimación", 0.3f, 1f, 1f, 0.05f, fCampo,
                    new Vector2(0.03f, 0.25f), new Vector2(0.97f, 0.55f));
                bModo = Ui.BotonAnclado("Modo", consola.transform, "", Ui.Boton, CambiarModo,
                    new Vector2(0.04f, 0.03f), new Vector2(0.96f, 0.22f), Vector2.zero, Vector2.zero, 19);
            }
            detector.AlCambiar += v => { estado.Arco.DetectorCm = v; Pintar(); };
            campo.AlCambiar += v => { estado.Arco.Colimacion = v; Pintar(); };

            // En el teléfono, a la derecha y desde arriba: la lista mide 290 y el dosímetro termina a 412 del borde
            var lista = c
                ? Ui.Caja("Lista5P", area, Ui.Panel, new Vector2(0.74f, 0.98f), new Vector2(0.98f, 0.98f), new Vector2(0f, -290f), Vector2.zero)
                : Ui.Caja("Lista5P", area, Ui.Panel, new Vector2(0.65f, 0.21f), new Vector2(0.98f, 0.53f));
            Ui.Texto("Titulo", lista.transform, "PROTOCOLO 5-P", Pantalla.Letra(18, 24), Ui.Cian, TextAlignmentOptions.TopLeft,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(16f, c ? -46f : -34f), new Vector2(-16f, -6f), negrita: true);
            for (int i = 0; i < 5; i++)
            {
                if (c)
                {
                    filas5P[i] = Ui.Texto("P" + i, lista.transform, "", 22, Ui.Claro, TextAlignmentOptions.MidlineLeft,
                        new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(18f, -52f - 44f * (i + 1)), new Vector2(-12f, -52f - 44f * i), negrita: true);
                    continue;
                }
                float y1 = 0.82f - i * 0.16f;
                filas5P[i] = Ui.Texto("P" + i, lista.transform, "", 19, Ui.Claro, TextAlignmentOptions.MidlineLeft,
                    new Vector2(0f, y1 - 0.16f), new Vector2(1f, y1), new Vector2(18f, 0f), new Vector2(-12f, 0f), negrita: true);
            }

            dosimetro = c
                ? Dosimetro.Crear(area, "DOSÍMETRO ACTIVO", new Vector2(0.74f, 0.98f), new Vector2(0.98f, 0.98f), new Vector2(0f, -412f), new Vector2(0f, -302f))
                : Dosimetro.Crear(area, "DOSÍMETRO ACTIVO", new Vector2(0.65f, 0.03f), new Vector2(0.98f, 0.19f));
            dosimetro.AgregarPersona("op", "Tú", 0.002, "mSv", propia: true, tasaReferenciaClics: 0.0005);
        }

        public override void EmpezarCaso(int indice)
        {
            caso = casos[indice];
            estado = caso.Sala();
            Sesion.IniciarCaso(caso.id, caso.title, ZonaSegura.Referencia(estado));
            SalaComun.ArmarFichas(sala, estado, _ => true);
            foreach (var f in sala.Fichas)
            {
                f.AlMover += Arrastrar;
                f.AlSoltar += Arrastrar;
            }
            detector.Fijar((float)estado.Arco.DetectorCm);
            campo.Fijar((float)estado.Arco.Colimacion);
            detector.OcultarMeta(); campo.OcultarMeta();
            avisoRestante = 0f;
            dosimetro.Reiniciar();
            Pintar();
        }

        public override void Pausar(bool p)
        {
            pausa = p;
            HabilitarControles();
        }

        private void HabilitarControles()
        {
            bool libre = !pausa && (pedal == null || !pedal.Activo);
            detector?.Habilitar(libre);
            campo?.Habilitar(libre);
            if (pedal != null) pedal.Habilitar(!pausa, "EN PAUSA");
        }

        // ── Tutor y cierre ───────────────────────────────────────────────────

        public override string TextoTutor()
        {
            var t = $"{caso.title} ({(estado.Arco.Lateral ? "lateral" : "AP")}).\n";
            t += estado.Arco.Lateral
                ? "• Posición: en lateral la dispersión vuelve hacia el tubo. Gira el tubo (toca el arco) o lleva al equipo al lado del detector; nadie a menos de 2 m del lado del tubo.\n"
                : "• Posición: tubo abajo y detector arriba (toca el arco si el tubo quedó arriba).\n";
            t += "• Nadie sin delantal dentro del círculo de 2 m.\n" +
                 $"• Proximidad: detector a {Dispersion.DetectorCercaCm:0} cm o menos.\n" +
                 $"• Precisión: campo al {ZonaSegura.ColimacionMaxima * 100:0} % o menos.\n" +
                 "• Pulsado en la consola.\n• Proclamación: «¡Disparo!» y enseguida el pedal.\n" +
                 "Las franjas verdes de la consola, los contornos rojos en la sala y la lista (● cumplida, ■ pendiente) marcan lo que falta.";
            return t;
        }

        public override void AlActivarTutor()
        {
            detector.MostrarMeta(5f, (float)Dispersion.DetectorCercaCm);
            campo.MostrarMeta(0.3f, (float)ZonaSegura.ColimacionMaxima);
            Pintar();
        }

        public override string ConceptoDe(string codigo) => codigo switch
        {
            ZonaSegura.LadoDelTubo => "Posición: en lateral la dispersión es varias veces mayor del lado del tubo. El equipo va del lado del detector.",
            ZonaSegura.TuboArriba => "Posición: tubo abajo y detector arriba; con el tubo arriba la dispersión sube a ojos y tiroides.",
            ZonaSegura.DetectorLejos => "Proximidad: el detector pegado al paciente baja la técnica automática y la dispersión.",
            ZonaSegura.Perimetro => "Perímetro de 2 m: dentro, todos con delantal; quien no lo tiene, sale.",
            ZonaSegura.SinAviso => "Proclamación: «¡Disparo!» justo antes del pedal, siempre.",
            ZonaSegura.SinColimar => "Precisión: colimar a la zona de interés reduce el área irradiada y la dispersión.",
            ZonaSegura.Continuo => "Pulsado: menos pulsos por segundo, menos dosis, con la misma guía.",
            _ => codigo,
        };

        // ── Mecánica ─────────────────────────────────────────────────────────

        private void GirarTubo()
        {
            if (pausa || pedal.Activo) return;
            if (estado.Arco.Lateral) estado.Arco.LadoTubo = -estado.Arco.LadoTubo;
            else estado.Arco.TuboArriba = !estado.Arco.TuboArriba;
            Ctx.Audio.Toque();
            Pintar();
        }

        private void CambiarModo()
        {
            if (pausa || pedal.Activo) return;
            estado.Arco.Pulsado = !estado.Arco.Pulsado;
            Ctx.Audio.Toque();
            Pintar();
        }

        private void Avisar()
        {
            if (pausa || pedal.Activo) return;
            avisoRestante = SegundosDeAviso;
            Ctx.Audio.Toque();
            Pintar();
        }

        private void Arrastrar(Ficha f, Pos p)
        {
            var persona = estado?.Buscar(f.Id);
            if (persona == null || pedal.Activo) { f.Mover(persona?.Posicion ?? p); return; }
            persona.Posicion = p;
            Pintar(mapa: false);
        }

        private void Presionar()
        {
            HabilitarControles();
            var op = estado.Buscar(ZonaSegura.Operador);
            tasaOperador = op == null ? 0d : Dispersion.Tasa(estado.Arco, op);
            dosimetro.FijarTasa("op", tasaOperador / 1000d);
            sala.PintarDispersion(estado.Arco, SalaComun.TasaCaliente, 0.85f);
        }

        private void Mantener(float dt)
        {
            Sesion.SumarDosis(tasaOperador * dt / 1000d, SalaComun.TasaPacienteMGy(estado.Arco) * dt);
            dosimetro.FijarDosis("op", Sesion.CasoEnCurso.DosisOperadorMsv);
        }

        private void Soltar(float segundos)
        {
            dosimetro.FijarTasa("op", 0);
            Ctx.Disparo();
            HabilitarControles();
            bool aviso = avisoRestante > 0f;
            avisoRestante = 0f;
            sala.EmitirDispersion(estado.Arco, (float)(Dispersion.Tasa(estado.Arco, new Pos(0, 1)) / SalaComun.TasaCaliente));

            if (segundos < SegundosMinimosDeDisparo)
            {
                Pintar();
                Ctx.Nova.Consecuencia("Disparo muy corto", new[] { "Sostén el pedal al menos medio segundo." }, Tono.Info, 4f);
                return;
            }

            var errores = ZonaSegura.Disparar(estado, aviso);
            foreach (var p in estado.Personas)
                if (Dispersion.DentroDelPerimetro(p.Posicion) && (Dispersion.LadoDelTubo(estado.Arco, p.Posicion) || !p.Delantal))
                    sala.FichaDe(p.Id)?.Golpe();
            Pintar();

            if (errores.Count == 0)
            {
                Ctx.Audio.Acierto();
                Ctx.Nova.Consecuencia("Cinco P cumplidas", new[] { "Posición, proximidad, precisión, pulsado y proclamación: la dispersión no alcanzó a nadie sin protección." }, Tono.Exito, 2.5f);
                Ctx.ResolverCaso();
                return;
            }
            Sesion.AnotarIntentoFallido(errores);
            var lineas = new List<string>();
            foreach (var (_, m) in errores) lineas.Add(m);
            Ctx.Nova.Consecuencia(errores.Count > 1 ? "Disparo inseguro: varios problemas" : "Disparo inseguro", lineas, Tono.Peligro);
        }

        private void Update()
        {
            if (pausa || avisoRestante <= 0f) return;
            avisoRestante -= Time.deltaTime;
            // Se repinta cuando cambia el segundo de la cuenta. Antes, en cada cuadro del último 5 % de cada
            // segundo: varias veces por segundo, con todos los rótulos de la sala (2026-12-11)
            if (SegundosDeAvisoAMostrar() != avisoMostrado) Pintar(mapa: false);
        }

        private void Pintar(bool mapa = true)
        {
            if (estado == null) return;
            sala.PintarArco(estado.Arco);
            if (mapa) sala.PintarDispersion(estado.Arco, SalaComun.TasaCaliente);
            bool tutor = Sesion.TutorActivo;
            foreach (var p in estado.Personas)
            {
                var f = sala.FichaDe(p.Id);
                if (f == null) continue;
                SalaComun.Rotular(f, p);
                bool mal = Dispersion.DentroDelPerimetro(p.Posicion) && (Dispersion.LadoDelTubo(estado.Arco, p.Posicion) || !p.Delantal);
                f.Resaltar(tutor && mal, Ui.Rojo);
            }
            Ui.EtiquetaDe(bModo, estado.Arco.Pulsado ? "MODO: PULSADO" : "MODO: CONTINUO");
            pedal.Pulsado = estado.Arco.Pulsado;

            bool aviso = avisoRestante > 0f;
            avisoMostrado = SegundosDeAvisoAMostrar();
            for (int i = 0; i < 5; i++)
            {
                var (p, nombre) = Lista5P[i];
                string extra = p == CincoP.Proclamacion && aviso ? $" · {avisoMostrado} s para disparar" : "";
                // Sin tutor la lista solo nombra las cinco P: marcarlas en vivo diría cuándo la sala está bien (pilar 4)
                if (!tutor) { filas5P[i].text = nombre + extra; filas5P[i].color = Ui.Claro; continue; }
                bool ok = ZonaSegura.Cumple(estado, p, aviso);
                filas5P[i].text = ok ? $"● {nombre}{extra}" : $"■ {nombre}{extra}";
                filas5P[i].color = ok ? Ui.Verde : Ui.TextoTenue;
            }
        }

        private int SegundosDeAvisoAMostrar() => avisoRestante > 0f ? Mathf.CeilToInt(avisoRestante) : 0;

        // ── Pruebas automatizadas (PuenteDePruebas; solo editor y builds de desarrollo) ──

        public IEnumerator JugarCaso(PuenteDePruebas p)
        {
            var a = estado.Arco;
            if (!a.Lateral && a.TuboArriba) { GirarTubo(); yield return p.Esperar(); }
            foreach (var per in estado.Personas.ToArray())
            {
                bool dentro = Dispersion.DentroDelPerimetro(per.Posicion);
                if (dentro && !per.Delantal)
                {
                    double x = per.Posicion.X >= 0 ? 2.6 : -2.6, y = System.Math.Max(-1.8, System.Math.Min(1.8, per.Posicion.Y));
                    yield return p.Arrastre(sala.FichaDe(per.Id), new Pos(x, y));
                }
                else if (dentro && Dispersion.LadoDelTubo(a, per.Posicion))
                    yield return p.Arrastre(sala.FichaDe(per.Id), new Pos(per.Posicion.X, -per.Posicion.Y));
            }
            yield return p.Perilla(detector, 5f);
            yield return p.Perilla(campo, 0.5f);
            if (!a.Pulsado) yield return p.Clic(bModo);
            yield return p.Clic(bAviso);
            yield return p.Disparo(pedal, 0.8f);
        }
    }
}
