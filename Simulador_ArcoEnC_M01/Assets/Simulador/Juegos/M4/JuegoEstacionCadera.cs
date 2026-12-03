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
    public class JuegoEstacionCadera : JuegoBase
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
        private readonly float[] buffer = new float[MonitorFluoroscopico.Resolucion * MonitorFluoroscopico.Resolucion];

        public override string Titulo => "Estación Cadera";
        public override string Mision =>
            "1. Entra con el arco entre las piernas en la mesa de tracción sin golpear los postes.\n" +
            "2. En axial translateral, ubica al equipo del lado del detector (cadera operada).\n" +
            "3. Toca la punta del tornillo y el ápex femoral en el monitor para medir el TAD y decide aceptar (< 25 mm) o reposicionar.";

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
            monitor = MonitorFluoroscopico.Crear(area, new Vector2(0.02f, 0.14f), new Vector2(0.54f, 0.98f));
            monitor.AlTocar += TocarMonitor;

            txtEstado = Ui.Texto("Estado", area, "", 16, Ui.Claro, TextAlignmentOptions.MidlineLeft,
                new Vector2(0.02f, 0.02f), new Vector2(0.54f, 0.12f), negrita: true);

            var der = Ui.Caja("Controles", area, Ui.Panel, new Vector2(0.56f, 0.03f), new Vector2(0.98f, 0.98f)).transform;
            Ui.Texto("TitLado", der, "2. UBICACIÓN EN AXIAL TRANSLATERAL", 16, Ui.Cian, TextAlignmentOptions.TopLeft,
                new Vector2(0.04f, 0.80f), new Vector2(0.96f, 0.96f), negrita: true);
            bLadoIzq = Ui.BotonAnclado("LadoIzq", der, "EQUIPO A LA IZQUIERDA", Ui.Boton, () => ElegirLado(false),
                new Vector2(0.04f, 0.62f), new Vector2(0.49f, 0.78f), Vector2.zero, Vector2.zero, 15);
            bLadoDer = Ui.BotonAnclado("LadoDer", der, "EQUIPO A LA DERECHA", Ui.Boton, () => ElegirLado(true),
                new Vector2(0.51f, 0.62f), new Vector2(0.96f, 0.78f), Vector2.zero, Vector2.zero, 15);

            Ui.Texto("TitTad", der, "3. MEDICIÓN DE TAD (BAUMGAERTNER < 25 mm)", 16, Ui.Cian, TextAlignmentOptions.TopLeft,
                new Vector2(0.04f, 0.42f), new Vector2(0.96f, 0.56f), negrita: true);
            bAceptar = Ui.BotonAnclado("Aceptar", der, "ACEPTAR GUÍA (TAD < 25 mm)", Ui.Accion, () => Decidir(true),
                new Vector2(0.04f, 0.22f), new Vector2(0.96f, 0.38f), Vector2.zero, Vector2.zero, 16);
            bReposicionar = Ui.BotonAnclado("Reposicionar", der, "REPOSICIONAR GUÍA (RIESGO CUT-OUT)", Ui.Rojo, () => Decidir(false),
                new Vector2(0.04f, 0.04f), new Vector2(0.96f, 0.20f), Vector2.zero, Vector2.zero, 16);
        }

        public override void EmpezarCaso(int indice)
        {
            caso = casos[indice];
            bool der = string.Equals(caso.side, "derecha", StringComparison.OrdinalIgnoreCase);
            cadera = new EstacionCadera(der, caso.tadApMm, caso.tadLatMm);
            Sesion.IniciarCaso(caso.id, caso.title, EstacionCadera.Referencia());
            toquesTad = 0;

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

        private void TocarMonitor(Vector2 _)
        {
            if (pausa || !cadera.ArcoEntrePiernas) return;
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
                float sep = (cadera.TadTotal - 14) * 0.015f;
                MonitorComun.Renderizar(monitor, buffer, (x, y) =>
                {
                    float cabeza = (x * x + y * y) < 0.25f ? 0.65f : 0.14f;
                    float tornillo = MonitorComun.Capsula(x, y, -0.65f, -0.25f, -sep, -sep * 0.3f, 0.045f) < 0f ? 0.95f : 0f;
                    return Mathf.Max(cabeza, tornillo);
                }, "AP + LATERAL CADERA");
                txtEstado.text = cadera.MedicionHecha
                    ? $"TAD medido: {cadera.TadApMm} + {cadera.TadLatMm} = {cadera.TadTotal} mm"
                    : $"Toca la punta del tornillo y el ápex femoral en el monitor ({toquesTad}/2)";
            }
            Ui.EtiquetaDe(bLadoIzq, !cadera.CaderaDerecha && cadera.EquipoLadoDetector ? "● IZQUIERDA (DETECTOR)" : "EQUIPO A LA IZQUIERDA");
            Ui.EtiquetaDe(bLadoDer, cadera.CaderaDerecha && cadera.EquipoLadoDetector ? "● DERECHA (DETECTOR)" : "EQUIPO A LA DERECHA");
        }
    }
}
