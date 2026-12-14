using System.Collections;
using System;
using System.Collections.Generic;
using ArcoC.Simulador.Kit;
using ArcoC.Simulador.Logica;
using ArcoC.Simulador.Nucleo;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ArcoC.Simulador.Juegos.M1
{
    /// <summary>
    /// M1 MG1 «Sala Segura» (paso m1_s1; docs/rediseno_minijuegos.md). Reemplaza a Protocolo Cero.
    ///
    /// Verbo: señalar los peligros y corregirlos. La sala llega con 3 o 4 peligros escondidos (tubo arriba,
    /// pedal en continuo, alguien sin delantal dentro de los 2 m, manos en el haz, el operador sin su
    /// equipo) y algún distractor que parece un error y no lo es. Tocar algo que estaba bien es falsa
    /// alarma. Al final: avisar «¡Rayos!» y hacer un disparo sostenido limpio.
    ///
    /// Casos: banco del servidor ArcoC/server/config/simulatorCases/m1_s1.json.
    /// </summary>
    public class JuegoSalaSegura : JuegoBase, IJugableEnPruebas
    {
        [Serializable]
        private class Caso : CasoBase
        {
            public bool tuboArriba;
            public bool pedalContinuo;
            public PersonaJson[] personas;

            public EstadoSala Sala() => BancoSala.Sala(new ArcoEnSala { TuboArriba = tuboArriba, Pulsado = !pedalContinuo, Colimacion = 0.5 }, personas);
        }

        [Serializable] private class Lista { public Caso[] cases; }

        private const float SegundosDeAviso = 8f;
        private const float SegundosMinimosDeDisparo = 0.5f;

        private Caso[] casos;
        private Caso caso;
        private EstadoSala estado;

        private SalaVista sala;
        private PedalDeExposicion pedal;
        private Dosimetro dosimetro;
        private VistaOperador operador;
        private Button bModo, bAviso;
        private TMP_Text textoAviso;

        private bool pausa = true;
        private float avisoRestante;
        private int avisoMostrado = -1; // segundos que dice el texto del aviso (0 = sin aviso)
        private double tasaOperador;

        public override string Titulo => "Sala Segura";

        public override string Mision =>
            "Antes del primer disparo, la sala tiene que estar segura.\n\n" +
            "Mira el plano y tu propio equipo. Toca lo que esté mal para corregirlo: el tubo, el modo del pedal, " +
            "a las personas o lo que te falte. Ojo: tocar algo que estaba bien es una falsa alarma. Cuando todo " +
            "esté en orden, avisa «¡Rayos!» y haz un disparo sostenido.";

        public override int CargarCasos(string json)
        {
            var todos = JsonUtility.FromJson<Lista>(json)?.cases ?? Array.Empty<Caso>();
            var validos = new List<Caso>();
            foreach (var c in todos)
                if (c != null && c.personas != null && Array.Exists(c.personas, p => p != null && p.id == SalaSegura.Operador)) validos.Add(c);
            casos = validos.ToArray();
            return Mathf.Min(casos.Length, 3);
        }

        public override (string titulo, string contexto) DescribirCaso(int i) => (casos[i].title, casos[i].context);

        // ── Pantalla ─────────────────────────────────────────────────────────

        public override void Construir(RectTransform area)
        {
            // Teléfono (Kit/Pantalla.cs): el pedal, el modo y el aviso van en un renglón debajo de la sala, de 44 px o más.
            // A la derecha quedan tu equipo, con sus nombres de 44 px o más, el dosímetro y, junto al aviso, su estado.
            bool c = Pantalla.Compacta;
            const float T = Pantalla.Tactil;
            sala = SalaVista.Crear(area, new Vector2(0.02f, c ? 0f : 0.20f), new Vector2(0.62f, 0.98f));
            if (c) Ui.Anclar((RectTransform)sala.transform, new Vector2(0.02f, 0f), new Vector2(0.62f, 0.98f), new Vector2(0f, 24f + T), Vector2.zero);
            sala.PrepararParticulas(SalaVista.MaxParticulasPorTanda); // una tanda por disparo
            sala.PrepararFichas(SalaComun.FichasPorCaso);
            sala.ArcoTocable(true);
            sala.AlTocarArco += () => Tocar(SalaSegura.Tubo);

            pedal = c
                ? PedalDeExposicion.Crear(area, new Vector2(0.02f, 0f), new Vector2(0.30f, 0f), new Vector2(0f, 12f), new Vector2(0f, 12f + T))
                : PedalDeExposicion.Crear(area, new Vector2(0.02f, 0.03f), new Vector2(0.62f, 0.17f));
            pedal.AlPresionar += Presionar;
            pedal.AlMantener += Mantener;
            pedal.AlSoltar += Soltar;

            // La silueta del operador con lo que lleva puesto (F7): lo que falta no se dibuja. Cada prenda se toca sobre la
            // silueta o en su nombre (en el teléfono, solo en su nombre). Ahí la caja mide 460 de alto desde arriba: los
            // nombres miden unas 122 de alto
            var fondoEquipo = new Color(0.03f, 0.10f, 0.14f, 0.95f);
            var equipo = c
                ? Ui.Caja("TuEquipo", area, fondoEquipo, new Vector2(0.65f, 0.98f), new Vector2(0.98f, 0.98f), new Vector2(0f, -460f), Vector2.zero)
                : Ui.Caja("TuEquipo", area, fondoEquipo, new Vector2(0.65f, 0.62f), new Vector2(0.98f, 0.98f));
            Ui.Texto("Titulo", equipo.transform, "TU EQUIPO (TOCA LO QUE FALTE)", Pantalla.Letra(18, 24), Ui.Cian, TextAlignmentOptions.TopLeft,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(16f, c ? -46f : -34f), new Vector2(-16f, -6f), negrita: true);
            operador = c
                ? VistaOperador.Crear(equipo.transform, Vector2.zero, Vector2.one,
                    () => Tocar(SalaSegura.OpDelantal), () => Tocar(SalaSegura.OpTiroides), () => Tocar(SalaSegura.OpDosimetro),
                    new Vector2(8f, 8f), new Vector2(-8f, -52f))
                : VistaOperador.Crear(equipo.transform, new Vector2(0.02f, 0.02f), new Vector2(0.98f, 0.86f),
                    () => Tocar(SalaSegura.OpDelantal), () => Tocar(SalaSegura.OpTiroides), () => Tocar(SalaSegura.OpDosimetro));

            bModo = c
                ? Ui.BotonAnclado("ModoPedal", area, "", Ui.Boton, () => Tocar(SalaSegura.Pedal),
                    new Vector2(0.31f, 0f), new Vector2(0.46f, 0f), new Vector2(0f, 12f), new Vector2(0f, 12f + T), 22)
                : Ui.BotonAnclado("ModoPedal", area, "", Ui.Boton, () => Tocar(SalaSegura.Pedal),
                    new Vector2(0.65f, 0.51f), new Vector2(0.98f, 0.60f), Vector2.zero, Vector2.zero, 20);

            // En el teléfono, debajo de tu equipo: termina a 582 del borde, y el estado del aviso empieza a 600 aun con el
            // iframe en la página (unos 812×292)
            dosimetro = c
                ? Dosimetro.Crear(area, "DOSÍMETRO ACTIVO", new Vector2(0.65f, 0.98f), new Vector2(0.98f, 0.98f), new Vector2(0f, -582f), new Vector2(0f, -472f))
                : Dosimetro.Crear(area, "DOSÍMETRO ACTIVO", new Vector2(0.65f, 0.33f), new Vector2(0.98f, 0.49f));
            dosimetro.AgregarPersona("op", "Tú", 0.002, "mSv", propia: true, tasaReferenciaClics: 0.0005);

            bAviso = c
                ? Ui.BotonAnclado("Aviso", area, "AVISAR «¡RAYOS!»", Ui.Accion, Avisar,
                    new Vector2(0.47f, 0f), new Vector2(0.62f, 0f), new Vector2(0f, 12f), new Vector2(0f, 12f + T), 22)
                : Ui.BotonAnclado("Aviso", area, "AVISAR «¡RAYOS!»", Ui.Accion, Avisar,
                    new Vector2(0.65f, 0.18f), new Vector2(0.98f, 0.30f), Vector2.zero, Vector2.zero, 22);
            textoAviso = c
                ? Ui.Texto("EstadoAviso", area, "", 22, Ui.TextoTenue, TextAlignmentOptions.Center,
                    new Vector2(0.65f, 0f), new Vector2(0.98f, 0f), new Vector2(0f, 12f), new Vector2(0f, 12f + T))
                : Ui.Texto("EstadoAviso", area, "", 17, Ui.TextoTenue, TextAlignmentOptions.Center,
                    new Vector2(0.65f, 0.09f), new Vector2(0.98f, 0.17f));
        }

        public override void EmpezarCaso(int indice)
        {
            caso = casos[indice];
            estado = caso.Sala();
            Sesion.IniciarCaso(caso.id, caso.title, SalaSegura.Referencia(estado));
            SalaComun.ArmarFichas(sala, estado, _ => false);
            foreach (var f in sala.Fichas)
            {
                f.AlTocar -= TocarFicha;
                f.AlTocar += TocarFicha;
            }
            avisoRestante = 0f;
            dosimetro.Reiniciar();
            Pintar();
        }

        private void TocarFicha(Ficha f)
        {
            // El operador se corrige desde «Tu equipo»; tocar su ficha no cambia nada
            if (f.Id == SalaSegura.Operador) return;
            Tocar(f.Id);
        }

        public override void Pausar(bool p)
        {
            pausa = p;
            if (pedal != null) pedal.Habilitar(!p, "EN PAUSA");
        }

        // ── Tutor y cierre ───────────────────────────────────────────────────

        public override string TextoTutor()
        {
            var peligros = SalaSegura.Peligros(estado);
            var t = $"{caso.title}: quedan {peligros.Count} peligro(s) en la sala.\n";
            foreach (var (_, d) in peligros) t += $"• {d}.\n";
            t += "Revisa: tubo abajo, pedal en pulsado, tu delantal, tu protector tiroideo y tu dosímetro, nadie sin delantal " +
                 "dentro del círculo de 2 m y nadie con las manos en el haz. Fuera de los 2 m no hace falta delantal.\n" +
                 "Luego avisa «¡Rayos!» y dispara. Los peligros quedan marcados en rojo.";
            return t;
        }

        public override void AlActivarTutor() => Pintar();

        public override string ConceptoDe(string codigo) => codigo switch
        {
            SalaSegura.PeligroOmitido => "Antes del primer disparo se revisa la sala: tubo abajo, pulsado, EPP propio, nadie sin delantal en 2 m y nadie en el haz.",
            SalaSegura.FalsaAlarma => "Criterio, no clic compulsivo: fuera de los 2 m no se necesita delantal; el tubo abajo ya está bien.",
            SalaSegura.DisparoSinAviso => "Cultura de seguridad: siempre se avisa «¡Rayos!» antes de pisar el pedal.",
            _ => codigo,
        };

        // ── Mecánica ─────────────────────────────────────────────────────────

        private void Tocar(string elemento)
        {
            if (pausa || pedal.Activo) return;
            var r = SalaSegura.Tocar(estado, elemento);
            if (r.Corrigio)
            {
                Ctx.Audio.Toque();
                Ctx.Nova.Consecuencia("Peligro corregido", new[] { r.Mensaje }, Tono.Exito, 3f);
            }
            else
            {
                Ctx.Audio.Error();
                Sesion.AnotarIntentoFallido(new[] { (SalaSegura.FalsaAlarma, r.Mensaje) });
                Ctx.Nova.Consecuencia("Falsa alarma: eso estaba bien", new[] { r.Mensaje }, Tono.Peligro);
            }
            Pintar();
        }

        private void Avisar()
        {
            if (pausa || pedal.Activo) return;
            avisoRestante = SegundosDeAviso;
            Ctx.Audio.Toque();
        }

        private void Presionar()
        {
            var op = estado.Buscar(SalaSegura.Operador);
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
            bool aviso = avisoRestante > 0f;
            avisoRestante = 0f;
            sala.EmitirDispersion(estado.Arco, (float)(Dispersion.Tasa(estado.Arco, new Pos(0, 1)) / SalaComun.TasaCaliente));
            Pintar();

            if (segundos < SegundosMinimosDeDisparo)
            {
                Ctx.Nova.Consecuencia("Disparo muy corto", new[] { "Sostén el pedal al menos medio segundo para verificar la sala." }, Tono.Info, 4f);
                return;
            }

            var errores = SalaSegura.Disparar(estado, aviso);
            // Quien quedó expuesto recibe la nube de dispersión
            foreach (var p in estado.Personas)
                if (p.Id != SalaSegura.Operador && (Dispersion.EnElHaz(p.Posicion) || (!p.Delantal && Dispersion.DentroDelPerimetro(p.Posicion))))
                    sala.FichaDe(p.Id)?.Golpe();

            if (errores.Count == 0)
            {
                Ctx.Audio.Acierto();
                Ctx.Nova.Consecuencia("Sala segura", new[] { "Tubo abajo, pulsado, todos protegidos y avisados: así empieza una cirugía." }, Tono.Exito, 2.5f);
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
            PintarAviso();
        }

        private void Pintar()
        {
            if (estado == null) return;
            sala.PintarArco(estado.Arco);
            sala.PintarDispersion(estado.Arco, SalaComun.TasaCaliente);
            var peligrosos = new HashSet<string>();
            if (Sesion.TutorActivo) foreach (var (e, _) in SalaSegura.Peligros(estado)) peligrosos.Add(e);
            foreach (var p in estado.Personas)
            {
                var f = sala.FichaDe(p.Id);
                SalaComun.Rotular(f, p);
                f?.Mover(p.Posicion);
                f?.Resaltar(peligrosos.Contains(p.Id), Ui.Rojo);
            }
            var op = estado.Buscar(SalaSegura.Operador);
            operador.Pintar(op?.Delantal ?? true, op?.Tiroides ?? true, op?.Dosimetro ?? true,
                peligrosos.Contains(SalaSegura.OpDelantal), peligrosos.Contains(SalaSegura.OpTiroides), peligrosos.Contains(SalaSegura.OpDosimetro));
            Ui.EtiquetaDe(bModo, estado.Arco.Pulsado ? "PEDAL: PULSADO" : "PEDAL: CONTINUO");
            pedal.Pulsado = estado.Arco.Pulsado;
            PintarAviso();
        }

        private void PintarAviso()
        {
            // Update la llama en cada cuadro de la cuenta: el texto se rehace solo cuando cambia el segundo
            int segundos = avisoRestante > 0f ? Mathf.CeilToInt(avisoRestante) : 0;
            if (segundos == avisoMostrado) return;
            avisoMostrado = segundos;
            textoAviso.text = segundos > 0 ? $"Aviso dado: dispara en los próximos {segundos} s" : "Sin aviso";
            textoAviso.color = segundos > 0 ? Ui.Verde : Ui.TextoTenue;
        }

        // ── Pruebas automatizadas (PuenteDePruebas; solo editor y builds de desarrollo) ──

        public IEnumerator JugarCaso(PuenteDePruebas p)
        {
            for (int n = 0; n < 10; n++)
            {
                var peligros = SalaSegura.Peligros(estado);
                if (peligros.Count == 0) break;
                string e = peligros[0].elemento;
                if (e == SalaSegura.OpDelantal) yield return p.Clic(operador.Delantal);
                else if (e == SalaSegura.OpTiroides) yield return p.Clic(operador.Tiroides);
                else if (e == SalaSegura.OpDosimetro) yield return p.Clic(operador.Dosimetro);
                else if (e == SalaSegura.Pedal) yield return p.Clic(bModo);
                else if (e == SalaSegura.Tubo) { Tocar(e); yield return p.Esperar(); }
                else { TocarFicha(sala.FichaDe(e)); yield return p.Esperar(); }
            }
            yield return p.Clic(bAviso);
            yield return p.Disparo(pedal, 0.8f);
        }
    }
}
