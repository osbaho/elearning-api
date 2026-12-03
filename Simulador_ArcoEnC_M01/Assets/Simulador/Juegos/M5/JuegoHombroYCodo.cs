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
    /// <summary>M5 MG1 «Hombro y Codo» (m5_s1).</summary>
    public class JuegoHombroYCodo : JuegoBase
    {
        [Serializable] private class Caso : CasoBase { public int glenoidTiltDeg; public bool calcarBreach; public string rotationFinding; public bool elbowCanFlex; }
        [Serializable] private class Lista { public Caso[] cases; }

        private Caso[] casos;
        private Caso caso;
        private HombroYCodo hc;

        private MonitorFluoroscopico monitor;
        private Perilla pGrashey, pRotacion;
        private Button bGrashey, bCalcarOk, bCalcarBreach, bFlexCodo, bRotarArcoCodo;
        private TMP_Text txtEstado;
        private bool pausa = true;
        private bool tocoCalcar, grasheyOk, calcarOk;
        private readonly float[] buffer = new float[MonitorFluoroscopico.Resolucion * MonitorFluoroscopico.Resolucion];

        public override string Titulo => "Hombro y Codo";
        public override string Mision =>
            "1. Angula el arco para lograr una Grashey verdadera (interlínea glenohumeral abierta).\n" +
            "2. Rota el húmero dinámicamente y toca el tornillo calcar si asoma en la articulación.\n" +
            "3. En el control lateral de codo, flexiona el codo si la lesión lo permite o retira la mesa auxiliar para rotar el arco.";

        public override int CargarCasos(string json)
        {
            var todos = JsonUtility.FromJson<Lista>(json)?.cases ?? Array.Empty<Caso>();
            var validos = new List<Caso>();
            foreach (var c in todos) if (c != null && c.glenoidTiltDeg >= 30) validos.Add(c);
            casos = validos.ToArray();
            return Mathf.Min(casos.Length, 3);
        }

        public override (string titulo, string contexto) DescribirCaso(int i) => (casos[i].title, casos[i].context);

        public override void Construir(RectTransform area)
        {
            monitor = MonitorFluoroscopico.Crear(area, new Vector2(0.02f, 0.14f), new Vector2(0.54f, 0.98f));
            monitor.AlTocar += _ => { if (!pausa && grasheyOk && hc.TornilloVisible) { tocoCalcar = true; Ctx.Audio.Toque(); Pintar(); } };
            txtEstado = Ui.Texto("Estado", area, "", 16, Ui.Claro, TextAlignmentOptions.MidlineLeft,
                new Vector2(0.02f, 0.02f), new Vector2(0.54f, 0.12f), negrita: true);

            var der = Ui.Caja("Controles", area, Ui.Panel, new Vector2(0.56f, 0.03f), new Vector2(0.98f, 0.98f)).transform;
            pGrashey = Perilla.Crear(der, "1. Angulación Grashey", 10f, 50f, 10f, 3f, v => $"{v:0}°", new Vector2(0.04f, 0.76f), new Vector2(0.96f, 0.97f));
            pGrashey.AlCambiar += v => { hc.AnguloGrasheyDeg = Mathf.RoundToInt(v); Pintar(); };
            bGrashey = Ui.BotonAnclado("VerGrashey", der, "1. CONFIRMAR GRASHEY", Ui.Boton, ConfirmarGrashey, new Vector2(0.04f, 0.65f), new Vector2(0.96f, 0.74f), Vector2.zero, Vector2.zero, 15);

            pRotacion = Perilla.Crear(der, "2. Rotación dinámica del húmero", -40f, 40f, 0f, 5f, v => $"{v:+0;-0;0}°", new Vector2(0.04f, 0.43f), new Vector2(0.96f, 0.63f));
            pRotacion.AlCambiar += v => { hc.RotacionHumeroDeg = Mathf.RoundToInt(v); Pintar(); };
            bCalcarBreach = Ui.BotonAnclado("CalcarSi", der, "REPORTAR TORNILLO CALCAR", Ui.Rojo, () => ConfirmarCalcar(true), new Vector2(0.04f, 0.31f), new Vector2(0.49f, 0.41f), Vector2.zero, Vector2.zero, 14);
            bCalcarOk = Ui.BotonAnclado("CalcarNo", der, "CALCAR LIBRE", Ui.Boton, () => ConfirmarCalcar(false), new Vector2(0.51f, 0.31f), new Vector2(0.96f, 0.41f), Vector2.zero, Vector2.zero, 14);

            Ui.Texto("Tit3", der, "3. LATERAL DE CODO", 15, Ui.Cian, TextAlignmentOptions.TopLeft, new Vector2(0.04f, 0.19f), new Vector2(0.96f, 0.28f), negrita: true);
            bFlexCodo = Ui.BotonAnclado("Flex", der, "FLEXIONAR CODO DEL PACIENTE", Ui.Accion, () => ConfirmarCodo(true), new Vector2(0.04f, 0.04f), new Vector2(0.49f, 0.18f), Vector2.zero, Vector2.zero, 14);
            bRotarArcoCodo = Ui.BotonAnclado("ArcCodo", der, "RETIRAR MESA Y ROTAR ARCO", Ui.Boton, () => ConfirmarCodo(false), new Vector2(0.51f, 0.04f), new Vector2(0.96f, 0.18f), Vector2.zero, Vector2.zero, 14);
        }

        public override void EmpezarCaso(int indice)
        {
            caso = casos[indice];
            hc = new HombroYCodo(caso.glenoidTiltDeg, caso.calcarBreach, caso.elbowCanFlex);
            Sesion.IniciarCaso(caso.id, caso.title, HombroYCodo.Referencia());
            tocoCalcar = grasheyOk = calcarOk = false;
            pGrashey.Fijar(10f);
            pRotacion.Fijar(0f);
            pGrashey.OcultarMeta();
            Pintar();
        }

        public override void Pausar(bool p) { pausa = p; }

        public override string TextoTutor() =>
            $"{caso.title}.\n1. Grashey a ~{caso.glenoidTiltDeg}°.\n2. Rota ±30°: {caso.rotationFinding}\n3. Codo: {(caso.elbowCanFlex ? "flexionar el codo" : "retirar mesa y rotar el arco")}.";

        public override void AlActivarTutor() => pGrashey.MostrarMeta(caso.glenoidTiltDeg - 5f, caso.glenoidTiltDeg + 5f);

        public override string ConceptoDe(string codigo) => codigo switch
        {
            HombroYCodo.FalsoApHombro => "Grashey verdadera: angula 30–45° hasta abrir la interlínea glenohumeral.",
            HombroYCodo.CalcarOmitido => "Rotación dinámica: los tornillos calcar inferomediales se comprueban rotando el húmero.",
            HombroYCodo.ColisionCodo => "Lateral de codo: flexiona el codo si es seguro; si no, retira la mesa auxiliar antes de rotar el arco.",
            _ => codigo,
        };

        private void ConfirmarGrashey()
        {
            if (pausa) return;
            Ctx.Disparo();
            Sesion.SumarDosis(0.0001d, 0.5d);
            var res = hc.VerificarGrashey();
            if (res.ok) { grasheyOk = true; Ctx.Audio.Toque(); Pintar(); return; }
            Ctx.Audio.Error();
            Sesion.AnotarIntentoFallido(new[] { (res.codigo, res.mensaje) });
            Ctx.Nova.Consecuencia("Grashey superpuesta", new[] { res.mensaje }, Tono.Peligro);
        }

        private void ConfirmarCalcar(bool reporta)
        {
            if (pausa || !grasheyOk) return;
            Ctx.Disparo();
            Sesion.SumarDosis(0.0001d, 0.5d);
            var res = hc.EvaluarCalcar(reporta, tocoCalcar);
            if (res.ok) { calcarOk = true; Ctx.Audio.Toque(); Pintar(); return; }
            Ctx.Audio.Error();
            Sesion.AnotarIntentoFallido(new[] { (res.codigo, res.mensaje) });
            Ctx.Nova.Consecuencia("Tornillo calcar", new[] { res.mensaje }, Tono.Peligro);
        }

        private void ConfirmarCodo(bool flex)
        {
            if (pausa || !calcarOk) return;
            Ctx.Disparo();
            Sesion.SumarDosis(0.0001d, 0.5d);
            var res = hc.EvaluarLateralCodo(flex);
            if (res.ok) { Ctx.Audio.Acierto(); Ctx.ResolverCaso(); return; }
            Ctx.Audio.Error();
            Sesion.AnotarIntentoFallido(new[] { (res.codigo, res.mensaje) });
            Ctx.Nova.Consecuencia("Colisión en lateral de codo", new[] { res.mensaje }, Tono.Peligro);
        }

        private void Pintar()
        {
            float sep = Mathf.Abs(hc.AnguloGrasheyDeg - hc.InclinacionGlenaDeg) <= 5 ? 0.14f : 0.01f;
            MonitorComun.Renderizar(monitor, buffer, (x, y) =>
            {
                float cab = ((x - 0.15f) * (x - 0.15f) + y * y) < 0.18f ? 0.72f : 0.14f;
                float glena = Mathf.Abs(x + 0.35f + sep) < 0.08f && Mathf.Abs(y) < 0.45f ? 0.68f : 0f;
                float v = Mathf.Max(cab, glena);
                if (hc.TornilloVisible && MonitorComun.Capsula(x, y, 0.1f, -0.35f, -0.18f, -0.1f, 0.035f) < 0f) v = 0.96f;
                return v;
            }, grasheyOk ? (calcarOk ? "LISTO PARA CODO" : "ROTACIÓN CALCAR") : "GRASHEY");
            txtEstado.text = $"1. Grashey: {(grasheyOk ? "OK" : "pendiente")} · 2. Calcar: {(calcarOk ? "OK" : (tocoCalcar ? "señalado" : "rotar"))} · 3. Codo";
        }
    }
}
