using System.Collections;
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
    /// <summary>M3 MG2 «Maestro de Consola» (m3_s2).</summary>
    public class JuegoMaestroDeConsola : JuegoBase, IJugableEnPruebas
    {
        [Serializable] private class Caso : CasoBase { public string brand; public bool miniCArm; public bool metalRemovable; public bool pediatric; }
        [Serializable] private class Lista { public Caso[] cases; }

        private Caso[] casos;
        private Caso caso;
        private MaestroDeConsola consola;

        private MonitorFluoroscopico monitor;
        private Perilla pPps, pSsd;
        private Button bCine, bMetal, bRetirar, bRejilla, bZoom, bDisparar;
        private TMP_Text txtSsd;
        private bool pausa = true;
        private readonly float[] buffer = new float[MonitorFluoroscopico.Resolucion * MonitorFluoroscopico.Resolucion];

        public override string Titulo => "Maestro de Consola";
        public override string Mision =>
            "La consola llegó configurada por el turno anterior.\n\n" +
            "Ajústala para este paciente y dispara la imagen de control: tiene que verse bien y con la menor dosis que permita el caso. " +
            "La imagen y la dosis del disparo te dirán si quedó bien.";

        public override int CargarCasos(string json)
        {
            var todos = JsonUtility.FromJson<Lista>(json)?.cases ?? Array.Empty<Caso>();
            var validos = new List<Caso>();
            foreach (var c in todos) if (c != null && !string.IsNullOrEmpty(c.brand)) validos.Add(c);
            casos = validos.ToArray();
            return Mathf.Min(casos.Length, 3);
        }

        public override (string titulo, string contexto) DescribirCaso(int i) => (casos[i].title, casos[i].context);

        public override void Construir(RectTransform area)
        {
            monitor = MonitorFluoroscopico.Crear(area, new Vector2(0.02f, 0.14f), new Vector2(0.54f, 0.98f));
            txtSsd = Ui.Texto("SsdEstado", area, "", 16, Ui.Claro, TextAlignmentOptions.MidlineLeft,
                new Vector2(0.02f, 0.02f), new Vector2(0.54f, 0.12f), negrita: true);

            var der = Ui.Caja("Consola", area, Ui.Panel, new Vector2(0.56f, 0.27f), new Vector2(0.98f, 0.98f)).transform;
            pPps = Perilla.Crear(der, "Tasa de pulsos (pps)", 1f, 30f, 15f, 1f, v => $"{v:0} pps",
                new Vector2(0.04f, 0.76f), new Vector2(0.96f, 0.96f));
            pPps.AlCambiar += v => { consola.PulsosPorSegundo = Mathf.RoundToInt(v); Pintar(); };

            pSsd = Perilla.Crear(der, "Distancia foco-piel (SSD)", 15f, 40f, 22f, 2f, v => $"{v:0} cm",
                new Vector2(0.04f, 0.54f), new Vector2(0.96f, 0.74f));
            pSsd.AlCambiar += v => { consola.SsdCm = Mathf.RoundToInt(v); Pintar(); };

            bCine = Ui.BotonAnclado("Cine", der, "", Ui.Boton, () => { consola.ModoCine = !consola.ModoCine; Pintar(); },
                new Vector2(0.04f, 0.43f), new Vector2(0.49f, 0.52f), Vector2.zero, Vector2.zero, 15);
            bZoom = Ui.BotonAnclado("Zoom", der, "", Ui.Boton, () => { consola.ZoomActivo = !consola.ZoomActivo; Pintar(); },
                new Vector2(0.51f, 0.43f), new Vector2(0.96f, 0.52f), Vector2.zero, Vector2.zero, 15);
            bMetal = Ui.BotonAnclado("Metal", der, "", Ui.Boton, () => { consola.MetalMode = !consola.MetalMode; Pintar(); },
                new Vector2(0.04f, 0.32f), new Vector2(0.49f, 0.41f), Vector2.zero, Vector2.zero, 15);
            bRetirar = Ui.BotonAnclado("RetirarSep", der, "", Ui.Boton, () => { consola.SeparadorRetirado = !consola.SeparadorRetirado; Pintar(); },
                new Vector2(0.51f, 0.32f), new Vector2(0.96f, 0.41f), Vector2.zero, Vector2.zero, 15);
            bRejilla = Ui.BotonAnclado("Rejilla", der, "", Ui.Boton, () => { consola.RejillaPuestaEstado = !consola.RejillaPuestaEstado; Pintar(); },
                new Vector2(0.04f, 0.20f), new Vector2(0.96f, 0.30f), Vector2.zero, Vector2.zero, 15);
            bDisparar = Ui.BotonAnclado("Disparar", der, "DISPARAR", Ui.Accion, Disparar,
                new Vector2(0.04f, 0.04f), new Vector2(0.96f, 0.17f), Vector2.zero, Vector2.zero, 17);
        }

        public override void EmpezarCaso(int indice)
        {
            caso = casos[indice];
            consola = new MaestroDeConsola(caso.miniCArm, caso.metalRemovable, caso.pediatric) { ModoCine = true, ZoomActivo = true };
            Sesion.IniciarCaso(caso.id, caso.title, MaestroDeConsola.Referencia());
            pPps.Fijar(15f);
            pSsd.Fijar(consola.SsdCm);
            pPps.OcultarMeta();
            pSsd.OcultarMeta();
            ultimoDisparo = null;
            monitor.Limpiar();
            Pintar();
        }

        public override void Pausar(bool p) { pausa = p; }

        public override string TextoTutor() =>
            $"{caso.title}.\n• Pulsado ≤ 8 pps (sin Cine ni Zoom).\n• SSD ≥ {consola.SsdMinimaCm} cm.\n" +
            (caso.metalRemovable ? "• Retira el separador o activa Metal Mode.\n" : "• Activa Metal Mode para el implante.\n") +
            (caso.pediatric ? "• Paciente pequeño/delgado: retira la rejilla." : "• Adulto estándar: mantén la rejilla.");

        public override void AlActivarTutor()
        {
            pPps.MostrarMeta(1f, 8f);
            pSsd.MostrarMeta(consola.SsdMinimaCm, 40f);
        }

        public override string ConceptoDe(string codigo) => codigo switch
        {
            MaestroDeConsola.CineUsado => "Modo Cine y altas tasas de pulsos multiplican la dosis: usa 1–8 pps.",
            MaestroDeConsola.SsdViolada => "SSD mínima de referencia: 30 cm en arco móvil estándar y 20 cm en mini arco.",
            MaestroDeConsola.SobrecargaMetal => "Metal en el centro satura la imagen por sobrecarga del ABC: retira el separador o activa Metal Mode.",
            MaestroDeConsola.RejillaPuesta => "En pacientes pequeños (< 20 kg) o extremidades delgadas, quitar la rejilla reduce la dosis.",
            MaestroDeConsola.ZoomInnecesario => "El zoom electrónico cuesta dosis adicional.",
            _ => codigo,
        };

        /// <summary>Dosis de entrada relativa del disparo: lo que la consola le cobra al paciente.</summary>
        private double DosisRelativa()
        {
            double d = Mathf.Clamp(consola.PulsosPorSegundo, 1, 30) / 8d;
            if (consola.ModoCine) d *= 3d;
            if (consola.ZoomActivo) d *= 1.8d;
            if (consola.RejillaPuestaEstado && caso.pediatric) d *= 1.6d;
            if (!consola.MetalMode && (!caso.metalRemovable || !consola.SeparadorRetirado)) d *= 1.5d; // el ABC sube la técnica
            d *= Math.Pow((double)consola.SsdMinimaCm / Math.Max(10, consola.SsdCm), 2d);
            return d;
        }

        private void Disparar()
        {
            if (pausa) return;
            Ctx.Disparo();
            double rel = DosisRelativa();
            Sesion.SumarDosis(0.00015d * rel, 0.6d * rel);
            ultimoDisparo = rel;
            PintarImagen();
            Pintar();
            var err = consola.EvaluarDisparo();
            if (err.Count == 0)
            {
                Ctx.Audio.Acierto();
                Ctx.Nova.Consecuencia("Consola optimizada", new[] { $"Configuración segura (referencia comercial en sala: {caso.brand.Replace('_', ' ')})." }, Tono.Exito, 2.2f);
                Ctx.ResolverCaso();
                return;
            }
            Sesion.AnotarIntentoFallido(err);
            var msgs = new List<string>();
            foreach (var (_, m) in err) msgs.Add(m);
            Ctx.Nova.Consecuencia("Ajusta la consola", msgs, Tono.Peligro);
        }

        private void PintarImagen()
        {
            bool satura = !consola.MetalMode && (!caso.metalRemovable || !consola.SeparadorRetirado);
            bool piel = consola.SsdCm < consola.SsdMinimaCm;
            float escala = consola.ZoomActivo ? 1.6f : 1f;
            bool rejillaDeMas = consola.RejillaPuestaEstado && caso.pediatric;
            MonitorComun.Renderizar(monitor, buffer, (x, y) =>
            {
                x /= escala; y /= escala;
                float hueso = Mathf.Abs(y) < 0.14f && Mathf.Abs(x) < 0.7f ? 0.65f : 0.15f;
                float metal = Mathf.Abs(x) < 0.20f && Mathf.Abs(y) < 0.08f ? 0.98f : 0f;
                float v = satura ? Mathf.Min(1f, hueso + 0.35f + metal) : Mathf.Max(hueso, metal);
                if (rejillaDeMas && Mathf.Repeat(x * 40f, 1f) < 0.12f) v *= 0.9f; // líneas de la rejilla en un paciente pequeño
                if (piel && y < -0.75f / escala) v = Mathf.Max(v, 0.9f);           // piel de entrada sobreexpuesta
                return v;
            }, consola.ZoomActivo ? "CONTROL · ZOOM" : "CONTROL");
        }

        private double? ultimoDisparo;

        private void Pintar()
        {
            txtSsd.text = ultimoDisparo == null
                ? $"Distancia foco-piel: {consola.SsdCm} cm · sin disparos"
                : $"Distancia foco-piel: {consola.SsdCm} cm · dosis del último disparo: {ultimoDisparo.Value:0.0}× la de un control bien configurado" +
                  (consola.SsdCm < consola.SsdMinimaCm ? " · ■ PIEL DE ENTRADA SOBREEXPUESTA" : "");
            txtSsd.color = ultimoDisparo == null ? Ui.Claro : ultimoDisparo.Value > 1.5d ? Ui.Ambar : Ui.Claro;

            Ui.EtiquetaDe(bCine, consola.ModoCine ? "MODO CINE: ACTIVO" : "MODO CINE: APAGADO");
            Ui.EtiquetaDe(bZoom, consola.ZoomActivo ? "ZOOM: ACTIVO" : "ZOOM: APAGADO");
            Ui.EtiquetaDe(bMetal, consola.MetalMode ? "METAL MODE: ON" : "METAL MODE: OFF");
            bRetirar.gameObject.SetActive(caso.metalRemovable);
            Ui.EtiquetaDe(bRetirar, consola.SeparadorRetirado ? "SEPARADOR: RETIRADO" : "SEPARADOR: EN EL HAZ");
            Ui.EtiquetaDe(bRejilla, consola.RejillaPuestaEstado ? "REJILLA: PUESTA" : "REJILLA: RETIRADA");
        }

        // ── Pruebas automatizadas (PuenteDePruebas; solo editor y builds de desarrollo) ──

        public IEnumerator JugarCaso(PuenteDePruebas p)
        {
            yield return p.Perilla(pPps, 6f);
            yield return p.Perilla(pSsd, consola.SsdMinimaCm + 2);
            if (consola.ModoCine) yield return p.Clic(bCine);
            if (consola.ZoomActivo) yield return p.Clic(bZoom);
            if (caso.metalRemovable && !consola.SeparadorRetirado) yield return p.Clic(bRetirar);
            else if (!caso.metalRemovable && !consola.MetalMode) yield return p.Clic(bMetal);
            if (caso.pediatric && consola.RejillaPuestaEstado) yield return p.Clic(bRejilla);
            yield return p.Clic(bDisparar);
        }
    }
}
