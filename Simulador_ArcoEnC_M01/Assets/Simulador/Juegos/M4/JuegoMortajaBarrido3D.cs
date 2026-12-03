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
    /// <summary>M4 MG3 «Mortaja y Barrido 3D» (m4_s3).</summary>
    public class JuegoMortajaBarrido3D : JuegoBase
    {
        [Serializable] private class Caso : CasoBase { public string mprFinding; public string invadedJoint; }
        [Serializable] private class Lista { public Caso[] cases; }

        private Caso[] casos;
        private Caso caso;
        private MortajaBarrido3D mortaja;

        private MonitorFluoroscopico monitor;
        private Perilla pRotacion, pCortes;
        private Button bDespejar, bBarrido, bTornillo, bAprobar;
        private TMP_Text txtEstado;
        private bool pausa = true;
        private bool tocoTornillo, barridoHecho;
        private readonly float[] buffer = new float[MonitorFluoroscopico.Resolucion * MonitorFluoroscopico.Resolucion];

        public override string Titulo => "Mortaja y Barrido 3D";
        public override string Mision =>
            "1. Rota internamente el tobillo hasta abrir el espacio claro (mortaja verdadera).\n" +
            "2. Despeja obstáculos del radio de giro antes del barrido 3D.\n" +
            "3. Recorre los cortes MPR y toca el tornillo intraarticular si existe, o aprueba si la articulación está libre.";

        public override int CargarCasos(string json)
        {
            var todos = JsonUtility.FromJson<Lista>(json)?.cases ?? Array.Empty<Caso>();
            var validos = new List<Caso>();
            foreach (var c in todos) if (c != null && !string.IsNullOrEmpty(c.invadedJoint)) validos.Add(c);
            casos = validos.ToArray();
            return Mathf.Min(casos.Length, 3);
        }

        public override (string titulo, string contexto) DescribirCaso(int i) => (casos[i].title, casos[i].context);

        public override void Construir(RectTransform area)
        {
            monitor = MonitorFluoroscopico.Crear(area, new Vector2(0.02f, 0.14f), new Vector2(0.54f, 0.98f));
            monitor.AlTocar += _ => { if (!pausa && barridoHecho && mortaja.CorteMprActual == mortaja.CorteConTornillo) { tocoTornillo = true; Ctx.Audio.Toque(); Pintar(); } };
            txtEstado = Ui.Texto("Estado", area, "", 16, Ui.Claro, TextAlignmentOptions.MidlineLeft,
                new Vector2(0.02f, 0.02f), new Vector2(0.54f, 0.12f), negrita: true);

            var der = Ui.Caja("Controles", area, Ui.Panel, new Vector2(0.56f, 0.03f), new Vector2(0.98f, 0.98f)).transform;
            pRotacion = Perilla.Crear(der, "1. Rotación interna del tobillo", 0f, 30f, 0f, 3f, _ => "Ajustar en imagen",
                new Vector2(0.04f, 0.74f), new Vector2(0.96f, 0.96f));
            pRotacion.AlCambiar += v => { mortaja.RotacionInternaDeg = Mathf.RoundToInt(v); Pintar(); };

            bDespejar = Ui.BotonAnclado("Despejar", der, "2. DESPEJAR CABLES Y SOPORTES", Ui.Boton, () => { mortaja.ObstaculoDespejado = true; Pintar(); },
                new Vector2(0.04f, 0.60f), new Vector2(0.96f, 0.71f), Vector2.zero, Vector2.zero, 15);
            bBarrido = Ui.BotonAnclado("Barrido", der, "EJECUTAR BARRIDO 3D", Ui.Boton, EjecutarBarrido,
                new Vector2(0.04f, 0.47f), new Vector2(0.96f, 0.58f), Vector2.zero, Vector2.zero, 16);

            pCortes = Perilla.Crear(der, "3. Cortes MPR (1 a 6)", 1f, 6f, 1f, 1f, v => $"Corte {v:0}/6",
                new Vector2(0.04f, 0.22f), new Vector2(0.96f, 0.44f));
            pCortes.AlCambiar += v => { mortaja.CorteMprActual = Mathf.RoundToInt(v); Pintar(); };

            bTornillo = Ui.BotonAnclado("Reportar", der, "REPORTAR TORNILLO INTRAARTICULAR", Ui.Rojo, () => Cerrar(true),
                new Vector2(0.04f, 0.04f), new Vector2(0.49f, 0.19f), Vector2.zero, Vector2.zero, 14);
            bAprobar = Ui.BotonAnclado("Aprobar", der, "APROBAR (LIBRE)", Ui.Accion, () => Cerrar(false),
                new Vector2(0.51f, 0.04f), new Vector2(0.96f, 0.19f), Vector2.zero, Vector2.zero, 15);
        }

        public override void EmpezarCaso(int indice)
        {
            caso = casos[indice];
            mortaja = new MortajaBarrido3D(caso.invadedJoint);
            Sesion.IniciarCaso(caso.id, caso.title, MortajaBarrido3D.Referencia());
            tocoTornillo = false;
            barridoHecho = false;
            pRotacion.Fijar(0f);
            pCortes.Fijar(1f);
            pRotacion.OcultarMeta();
            Pintar();
        }

        public override void Pausar(bool p) { pausa = p; }

        public override string TextoTutor() =>
            $"{caso.title}.\n1. Rota el tobillo hasta abrir el espacio claro (15–22°).\n2. Despeja cables y ejecuta barrido 3D.\n3. En corte 4/6: {caso.mprFinding}";

        public override void AlActivarTutor() => pRotacion.MostrarMeta(15f, 22f);

        public override string ConceptoDe(string codigo) => codigo switch
        {
            MortajaBarrido3D.MortajaInvalida => "Mortaja verdadera: rota internamente el tobillo hasta abrir el espacio claro tibioperoneo.",
            MortajaBarrido3D.ColisionBarrido => "Antes de un barrido 3D, verifica el despeje de obstáculos en el radio de giro.",
            MortajaBarrido3D.TornilloOmitido => "Recorre los cortes MPR para detectar tornillos intraarticulares ocultos.",
            MortajaBarrido3D.FalsoTornillo => "Verifica el corte antes de reportar invasión: los tornillos subcondrales extraarticulares se aprueban.",
            _ => codigo,
        };

        private void EjecutarBarrido()
        {
            if (pausa) return;
            var m = mortaja.VerificarMortaja();
            if (!m.ok) { Ctx.Audio.Error(); Sesion.AnotarIntentoFallido(new[] { (m.codigo, m.mensaje) }); Ctx.Nova.Consecuencia("Mortaja cerrada", new[] { m.mensaje }, Tono.Peligro); return; }
            var b = mortaja.IniciarBarrido3D();
            if (!b.ok) { Ctx.Audio.Error(); Sesion.AnotarIntentoFallido(new[] { (b.codigo, b.mensaje) }); Ctx.Nova.Consecuencia("Colisión en barrido 3D", new[] { b.mensaje }, Tono.Peligro); return; }
            Ctx.Disparo();
            Sesion.SumarDosis(0.0002d, 1.0d);
            barridoHecho = true;
            Pintar();
        }

        private void Cerrar(bool reporta)
        {
            if (pausa || !barridoHecho) return;
            var res = mortaja.EvaluarMpr(reporta, tocoTornillo);
            if (res.ok) { Ctx.Audio.Acierto(); Ctx.ResolverCaso(); return; }
            Ctx.Audio.Error();
            Sesion.AnotarIntentoFallido(new[] { (res.codigo, res.mensaje) });
            Ctx.Nova.Consecuencia("Lectura MPR", new[] { res.mensaje }, Tono.Peligro);
        }

        private void Pintar()
        {
            if (!barridoHecho)
            {
                float claro = mortaja.MortajaAbierta ? 0.14f : 0.02f;
                MonitorComun.Renderizar(monitor, buffer, (x, y) =>
                {
                    if (Mathf.Abs(x + claro) < 0.05f && y > -0.3f && y < 0.4f) return 0.10f;
                    return Mathf.Abs(x) < 0.35f && Mathf.Abs(y) < 0.55f ? 0.68f : 0.14f;
                }, mortaja.MortajaAbierta ? "MORTAJA ABIERTA" : "MORTAJA SUPERPUESTA");
                txtEstado.text = $"1. Mortaja: {(mortaja.MortajaAbierta ? "abierta" : "superpuesta")} · 2. Obstáculos: {(mortaja.ObstaculoDespejado ? "despejados" : "pendiente")}";
            }
            else
            {
                bool muestraTornillo = mortaja.CorteMprActual == mortaja.CorteConTornillo;
                MonitorComun.Renderizar(monitor, buffer, (x, y) =>
                {
                    float baseH = Mathf.Abs(y) < 0.35f && Mathf.Abs(x) < 0.65f ? 0.62f : 0.14f;
                    if (Mathf.Abs(y) < 0.04f && Mathf.Abs(x) < 0.55f) baseH = 0.10f;
                    if (muestraTornillo && MonitorComun.Capsula(x, y, -0.3f, 0.25f, 0.05f, -0.02f, 0.04f) < 0f) baseH = 0.96f;
                    return baseH;
                }, $"MPR CORTE {mortaja.CorteMprActual}/6");
                txtEstado.text = tocoTornillo ? "Tornillo intraarticular señalado." : "Recorre los cortes 1–6 y toca el tornillo si invade la articulación.";
            }
            Ui.EtiquetaDe(bDespejar, mortaja.ObstaculoDespejado ? "● 2. OBSTÁCULOS DESPEJADOS" : "2. DESPEJAR CABLES Y SOPORTES");
        }
    }
}
