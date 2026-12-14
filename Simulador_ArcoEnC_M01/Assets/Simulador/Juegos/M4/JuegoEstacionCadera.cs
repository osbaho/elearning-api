using System.Collections;
using System;
using System.Collections.Generic;
using ArcoC.Simulador.Kit;
using ArcoC.Simulador.Logica;
using ArcoC.Simulador.Nucleo;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ArcoC.Simulador.Juegos.M4
{
    /// <summary>M4 MG1 «Estación Cadera» (m4_s1).</summary>
    public class JuegoEstacionCadera : JuegoBase, IJugableEnPruebas
    {
        [Serializable] private class Caso : CasoBase { public string side; public int tadApMm; public int tadLatMm; }
        [Serializable] private class Lista { public Caso[] cases; }

        private Caso[] casos;
        private Caso caso;
        private EstacionCadera cadera;

        private SalaVista sala;
        private MonitorFluoroscopico monitor;
        private TMP_Text txtEstado;
        private Button bLadoIzq, bLadoDer, bAceptar, bReposicionar;
        private bool pausa = true;
        private int toquesTad;
        private bool? ladoElegido;
        private readonly float[] buffer = new float[MonitorFluoroscopico.Resolucion * MonitorFluoroscopico.Resolucion];

        // Geometría de la imagen: el tornillo entra desde la cortical lateral hacia la cabeza (radio 0,5)
        private static readonly Vector2 Entrada = new Vector2(-0.65f, -0.25f);
        private const float RadioCabeza = 0.5f, ToleranciaToque = 0.12f;
        private float Separacion => (cadera.TadTotal - 14) * 0.015f;
        private Vector2 Punta => new Vector2(-Separacion, -Separacion * 0.3f);

        /// <summary>Ápex: donde el eje del tornillo corta el borde de la cabeza femoral.</summary>
        private Vector2 Apex
        {
            get
            {
                Vector2 d = (Punta - Entrada).normalized, o = Punta;
                float b = Vector2.Dot(o, d), c = o.sqrMagnitude - RadioCabeza * RadioCabeza;
                return o + d * (-b + Mathf.Sqrt(Mathf.Max(0f, b * b - c)));
            }
        }

        public override string Titulo => "Estación Cadera";
        public override string Mision =>
            "Fractura de cadera en mesa de tracción.\n\n" +
            "1. Lleva el arco a su posición de trabajo sin golpear el poste.\n" +
            "2. Decide de qué lado de la mesa se ubica el equipo para la axial translateral.\n" +
            "3. Mide la guía en la imagen (toca la punta del tornillo y luego el ápex de la cabeza femoral) y decide si se acepta.";

        public override int CargarCasos(string json)
        {
            var todos = JsonUtility.FromJson<Lista>(json)?.cases ?? Array.Empty<Caso>();
            var validos = new List<Caso>();
            foreach (var c in todos) if (c != null && !string.IsNullOrEmpty(c.side)) validos.Add(c);
            casos = validos.ToArray();
            return Mathf.Min(casos.Length, 3);
        }

        public override (string titulo, string contexto) DescribirCaso(int i) => (casos[i].title, casos[i].context);

        public override void Construir(RectTransform area)
        {
            sala = SalaVista.Crear(area, new Vector2(0.02f, 0.14f), new Vector2(0.54f, 0.98f));
            sala.PrepararFichas(3); // arco, poste de tracción y entrada entre piernas
            monitor = MonitorFluoroscopico.Crear(area, new Vector2(0.02f, 0.14f), new Vector2(0.54f, 0.98f));
            monitor.AlTocar += TocarMonitor;

            txtEstado = Ui.Texto("Estado", area, "", Pantalla.Letra(16, 24), Ui.Claro, TextAlignmentOptions.MidlineLeft,
                new Vector2(0.02f, 0.02f), new Vector2(0.54f, 0.12f), negrita: true);

            var der = Ui.Caja("Controles", area, Ui.Panel, new Vector2(0.56f, 0.03f), new Vector2(0.98f, 0.98f)).transform;
            if (Pantalla.Compacta)
            {
                // Teléfono (Kit/Pantalla.cs): renglones de alto fijo, con botones de 44 px o más; terminan a 372 del borde
                const float T = Pantalla.Tactil;
                Pantalla.Texto("TitLado", der, "2. UBICACIÓN EN AXIAL TRANSLATERAL", 24, Ui.Cian, TextAlignmentOptions.TopLeft, 0.04f, 0.96f, 12f, 36f, negrita: true);
                bLadoIzq = Pantalla.Boton("LadoIzq", der, "EQUIPO A LA IZQUIERDA", Ui.Boton, () => ElegirLado(false), 0.04f, 0.49f, 56f, T, 22);
                bLadoDer = Pantalla.Boton("LadoDer", der, "EQUIPO A LA DERECHA", Ui.Boton, () => ElegirLado(true), 0.51f, 0.96f, 56f, T, 22);
                Pantalla.Texto("TitTad", der, "3. MEDICIÓN DEL TAD Y DECISIÓN", 24, Ui.Cian, TextAlignmentOptions.TopLeft, 0.04f, 0.96f, 76f + T, 36f, negrita: true);
                bAceptar = Pantalla.Boton("Aceptar", der, "ACEPTAR LA GUÍA", Ui.Boton, () => Decidir(true), 0.04f, 0.49f, 132f + T, T, 22);
                bReposicionar = Pantalla.Boton("Reposicionar", der, "REPOSICIONAR LA GUÍA", Ui.Boton, () => Decidir(false), 0.51f, 0.96f, 132f + T, T, 22);
                return;
            }
            Ui.Texto("TitLado", der, "2. UBICACIÓN EN AXIAL TRANSLATERAL", 16, Ui.Cian, TextAlignmentOptions.TopLeft,
                new Vector2(0.04f, 0.80f), new Vector2(0.96f, 0.96f), negrita: true);
            bLadoIzq = Ui.BotonAnclado("LadoIzq", der, "EQUIPO A LA IZQUIERDA", Ui.Boton, () => ElegirLado(false),
                new Vector2(0.04f, 0.62f), new Vector2(0.49f, 0.78f), Vector2.zero, Vector2.zero, 15);
            bLadoDer = Ui.BotonAnclado("LadoDer", der, "EQUIPO A LA DERECHA", Ui.Boton, () => ElegirLado(true),
                new Vector2(0.51f, 0.62f), new Vector2(0.96f, 0.78f), Vector2.zero, Vector2.zero, 15);

            Ui.Texto("TitTad", der, "3. MEDICIÓN DEL TAD Y DECISIÓN", 16, Ui.Cian, TextAlignmentOptions.TopLeft,
                new Vector2(0.04f, 0.44f), new Vector2(0.96f, 0.58f), negrita: true);
            bAceptar = Ui.BotonAnclado("Aceptar", der, "ACEPTAR LA GUÍA", Ui.Boton, () => Decidir(true),
                new Vector2(0.04f, 0.33f), new Vector2(0.49f, 0.45f), Vector2.zero, Vector2.zero, 16);
            bReposicionar = Ui.BotonAnclado("Reposicionar", der, "REPOSICIONAR LA GUÍA", Ui.Boton, () => Decidir(false),
                new Vector2(0.51f, 0.33f), new Vector2(0.96f, 0.45f), Vector2.zero, Vector2.zero, 16);
        }

        public override void EmpezarCaso(int indice)
        {
            caso = casos[indice];
            bool der = string.Equals(caso.side, "derecha", StringComparison.OrdinalIgnoreCase);
            cadera = new EstacionCadera(der, caso.tadApMm, caso.tadLatMm);
            Sesion.IniciarCaso(caso.id, caso.title, EstacionCadera.Referencia());
            toquesTad = 0;
            ladoElegido = null;

            sala.QuitarFichas();
            var fArco = sala.AgregarFicha("arco", "ARCO", "Arco en C", cadera.PosicionArco, Ui.Cian, true);
            fArco.AlMover += Arrastrar;
            fArco.AlSoltar += Arrastrar;
            sala.AgregarFicha("poste", "POSTE", "Poste de tracción", cadera.PosteTraccion, Ui.Ambar, false);
            sala.AgregarFicha("meta", "ENTRE", "Entrada entre piernas", new Pos(0, 0), Ui.Verde, false);
            sala.PintarArco(new ArcoEnSala());
            Pintar();
        }

        public override void Pausar(bool p) { pausa = p; }

        public override string TextoTutor() =>
            $"{caso.title}.\n1. Arrastra ARCO hasta la ficha verde evitando el poste.\n2. En cadera {caso.side}, el equipo va a la {caso.side} (lado del detector).\n3. Toca dos veces en el monitor para medir: TAD = {cadera.TadTotal} mm ({(cadera.TadAceptable ? "aceptar" : "reposicionar")}).";

        public override string ConceptoDe(string codigo) => codigo switch
        {
            EstacionCadera.ColisionPoste => "Mesa de tracción: entra entre las piernas a ~45° sin golpear los postes.",
            EstacionCadera.LadoTuboTranslateral => "Axial translateral: el equipo se ubica del lado del detector (cadera operada), nunca frente al tubo.",
            EstacionCadera.RiesgoCutout => "TAD ≥ 25 mm o posición superior aumenta el riesgo de cut-out (Baumgaertner).",
            EstacionCadera.BuenaRechazada => "TAD < 25 mm centro-centro es aceptable: evita disparos innecesarios.",
            _ => codigo,
        };

        private void Arrastrar(Ficha f, Pos p)
        {
            if (pausa || cadera.ArcoEntrePiernas) { f.Mover(cadera.PosicionArco); return; }
            var res = cadera.MoverArco(p);
            if (res.choco)
            {
                f.Mover(cadera.PosicionArco);
                f.Golpe();
                Ctx.Audio.Error();
                Sesion.AnotarIntentoFallido(new[] { (EstacionCadera.ColisionPoste, res.mensaje) });
                Ctx.Nova.Consecuencia("Colisión con poste", new[] { res.mensaje }, Tono.Peligro);
                return;
            }
            if (res.llego) { Ctx.Audio.Acierto(); Pintar(); }
        }

        private void ElegirLado(bool derecha)
        {
            if (pausa) return;
            ladoElegido = derecha;
            cadera.EquipoLadoDetector = derecha == cadera.CaderaDerecha;
            if (!cadera.EquipoLadoDetector)
            {
                Ctx.Audio.Error();
                Sesion.AnotarIntentoFallido(new[] { (EstacionCadera.LadoTuboTranslateral, "Quedaste del lado del tubo en la axial translateral.") });
                Ctx.Nova.Consecuencia("Lado del tubo", new[] { "Ubica al equipo del lado de la cadera operada (lado del detector)." }, Tono.Peligro);
            }
            else Ctx.Audio.Toque();
            Pintar();
        }

        private void TocarMonitor(Vector2 p)
        {
            if (pausa || !cadera.ArcoEntrePiernas || cadera.MedicionHecha) return;
            var objetivo = toquesTad == 0 ? Punta : Apex;
            if (Vector2.Distance(p, objetivo) > ToleranciaToque)
            {
                Ctx.Nova.Consecuencia("Medición", new[] { toquesTad == 0 ? "Toca justo en la punta del tornillo." : "Ahora toca el ápex: donde el eje del tornillo corta el borde de la cabeza femoral." }, Tono.Info, 3f);
                return;
            }
            toquesTad++;
            Ctx.Audio.Toque();
            if (toquesTad >= 2) cadera.MedicionHecha = true;
            Pintar();
        }

        private void Decidir(bool aceptar)
        {
            if (pausa || !cadera.ArcoEntrePiernas) return;
            Ctx.Disparo();
            Sesion.SumarDosis(0.00015d, 0.8d);
            var err = cadera.EvaluarDecision(aceptar);
            if (err.Count == 0) { Ctx.Audio.Acierto(); Ctx.ResolverCaso(); return; }
            Sesion.AnotarIntentoFallido(err);
            var msgs = new List<string>();
            foreach (var (_, m) in err) msgs.Add(m);
            Ctx.Nova.Consecuencia("Revisa la estación", msgs, Tono.Peligro);
        }

        private void Pintar()
        {
            bool faseMon = cadera.ArcoEntrePiernas;
            sala.gameObject.SetActive(!faseMon);
            monitor.gameObject.SetActive(faseMon);
            if (!faseMon)
            {
                txtEstado.text = "Etapa 1: Arrastra el arco entre las piernas sin tocar el poste.";
            }
            else
            {
                var punta = Punta; var apex = Apex; bool medido = cadera.MedicionHecha; int toques = toquesTad;
                MonitorComun.Renderizar(monitor, buffer, (x, y) =>
                {
                    var q = new Vector2(x, y);
                    float v = q.sqrMagnitude < RadioCabeza * RadioCabeza ? 0.65f : 0.14f;
                    if (MonitorComun.Capsula(x, y, Entrada.x, Entrada.y, -1.2f, -0.6f, 0.2f) < 0f) v = Mathf.Max(v, 0.58f); // cuello y diáfisis
                    if (MonitorComun.Capsula(x, y, Entrada.x, Entrada.y, punta.x, punta.y, 0.045f) < 0f) v = 0.95f;
                    // Marcas de la medición: un aro en cada punto tocado y la línea entre ambos
                    if (toques >= 1 && Mathf.Abs(Vector2.Distance(q, punta) - 0.05f) < 0.008f) v = 1f;
                    if (toques >= 2 && Mathf.Abs(Vector2.Distance(q, apex) - 0.05f) < 0.008f) v = 1f;
                    if (medido && MonitorComun.Capsula(x, y, punta.x, punta.y, apex.x, apex.y, 0.006f) < 0f) v = 1f;
                    return v;
                }, "CADERA AP");
                txtEstado.text = cadera.MedicionHecha
                    ? $"TAD medido: {cadera.TadApMm} + {cadera.TadLatMm} = {cadera.TadTotal} mm"
                    : toquesTad == 0 ? "Toca la punta del tornillo." : "Toca el ápex de la cabeza femoral.";
            }
            Ui.EtiquetaDe(bLadoIzq, ladoElegido == false ? "EQUIPO A LA IZQUIERDA · ELEGIDO" : "EQUIPO A LA IZQUIERDA");
            Ui.EtiquetaDe(bLadoDer, ladoElegido == true ? "EQUIPO A LA DERECHA · ELEGIDO" : "EQUIPO A LA DERECHA");
        }

        // ── Pruebas automatizadas (PuenteDePruebas; solo editor y builds de desarrollo) ──

        public IEnumerator JugarCaso(PuenteDePruebas p)
        {
            var arco = sala.FichaDe("arco");
            foreach (var punto in new[] { new Pos(-1.0, -1.2), new Pos(0.2, -0.6), new Pos(0, 0) })
                yield return p.Arrastre(arco, punto);
            ElegirLado(cadera.CaderaDerecha);
            yield return p.Esperar();
            yield return p.Toque(monitor, Punta);
            yield return p.Toque(monitor, Apex);
            Decidir(cadera.TadAceptable);
            yield return p.Esperar();
        }
    }
}
