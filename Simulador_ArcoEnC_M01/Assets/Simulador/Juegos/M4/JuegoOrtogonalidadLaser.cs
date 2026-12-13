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
    /// <summary>
    /// M4 MG2 «Ortogonalidad y Láser» (m4_s2; docs/rediseno_minijuegos.md). Reglas en Logica/LogicaM4.
    ///
    /// Verbo: apuntar, rotar y disparar. El estudiante elige con qué centrar la rodilla y la cadera de la
    /// lista (el costo se ve en disparos o en una imagen descentrada), rota la pierna hasta que los cóndilos se
    /// superponen en la lateral y decide con la última imagen. Ningún botón nombra la respuesta y el monitor
    /// solo dice qué proyección es.
    ///
    /// Casos: banco del servidor ArcoC/server/config/simulatorCases/m4_s2.json.
    /// </summary>
    public class JuegoOrtogonalidadLaser : JuegoBase, IJugableEnPruebas
    {
        [Serializable] private class Caso : CasoBase { public bool hipPatientObese; public int initialCondylarErrorDeg; public int hiddenDisplacementMm; }
        [Serializable] private class Lista { public Caso[] cases; }

        private Caso[] casos;
        private Caso caso;
        private OrtogonalidadLaser orto;

        private MonitorFluoroscopico monitor;
        private TMP_Text txtEstado, txtRodilla, txtCadera;
        private Button bRodLaser, bRodReparos, bCadLaser, bCadReparos, bAP, bLat;
        private readonly List<Button> controlesFase2 = new List<Button>();
        private GameObject grupoCentrado, grupoFase2; // solo en el diseño compacto: una etapa a la vez
        private bool pausa = true;
        private int disparos;
        private readonly float[] buffer = new float[MonitorFluoroscopico.Resolucion * MonitorFluoroscopico.Resolucion];

        public override string Titulo => "Ortogonalidad y Láser";
        public override string Mision =>
            "Centra la rodilla y la cadera de la lista con el menor número de disparos.\n\n" +
            "Después consigue una lateral verdadera de la rodilla y decide, con la imagen, si la reducción se aprueba " +
            "o necesita corrección.";

        public override int CargarCasos(string json)
        {
            var todos = JsonUtility.FromJson<Lista>(json)?.cases ?? Array.Empty<Caso>();
            var validos = new List<Caso>();
            foreach (var c in todos) if (c != null && c.initialCondylarErrorDeg % OrtogonalidadLaser.PasoDeRotacionDeg == 0 && c.initialCondylarErrorDeg != 0) validos.Add(c);
            casos = validos.ToArray();
            return Mathf.Min(casos.Length, 3);
        }

        public override (string titulo, string contexto) DescribirCaso(int i) => (casos[i].title, casos[i].context);

        // ── Pantalla ─────────────────────────────────────────────────────────

        public override void Construir(RectTransform area)
        {
            monitor = MonitorFluoroscopico.Crear(area, new Vector2(0.02f, 0.12f), new Vector2(0.54f, 0.98f));
            txtEstado = Ui.Texto("Estado", area, "", Pantalla.Letra(17, 24), Ui.Claro, TextAlignmentOptions.MidlineLeft,
                new Vector2(0.02f, 0.02f), new Vector2(0.54f, 0.10f), negrita: true);

            var der = Ui.Caja("Controles", area, Ui.Panel, new Vector2(0.56f, 0.02f), new Vector2(0.98f, 0.98f)).transform;
            if (Pantalla.Compacta)
            {
                ConstruirCompacto(der);
                return;
            }
            Titulo1(der, "CENTRADO · ¿CON QUÉ APUNTAS EL PRIMER DISPARO?", 0.92f);
            txtRodilla = Ui.Texto("Rodilla", der, "", 15, Ui.Claro, TextAlignmentOptions.MidlineLeft, new Vector2(0.04f, 0.85f), new Vector2(0.40f, 0.91f), negrita: true);
            bRodLaser = Boton(der, "LÁSER", () => CentrarRodilla(MetodoDeCentrado.Laser), 0.40f, 0.68f, 0.84f, 0.91f);
            bRodReparos = Boton(der, "REPAROS ÓSEOS", () => CentrarRodilla(MetodoDeCentrado.ReparosOseos), 0.69f, 0.97f, 0.84f, 0.91f);
            txtCadera = Ui.Texto("Cadera", der, "", 15, Ui.Claro, TextAlignmentOptions.MidlineLeft, new Vector2(0.04f, 0.76f), new Vector2(0.40f, 0.82f), negrita: true);
            bCadLaser = Boton(der, "LÁSER", () => CentrarCadera(MetodoDeCentrado.Laser), 0.40f, 0.68f, 0.75f, 0.82f);
            bCadReparos = Boton(der, "REPAROS ÓSEOS", () => CentrarCadera(MetodoDeCentrado.ReparosOseos), 0.69f, 0.97f, 0.75f, 0.82f);

            Titulo1(der, "RODILLA · PROYECCIÓN Y POSICIÓN", 0.69f);
            bAP = Boton(der, "VISTA AP", () => CambiarVista(VistaRodilla.AP), 0.03f, 0.49f, 0.62f, 0.69f);
            bLat = Boton(der, "VISTA LATERAL", () => CambiarVista(VistaRodilla.Lateral), 0.51f, 0.97f, 0.62f, 0.69f);
            controlesFase2.Add(bAP); controlesFase2.Add(bLat);
            controlesFase2.Add(Boton(der, "PIERNA: ROTAR −4°", () => RotarPierna(-1), 0.03f, 0.49f, 0.54f, 0.61f));
            controlesFase2.Add(Boton(der, "PIERNA: ROTAR +4°", () => RotarPierna(1), 0.51f, 0.97f, 0.54f, 0.61f));
            controlesFase2.Add(Boton(der, "ARCO: ORBITAR −4°", RotarArco, 0.03f, 0.49f, 0.46f, 0.53f));
            controlesFase2.Add(Boton(der, "ARCO: ORBITAR +4°", RotarArco, 0.51f, 0.97f, 0.46f, 0.53f));
            controlesFase2.Add(Ui.BotonAnclado("Disparar", der, "DISPARAR", Ui.Accion, Disparar,
                new Vector2(0.03f, 0.38f), new Vector2(0.97f, 0.45f), Vector2.zero, Vector2.zero, 20));

            Titulo1(der, "DECISIÓN CON LA ÚLTIMA IMAGEN", 0.36f);
            controlesFase2.Add(Boton(der, "APROBAR LA REDUCCIÓN", () => Decidir(true), 0.03f, 0.49f, 0.29f, 0.36f));
            controlesFase2.Add(Boton(der, "PEDIR CORRECCIÓN", () => Decidir(false), 0.51f, 0.97f, 0.29f, 0.36f));
        }

        /// <summary>
        /// Teléfono (Kit/Pantalla.cs): renglones de 44 px o más y una etapa a la vez. Primero el centrado; con el centrado
        /// completo, la proyección, la posición, el disparo y la decisión (<see cref="Pintar"/>).
        /// </summary>
        private void ConstruirCompacto(Transform der)
        {
            const float paso = Pantalla.Tactil + 6f; // la etapa 2 termina a 726 del borde: cabe con la barra del navegador
            grupoCentrado = Ui.Rect("Centrado", der, Vector2.zero, Vector2.one).gameObject;
            var g1 = grupoCentrado.transform;
            Pantalla.Texto("T_Centrado", g1, "CENTRADO · ¿CON QUÉ APUNTAS EL PRIMER DISPARO?", 24, Ui.Cian, TextAlignmentOptions.TopLeft, 0.03f, 0.97f, 12f, 40f, negrita: true);
            txtRodilla = Pantalla.Texto("Rodilla", g1, "", 24, Ui.Claro, TextAlignmentOptions.BottomLeft, 0.03f, 0.97f, 64f, 40f, negrita: true);
            bRodLaser = Pantalla.Boton("B_Rodilla_Laser", g1, "LÁSER", Ui.Boton, () => CentrarRodilla(MetodoDeCentrado.Laser), 0.03f, 0.49f, 110f);
            bRodReparos = Pantalla.Boton("B_Rodilla_Reparos", g1, "REPAROS ÓSEOS", Ui.Boton, () => CentrarRodilla(MetodoDeCentrado.ReparosOseos), 0.51f, 0.97f, 110f);
            txtCadera = Pantalla.Texto("Cadera", g1, "", 24, Ui.Claro, TextAlignmentOptions.BottomLeft, 0.03f, 0.97f, 250f, 40f, negrita: true);
            bCadLaser = Pantalla.Boton("B_Cadera_Laser", g1, "LÁSER", Ui.Boton, () => CentrarCadera(MetodoDeCentrado.Laser), 0.03f, 0.49f, 296f);
            bCadReparos = Pantalla.Boton("B_Cadera_Reparos", g1, "REPAROS ÓSEOS", Ui.Boton, () => CentrarCadera(MetodoDeCentrado.ReparosOseos), 0.51f, 0.97f, 296f);

            grupoFase2 = Ui.Rect("Fase2", der, Vector2.zero, Vector2.one).gameObject;
            var g2 = grupoFase2.transform;
            Pantalla.Texto("T_Rodilla", g2, "RODILLA · PROYECCIÓN Y POSICIÓN", 24, Ui.Cian, TextAlignmentOptions.TopLeft, 0.03f, 0.97f, 12f, 40f, negrita: true);
            float y = 56f;
            bAP = Pantalla.Boton("B_VistaAP", g2, "VISTA AP", Ui.Boton, () => CambiarVista(VistaRodilla.AP), 0.03f, 0.49f, y);
            bLat = Pantalla.Boton("B_VistaLateral", g2, "VISTA LATERAL", Ui.Boton, () => CambiarVista(VistaRodilla.Lateral), 0.51f, 0.97f, y);
            controlesFase2.Add(bAP); controlesFase2.Add(bLat);
            y += paso;
            controlesFase2.Add(Pantalla.Boton("B_PiernaMenos", g2, "PIERNA: ROTAR −4°", Ui.Boton, () => RotarPierna(-1), 0.03f, 0.49f, y));
            controlesFase2.Add(Pantalla.Boton("B_PiernaMas", g2, "PIERNA: ROTAR +4°", Ui.Boton, () => RotarPierna(1), 0.51f, 0.97f, y));
            y += paso;
            controlesFase2.Add(Pantalla.Boton("B_ArcoMenos", g2, "ARCO: ORBITAR −4°", Ui.Boton, RotarArco, 0.03f, 0.49f, y));
            controlesFase2.Add(Pantalla.Boton("B_ArcoMas", g2, "ARCO: ORBITAR +4°", Ui.Boton, RotarArco, 0.51f, 0.97f, y));
            y += paso;
            controlesFase2.Add(Pantalla.Boton("Disparar", g2, "DISPARAR", Ui.Accion, Disparar, 0.03f, 0.97f, y));
            y += paso;
            Pantalla.Texto("T_Decision", g2, "DECISIÓN CON LA ÚLTIMA IMAGEN", 24, Ui.Cian, TextAlignmentOptions.BottomLeft, 0.03f, 0.97f, y, 40f, negrita: true);
            y += 46f;
            controlesFase2.Add(Pantalla.Boton("B_Aprobar", g2, "APROBAR LA REDUCCIÓN", Ui.Boton, () => Decidir(true), 0.03f, 0.49f, y));
            controlesFase2.Add(Pantalla.Boton("B_Corregir", g2, "PEDIR CORRECCIÓN", Ui.Boton, () => Decidir(false), 0.51f, 0.97f, y));
        }

        private static void Titulo1(Transform t, string texto, float y) =>
            Ui.Texto("T_" + texto, t, texto, 15, Ui.Cian, TextAlignmentOptions.TopLeft, new Vector2(0.03f, y), new Vector2(0.97f, y + 0.05f), negrita: true);

        private static Button Boton(Transform t, string texto, UnityEngine.Events.UnityAction a, float x0, float x1, float y0, float y1) =>
            Ui.BotonAnclado($"B_{texto}_{y0:0.00}", t, texto, Ui.Boton, a, new Vector2(x0, y0), new Vector2(x1, y1), Vector2.zero, Vector2.zero, 15);

        public override void EmpezarCaso(int indice)
        {
            caso = casos[indice];
            orto = new OrtogonalidadLaser(caso.hipPatientObese, caso.initialCondylarErrorDeg, caso.hiddenDisplacementMm);
            Sesion.IniciarCaso(caso.id, caso.title, OrtogonalidadLaser.Referencia());
            disparos = 0;
            monitor.Limpiar();
            Pintar();
        }

        public override void Pausar(bool p) { pausa = p; }

        // ── Tutor y cierre ───────────────────────────────────────────────────

        public override string TextoTutor() =>
            $"{caso.title}.\n" +
            "1. Rodilla: apunta con LÁSER (un disparo). Cadera: con REPAROS ÓSEOS; el láser no ayuda en cadera y con IMC alto desvía.\n" +
            $"2. En VISTA LATERAL rota la PIERNA (no el arco) hasta que los dos cóndilos formen un solo contorno: hoy faltan {-orto.ErrorCondilarActualDeg:+#;-#;0}°.\n" +
            "3. Dispara la lateral verdadera y decide con esa imagen: " +
            (caso.hiddenDisplacementMm > 0 ? $"muestra {caso.hiddenDisplacementMm} mm de escalón en el trazo (pedir corrección)." : "el trazo está alineado (aprobar).");

        public override string ConceptoDe(string codigo) => codigo switch
        {
            OrtogonalidadLaser.LaserEnCadera => "Shuler 2013: el láser ahorra disparos en rodilla (−39 %) y tobillo, pero no en cadera; con IMC alto se centra con reparos óseos.",
            OrtogonalidadLaser.MovioTodoElArco => "Para la lateral condilar verdadera se rota la extremidad, no el arco: rotar el arco pierde el centrado.",
            OrtogonalidadLaser.UnSoloPlano => "Nunca se aprueba en un solo plano: la lateral revela desplazamientos que la AP no muestra.",
            OrtogonalidadLaser.DisparoCiego => "Una lateral con doble contorno condilar no es lateral verdadera: no sirve para decidir.",
            OrtogonalidadLaser.CorreccionInnecesaria => "Si la lateral verdadera está alineada, se aprueba: corregir sin motivo cuesta tiempo y dosis.",
            _ => codigo,
        };

        // ── Mecánica ─────────────────────────────────────────────────────────

        private void Cobrar(int n)
        {
            for (int i = 0; i < n; i++)
            {
                Sesion.SumarDosis(OrtogonalidadLaser.DosisPorDisparoMsv, 0.05);
                Ctx.Disparo();
                disparos++;
            }
        }

        private void CentrarRodilla(MetodoDeCentrado m)
        {
            if (pausa || orto.RodillaCentrada) return;
            var r = orto.CentrarRodilla(m);
            Cobrar(r.disparos);
            Ctx.Nova.Consecuencia("Rodilla", new[] { r.mensaje }, m == MetodoDeCentrado.Laser ? Tono.Exito : Tono.Info, 4f);
            orto.Vista = VistaRodilla.AP;
            orto.Disparar();
            Pintar(mostrar: true);
        }

        private void CentrarCadera(MetodoDeCentrado m)
        {
            if (pausa || orto.CaderaCentrada) return;
            var r = orto.CentrarCadera(m);
            Cobrar(r.disparos);
            PintarCadera(centrada: r.codigo == null);
            if (r.codigo != null)
            {
                Ctx.Audio.Error();
                Sesion.AnotarIntentoFallido(new[] { (r.codigo, r.mensaje) });
                Ctx.Nova.Consecuencia("Cadera descentrada", new[] { r.mensaje }, Tono.Peligro);
            }
            else Ctx.Nova.Consecuencia("Cadera", new[] { r.mensaje }, Tono.Info, 4f);
            Pintar(mostrar: false);
        }

        private void CambiarVista(VistaRodilla v)
        {
            if (pausa || !orto.CentradoCompleto) return;
            orto.Vista = v;
            Ctx.Audio.Toque();
            Pintar(mostrar: false);
        }

        private void RotarPierna(int signo)
        {
            if (pausa || !orto.CentradoCompleto) return;
            orto.RotarPierna(signo);
            Ctx.Audio.Toque();
            Pintar(mostrar: false);
        }

        private void RotarArco()
        {
            if (pausa || !orto.CentradoCompleto) return;
            var (codigo, mensaje) = orto.RotarArco();
            Ctx.Audio.Error();
            Sesion.AnotarIntentoFallido(new[] { (codigo, mensaje) });
            Ctx.Nova.Consecuencia("El arco se movió entero", new[] { mensaje, "Vuelve a centrar la rodilla." }, Tono.Peligro);
            Pintar(mostrar: false);
        }

        private void Disparar()
        {
            if (pausa || !orto.CentradoCompleto) return;
            Cobrar(1);
            orto.Disparar();
            Pintar(mostrar: true);
        }

        private void Decidir(bool aprobar)
        {
            if (pausa || !orto.CentradoCompleto) return;
            var err = orto.Decidir(aprobar);
            if (err.Count == 0)
            {
                Ctx.Audio.Acierto();
                Ctx.Nova.Consecuencia(aprobar ? "Reducción aprobada en dos planos" : "Corrección pedida a tiempo",
                    new[] { aprobar ? "AP y lateral verdadera alineadas." : "La lateral verdadera mostró el escalón que la AP escondía." }, Tono.Exito, 2.5f);
                Ctx.ResolverCaso();
                return;
            }
            Ctx.Audio.Error();
            Sesion.AnotarIntentoFallido(err);
            var msgs = new List<string>();
            foreach (var (_, m) in err) msgs.Add(m);
            Ctx.Nova.Consecuencia("Revisa la decisión", msgs, Tono.Peligro);
        }

        // ── Pintura ──────────────────────────────────────────────────────────

        private void Pintar(bool mostrar = false)
        {
            txtRodilla.text = orto.RodillaCentrada ? "Rodilla: centrada" : "Rodilla (este caso)";
            txtCadera.text = orto.CaderaCentrada ? "Cadera: centrada" : "Cadera de la lista";
            bRodLaser.interactable = bRodReparos.interactable = !orto.RodillaCentrada;
            bCadLaser.interactable = bCadReparos.interactable = !orto.CaderaCentrada;
            foreach (var b in controlesFase2) b.interactable = orto.CentradoCompleto;
            if (grupoCentrado != null)
            {
                grupoCentrado.SetActive(!orto.CentradoCompleto);
                grupoFase2.SetActive(orto.CentradoCompleto);
            }
            Ui.EtiquetaDe(bAP, orto.Vista == VistaRodilla.AP ? "VISTA AP · EN USO" : "VISTA AP");
            Ui.EtiquetaDe(bLat, orto.Vista == VistaRodilla.Lateral ? "VISTA LATERAL · EN USO" : "VISTA LATERAL");
            txtEstado.text = $"Disparos: {disparos} · Proyección elegida: {(orto.Vista == VistaRodilla.AP ? "AP" : "lateral")}" +
                             (orto.UltimaVista == null && disparos > 0 ? " · la imagen ya no corresponde a la posición actual" : "");
            if (mostrar && orto.UltimaVista != null) PintarRodilla();
        }

        private void PintarRodilla()
        {
            bool lateral = orto.UltimaVista == VistaRodilla.Lateral;
            float desc = orto.RodillaCentrada ? 0f : 0.45f;
            float sep = lateral ? orto.UltimoErrorCondilar * 0.014f : 0f;
            float escalon = lateral ? caso.hiddenDisplacementMm * 0.035f : 0f;
            MonitorComun.Renderizar(monitor, buffer, (x, y) =>
            {
                x -= desc; y -= desc * 0.5f;
                float v = 0.13f;
                // Diáfisis con el trazo de fractura a la altura y = 0,25; en lateral el fragmento proximal se corre
                float dx = y > 0.25f ? escalon : 0f;
                if (MonitorComun.Capsula(x - dx, y, 0f, 0.25f, 0f, 1.1f, 0.17f) < 0f) v = 0.62f;
                if (MonitorComun.Capsula(x, y, 0f, -0.25f, 0f, 0.25f, 0.19f) < 0f) v = 0.62f;
                if (Mathf.Abs(y - 0.25f) < 0.012f && Mathf.Abs(x) < 0.25f) v = 0.2f;
                if (lateral)
                {
                    // Dos cóndilos: un solo contorno si la lateral es verdadera
                    float c1 = Circulo(x, y, 0f, -0.45f, 0.30f), c2 = Circulo(x, y, sep, -0.45f - sep * 0.3f, 0.30f);
                    if (c1 < 0f || c2 < 0f) v = Mathf.Max(v, c1 < 0f && c2 < 0f ? 0.72f : 0.55f);
                    if (Mathf.Abs(c1) < 0.012f || Mathf.Abs(c2) < 0.012f) v = 0.85f;
                }
                else if (MonitorComun.Capsula(x, y, -0.28f, -0.48f, 0.28f, -0.48f, 0.2f) < 0f) v = 0.64f;
                return v;
            }, lateral ? "LATERAL" : "AP");
        }

        private void PintarCadera(bool centrada)
        {
            float d = centrada ? 0f : 0.5f;
            MonitorComun.Renderizar(monitor, buffer, (x, y) =>
            {
                x -= d; y += d * 0.6f;
                float v = 0.13f;
                if (Circulo(x, y, -0.15f, 0.25f, 0.27f) < 0f) v = 0.66f;
                if (MonitorComun.Capsula(x, y, -0.05f, 0.15f, 0.25f, -0.15f, 0.13f) < 0f) v = 0.62f;
                if (MonitorComun.Capsula(x, y, 0.28f, -0.1f, 0.3f, -1.1f, 0.18f) < 0f) v = 0.62f;
                return v;
            }, "CADERA AP");
        }

        private static float Circulo(float x, float y, float cx, float cy, float r) => Mathf.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy)) - r;

        // ── Pruebas automatizadas (PuenteDePruebas; solo editor y builds de desarrollo) ──

        public IEnumerator JugarCaso(PuenteDePruebas p)
        {
            CentrarRodilla(MetodoDeCentrado.Laser);
            yield return p.Esperar();
            CentrarCadera(MetodoDeCentrado.ReparosOseos);
            yield return p.Esperar();
            CambiarVista(VistaRodilla.Lateral);
            int pasos = -orto.ErrorCondilarActualDeg / OrtogonalidadLaser.PasoDeRotacionDeg;
            for (int i = 0; i < System.Math.Abs(pasos); i++) { RotarPierna(System.Math.Sign(pasos)); yield return p.Esperar(0.15f); }
            Disparar();
            yield return p.Esperar();
            Decidir(caso.hiddenDisplacementMm == 0);
            yield return p.Esperar();
        }
    }
}
