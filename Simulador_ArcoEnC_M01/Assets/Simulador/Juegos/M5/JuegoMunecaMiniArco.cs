using System;
using System.Collections.Generic;
using ArcoC.Simulador.Kit;
using ArcoC.Simulador.Logica;
using ArcoC.Simulador.Nucleo;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ArcoC.Simulador.Juegos.M5
{
    /// <summary>M5 MG2 «Muñeca y Manos Fuera del Haz» (m5_s2).</summary>
    public class JuegoMunecaMiniArco : JuegoBase
    {
        [Serializable] private class Caso : CasoBase { public string tangentialFinding; public string obliqueFinding; public bool drujBreach; public bool eplProtrusion; public int[] forcepsOptionsCm; }
        [Serializable] private class Lista { public Caso[] cases; }

        private Caso[] casos;
        private Caso caso;
        private MunecaMiniArco muneca;

        private MonitorFluoroscopico monitor;
        private TMP_Text txtEstado;
        private Button bVistaDorsal, bVistaDruj, bEscafoides, bMiniVert, bLadoDet, bPinza, bGuante, bConfirmar;
        private bool pausa = true;
        private bool tocoDorsal, tocoDruj, escafoidesOk, miniVert, ladoDet, guantePlomado;
        private string vistaDorsal = "pa_11", vistaDruj = "pa_11";
        private int idxPinza;
        private readonly float[] buffer = new float[MonitorFluoroscopico.Resolucion * MonitorFluoroscopico.Resolucion];

        public override string Titulo => "Muñeca y Manos Fuera del Haz";
        public override string Mision =>
            "1. En placa volar de radio distal, usa tangencial dorsal para tornillos dorsales y oblicua a 45° para DRUJ; toca el tornillo problemático en el monitor.\n" +
            "2. Despeja el escafoides con desviación cubital y extensión.\n" +
            "3. En mini arco: configuración vertical, lado del detector, pinza larga (> 15 cm) y sin guante plomado en el haz.";

        public override int CargarCasos(string json)
        {
            var todos = JsonUtility.FromJson<Lista>(json)?.cases ?? Array.Empty<Caso>();
            var validos = new List<Caso>();
            foreach (var c in todos) if (c != null && c.forcepsOptionsCm != null && c.forcepsOptionsCm.Length >= 2) validos.Add(c);
            casos = validos.ToArray();
            return Mathf.Min(casos.Length, 3);
        }

        public override (string titulo, string contexto) DescribirCaso(int i) => (casos[i].title, casos[i].context);

        public override void Construir(RectTransform area)
        {
            monitor = MonitorFluoroscopico.Crear(area, new Vector2(0.02f, 0.14f), new Vector2(0.54f, 0.98f));
            monitor.AlTocar += TocarMonitor;
            txtEstado = Ui.Texto("Estado", area, "", 16, Ui.Claro, TextAlignmentOptions.MidlineLeft,
                new Vector2(0.02f, 0.02f), new Vector2(0.54f, 0.12f), negrita: true);

            var der = Ui.Caja("Controles", area, Ui.Panel, new Vector2(0.56f, 0.03f), new Vector2(0.98f, 0.98f)).transform;
            bVistaDorsal = Ui.BotonAnclado("VDorsal", der, "", Ui.Boton, () => { vistaDorsal = vistaDorsal == "pa_11" ? "tangencial_dorsal" : "pa_11"; Pintar(); },
                new Vector2(0.04f, 0.85f), new Vector2(0.96f, 0.96f), Vector2.zero, Vector2.zero, 14);
            bVistaDruj = Ui.BotonAnclado("VDruj", der, "", Ui.Boton, () => { vistaDruj = vistaDruj == "pa_11" ? "oblicua_45" : "pa_11"; Pintar(); },
                new Vector2(0.04f, 0.72f), new Vector2(0.96f, 0.83f), Vector2.zero, Vector2.zero, 14);
            bEscafoides = Ui.BotonAnclado("Escaf", der, "", Ui.Boton, () => { escafoidesOk = !escafoidesOk; Pintar(); },
                new Vector2(0.04f, 0.59f), new Vector2(0.96f, 0.70f), Vector2.zero, Vector2.zero, 14);
            bMiniVert = Ui.BotonAnclado("MiniV", der, "", Ui.Boton, () => { miniVert = !miniVert; Pintar(); },
                new Vector2(0.04f, 0.46f), new Vector2(0.49f, 0.57f), Vector2.zero, Vector2.zero, 14);
            bLadoDet = Ui.BotonAnclado("LadoD", der, "", Ui.Boton, () => { ladoDet = !ladoDet; Pintar(); },
                new Vector2(0.51f, 0.46f), new Vector2(0.96f, 0.57f), Vector2.zero, Vector2.zero, 14);
            bPinza = Ui.BotonAnclado("Pinza", der, "", Ui.Boton, () => { idxPinza = (idxPinza + 1) % caso.forcepsOptionsCm.Length; Pintar(); },
                new Vector2(0.04f, 0.33f), new Vector2(0.96f, 0.44f), Vector2.zero, Vector2.zero, 14);
            bGuante = Ui.BotonAnclado("Guante", der, "", Ui.Boton, () => { guantePlomado = !guantePlomado; Pintar(); },
                new Vector2(0.04f, 0.20f), new Vector2(0.96f, 0.31f), Vector2.zero, Vector2.zero, 14);
            bConfirmar = Ui.BotonAnclado("Confirmar", der, "DISPARAR Y VERIFICAR MUÑECA", Ui.Accion, Confirmar,
                new Vector2(0.04f, 0.04f), new Vector2(0.96f, 0.17f), Vector2.zero, Vector2.zero, 16);
        }

        public override void EmpezarCaso(int indice)
        {
            caso = casos[indice];
            muneca = new MunecaMiniArco(caso.eplProtrusion, caso.drujBreach, caso.forcepsOptionsCm);
            Sesion.IniciarCaso(caso.id, caso.title, MunecaMiniArco.Referencia());
            tocoDorsal = tocoDruj = escafoidesOk = miniVert = ladoDet = false;
            guantePlomado = true;
            vistaDorsal = vistaDruj = "pa_11";
            idxPinza = 0;
            Pintar();
        }

        public override void Pausar(bool p) { pausa = p; }

        public override string TextoTutor() =>
            $"{caso.title}.\n• Dorsal: tangencial dorsal ({(caso.eplProtrusion ? "tocar tornillo arriba" : "sin protrusión")}).\n" +
            $"• DRUJ: oblicua 45° ({(caso.drujBreach ? "tocar tornillo abajo" : "libre")}).\n• Escafoides: desviación cubital + extensión.\n• Mini arco vertical, lado detector, pinza > 15 cm y sin guante plomado.";

        public override string ConceptoDe(string codigo) => codigo switch
        {
            MunecaMiniArco.VistaIncorrecta => "Radio distal: tangencial dorsal para tornillos dorsales (EPL) y oblicua 45° para DRUJ; escafoides con desviación cubital y extensión.",
            MunecaMiniArco.TornilloDorsalOmitido => "La vista tangencial dorsal revela tornillos que invaden el 3er/4to compartimento extensor.",
            MunecaMiniArco.TornilloDrujOmitido => "La oblicua a 45° despeja la articulación radiocubital distal.",
            MunecaMiniArco.ManoEnElHaz => "Mini arco: usa configuración vertical, lado del detector y pinza > 15 cm.",
            MunecaMiniArco.GuantePlomadoEnHaz => "Guante plomado en el haz hace que el ABC suba la técnica (Wagner 1996).",
            _ => codigo,
        };

        private void TocarMonitor(Vector2 p)
        {
            if (pausa) return;
            if (vistaDorsal == "tangencial_dorsal" && p.y > 0f && caso.eplProtrusion) { tocoDorsal = true; Ctx.Audio.Toque(); }
            if (vistaDruj == "oblicua_45" && p.y <= 0f && caso.drujBreach) { tocoDruj = true; Ctx.Audio.Toque(); }
            Pintar();
        }

        private void Confirmar()
        {
            if (pausa) return;
            Ctx.Disparo();
            Sesion.SumarDosis(0.0001d, 0.3d);
            var err = muneca.Evaluar(vistaDorsal, vistaDruj, tocoDorsal, tocoDruj, escafoidesOk, miniVert, ladoDet, caso.forcepsOptionsCm[idxPinza], guantePlomado);
            if (err.Count == 0) { Ctx.Audio.Acierto(); Ctx.ResolverCaso(); return; }
            Sesion.AnotarIntentoFallido(err);
            var msgs = new List<string>();
            foreach (var (_, m) in err) msgs.Add(m);
            Ctx.Nova.Consecuencia("Revisa proyecciones y manos", msgs, Tono.Peligro);
        }

        private void Pintar()
        {
            MonitorComun.Renderizar(monitor, buffer, (x, y) =>
            {
                float placa = Mathf.Abs(x) < 0.45f && Mathf.Abs(y) < 0.12f ? 0.85f : 0.14f;
                if (vistaDorsal == "tangencial_dorsal" && caso.eplProtrusion && MonitorComun.Capsula(x, y, 0.1f, 0.05f, 0.1f, 0.38f, 0.035f) < 0f) placa = 0.96f;
                if (vistaDruj == "oblicua_45" && caso.drujBreach && MonitorComun.Capsula(x, y, -0.15f, -0.05f, -0.15f, -0.38f, 0.035f) < 0f) placa = 0.96f;
                return placa;
            }, "MINI ARCO · MUÑECA");

            txtEstado.text = $"Dorsal: {(tocoDorsal ? "tocado" : (caso.eplProtrusion ? "tocar arriba" : "libre"))} · DRUJ: {(tocoDruj ? "tocado" : (caso.drujBreach ? "tocar abajo" : "libre"))}";
            Ui.EtiquetaDe(bVistaDorsal, $"Dorsal (EPL): {(vistaDorsal == "tangencial_dorsal" ? "● Tangencial dorsal" : "PA inclinada 11°")}");
            Ui.EtiquetaDe(bVistaDruj, $"DRUJ: {(vistaDruj == "oblicua_45" ? "● Oblicua 45°" : "PA inclinada 11°")}");
            Ui.EtiquetaDe(bEscafoides, escafoidesOk ? "● Escafoides: Desv. cubital + extensión" : "Escafoides: Posición neutra");
            Ui.EtiquetaDe(bMiniVert, miniVert ? "● Mini arco: VERTICAL" : "Mini arco: HORIZONTAL");
            Ui.EtiquetaDe(bLadoDet, ladoDet ? "● Lado DETECTOR" : "Lado TUBO");
            Ui.EtiquetaDe(bPinza, $"Pinza: {caso.forcepsOptionsCm[idxPinza]} cm");
            Ui.EtiquetaDe(bGuante, guantePlomado ? "■ Guante plomado EN EL HAZ" : "● Sin guante plomado en el haz");
        }
    }
}
