using System;
using System.Collections.Generic;
using ArcoC.Simulador.Kit;
using ArcoC.Simulador.Logica;
using ArcoC.Simulador.Nucleo;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ArcoC.Simulador.Juegos.M2
{
    /// <summary>M2 MG2 «Escáner de Blindaje» (m2_s2).</summary>
    public class JuegoEscannerBlindaje : JuegoBase
    {
        [Serializable] private class DelantalJson { public string label; public bool cracked; }
        [Serializable] private class Caso : CasoBase { public bool pregnantStaff; public DelantalJson[] aprons; }
        [Serializable] private class Lista { public Caso[] cases; }

        private Caso[] casos;
        private Caso caso;
        private EscannerBlindaje escanner;

        private MonitorFluoroscopico monitor;
        private TMP_Text txtEstado;
        private GameObject panelDelantal, panelProteccion;
        private Button bColgar, bRetirar, bCollar, bDoble, bFetal, bDrfDetras, bDrfFuera, bConfirmar;
        private bool pausa = true;
        private bool grietaTocada;
        private readonly float[] buffer = new float[MonitorFluoroscopico.Resolucion * MonitorFluoroscopico.Resolucion];

        public override string Titulo => "Escáner de Blindaje";
        public override string Mision =>
            "1. Inspecciona los 4 delantales bajo radioscopia: si ves una grieta, tócala en el monitor y retíralo; si está sano, cuélgalo.\n" +
            "2. Si hay personal gestante, desinfecta el collar tiroideo, pon doble delantal y ubica el 2.º dosímetro en el abdomen bajo el delantal.\n" +
            "3. Coloca la tela DRF detrás en la ROI y por fuera de ella en ambas caras (Cha 2020).";

        public override int CargarCasos(string json)
        {
            var todos = JsonUtility.FromJson<Lista>(json)?.cases ?? Array.Empty<Caso>();
            var validos = new List<Caso>();
            foreach (var c in todos) if (c != null && c.aprons != null && c.aprons.Length >= 4) validos.Add(c);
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

            panelDelantal = Ui.Caja("PanelDelantal", area, Ui.Panel, new Vector2(0.56f, 0.56f), new Vector2(0.98f, 0.98f)).gameObject;
            Ui.Texto("Tit1", panelDelantal.transform, "ESTACIÓN 1 · CONTROL DE CALIDAD EPP", 16, Ui.Cian, TextAlignmentOptions.TopLeft,
                new Vector2(0.04f, 0.80f), new Vector2(0.96f, 0.96f), negrita: true);
            bColgar = Ui.BotonAnclado("Colgar", panelDelantal.transform, "COLGAR EN PERCHA CURVA (SANO)", Ui.Boton, () => DecidirDelantal(false),
                new Vector2(0.04f, 0.44f), new Vector2(0.96f, 0.72f), Vector2.zero, Vector2.zero, 17);
            bRetirar = Ui.BotonAnclado("Retirar", panelDelantal.transform, "RETIRAR DE SERVICIO (FISURADO)", Ui.Rojo, () => DecidirDelantal(true),
                new Vector2(0.04f, 0.10f), new Vector2(0.96f, 0.38f), Vector2.zero, Vector2.zero, 17);

            panelProteccion = Ui.Caja("PanelProt", area, Ui.Panel, new Vector2(0.56f, 0.03f), new Vector2(0.98f, 0.54f)).gameObject;
            bCollar = Ui.BotonAnclado("Collar", panelProteccion.transform, "", Ui.Boton, () => { escanner.CollarDesinfectado = !escanner.CollarDesinfectado; Pintar(); },
                new Vector2(0.04f, 0.80f), new Vector2(0.96f, 0.95f), Vector2.zero, Vector2.zero, 15);
            bDoble = Ui.BotonAnclado("Doble", panelProteccion.transform, "", Ui.Boton, () => { escanner.DobleDelantal = !escanner.DobleDelantal; Pintar(); },
                new Vector2(0.04f, 0.63f), new Vector2(0.96f, 0.78f), Vector2.zero, Vector2.zero, 15);
            bFetal = Ui.BotonAnclado("Fetal", panelProteccion.transform, "", Ui.Boton, () => { escanner.DosimetroEnAbdomenBajoDelantal = !escanner.DosimetroEnAbdomenBajoDelantal; Pintar(); },
                new Vector2(0.04f, 0.46f), new Vector2(0.96f, 0.61f), Vector2.zero, Vector2.zero, 15);
            bDrfDetras = Ui.BotonAnclado("DrfD", panelProteccion.transform, "", Ui.Boton, () => { escanner.DrfDetrasRoi = !escanner.DrfDetrasRoi; Pintar(); },
                new Vector2(0.04f, 0.29f), new Vector2(0.96f, 0.44f), Vector2.zero, Vector2.zero, 15);
            bDrfFuera = Ui.BotonAnclado("DrfF", panelProteccion.transform, "", Ui.Boton, () => { escanner.DrfFueraRoiAmbasCaras = !escanner.DrfFueraRoiAmbasCaras; Pintar(); },
                new Vector2(0.04f, 0.12f), new Vector2(0.96f, 0.27f), Vector2.zero, Vector2.zero, 15);
            bConfirmar = Ui.BotonAnclado("Confirmar", panelProteccion.transform, "CONFIRMAR PROTECCIÓN Y DRF", Ui.Accion, ConfirmarProteccion,
                new Vector2(0.04f, 0.01f), new Vector2(0.96f, 0.11f), Vector2.zero, Vector2.zero, 16);
        }

        public override void EmpezarCaso(int indice)
        {
            caso = casos[indice];
            var fis = new bool[caso.aprons.Length];
            for (int i = 0; i < fis.Length; i++) fis[i] = caso.aprons[i].cracked;
            escanner = new EscannerBlindaje(fis, caso.pregnantStaff);
            Sesion.IniciarCaso(caso.id, caso.title, EscannerBlindaje.Referencia());
            grietaTocada = false;
            Pintar();
        }

        public override void Pausar(bool p) { pausa = p; }

        public override string TextoTutor() =>
            $"{caso.title}.\n" +
            "• Estación 1: retira solo los delantales que muestran línea blanca/grieta en el monitor.\n" +
            (caso.pregnantStaff ? "• Estación 2: desinfecta collar, doble delantal y dosímetro fetal en abdomen bajo el delantal.\n" : "• Estación 2: sin personal gestante.\n") +
            "• Estación 3: tela DRF detrás en la ROI y fuera de la ROI en ambas caras.";

        public override string ConceptoDe(string codigo) => codigo switch
        {
            EscannerBlindaje.GrietaOmitida => "Control de calidad: las fisuras en el plomo se ven bajo fluoroscopia y obligan a retirar el delantal.",
            EscannerBlindaje.SanoDescartado => "Un delantal íntegro se cuelga en percha curva sin doblar para no fracturar el plomo.",
            EscannerBlindaje.TiroidesSinDesinfectar => "El protector tiroideo compartido debe desinfectarse entre usos.",
            EscannerBlindaje.DosimetroFetalMal => "Gestación: doble delantal y 2.º dosímetro en abdomen debajo del delantal.",
            EscannerBlindaje.DrfMalUbicada => "Tela DRF (Cha 2020): detrás en la ROI y fuera de ella en ambas caras.",
            _ => codigo,
        };

        private void TocarMonitor(Vector2 p)
        {
            if (pausa || escanner.ControlCalidadTerminado) return;
            if (caso.aprons[escanner.IndiceDelantal].cracked && Mathf.Abs(p.x - 0.15f) < 0.35f && Mathf.Abs(p.y + 0.1f) < 0.35f)
            {
                grietaTocada = true;
                Ctx.Audio.Toque();
                Ctx.Nova.Consecuencia("Grieta señalada", new[] { "Fisura detectada en la radioscopia: retira este delantal." }, Tono.Info, 2.5f);
            }
        }

        private void DecidirDelantal(bool retirar)
        {
            if (pausa || escanner.ControlCalidadTerminado) return;
            var res = escanner.EvaluarDelantal(retirar);
            if (!res.ok)
            {
                Ctx.Audio.Error();
                Sesion.AnotarIntentoFallido(new[] { (res.codigo, res.mensaje) });
                Ctx.Nova.Consecuencia("Inspección incorrecta", new[] { res.mensaje }, Tono.Peligro);
                return;
            }
            Ctx.Audio.Toque();
            grietaTocada = false;
            Pintar();
        }

        private void ConfirmarProteccion()
        {
            if (pausa || !escanner.ControlCalidadTerminado) return;
            var err = escanner.EvaluarProteccionYDrf();
            if (err.Count == 0)
            {
                Ctx.Audio.Acierto();
                Ctx.Nova.Consecuencia("Blindaje verificado", new[] { "EPP íntegro, protocolo de gestación y tela DRF correctos." }, Tono.Exito, 2.2f);
                Ctx.ResolverCaso();
                return;
            }
            Sesion.AnotarIntentoFallido(err);
            var msgs = new List<string>();
            foreach (var (_, m) in err) msgs.Add(m);
            Ctx.Nova.Consecuencia("Faltan medidas de blindaje", msgs, Tono.Peligro);
        }

        private void Pintar()
        {
            bool finQc = escanner.ControlCalidadTerminado;
            panelDelantal.SetActive(!finQc);
            panelProteccion.SetActive(finQc);

            if (!finQc)
            {
                int idx = escanner.IndiceDelantal;
                bool fis = caso.aprons[idx].cracked;
                txtEstado.text = $"Delantal {idx + 1}/4: {caso.aprons[idx].label}" + (grietaTocada ? " (grieta marcada)" : "");
                MonitorComun.Renderizar(monitor, buffer, (x, y) =>
                {
                    float v = Mathf.Abs(x) < 0.45f && Mathf.Abs(y) < 0.72f ? 0.65f : 0.10f;
                    if (fis && Mathf.Abs(y - (0.35f * x - 0.15f)) < 0.025f && x > -0.25f && x < 0.40f) v = 0.12f;
                    return v;
                }, $"RADIOSCOPIA DELANTAL {idx + 1}/4");
            }
            else
            {
                txtEstado.text = caso.pregnantStaff ? "Estaciones 2 y 3: Gestación y Tela DRF" : "Estación 3: Tela DRF (sin gestante)";
            }

            bCollar.gameObject.SetActive(caso.pregnantStaff);
            bDoble.gameObject.SetActive(caso.pregnantStaff);
            bFetal.gameObject.SetActive(caso.pregnantStaff);
            Ui.EtiquetaDe(bCollar, (escanner.CollarDesinfectado ? "● " : "■ ") + "Desinfectar collar tiroideo compartido");
            Ui.EtiquetaDe(bDoble, (escanner.DobleDelantal ? "● " : "■ ") + "Colocar doble delantal (1,0 mm Pb)");
            Ui.EtiquetaDe(bFetal, (escanner.DosimetroEnAbdomenBajoDelantal ? "● " : "■ ") + "2.º dosímetro en abdomen bajo el delantal");
            Ui.EtiquetaDe(bDrfDetras, (escanner.DrfDetrasRoi ? "● " : "■ ") + "Tela DRF detrás en la zona de interés (ROI)");
            Ui.EtiquetaDe(bDrfFuera, (escanner.DrfFueraRoiAmbasCaras ? "● " : "■ ") + "Tela DRF fuera de la ROI en ambas caras");
        }
    }
}
