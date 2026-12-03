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
    /// <summary>M5 MG3 «Desafío Espinal» (m5_s3).</summary>
    public class JuegoDesafioEspinal : JuegoBase
    {
        [Serializable] private class Caso : CasoBase { public float initialVertebraOffset; public bool cervicothoracic; public string axialFinding; public string breach; }
        [Serializable] private class Lista { public Caso[] cases; }

        private Caso[] casos;
        private Caso caso;
        private DesafioEspinal espinal;

        private MonitorFluoroscopico monitor;
        private Perilla pParalelaje;
        private Button bConfirmarPar, bGafas, bManos, bTraccion, bGiroCabezaPedal, bMedial, bAprobarCbct;
        private TMP_Text txtEstado;
        private bool pausa = true;
        private bool parOk, latOk, tocoMedial, gafas, manosFuera, traccion, giroSostenido;
        private readonly float[] buffer = new float[MonitorFluoroscopico.Resolucion * MonitorFluoroscopico.Resolucion];

        public override string Titulo => "Desafío Espinal";
        public override string Mision =>
            "1. Centra la vértebra para eliminar el doble contorno de los platillos (paralelaje).\n" +
            "2. En lateral, mantén pulsado el giro de cabeza al disparar, con gafas plomadas y manos fuera.\n" +
            "3. En el CBCT axial, toca el tornillo que rompe la cortical medial o aprueba si el canal está libre.";

        public override int CargarCasos(string json)
        {
            var todos = JsonUtility.FromJson<Lista>(json)?.cases ?? Array.Empty<Caso>();
            var validos = new List<Caso>();
            foreach (var c in todos) if (c != null && !string.IsNullOrEmpty(c.breach)) validos.Add(c);
            casos = validos.ToArray();
            return Mathf.Min(casos.Length, 3);
        }

        public override (string titulo, string contexto) DescribirCaso(int i) => (casos[i].title, casos[i].context);

        public override void Construir(RectTransform area)
        {
            monitor = MonitorFluoroscopico.Crear(area, new Vector2(0.02f, 0.14f), new Vector2(0.54f, 0.98f));
            monitor.AlTocar += _ => { if (!pausa && latOk && espinal.Perforacion == "medial") { tocoMedial = true; Ctx.Audio.Toque(); Pintar(); } };
            txtEstado = Ui.Texto("Estado", area, "", 16, Ui.Claro, TextAlignmentOptions.MidlineLeft,
                new Vector2(0.02f, 0.02f), new Vector2(0.54f, 0.12f), negrita: true);

            var der = Ui.Caja("Controles", area, Ui.Panel, new Vector2(0.56f, 0.03f), new Vector2(0.98f, 0.98f)).transform;
            pParalelaje = Perilla.Crear(der, "1. Centrado vertebral (paralelaje)", -0.7f, 0.7f, 0f, 0.08f, v => $"{v:+0.00;-0.00;0.00}",
                new Vector2(0.04f, 0.76f), new Vector2(0.96f, 0.97f));
            pParalelaje.AlCambiar += v => { espinal.DesfaseActual = v; Pintar(); };
            bConfirmarPar = Ui.BotonAnclado("ParOk", der, "1. VERIFICAR PLATILLOS", Ui.Boton, VerificarPar, new Vector2(0.04f, 0.65f), new Vector2(0.96f, 0.74f), Vector2.zero, Vector2.zero, 15);

            bGafas = Ui.BotonAnclado("Gafas", der, "", Ui.Boton, () => { gafas = !gafas; Pintar(); }, new Vector2(0.04f, 0.53f), new Vector2(0.49f, 0.63f), Vector2.zero, Vector2.zero, 14);
            bManos = Ui.BotonAnclado("Manos", der, "", Ui.Boton, () => { manosFuera = !manosFuera; Pintar(); }, new Vector2(0.51f, 0.53f), new Vector2(0.96f, 0.63f), Vector2.zero, Vector2.zero, 14);
            bTraccion = Ui.BotonAnclado("Tracc", der, "", Ui.Boton, () => { traccion = !traccion; Pintar(); }, new Vector2(0.04f, 0.41f), new Vector2(0.96f, 0.51f), Vector2.zero, Vector2.zero, 14);
            bGiroCabezaPedal = Ui.BotonAnclado("Giro", der, "2. SOSTENER GIRO CABEZA + DISPARAR LATERAL", Ui.Accion, () => { giroSostenido = true; VerificarLateral(); },
                new Vector2(0.04f, 0.25f), new Vector2(0.96f, 0.39f), Vector2.zero, Vector2.zero, 15);

            bMedial = Ui.BotonAnclado("Medial", der, "3. REPORTAR INVASIÓN MEDIAL", Ui.Rojo, () => CerrarCbct(true), new Vector2(0.04f, 0.04f), new Vector2(0.49f, 0.21f), Vector2.zero, Vector2.zero, 14);
            bAprobarCbct = Ui.BotonAnclado("Libre", der, "3. APROBAR CANAL LIBRE", Ui.Accion, () => CerrarCbct(false), new Vector2(0.51f, 0.04f), new Vector2(0.96f, 0.21f), Vector2.zero, Vector2.zero, 14);
        }

        public override void EmpezarCaso(int indice)
        {
            caso = casos[indice];
            espinal = new DesafioEspinal(caso.initialVertebraOffset, caso.cervicothoracic, caso.breach);
            Sesion.IniciarCaso(caso.id, caso.title, DesafioEspinal.Referencia());
            parOk = latOk = tocoMedial = gafas = manosFuera = traccion = giroSostenido = false;
            pParalelaje.Fijar(caso.initialVertebraOffset);
            pParalelaje.OcultarMeta();
            Pintar();
        }

        public override void Pausar(bool p) { pausa = p; }

        public override string TextoTutor() =>
            $"{caso.title}.\n1. Centra a 0,00 para alinear platillos.\n2. Gafas, manos fuera, {(caso.cervicothoracic ? "tracción de hombros (C7-T1), " : "")}y giro de cabeza.\n3. CBCT: {caso.axialFinding}";

        public override void AlActivarTutor() => pParalelaje.MostrarMeta(-0.08f, 0.08f);

        public override string ConceptoDe(string codigo) => codigo switch
        {
            DesafioEspinal.ErrorParalelaje => "Paralelaje: centra la vértebra hasta que los platillos dejen de verse dobles.",
            DesafioEspinal.SinGiroCabeza => "En lateral espinal, gira la cabeza y usa gafas plomadas para proteger cristalino y tiroides.",
            DesafioEspinal.ManosEnElHaz => "Mantén las manos fuera del haz primario.",
            DesafioEspinal.PerforacionOmitida => "CBCT axial: las perforaciones mediales invaden el canal medular y deben revisarse.",
            _ => codigo,
        };

        private void VerificarPar()
        {
            if (pausa) return;
            Ctx.Disparo();
            Sesion.SumarDosis(0.0001d, 0.6d);
            var res = espinal.VerificarParalelaje();
            if (res.ok) { parOk = true; Ctx.Audio.Toque(); Pintar(); return; }
            Ctx.Audio.Error();
            Sesion.AnotarIntentoFallido(new[] { (res.codigo, res.mensaje) });
            Ctx.Nova.Consecuencia("Doble contorno", new[] { res.mensaje }, Tono.Peligro);
        }

        private void VerificarLateral()
        {
            if (pausa || !parOk) return;
            Ctx.Disparo();
            Sesion.SumarDosis(0.0001d, 0.8d);
            var err = espinal.EvaluarLateral(giroSostenido, gafas, manosFuera, traccion);
            if (err.Count == 0) { latOk = true; Ctx.Audio.Toque(); Pintar(); return; }
            Sesion.AnotarIntentoFallido(err);
            var msgs = new List<string>();
            foreach (var (_, m) in err) msgs.Add(m);
            Ctx.Nova.Consecuencia("Lateral incompleta", msgs, Tono.Peligro);
        }

        private void CerrarCbct(bool reportaMedial)
        {
            if (pausa || !latOk) return;
            var res = espinal.EvaluarCbct(reportaMedial, tocoMedial);
            if (res.ok) { Ctx.Audio.Acierto(); Ctx.ResolverCaso(); return; }
            Ctx.Audio.Error();
            Sesion.AnotarIntentoFallido(new[] { (res.codigo, res.mensaje) });
            Ctx.Nova.Consecuencia("Lectura CBCT", new[] { res.mensaje }, Tono.Peligro);
        }

        private void Pintar()
        {
            if (!latOk)
            {
                float d = (float)Math.Abs(espinal.DesfaseActual) * 0.25f;
                MonitorComun.Renderizar(monitor, buffer, (x, y) =>
                {
                    float p1 = Mathf.Abs(y - 0.2f) < 0.04f && Mathf.Abs(x) < 0.45f ? 0.82f : 0.14f;
                    float p2 = Mathf.Abs(y - 0.2f - d) < 0.04f && Mathf.Abs(x) < 0.45f ? 0.55f : 0f;
                    return Mathf.Max(p1, p2);
                }, parOk ? "LATERAL DE COLUMNA" : "PARALAJE VERTEBRAL");
            }
            else
            {
                MonitorComun.Renderizar(monitor, buffer, (x, y) =>
                {
                    float canal = (x * x + y * y) < 0.18f ? 0.08f : 0.14f;
                    float cuerpo = (x * x + y * y) >= 0.18f && (x * x + y * y) < 0.48f ? 0.68f : canal;
                    if (espinal.Perforacion == "medial" && MonitorComun.Capsula(x, y, -0.45f, -0.35f, -0.05f, -0.05f, 0.04f) < 0f) cuerpo = 0.96f;
                    return cuerpo;
                }, "CBCT AXIAL · PEDÍCULOS");
            }
            txtEstado.text = $"1. Paralelaje: {(parOk ? "OK" : "pendiente")} · 2. Lateral: {(latOk ? "OK" : "pendiente")} · 3. CBCT{(tocoMedial ? " (tocado)" : "")}";
            Ui.EtiquetaDe(bGafas, gafas ? "● Gafas plomadas" : "Sin gafas");
            Ui.EtiquetaDe(bManos, manosFuera ? "● Manos fuera" : "Manos en haz");
            bTraccion.gameObject.SetActive(caso.cervicothoracic);
            Ui.EtiquetaDe(bTraccion, traccion ? "● Tracción de hombros (C7-T1)" : "Aplicar tracción hombros (C7-T1)");
        }
    }
}
