using System;
using System.Collections.Generic;
using ArcoC.Simulador.Kit;
using ArcoC.Simulador.Logica;
using ArcoC.Simulador.Nucleo;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ArcoC.Simulador.Juegos.M3
{
    /// <summary>M3 MG1 «Arquitecto del Haz» (m3_s1).</summary>
    public class JuegoArquitectoDelHaz : JuegoBase
    {
        [Serializable] private class Caso : CasoBase { public string receptorImage; public string receptor; public int heightOffsetCm; }
        [Serializable] private class Lista { public Caso[] cases; }

        private Caso[] casos;
        private Caso caso;
        private ArquitectoDelHaz arq;

        private MonitorFluoroscopico monitor;
        private Perilla pColimacion, pAltura;
        private Button bBloques, bIi, bFpd, bConfirmarLih, bPedalInnecesario;
        private TMP_Text txtInfo;
        private bool pausa = true;
        private bool disparoInnecesario;
        private readonly float[] buffer = new float[MonitorFluoroscopico.Resolucion * MonitorFluoroscopico.Resolucion];

        public override string Titulo => "Arquitecto del Haz";
        public override string Mision =>
            "1. Verifica los 4 bloques funcionales del arco.\n" +
            "2. Compara la imagen en el monitor y distingue entre intensificador (II) y panel plano (FPD).\n" +
            "3. Colima y compensa la altura sobre la última imagen retenida (LIH) sin volver a disparar.";

        public override int CargarCasos(string json)
        {
            var todos = JsonUtility.FromJson<Lista>(json)?.cases ?? Array.Empty<Caso>();
            var validos = new List<Caso>();
            foreach (var c in todos) if (c != null && !string.IsNullOrEmpty(c.receptor)) validos.Add(c);
            casos = validos.ToArray();
            return Mathf.Min(casos.Length, 3);
        }

        public override (string titulo, string contexto) DescribirCaso(int i) => (casos[i].title, $"{casos[i].context}\n\n{casos[i].receptorImage}");

        public override void Construir(RectTransform area)
        {
            monitor = MonitorFluoroscopico.Crear(area, new Vector2(0.02f, 0.14f), new Vector2(0.54f, 0.98f));
            txtInfo = Ui.Texto("Info", area, "", 16, Ui.Claro, TextAlignmentOptions.MidlineLeft,
                new Vector2(0.02f, 0.02f), new Vector2(0.54f, 0.12f), negrita: true);

            var der = Ui.Caja("Controles", area, Ui.Panel, new Vector2(0.56f, 0.03f), new Vector2(0.98f, 0.98f)).transform;
            bBloques = Ui.BotonAnclado("Bloques", der, "1. BLOQUES: TUBO → COLIMADOR → PACIENTE → RECEPTOR", Ui.Boton, () => { arq.Etapa1Completa = true; Pintar(); },
                new Vector2(0.04f, 0.84f), new Vector2(0.96f, 0.96f), Vector2.zero, Vector2.zero, 15);
            bIi = Ui.BotonAnclado("II", der, "2. ES INTENSIFICADOR (II)", Ui.Boton, () => ElegirReceptor("II"),
                new Vector2(0.04f, 0.70f), new Vector2(0.49f, 0.82f), Vector2.zero, Vector2.zero, 16);
            bFpd = Ui.BotonAnclado("FPD", der, "2. ES PANEL PLANO (FPD)", Ui.Boton, () => ElegirReceptor("FPD"),
                new Vector2(0.51f, 0.70f), new Vector2(0.96f, 0.82f), Vector2.zero, Vector2.zero, 16);

            pColimacion = Perilla.Crear(der, "3. Colimación sobre LIH", 0.3f, 1.0f, 1.0f, 0.05f, v => $"{v * 100f:0} %",
                new Vector2(0.04f, 0.44f), new Vector2(0.96f, 0.67f));
            pColimacion.AlCambiar += v => { arq.ColimacionLih = v; monitor.MarcoColimacion(v); };

            pAltura = Perilla.Crear(der, "3. Ajuste de altura (pasos de 4 cm)", -20f, 20f, 0f, 4f, v => $"{v:+0;-0;0} cm",
                new Vector2(0.04f, 0.20f), new Vector2(0.96f, 0.42f));
            pAltura.AlCambiar += v => { arq.AlturaActualCm = Mathf.RoundToInt(v); Pintar(); };

            bPedalInnecesario = Ui.BotonAnclado("LiveFluoro", der, "DISPARAR EN VIVO", Ui.Boton, () => { disparoInnecesario = true; Ctx.Disparo(); },
                new Vector2(0.04f, 0.04f), new Vector2(0.44f, 0.17f), Vector2.zero, Vector2.zero, 15);
            bConfirmarLih = Ui.BotonAnclado("ConfirmarLIH", der, "CONFIRMAR SOBRE LIH", Ui.Accion, ConfirmarLih,
                new Vector2(0.46f, 0.04f), new Vector2(0.96f, 0.17f), Vector2.zero, Vector2.zero, 16);
        }

        public override void EmpezarCaso(int indice)
        {
            caso = casos[indice];
            arq = new ArquitectoDelHaz(caso.receptor, caso.heightOffsetCm);
            Sesion.IniciarCaso(caso.id, caso.title, ArquitectoDelHaz.Referencia());
            disparoInnecesario = false;
            pColimacion.Fijar(1f);
            pAltura.Fijar(caso.heightOffsetCm);
            pColimacion.OcultarMeta();
            pAltura.OcultarMeta();
            Pintar();
        }

        public override void Pausar(bool p) { pausa = p; }

        public override string TextoTutor() =>
            $"{caso.title}.\n1. Confirma los 4 bloques.\n2. Receptor: {caso.receptor}.\n3. Cierra el colimador ≤ 60 % y lleva la altura a 0 cm sobre la LIH sin volver a disparar.";

        public override void AlActivarTutor()
        {
            pColimacion.MostrarMeta(0.3f, 0.6f);
            pAltura.MostrarMeta(-2f, 2f);
        }

        public override string ConceptoDe(string codigo) => codigo switch
        {
            ArquitectoDelHaz.ReceptorIncorrecto => "II vs FPD: el intensificador tiene campo circular con distorsión en corsé/S; el panel plano es cuadrado y recto.",
            ArquitectoDelHaz.DisparoSinColimar => "Colimar sobre la LIH reduce la dispersión y mejora el contraste.",
            ArquitectoDelHaz.FluoroInnecesaria => "LIH (última imagen retenida): planifica sobre la imagen congelada sin pisar de nuevo el pedal.",
            _ => codigo,
        };

        private void ElegirReceptor(string r)
        {
            if (pausa) return;
            var res = arq.VerificarReceptor(r);
            if (res.ok) { Ctx.Audio.Toque(); Pintar(); return; }
            Ctx.Audio.Error();
            Sesion.AnotarIntentoFallido(new[] { (res.codigo, res.mensaje) });
            Ctx.Nova.Consecuencia("Receptor incorrecto", new[] { res.mensaje }, Tono.Peligro);
        }

        private void ConfirmarLih()
        {
            if (pausa) return;
            var err = arq.EvaluarLih(disparoInnecesario);
            disparoInnecesario = false;
            if (!arq.Etapa1Completa) err.Add((ArquitectoDelHaz.ComponenteIncorrecto, "Confirma primero los 4 bloques funcionales del arco."));
            if (!arq.Etapa2Completa) err.Add((ArquitectoDelHaz.ReceptorIncorrecto, "Identifica primero si la imagen corresponde a II o FPD."));
            if (err.Count == 0)
            {
                Ctx.Audio.Acierto();
                Ctx.ResolverCaso();
                return;
            }
            Sesion.AnotarIntentoFallido(err);
            var msgs = new List<string>();
            foreach (var (_, m) in err) msgs.Add(m);
            Ctx.Nova.Consecuencia("Planificación incompleta", msgs, Tono.Peligro);
        }

        private void Pintar()
        {
            bool esIi = caso.receptor == "II";
            float dyOff = arq.AlturaActualCm * 0.02f;
            MonitorComun.Renderizar(monitor, buffer, (x, y) =>
            {
                if (!esIi && (Mathf.Abs(x) > 0.85f || Mathf.Abs(y) > 0.85f)) return 0.02f;
                float warp = esIi ? 0.14f * x * x * Mathf.Sign(y) : 0f;
                float v = Mathf.Abs((y - dyOff - warp)) < 0.08f && Mathf.Abs(x) < 0.72f ? 0.78f : 0.14f;
                return v;
            }, "LIH · ÚLTIMA IMAGEN RETENIDA");
            monitor.MarcoColimacion((float)arq.ColimacionLih);
            txtInfo.text = $"Desviación actual: {arq.AlturaActualCm:+0;-0;0} cm · {(arq.Etapa2Completa ? "Receptor verificado" : "Identifica II vs FPD")}";
            Ui.EtiquetaDe(bBloques, arq.Etapa1Completa ? "● 1. BLOQUES VERIFICADOS" : "1. CONFIRMAR BLOQUES: TUBO → COLIMADOR → PACIENTE → RECEPTOR");
        }
    }
}
