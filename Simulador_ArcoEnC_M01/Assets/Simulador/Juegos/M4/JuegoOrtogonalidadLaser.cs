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
    /// <summary>M4 MG2 «Ortogonalidad y Láser» (m4_s2).</summary>
    public class JuegoOrtogonalidadLaser : JuegoBase
    {
        [Serializable] private class Caso : CasoBase { public bool hipPatientObese; public int initialCondylarErrorDeg; public int hiddenDisplacementMm; }
        [Serializable] private class Lista { public Caso[] cases; }

        private Caso[] casos;
        private Caso caso;
        private OrtogonalidadLaser orto;

        private MonitorFluoroscopico monitor;
        private TMP_Text txtEstado;
        private Button bLaserRodilla, bReparosCadera, bLaserCadera, bRotIzq, bRotDer, bRotArco, bTomarLat, bAprobar, bCorregir;
        private bool pausa = true;
        private bool movioArco;
        private readonly float[] buffer = new float[MonitorFluoroscopico.Resolucion * MonitorFluoroscopico.Resolucion];

        public override string Titulo => "Ortogonalidad y Láser";
        public override string Mision =>
            "1. Elige cuándo usar láser (rodilla/tobillo) frente a reparos óseos (cadera).\n" +
            "2. Logra la lateral condilar verdadera rotando la pierna (no el arco) hasta superponer los cóndilos.\n" +
            "3. Toma la proyección lateral ortogonal y detecta si existe desplazamiento oculto antes de aprobar.";

        public override int CargarCasos(string json)
        {
            var todos = JsonUtility.FromJson<Lista>(json)?.cases ?? Array.Empty<Caso>();
            var validos = new List<Caso>();
            foreach (var c in todos) if (c != null && c.initialCondylarErrorDeg != 0) validos.Add(c);
            casos = validos.ToArray();
            return Mathf.Min(casos.Length, 3);
        }

        public override (string titulo, string contexto) DescribirCaso(int i) => (casos[i].title, casos[i].context);

        public override void Construir(RectTransform area)
        {
            monitor = MonitorFluoroscopico.Crear(area, new Vector2(0.02f, 0.14f), new Vector2(0.54f, 0.98f));
            txtEstado = Ui.Texto("Estado", area, "", 16, Ui.Claro, TextAlignmentOptions.MidlineLeft,
                new Vector2(0.02f, 0.02f), new Vector2(0.54f, 0.12f), negrita: true);

            var der = Ui.Caja("Controles", area, Ui.Panel, new Vector2(0.56f, 0.03f), new Vector2(0.98f, 0.98f)).transform;
            Ui.Texto("Tit1", der, "1. LÁSER O REPAROS ÓSEOS", 15, Ui.Cian, TextAlignmentOptions.TopLeft, new Vector2(0.04f, 0.88f), new Vector2(0.96f, 0.97f), negrita: true);
            bLaserRodilla = Ui.BotonAnclado("LasRod", der, "RODILLA CON LÁSER", Ui.Boton, () => DecidirLaser(true, false), new Vector2(0.04f, 0.77f), new Vector2(0.49f, 0.87f), Vector2.zero, Vector2.zero, 14);
            bReparosCadera = Ui.BotonAnclado("RepCad", der, "CADERA: REPAROS", Ui.Boton, () => DecidirLaser(true, false), new Vector2(0.51f, 0.77f), new Vector2(0.96f, 0.87f), Vector2.zero, Vector2.zero, 14);
            bLaserCadera = Ui.BotonAnclado("LasCad", der, "CADERA CON LÁSER", Ui.Boton, () => DecidirLaser(true, true), new Vector2(0.04f, 0.66f), new Vector2(0.96f, 0.75f), Vector2.zero, Vector2.zero, 14);

            Ui.Texto("Tit2", der, "2. LATERAL CONDILAR VERDADERA", 15, Ui.Cian, TextAlignmentOptions.TopLeft, new Vector2(0.04f, 0.54f), new Vector2(0.96f, 0.63f), negrita: true);
            bRotIzq = Ui.BotonAnclado("RotI", der, "ROTAR PIERNA −4°", Ui.Boton, () => { orto.RotarPierna(-4); Pintar(); }, new Vector2(0.04f, 0.43f), new Vector2(0.49f, 0.53f), Vector2.zero, Vector2.zero, 14);
            bRotDer = Ui.BotonAnclado("RotD", der, "ROTAR PIERNA +4°", Ui.Boton, () => { orto.RotarPierna(4); Pintar(); }, new Vector2(0.51f, 0.43f), new Vector2(0.96f, 0.53f), Vector2.zero, Vector2.zero, 14);
            bRotArco = Ui.BotonAnclado("RotArc", der, "ROTAR EL ARCO COMPLETO", Ui.Boton, () => { movioArco = true; Ctx.Audio.Error(); }, new Vector2(0.04f, 0.32f), new Vector2(0.96f, 0.41f), Vector2.zero, Vector2.zero, 14);

            bTomarLat = Ui.BotonAnclado("Lat", der, "3. TOMAR LATERAL ORTOGONAL (90°)", Ui.Boton, () => { orto.LateralTomada = true; Ctx.Disparo(); Pintar(); }, new Vector2(0.04f, 0.19f), new Vector2(0.96f, 0.29f), Vector2.zero, Vector2.zero, 15);
            bAprobar = Ui.BotonAnclado("Aprobar", der, "APROBAR REDUCCIÓN", Ui.Accion, () => Cerrar(true), new Vector2(0.04f, 0.04f), new Vector2(0.49f, 0.16f), Vector2.zero, Vector2.zero, 15);
            bCorregir = Ui.BotonAnclado("Corregir", der, "CORREGIR DESPLAZAMIENTO", Ui.Rojo, () => Cerrar(false), new Vector2(0.51f, 0.04f), new Vector2(0.96f, 0.16f), Vector2.zero, Vector2.zero, 14);
        }

        public override void EmpezarCaso(int indice)
        {
            caso = casos[indice];
            orto = new OrtogonalidadLaser(caso.hipPatientObese, caso.initialCondylarErrorDeg, caso.hiddenDisplacementMm);
            Sesion.IniciarCaso(caso.id, caso.title, OrtogonalidadLaser.Referencia());
            movioArco = false;
            Pintar();
        }

        public override void Pausar(bool p) { pausa = p; }

        public override string TextoTutor() =>
            $"{caso.title}.\n1. Rodilla con láser y cadera con reparos óseos.\n2. Rota la pierna hasta superponer los cóndilos.\n3. Toma la lateral: {(caso.hiddenDisplacementMm > 0 ? $"revela {caso.hiddenDisplacementMm} mm de desplazamiento (corregir)." : "sin desplazamiento oculto (aprobar).")}";

        public override string ConceptoDe(string codigo) => codigo switch
        {
            OrtogonalidadLaser.LaserEnCadera => "Shuler 2013: el láser ayuda en rodilla/tobillo, pero no en cadera.",
            OrtogonalidadLaser.MovioTodoElArco => "Para la lateral condilar verdadera se rota la extremidad, no el arco.",
            OrtogonalidadLaser.UnSoloPlano => "Nunca apruebes en un solo plano: la lateral revela desplazamientos ocultos.",
            _ => codigo,
        };

        private void DecidirLaser(bool rodilla, bool caderaLaser)
        {
            if (pausa) return;
            var res = orto.DecidirMetodo(rodilla, caderaLaser);
            if (res.ok) { Ctx.Audio.Toque(); Pintar(); return; }
            Ctx.Audio.Error();
            Sesion.AnotarIntentoFallido(new[] { (res.codigo, res.mensaje) });
            Ctx.Nova.Consecuencia("Uso del láser", new[] { res.mensaje }, Tono.Peligro);
        }

        private void Cerrar(bool aprobar)
        {
            if (pausa) return;
            var err = orto.EvaluarCierre(aprobar, movioArco);
            movioArco = false;
            if (!orto.Etapa1Completa) err.Add((OrtogonalidadLaser.LaserEnCadera, "Define primero el método de láser/reparos."));
            if (err.Count == 0) { Ctx.Audio.Acierto(); Ctx.ResolverCaso(); return; }
            Sesion.AnotarIntentoFallido(err);
            var msgs = new List<string>();
            foreach (var (_, m) in err) msgs.Add(m);
            Ctx.Nova.Consecuencia("Revisa la reducción", msgs, Tono.Peligro);
        }

        private void Pintar()
        {
            float sep = Mathf.Abs(orto.ErrorCondilarActualDeg) * 0.015f;
            float desp = orto.LateralTomada ? orto.DesplazamientoOcultoMm * 0.04f : 0f;
            MonitorComun.Renderizar(monitor, buffer, (x, y) =>
            {
                float c1 = MonitorComun.Capsula(x, y, -0.35f, -sep, 0.35f, -sep, 0.14f) < 0f ? 0.72f : 0.14f;
                float c2 = MonitorComun.Capsula(x, y, -0.35f, sep + desp, 0.35f, sep + desp, 0.14f) < 0f ? 0.60f : 0.14f;
                return Mathf.Max(c1, c2);
            }, orto.LateralTomada ? (caso.hiddenDisplacementMm > 0 ? "LATERAL: DESPLAZAMIENTO" : "LATERAL: ALINEADA") : "CONDILOS");
            txtEstado.text = $"Superposición condilar: {(orto.CondilosSuperpuestos ? "ALINEADOS" : "DOBLE CONTORNO")} · Lateral: {(orto.LateralTomada ? "TOMADA" : "PENDIENTE")}";
        }
    }
}
