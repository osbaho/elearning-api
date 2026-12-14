using System.Collections;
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
    /// <summary>
    /// M5 MG3 «Desafío Espinal» (m5_s3; docs/rediseno_minijuegos.md). Reglas en Logica/LogicaM5.
    ///
    /// 1. Paralelaje: se centra la vértebra con una perilla sin número y se dispara hasta que los platillos se
    ///    vean como una sola línea.
    /// 2. Lateral: gesto doble. Se mantiene «girar la cabeza» y a la vez el pedal (barra espaciadora o un
    ///    segundo dedo). Gafas, manos y tracción se ajustan antes; ninguna opción viene marcada como correcta.
    /// 3. CBCT axial: se toca el tornillo que entra al canal o se dice "nada que señalar". Los tornillos que
    ///    salen por fuera (laterales) no son la pregunta.
    ///
    /// Casos: banco del servidor ArcoC/server/config/simulatorCases/m5_s3.json.
    /// </summary>
    public class JuegoDesafioEspinal : JuegoBase, IJugableEnPruebas
    {
        [Serializable] private class Caso : CasoBase { public float initialVertebraOffset; public bool cervicothoracic; public string axialFinding; public string breach; }
        [Serializable] private class Lista { public Caso[] cases; }

        private const double DosisDisparoMsv = 0.0001d;
        private static readonly Vector2 PuntaMedial = new Vector2(-0.08f, -0.02f);

        private Caso[] casos;
        private Caso caso;
        private DesafioEspinal espinal;

        private MonitorFluoroscopico monitor;
        private Perilla pParalelaje;
        private Button bGafas, bManos, bTraccion;
        private BotonSostenido giroCabeza;
        private PedalDeExposicion pedal;
        private TMP_Text txtEstado;
        private bool pausa = true;
        private bool parOk, latOk, gafas, manosFuera, traccion;
        private GameObject panelParalelaje, panelLateral, panelCbct; // solo en el teléfono: una etapa a la vez
        private float? desfaseDisparado;
        private bool cabezaDuranteTodoElDisparo;
        private readonly float[] buffer = new float[MonitorFluoroscopico.Resolucion * MonitorFluoroscopico.Resolucion];

        public override string Titulo => "Desafío Espinal";
        public override string Mision =>
            "Instrumentación de columna con fluoroscopia y CBCT.\n\n" +
            "1. Consigue una imagen en la que los platillos de la vértebra se vean como una sola línea.\n" +
            "2. Toma la lateral protegiéndote: prepara tu protección y la del paciente y dispara con el gesto que corresponde.\n" +
            "3. Lee el corte axial del CBCT y señala cualquier tornillo que entre al canal medular.";

        public override int CargarCasos(string json)
        {
            var todos = JsonUtility.FromJson<Lista>(json)?.cases ?? Array.Empty<Caso>();
            var validos = new List<Caso>();
            foreach (var c in todos) if (c != null && !string.IsNullOrEmpty(c.breach)) validos.Add(c);
            casos = validos.ToArray();
            return Mathf.Min(casos.Length, 3);
        }

        public override (string titulo, string contexto) DescribirCaso(int i) => (casos[i].title, casos[i].context);

        // ── Pantalla ─────────────────────────────────────────────────────────

        public override void Construir(RectTransform area)
        {
            monitor = MonitorFluoroscopico.Crear(area, new Vector2(0.02f, 0.12f), new Vector2(0.54f, 0.98f));
            monitor.AlTocar += TocarMonitor;
            txtEstado = Ui.Texto("Estado", area, "", Pantalla.Letra(16, 24), Ui.Claro, TextAlignmentOptions.MidlineLeft,
                new Vector2(0.02f, 0.02f), new Vector2(0.54f, 0.10f), negrita: true);

            if (Pantalla.Compacta)
            {
                ConstruirCompacto(area);
                return;
            }

            var der = Ui.Caja("Controles", area, Ui.Panel, new Vector2(0.56f, 0.30f), new Vector2(0.98f, 0.98f)).transform;
            pParalelaje = Perilla.Crear(der, "1. Centrado de la vértebra", -0.7f, 0.7f, 0f, 0.08f, _ => "ajustar en la imagen",
                new Vector2(0.03f, 0.80f), new Vector2(0.97f, 0.98f));
            Ui.BotonAnclado("DispPar", der, "DISPARAR", Ui.Accion, DispararParalelaje, new Vector2(0.03f, 0.70f), new Vector2(0.49f, 0.79f), Vector2.zero, Vector2.zero, 16);
            Ui.BotonAnclado("UsarPar", der, "USAR ESTA PROYECCIÓN", Ui.Boton, UsarParalelaje, new Vector2(0.51f, 0.70f), new Vector2(0.97f, 0.79f), Vector2.zero, Vector2.zero, 15);

            Ui.Texto("Tit2", der, "2. LATERAL", 15, Ui.Cian, TextAlignmentOptions.TopLeft, new Vector2(0.03f, 0.62f), new Vector2(0.97f, 0.68f), negrita: true);
            bGafas = Ui.BotonAnclado("Gafas", der, "", Ui.Boton, () => Alternar(ref gafas), new Vector2(0.03f, 0.53f), new Vector2(0.49f, 0.62f), Vector2.zero, Vector2.zero, 14);
            bManos = Ui.BotonAnclado("Manos", der, "", Ui.Boton, () => Alternar(ref manosFuera), new Vector2(0.51f, 0.53f), new Vector2(0.97f, 0.62f), Vector2.zero, Vector2.zero, 14);
            bTraccion = Ui.BotonAnclado("Tracc", der, "", Ui.Boton, () => Alternar(ref traccion), new Vector2(0.03f, 0.44f), new Vector2(0.97f, 0.52f), Vector2.zero, Vector2.zero, 14);
            giroCabeza = BotonSostenido.Crear(der, "GIRAR LA CABEZA (mantener)", 0.01f, new Vector2(0.03f, 0.33f), new Vector2(0.49f, 0.43f), 14);
            pedal = PedalDeExposicion.Crear(der, new Vector2(0.51f, 0.33f), new Vector2(0.97f, 0.43f));
            PrepararPedal();

            Ui.Texto("Tit3", der, "3. CBCT AXIAL", 15, Ui.Cian, TextAlignmentOptions.TopLeft, new Vector2(0.03f, 0.24f), new Vector2(0.97f, 0.30f), negrita: true);
            Ui.Texto("Ayuda3", der, AyudaCbct, 14, Ui.TextoTenue, TextAlignmentOptions.MidlineLeft, new Vector2(0.03f, 0.16f), new Vector2(0.97f, 0.23f));
            Ui.BotonAnclado("Nada", der, "NADA QUE SEÑALAR EN EL CORTE", Ui.Boton, () => CerrarCbct(false), new Vector2(0.03f, 0.03f), new Vector2(0.97f, 0.15f), Vector2.zero, Vector2.zero, 15);
        }

        private const string AyudaCbct = "Si un tornillo entra al canal, tócalo en la imagen.";

        private void PrepararPedal()
        {
            pedal.TextoEnReposo("PEDAL (mantener o barra)");
            pedal.AlPresionar += () => cabezaDuranteTodoElDisparo = giroCabeza.Presionado;
            pedal.AlMantener += _ => { if (!giroCabeza.Presionado) cabezaDuranteTodoElDisparo = false; };
            pedal.AlSoltar += SoltarPedal;
        }

        /// <summary>
        /// Teléfono (Kit/Pantalla.cs): cada etapa tiene toda la columna derecha, con controles de 44 px o más.
        /// <see cref="Pintar"/> muestra la de la etapa en curso. En la lateral, «Girar la cabeza» y el pedal van abajo,
        /// uno al lado del otro, para sostenerlos con los dos pulgares.
        /// </summary>
        private void ConstruirCompacto(RectTransform area)
        {
            const float T = Pantalla.Tactil;
            var der = Ui.Caja("Controles", area, Ui.Panel, new Vector2(0.56f, 0.02f), new Vector2(0.98f, 0.98f)).transform;

            panelParalelaje = Ui.Rect("Paralelaje", der, Vector2.zero, Vector2.one).gameObject;
            var p1 = panelParalelaje.transform;
            pParalelaje = Perilla.CrearCompacta(p1, "1. Centrado de la vértebra", -0.7f, 0.7f, 0f, 0.08f, _ => "ajustar en la imagen", 0.03f, 0.97f, 12f, 180f);
            Pantalla.BotonAbajo("DispPar", p1, "DISPARAR", Ui.Accion, DispararParalelaje, 0.03f, 0.49f);
            Pantalla.BotonAbajo("UsarPar", p1, "USAR ESTA PROYECCIÓN", Ui.Boton, UsarParalelaje, 0.51f, 0.97f);

            // Dos renglones arriba (terminan a 312 del borde) y el gesto doble abajo, que empieza a 578 aun con el iframe en
            // la página (unos 812×292)
            panelLateral = Ui.Rect("Lateral", der, Vector2.zero, Vector2.one).gameObject;
            var p2 = panelLateral.transform;
            Pantalla.Texto("Tit2", p2, "2. LATERAL", 24, Ui.Cian, TextAlignmentOptions.TopLeft, 0.03f, 0.97f, 12f, 36f, negrita: true);
            bGafas = Pantalla.Boton("Gafas", p2, "", Ui.Boton, () => Alternar(ref gafas), 0.03f, 0.49f, 60f, T, 22);
            bManos = Pantalla.Boton("Manos", p2, "", Ui.Boton, () => Alternar(ref manosFuera), 0.51f, 0.97f, 60f, T, 22);
            bTraccion = Pantalla.Boton("Tracc", p2, "", Ui.Boton, () => Alternar(ref traccion), 0.03f, 0.97f, 72f + T, T, 22);
            giroCabeza = BotonSostenido.Crear(p2, "GIRAR LA CABEZA (mantener)", 0.01f, Vector2.zero, Vector2.one, 22);
            Ui.Anclar((RectTransform)giroCabeza.transform, new Vector2(0.03f, 0f), new Vector2(0.49f, 0f), new Vector2(0f, 12f), new Vector2(0f, 12f + T));
            pedal = PedalDeExposicion.Crear(p2, new Vector2(0.51f, 0f), new Vector2(0.97f, 0f), new Vector2(0f, 12f), new Vector2(0f, 12f + T));
            PrepararPedal();

            panelCbct = Ui.Rect("Cbct", der, Vector2.zero, Vector2.one).gameObject;
            var p3 = panelCbct.transform;
            Pantalla.Texto("Tit3", p3, "3. CBCT AXIAL", 24, Ui.Cian, TextAlignmentOptions.TopLeft, 0.03f, 0.97f, 12f, 36f, negrita: true);
            Pantalla.Texto("Ayuda3", p3, AyudaCbct, 22, Ui.TextoTenue, TextAlignmentOptions.TopLeft, 0.03f, 0.97f, 52f, 60f);
            Pantalla.BotonAbajo("Nada", p3, "NADA QUE SEÑALAR EN EL CORTE", Ui.Boton, () => CerrarCbct(false), 0.03f, 0.97f);
        }

        public override void EmpezarCaso(int indice)
        {
            caso = casos[indice];
            espinal = new DesafioEspinal(caso.initialVertebraOffset, caso.cervicothoracic, caso.breach);
            Sesion.IniciarCaso(caso.id, caso.title, DesafioEspinal.Referencia());
            parOk = latOk = gafas = manosFuera = traccion = false;
            desfaseDisparado = null;
            pParalelaje.Fijar(caso.initialVertebraOffset);
            pParalelaje.OcultarMeta();
            giroCabeza.Reiniciar();
            monitor.Limpiar();
            Pintar();
        }

        public override void Pausar(bool p)
        {
            pausa = p;
            pedal?.Habilitar(!p, "EN PAUSA");
            if (giroCabeza != null) giroCabeza.Habilitado = !p;
        }

        // ── Tutor y cierre ───────────────────────────────────────────────────

        public override string TextoTutor() =>
            $"{caso.title}.\n1. Mueve la perilla hasta el centro de la franja verde y dispara: los platillos deben verse como una sola línea.\n" +
            $"2. Gafas puestas, manos fuera del campo{(caso.cervicothoracic ? ", tracción de hombros (C7–T1)" : "")}; luego mantén GIRAR LA CABEZA y, sin soltarlo, el pedal.\n" +
            $"3. CBCT: {caso.axialFinding}";

        public override void AlActivarTutor() => pParalelaje.MostrarMeta(-0.08f, 0.08f);

        public override string ConceptoDe(string codigo) => codigo switch
        {
            DesafioEspinal.ErrorParalelaje => "Paralelaje: centra la vértebra hasta que los platillos dejen de verse dobles; en C7–T1, tracción de hombros.",
            DesafioEspinal.SinGiroCabeza => "En la lateral de columna, cabeza girada durante todo el disparo y gafas plomadas: protegen cristalino y tiroides.",
            DesafioEspinal.ManosEnElHaz => "Manos fuera del haz primario.",
            DesafioEspinal.PerforacionOmitida => "CBCT axial: un tornillo que rompe la cortical medial invade el canal medular.",
            _ => codigo,
        };

        // ── Mecánica ─────────────────────────────────────────────────────────

        private void Alternar(ref bool campo)
        {
            if (pausa || !parOk || latOk) return;
            campo = !campo;
            Ctx.Audio.Toque();
            Pintar();
        }

        private void DispararParalelaje()
        {
            if (pausa || parOk) return;
            Ctx.Disparo();
            Sesion.SumarDosis(DosisDisparoMsv, 0.6d);
            desfaseDisparado = pParalelaje.Valor;
            PintarPlatillos(desfaseDisparado.Value);
            Pintar();
        }

        private void UsarParalelaje()
        {
            if (pausa || parOk) return;
            if (desfaseDisparado == null)
            {
                Ctx.Nova.Consecuencia("Sin imagen", new[] { "Dispara antes de decidir." }, Tono.Info, 3f);
                return;
            }
            espinal.DesfaseActual = desfaseDisparado.Value;
            var res = espinal.VerificarParalelaje();
            if (res.ok) { parOk = true; Ctx.Audio.Toque(); Ctx.Nova.Consecuencia("Paralelaje", new[] { res.mensaje }, Tono.Exito, 2.5f); Pintar(); return; }
            Fallo(new List<(string, string)> { (res.codigo, res.mensaje) }, "Doble contorno");
        }

        private void SoltarPedal(float segundos)
        {
            if (pausa || !parOk || latOk) return;
            Ctx.Disparo();
            Sesion.SumarDosis(DosisDisparoMsv * Math.Max(1d, segundos), 0.8d);
            if (segundos < 0.3f)
            {
                Ctx.Nova.Consecuencia("Disparo muy corto", new[] { "Mantén el pedal hasta que se forme la imagen." }, Tono.Info, 3f);
                return;
            }
            PintarLateral();
            var err = espinal.EvaluarLateral(cabezaDuranteTodoElDisparo, gafas, manosFuera, traccion);
            if (Fallo(err, "Lateral insegura")) return;
            latOk = true;
            Ctx.Audio.Toque();
            Ctx.Nova.Consecuencia("Lateral", new[] { "Nivel despejado, cabeza girada y manos fuera: cristalino y tiroides protegidos." }, Tono.Exito, 2.5f);
            PintarCbct();
            Pintar();
        }

        private void TocarMonitor(Vector2 p)
        {
            if (pausa || !latOk) return;
            bool sobreMedial = espinal.Perforacion == "medial" && Vector2.Distance(p, PuntaMedial) <= 0.14f;
            bool sobreTornillo = sobreMedial || p.y < 0.1f && p.y > -0.5f && Mathf.Abs(p.x) > 0.05f && Mathf.Abs(p.x) < 0.6f;
            if (!sobreTornillo)
            {
                Ctx.Nova.Consecuencia("Nada señalado", new[] { "Toca sobre el tornillo que te preocupa." }, Tono.Info, 3f);
                return;
            }
            CerrarCbct(true, sobreMedial);
        }

        private void CerrarCbct(bool reporta, bool tocoMedial = false)
        {
            if (pausa || !latOk) return;
            var res = espinal.EvaluarCbct(reporta, tocoMedial);
            if (!res.ok && reporta && espinal.Perforacion == "medial" && !tocoMedial)
                res = (false, res.codigo, "Tocaste un tornillo que queda dentro del pedículo: el que invade el canal es otro.");
            if (res.ok)
            {
                Ctx.Audio.Acierto();
                Ctx.Nova.Consecuencia("CBCT", new[] { res.mensaje }, Tono.Exito, 2.5f);
                Ctx.ResolverCaso();
                return;
            }
            Fallo(new List<(string, string)> { (res.codigo, res.mensaje) }, "Lectura del CBCT");
        }

        private bool Fallo(List<(string codigo, string mensaje)> err, string titulo)
        {
            if (err.Count == 0) return false;
            Ctx.Audio.Error();
            Sesion.AnotarIntentoFallido(err);
            var msgs = new List<string>();
            foreach (var (_, m) in err) msgs.Add(m);
            Ctx.Nova.Consecuencia(titulo, msgs, Tono.Peligro);
            return true;
        }

        // ── Pintura ──────────────────────────────────────────────────────────

        private void PintarPlatillos(float desfase)
        {
            float d = Mathf.Abs(desfase) * 0.25f;
            MonitorComun.Renderizar(monitor, buffer, (x, y) =>
            {
                float v = 0.14f;
                if (Mathf.Abs(x) < 0.45f && y > -0.55f && y < 0.2f) v = 0.5f; // cuerpo vertebral
                if (Mathf.Abs(y - 0.2f) < 0.03f && Mathf.Abs(x) < 0.45f) v = 0.82f;
                if (Mathf.Abs(y - 0.2f - d) < 0.03f && Mathf.Abs(x) < 0.45f) v = Mathf.Max(v, 0.62f);
                if (Mathf.Abs(y + 0.55f) < 0.03f && Mathf.Abs(x) < 0.45f) v = 0.82f;
                if (Mathf.Abs(y + 0.55f - d) < 0.03f && Mathf.Abs(x) < 0.45f) v = Mathf.Max(v, 0.62f);
                return v;
            }, "VÉRTEBRA");
        }

        private void PintarLateral()
        {
            bool despejado = !espinal.Cervicotoracica || traccion;
            MonitorComun.Renderizar(monitor, buffer, (x, y) =>
            {
                float v = 0.14f;
                for (int i = -2; i <= 2; i++)
                    if (Mathf.Abs(x) < 0.3f && Mathf.Abs(y - i * 0.36f) < 0.14f) v = 0.6f;
                if (!despejado && y > 0.2f) v = Mathf.Max(v, 0.85f); // hombros tapan C7–T1
                if (!manosFuera && MonitorComun.Capsula(x, y, 0.95f, -0.2f, 0.45f, -0.1f, 0.06f) < 0f) v = 0.55f;
                return v;
            }, "LATERAL");
        }

        private void PintarCbct()
        {
            string perf = espinal.Perforacion;
            MonitorComun.Renderizar(monitor, buffer, (x, y) =>
            {
                float r2 = x * x + (y - 0.25f) * (y - 0.25f);
                float v = 0.14f;
                if (MonitorComun.Capsula(x, y, -0.25f, -0.35f, 0.25f, -0.35f, 0.25f) < 0f) v = 0.62f; // cuerpo
                if (r2 < 0.05f) v = 0.08f; // canal
                // Dos tornillos pediculares; uno puede salir medial (al canal) o lateral (fuera del cuerpo)
                Vector2 izq = perf == "medial" ? PuntaMedial : new Vector2(-0.18f, -0.42f);
                Vector2 der = perf == "lateral" ? new Vector2(0.55f, -0.5f) : new Vector2(0.18f, -0.42f);
                if (MonitorComun.Capsula(x, y, -0.45f, 0.15f, izq.x, izq.y, 0.035f) < 0f) v = 0.96f;
                if (MonitorComun.Capsula(x, y, 0.45f, 0.15f, der.x, der.y, 0.035f) < 0f) v = 0.96f;
                return v;
            }, "CBCT AXIAL");
        }

        private void Pintar()
        {
            txtEstado.text = !parOk ? "Etapa 1 de 3: paralelaje" : !latOk ? "Etapa 2 de 3: lateral" : "Etapa 3 de 3: CBCT axial";
            if (panelParalelaje != null)
            {
                panelParalelaje.SetActive(!parOk);
                panelLateral.SetActive(parOk && !latOk);
                panelCbct.SetActive(latOk);
            }
            Ui.EtiquetaDe(bGafas, gafas ? "Gafas plomadas: PUESTAS" : "Gafas plomadas: NO");
            Ui.EtiquetaDe(bManos, manosFuera ? "Tus manos: FUERA DEL CAMPO" : "Tus manos: SOSTIENEN AL PACIENTE");
            Ui.EtiquetaDe(bTraccion, traccion ? "Tracción de hombros: APLICADA" : "Tracción de hombros: NO");
        }

        // ── Pruebas automatizadas (PuenteDePruebas; solo editor y builds de desarrollo) ──

        public IEnumerator JugarCaso(PuenteDePruebas p)
        {
            yield return p.Perilla(pParalelaje, 0f);
            DispararParalelaje();
            yield return p.Esperar();
            UsarParalelaje();
            yield return p.Esperar();
            if (!gafas) yield return p.Clic(bGafas);
            if (!manosFuera) yield return p.Clic(bManos);
            if (!traccion) yield return p.Clic(bTraccion);
            // Gesto doble: la cabeza girada durante todo el disparo
            var e = new UnityEngine.EventSystems.PointerEventData(UnityEngine.EventSystems.EventSystem.current);
            giroCabeza.OnPointerDown(e);
            yield return p.Esperar(0.2f);
            yield return p.Disparo(pedal, 0.8f);
            giroCabeza.OnPointerUp(e);
            yield return p.Esperar();
            if (espinal.Perforacion == "medial") yield return p.Toque(monitor, PuntaMedial);
            else CerrarCbct(false);
            yield return p.Esperar();
        }
    }
}
