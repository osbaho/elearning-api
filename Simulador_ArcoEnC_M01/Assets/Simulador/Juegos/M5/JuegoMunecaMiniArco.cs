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
    /// M5 MG2 «Muñeca y Manos Fuera del Haz» (m5_s2; docs/rediseno_minijuegos.md). Reglas en Logica/LogicaM5.
    ///
    /// Tres etapas: (1) responder dos preguntas sobre la placa volar disparando la proyección que las muestra y
    /// tocando el tornillo (o "nada que señalar"); (2) alargar el escafoides con dos perillas; (3) armar el mini
    /// arco, cuya imagen muestra los dedos o el guante si quedaron en el haz. Ninguna opción viene marcada.
    ///
    /// Casos: banco del servidor ArcoC/server/config/simulatorCases/m5_s2.json.
    /// </summary>
    public class JuegoMunecaMiniArco : JuegoBase, IJugableEnPruebas
    {
        [Serializable] private class Caso : CasoBase { public bool drujBreach; public bool eplProtrusion; public int[] forcepsOptionsCm; }
        [Serializable] private class Lista { public Caso[] cases; }

        private const double ManoUSvBase = 0.6d;

        private Caso[] casos;
        private Caso caso;
        private MunecaMiniArco w;
        private int etapa; // 0 placa, 1 escafoides, 2 mini arco

        private MonitorFluoroscopico monitor;
        private VistaMiniArco vistaMini;
        // animando: mientras se ve el haz del disparo (la tarjeta espera, regla R4). imagenMini: el monitor muestra la
        // imagen del último disparo; un cambio en el armado vuelve a la vista desde arriba
        private bool animando, imagenMini;
        private TMP_Text txtEtapa, txtPregunta, txtEstado;
        private GameObject panelPlaca, panelEscafoides, panelMini;
        private Perilla pDesviacion, pExtension;
        private Button bConfig, bLado, bPinza, bGuante;
        private Dosimetro dosimetro;
        private bool pausa = true;
        private int idxPinza;
        private double manoUSv;
        private readonly float[] buffer = new float[MonitorFluoroscopico.Resolucion * MonitorFluoroscopico.Resolucion];

        private static readonly (VistaMuneca v, string rotulo)[] Vistas =
        {
            (VistaMuneca.PaInclinada11, "PA INCLINADA 11°"), (VistaMuneca.LateralInclinada22, "LATERAL INCLINADA 22°"),
            (VistaMuneca.TangencialDorsal, "TANGENCIAL DORSAL"), (VistaMuneca.Oblicua45, "OBLICUA 45°"),
        };

        public override string Titulo => "Muñeca y Manos Fuera del Haz";
        public override string Mision =>
            "Controla una placa volar de radio distal con el mini arco.\n\n" +
            "1. Responde las dos preguntas del cirujano con la proyección que las muestra: toca el tornillo en la imagen o di que no hay nada que señalar.\n" +
            "2. Consigue una proyección del escafoides que muestre la cintura completa.\n" +
            "3. Arma el mini arco para el control final y dispara: la imagen y el dosímetro de la mano te dirán si quedó bien.";

        public override int CargarCasos(string json)
        {
            var todos = JsonUtility.FromJson<Lista>(json)?.cases ?? Array.Empty<Caso>();
            var validos = new List<Caso>();
            foreach (var c in todos) if (c != null && c.forcepsOptionsCm != null && c.forcepsOptionsCm.Length >= 2) validos.Add(c);
            casos = validos.ToArray();
            return Mathf.Min(casos.Length, 3);
        }

        public override (string titulo, string contexto) DescribirCaso(int i) => (casos[i].title, casos[i].context);

        // ── Pantalla ─────────────────────────────────────────────────────────

        public override void Construir(RectTransform area)
        {
            monitor = MonitorFluoroscopico.Crear(area, new Vector2(0.02f, 0.12f), new Vector2(0.54f, 0.98f));
            monitor.AlTocar += TocarMonitor;
            // Etapa 3: el mini arco visto desde arriba ocupa el lugar del monitor hasta el disparo (F7)
            vistaMini = VistaMiniArco.Crear(area, new Vector2(0.02f, 0.12f), new Vector2(0.54f, 0.98f));
            txtEstado = Ui.Texto("Estado", area, "", Pantalla.Letra(17, 24), Ui.Claro, TextAlignmentOptions.MidlineLeft,
                new Vector2(0.02f, 0.02f), new Vector2(0.54f, 0.10f), negrita: true);

            var der = Ui.Caja("Controles", area, Ui.Panel, new Vector2(0.56f, Pantalla.Compacta ? 0.02f : 0.30f), new Vector2(0.98f, 0.80f)).transform;
            dosimetro = Dosimetro.Crear(area, "DOSÍMETRO DE ANILLO", new Vector2(0.56f, 0.82f), new Vector2(0.98f, Pantalla.Compacta ? 0.99f : 0.98f));
            dosimetro.AgregarPersona("mano", "Mano Cx", 10, "µSv");
            if (Pantalla.Compacta)
            {
                ConstruirCompacto(der);
                return;
            }
            txtEtapa = Ui.Texto("Etapa", der, "", 16, Ui.Cian, TextAlignmentOptions.TopLeft, new Vector2(0.03f, 0.91f), new Vector2(0.97f, 0.98f), negrita: true);

            // 1. Placa
            panelPlaca = Ui.Rect("Placa", der, Vector2.zero, new Vector2(1f, 0.90f)).gameObject;
            txtPregunta = Ui.Texto("Pregunta", panelPlaca.transform, "", 18, Ui.Claro, TextAlignmentOptions.TopLeft,
                new Vector2(0.03f, 0.74f), new Vector2(0.97f, 0.98f), negrita: true);
            for (int i = 0; i < Vistas.Length; i++)
            {
                var (v, rot) = Vistas[i];
                float x0 = i % 2 == 0 ? 0.03f : 0.51f, y1 = i < 2 ? 0.70f : 0.52f;
                Ui.BotonAnclado("Vista_" + v, panelPlaca.transform, "DISPARAR " + rot, Ui.Boton, () => DispararVista(v),
                    new Vector2(x0, y1 - 0.16f), new Vector2(x0 + 0.46f, y1), Vector2.zero, Vector2.zero, 15);
            }
            Ui.Texto("Ayuda", panelPlaca.transform, "Para señalar un tornillo, tócalo en la imagen.", 15, Ui.TextoTenue, TextAlignmentOptions.MidlineLeft,
                new Vector2(0.03f, 0.18f), new Vector2(0.97f, 0.30f));
            Ui.BotonAnclado("Nada", panelPlaca.transform, "NADA QUE SEÑALAR EN ESTA IMAGEN", Ui.Boton, () => ResponderPlaca(false),
                new Vector2(0.03f, 0.03f), new Vector2(0.97f, 0.17f), Vector2.zero, Vector2.zero, 16);

            // 2. Escafoides
            panelEscafoides = Ui.Rect("Escafoides", der, Vector2.zero, new Vector2(1f, 0.90f)).gameObject;
            pDesviacion = Perilla.Crear(panelEscafoides.transform, "Desviación (− radial / + cubital)", -20f, 30f, 0f, 5f, v => $"{v:+0;-0;0}°",
                new Vector2(0.03f, 0.66f), new Vector2(0.97f, 0.96f));
            pExtension = Perilla.Crear(panelEscafoides.transform, "Muñeca (− flexión / + extensión)", -30f, 30f, 0f, 5f, v => $"{v:+0;-0;0}°",
                new Vector2(0.03f, 0.34f), new Vector2(0.97f, 0.64f));
            Ui.BotonAnclado("DispEsc", panelEscafoides.transform, "DISPARAR", Ui.Accion, DispararEscafoides,
                new Vector2(0.03f, 0.18f), new Vector2(0.97f, 0.31f), Vector2.zero, Vector2.zero, 18);
            Ui.BotonAnclado("UsarEsc", panelEscafoides.transform, "USAR ESTA PROYECCIÓN", Ui.Boton, UsarEscafoides,
                new Vector2(0.03f, 0.03f), new Vector2(0.97f, 0.16f), Vector2.zero, Vector2.zero, 16);

            // 3. Mini arco
            panelMini = Ui.Rect("MiniArco", der, Vector2.zero, new Vector2(1f, 0.90f)).gameObject;
            bConfig = Ui.BotonAnclado("Config", panelMini.transform, "", Ui.Boton, CambiarConfig,
                new Vector2(0.03f, 0.79f), new Vector2(0.97f, 0.96f), Vector2.zero, Vector2.zero, 16);
            bLado = Ui.BotonAnclado("Lado", panelMini.transform, "", Ui.Boton, CambiarLado,
                new Vector2(0.03f, 0.60f), new Vector2(0.97f, 0.77f), Vector2.zero, Vector2.zero, 16);
            bPinza = Ui.BotonAnclado("Pinza", panelMini.transform, "", Ui.Boton, CambiarPinza,
                new Vector2(0.03f, 0.41f), new Vector2(0.97f, 0.58f), Vector2.zero, Vector2.zero, 16);
            bGuante = Ui.BotonAnclado("Guante", panelMini.transform, "", Ui.Boton, CambiarGuante,
                new Vector2(0.03f, 0.22f), new Vector2(0.97f, 0.39f), Vector2.zero, Vector2.zero, 16);
            Ui.BotonAnclado("DispMini", panelMini.transform, "DISPARAR CONTROL FINAL", Ui.Accion, DispararMiniArco,
                new Vector2(0.03f, 0.03f), new Vector2(0.97f, 0.19f), Vector2.zero, Vector2.zero, 18);
        }

        /// <summary>
        /// Teléfono (Kit/Pantalla.cs): el panel de la etapa ocupa la columna derecha, con controles de 44 px o más. Las
        /// cuatro vistas y los cuatro cambios del mini arco van de dos en dos.
        /// </summary>
        private void ConstruirCompacto(Transform der)
        {
            const float T = Pantalla.Tactil;
            txtEtapa = Pantalla.Texto("Etapa", der, "", 24, Ui.Cian, TextAlignmentOptions.TopLeft, 0.03f, 0.97f, 10f, 36f, negrita: true);
            var debajoDelTitulo = new Vector2(0f, -52f);

            // 1. Placa
            panelPlaca = Ui.Rect("Placa", der, Vector2.zero, Vector2.one, Vector2.zero, debajoDelTitulo).gameObject;
            var pp = panelPlaca.transform;
            txtPregunta = Pantalla.Texto("Pregunta", pp, "", 26, Ui.Claro, TextAlignmentOptions.TopLeft, 0.03f, 0.97f, 0f, 80f, negrita: true);
            for (int i = 0; i < Vistas.Length; i++)
            {
                var (v, rot) = Vistas[i];
                float x0 = i % 2 == 0 ? 0.03f : 0.51f, arriba = i < 2 ? 88f : 98f + T;
                Pantalla.Boton("Vista_" + v, pp, "DISPARAR " + rot, Ui.Boton, () => DispararVista(v), x0, x0 + 0.46f, arriba, T, 22);
            }
            Pantalla.Texto("Ayuda", pp, "Para señalar un tornillo, tócalo en la imagen.", 22, Ui.TextoTenue, TextAlignmentOptions.MidlineLeft,
                0.03f, 0.97f, 108f + 2f * T, 44f);
            Pantalla.BotonAbajo("Nada", pp, "NADA QUE SEÑALAR EN ESTA IMAGEN", Ui.Boton, () => ResponderPlaca(false), 0.03f, 0.97f);

            // 2. Escafoides: las perillas con su alto mínimo (180) terminan a 372 del título, así que «Disparar» y «Usar esta
            // proyección» no se les montan ni con el iframe en la página, sin pantalla completa (unos 812×292)
            panelEscafoides = Ui.Rect("Escafoides", der, Vector2.zero, Vector2.one, Vector2.zero, debajoDelTitulo).gameObject;
            var pe = panelEscafoides.transform;
            pDesviacion = Perilla.CrearCompacta(pe, "Desviación (− radial / + cubital)", -20f, 30f, 0f, 5f, v => $"{v:+0;-0;0}°",
                0.03f, 0.97f, 0f, 180f);
            pExtension = Perilla.CrearCompacta(pe, "Muñeca (− flexión / + extensión)", -30f, 30f, 0f, 5f, v => $"{v:+0;-0;0}°",
                0.03f, 0.97f, 192f, 180f);
            Pantalla.BotonAbajo("DispEsc", pe, "DISPARAR", Ui.Accion, DispararEscafoides, 0.03f, 0.49f);
            Pantalla.BotonAbajo("UsarEsc", pe, "USAR ESTA PROYECCIÓN", Ui.Boton, UsarEscafoides, 0.51f, 0.97f);

            // 3. Mini arco: cada botón dice el estado y, abajo, que se toca para cambiarlo
            panelMini = Ui.Rect("MiniArco", der, Vector2.zero, Vector2.one, Vector2.zero, debajoDelTitulo).gameObject;
            var pm = panelMini.transform;
            const float alto = T + 30f;
            bConfig = Pantalla.Boton("Config", pm, "", Ui.Boton, CambiarConfig, 0.03f, 0.49f, 4f, alto, 22);
            bLado = Pantalla.Boton("Lado", pm, "", Ui.Boton, CambiarLado, 0.51f, 0.97f, 4f, alto, 22);
            bPinza = Pantalla.Boton("Pinza", pm, "", Ui.Boton, CambiarPinza, 0.03f, 0.49f, 14f + alto, alto, 22);
            bGuante = Pantalla.Boton("Guante", pm, "", Ui.Boton, CambiarGuante, 0.51f, 0.97f, 14f + alto, alto, 22);
            Pantalla.BotonAbajo("DispMini", pm, "DISPARAR CONTROL FINAL", Ui.Accion, DispararMiniArco, 0.03f, 0.97f);
        }

        public override void EmpezarCaso(int indice)
        {
            caso = casos[indice];
            w = new MunecaMiniArco(caso.eplProtrusion, caso.drujBreach, caso.forcepsOptionsCm);
            Sesion.IniciarCaso(caso.id, caso.title, MunecaMiniArco.Referencia());
            // El mini arco llega armado distinto en cada caso: hay que mirarlo
            int h = 0; foreach (char ch in caso.id ?? "") h = h * 31 + ch; h = Mathf.Abs(h); // estable entre plataformas
            w.MiniArcoVertical = (h & 1) == 0;
            w.CirujanoLadoDetector = (h & 2) == 0;
            w.GuantePlomado = (h & 4) != 0;
            idxPinza = 0;
            w.PinzaCm = caso.forcepsOptionsCm[0];
            pDesviacion.Fijar(0f); pExtension.Fijar(0f);
            pDesviacion.OcultarMeta(); pExtension.OcultarMeta();
            manoUSv = 0;
            dosimetro.Reiniciar();
            etapa = 0;
            animando = imagenMini = false;
            monitor.Limpiar();
            Pintar();
        }

        public override void Pausar(bool p) { pausa = p; }

        // ── Tutor y cierre ───────────────────────────────────────────────────

        public override string TextoTutor() => etapa switch
        {
            0 => $"{caso.title}.\n• Tornillos dorsales (3.er y 4.º compartimento, EPL): TANGENCIAL DORSAL.\n• Radiocubital distal: OBLICUA 45°.\n" +
                 "La PA inclinada 11° y la lateral inclinada 22° muestran la superficie articular, no estas dos preguntas.\n" +
                 $"En este caso: {(caso.eplProtrusion ? "hay un tornillo dorsal largo" : "no hay tornillo dorsal largo")} y {(caso.drujBreach ? "un tornillo entra en la radiocubital distal" : "la radiocubital distal está libre")}.",
            1 => $"Escafoides: desviación cubital de {MunecaMiniArco.DesviacionCubitalMinima}° o más y extensión de {MunecaMiniArco.ExtensionMinima}° o más. Las franjas verdes lo marcan.",
            _ => $"Mini arco en VERTICAL, cirujano del lado del DETECTOR, pinza de más de 15 cm (en este caso: {Largas()}) y SIN guante plomado en el haz.",
        };

        private string Largas()
        {
            var l = new List<string>();
            foreach (var p in caso.forcepsOptionsCm) if (p >= MunecaMiniArco.PinzaMinimaCm) l.Add(p + " cm");
            return l.Count > 0 ? string.Join(", ", l) : "ninguna";
        }

        public override void AlActivarTutor()
        {
            if (etapa == 1)
            {
                pDesviacion.MostrarMeta(MunecaMiniArco.DesviacionCubitalMinima, 30f);
                pExtension.MostrarMeta(MunecaMiniArco.ExtensionMinima, 30f);
            }
        }

        public override string ConceptoDe(string codigo) => codigo switch
        {
            MunecaMiniArco.TornilloDorsalOmitido => "Los tornillos dorsales largos (EPL, 3.er y 4.º compartimento) solo se ven en la tangencial dorsal.",
            MunecaMiniArco.TornilloDrujOmitido => "La radiocubital distal se abre en la oblicua a 45°: ahí se ve el tornillo que la invade.",
            MunecaMiniArco.VistaIncorrecta => "Cada pregunta tiene su proyección: PA 11° y lateral 22° (articular), tangencial dorsal (dorsal), oblicua 45° (DRUJ); escafoides con cubital y extensión.",
            MunecaMiniArco.ManoEnElHaz => "Mini arco: vertical, cirujano del lado del detector y pinza larga para sacar los dedos del haz.",
            MunecaMiniArco.GuantePlomadoEnHaz => "El guante plomado dentro del haz hace subir la técnica automática: más dosis (Wagner 1996).",
            _ => codigo,
        };

        // ── Mecánica ─────────────────────────────────────────────────────────

        private void Cobrar(double manoRel)
        {
            Sesion.SumarDosis(MunecaMiniArco.DosisPorDisparoMsv, 0.02);
            Ctx.Disparo();
            manoUSv += ManoUSvBase * manoRel;
            dosimetro.FijarDosis("mano", manoUSv);
        }

        private void DispararVista(VistaMuneca v)
        {
            if (pausa || etapa != 0) return;
            Cobrar(1d);
            w.Disparar(v);
            PintarPlaca();
            Pintar();
        }

        private void TocarMonitor(Vector2 p)
        {
            if (pausa || etapa != 0 || w.UltimaVista == null) return;
            var t = (p.x, p.y);
            // Un toque sobre un tornillo es una respuesta («señalé»). Fuera de los tornillos solo se pide precisión, haya
            // o no un tornillo salido en la imagen: si el aviso saliera solo cuando lo hay, delataría el hallazgo.
            bool sobreUnTornillo = MunecaMiniArco.TocaTornillo(t, MunecaMiniArco.PosTornilloDorsal) ||
                                   MunecaMiniArco.TocaTornillo(t, MunecaMiniArco.PosTornilloDruj);
            if (!sobreUnTornillo)
            {
                bool sobreLaPlaca = Mathf.Abs(p.x) < 0.65f && Mathf.Abs(p.y) < 0.6f;
                if (sobreLaPlaca)
                    Ctx.Nova.Consecuencia("Toque fuera del tornillo", new[] { "Toca justo sobre la punta del tornillo que te preocupa." }, Tono.Info, 3f);
                return;
            }
            ResponderPlaca(true);
        }

        private void ResponderPlaca(bool senalo)
        {
            if (pausa || etapa != 0) return;
            var q = !w.DorsalRespondida ? PreguntaMuneca.TornilloDorsal : PreguntaMuneca.RadiocubitalDistal;
            var err = w.Responder(q, senalo);
            if (!Fallo(err, "Respuesta sin sustento en la imagen"))
            {
                Ctx.Audio.Toque();
                Ctx.Nova.Consecuencia("Respuesta registrada", new[] { senalo ? "Tornillo señalado: el cirujano lo cambia por uno más corto." : "Bien leído: en esa proyección no hay nada que corregir." }, Tono.Exito, 2.5f);
                if (w.PlacaTerminada) { etapa = 1; monitor.Limpiar(); }
            }
            Pintar();
        }

        private void DispararEscafoides()
        {
            if (pausa || etapa != 1) return;
            w.DesviacionDeg = Mathf.RoundToInt(pDesviacion.Valor);
            w.ExtensionDeg = Mathf.RoundToInt(pExtension.Valor);
            Cobrar(1d);
            w.DispararEscafoides();
            PintarEscafoides(w.UltimoEscafoidesAlargado == true);
            Pintar();
        }

        private void UsarEscafoides()
        {
            if (pausa || etapa != 1) return;
            var r = w.UsarProyeccionEscafoides();
            if (r.ok)
            {
                Ctx.Audio.Toque();
                Ctx.Nova.Consecuencia("Escafoides", new[] { r.mensaje }, Tono.Exito, 2.5f);
                etapa = 2;
                monitor.Limpiar();
            }
            else Fallo(new List<(string, string)> { (r.codigo, r.mensaje) }, "Esa proyección no sirve");
            Pintar();
        }

        // Un control del mini arco: el armado cambia solo en la etapa 3 y no durante el disparo, así la imagen y la tarjeta
        // corresponden a lo que se disparó
        private void CambiarConfig() => Cambiar(() => w.MiniArcoVertical = !w.MiniArcoVertical);
        private void CambiarLado() => Cambiar(() => w.CirujanoLadoDetector = !w.CirujanoLadoDetector);
        private void CambiarPinza() => Cambiar(() => { idxPinza = (idxPinza + 1) % caso.forcepsOptionsCm.Length; w.PinzaCm = caso.forcepsOptionsCm[idxPinza]; });
        private void CambiarGuante() => Cambiar(() => w.GuantePlomado = !w.GuantePlomado);

        private void Cambiar(Action cambio)
        {
            if (pausa || animando || etapa != 2) return;
            cambio();
            imagenMini = false;
            Ctx.Audio.Toque();
            Pintar();
        }

        private void DispararMiniArco()
        {
            if (pausa || animando || etapa != 2) return;
            Cobrar(w.DosisManoRelativa);
            var err = w.DispararMiniArco();
            // R4: primero el haz sobre el armado, que tiñe la mano del cirujano si la tarjeta va a decir que la alcanzó, y la
            // imagen; después la tarjeta
            animando = true;
            vistaMini.Disparar(err.Exists(x => x.codigo == MunecaMiniArco.ManoEnElHaz), () =>
            {
                animando = false;
                imagenMini = true;
                Pintar();
                PintarMini();
                if (Fallo(err, "Control final inseguro")) return;
                Ctx.Audio.Acierto();
                Ctx.Nova.Consecuencia("Control final limpio", new[] { "Placa revisada en sus proyecciones, escafoides completo y manos fuera del haz." }, Tono.Exito, 2.5f);
                Ctx.ResolverCaso();
            });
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

        private void Pintar()
        {
            panelPlaca.SetActive(etapa == 0);
            panelEscafoides.SetActive(etapa == 1);
            panelMini.SetActive(etapa == 2);
            bool verArmado = etapa == 2 && !imagenMini;
            vistaMini.Raiz.SetActive(verArmado);
            monitor.gameObject.SetActive(!verArmado);
            if (verArmado && !animando) vistaMini.Pintar(w.MiniArcoVertical, w.CirujanoLadoDetector, w.PinzaCm, w.GuantePlomado);
            txtEtapa.text = etapa switch { 0 => "ETAPA 1 DE 3 · PLACA VOLAR", 1 => "ETAPA 2 DE 3 · ESCAFOIDES", _ => "ETAPA 3 DE 3 · MINI ARCO" };
            txtPregunta.text = !w.DorsalRespondida
                ? "Pregunta 1 de 2 del cirujano:\n¿algún tornillo protruye por dorsal?"
                : "Pregunta 2 de 2 del cirujano:\n¿algún tornillo entra en la radiocubital distal?";
            // En el teléfono los botones van de dos en dos: «(tocar para cambiar)» en su propia línea
            string tocar = Pantalla.Compacta ? "\n(tocar para cambiar)" : "  (tocar para cambiar)";
            Ui.EtiquetaDe(bConfig, "Mini arco: " + (w.MiniArcoVertical ? "VERTICAL" : "HORIZONTAL") + tocar);
            Ui.EtiquetaDe(bLado, "Cirujano: " + (w.CirujanoLadoDetector ? "LADO DEL DETECTOR" : "LADO DEL TUBO") + tocar);
            Ui.EtiquetaDe(bPinza, $"Pinza en uso: {w.PinzaCm} cm" + tocar);
            Ui.EtiquetaDe(bGuante, "Guante plomado: " + (w.GuantePlomado ? "PUESTO" : "SIN GUANTE") + tocar);
            string vista = w.UltimaVista == null ? "sin imagen" : MunecaMiniArco.Nombre(w.UltimaVista.Value);
            txtEstado.text = etapa == 0 ? $"Última imagen: {vista}" : etapa == 1 ? "Ajusta la muñeca y dispara" : "Revisa el armado y dispara";
        }

        private void PintarPlaca()
        {
            var v = w.UltimaVista.Value;
            bool dorsal = w.MuestraTornilloDorsal, druj = w.MuestraTornilloDruj;
            var td = MunecaMiniArco.PosTornilloDorsal; var tr = MunecaMiniArco.PosTornilloDruj;
            float incl = v switch { VistaMuneca.PaInclinada11 => 0f, VistaMuneca.LateralInclinada22 => 0.25f, VistaMuneca.TangencialDorsal => 0.5f, _ => -0.3f };
            MonitorComun.Renderizar(monitor, buffer, (x, y) =>
            {
                float val = 0.12f;
                // Radio distal ensanchado, con la placa volar (blanca) y cinco tornillos distales
                if (MonitorComun.Capsula(x, y, 0f, -1.1f, 0f, -0.1f, 0.32f - Mathf.Abs(incl) * 0.1f) < 0f) val = 0.58f;
                if (MonitorComun.Capsula(x, y, -0.35f, 0.05f, 0.35f, 0.05f + incl * 0.2f, 0.22f) < 0f) val = 0.6f;
                if (v == VistaMuneca.Oblicua45 && MonitorComun.Capsula(x, y, -0.55f, -1.1f, -0.55f, -0.15f, 0.14f) < 0f) val = 0.52f; // cúbito separado
                if (MonitorComun.Capsula(x, y, -0.06f, -0.9f, -0.06f, -0.15f, 0.06f) < 0f) val = 0.95f;
                for (int i = 0; i < 5; i++)
                {
                    float sx = -0.28f + i * 0.14f;
                    if (MonitorComun.Capsula(x, y, sx, -0.08f, sx + incl * 0.1f, 0.18f, 0.025f) < 0f) val = 0.97f;
                }
                if (dorsal && MonitorComun.Capsula(x, y, td.x - 0.08f, td.y - 0.25f, td.x, td.y, 0.03f) < 0f) val = 0.97f;
                if (druj && MonitorComun.Capsula(x, y, tr.x + 0.25f, tr.y + 0.02f, tr.x, tr.y, 0.03f) < 0f) val = 0.97f;
                return val;
            }, Vistas[(int)v].rotulo);
        }

        private void PintarEscafoides(bool alargado)
        {
            float largo = alargado ? 0.34f : 0.14f;
            MonitorComun.Renderizar(monitor, buffer, (x, y) =>
            {
                float val = 0.12f;
                if (MonitorComun.Capsula(x, y, -0.1f, -1.1f, -0.1f, -0.45f, 0.3f) < 0f) val = 0.56f;
                if (MonitorComun.Capsula(x, y, 0.05f, -0.15f - largo * 0.3f, 0.12f, -0.15f + largo, 0.12f) < 0f) val = 0.7f;
                if (MonitorComun.Capsula(x, y, -0.25f, 0.0f, -0.25f, 0.25f, 0.12f) < 0f) val = alargado ? Mathf.Max(val, 0.55f) : 0.75f;
                if (MonitorComun.Capsula(x, y, -0.3f, 0.45f, 0.3f, 0.45f, 0.14f) < 0f) val = 0.55f;
                return val;
            }, "ESCAFOIDES");
        }

        private void PintarMini()
        {
            bool dedos = w.DedosEnElHaz, guante = w.GuantePlomado;
            MonitorComun.Renderizar(monitor, buffer, (x, y) =>
            {
                float val = 0.12f;
                if (MonitorComun.Capsula(x, y, 0f, -1.1f, 0f, -0.1f, 0.3f) < 0f) val = 0.58f;
                if (MonitorComun.Capsula(x, y, -0.06f, -0.9f, -0.06f, -0.15f, 0.06f) < 0f) val = 0.95f;
                if (dedos)
                    for (int i = 0; i < 3; i++)
                        if (MonitorComun.Capsula(x, y, 0.95f, 0.35f + i * 0.16f, 0.35f, 0.25f + i * 0.14f, 0.055f) < 0f) val = guante ? 1f : 0.5f;
                if (guante && !dedos && MonitorComun.Capsula(x, y, 0.95f, 0.6f, 0.55f, 0.5f, 0.12f) < 0f) val = 1f;
                return guante ? Mathf.Min(1f, val * 0.7f + 0.05f) : val;
            }, "CONTROL FINAL");
        }

        // ── Pruebas automatizadas (PuenteDePruebas; solo editor y builds de desarrollo) ──

        public IEnumerator JugarCaso(PuenteDePruebas p)
        {
            DispararVista(VistaMuneca.TangencialDorsal);
            yield return p.Esperar();
            if (caso.eplProtrusion) yield return p.Toque(monitor, new Vector2(MunecaMiniArco.PosTornilloDorsal.x, MunecaMiniArco.PosTornilloDorsal.y));
            else ResponderPlaca(false);
            yield return p.Esperar();
            DispararVista(VistaMuneca.Oblicua45);
            yield return p.Esperar();
            if (caso.drujBreach) yield return p.Toque(monitor, new Vector2(MunecaMiniArco.PosTornilloDruj.x, MunecaMiniArco.PosTornilloDruj.y));
            else ResponderPlaca(false);
            yield return p.Esperar();
            yield return p.Perilla(pDesviacion, 20f);
            yield return p.Perilla(pExtension, 15f);
            DispararEscafoides();
            yield return p.Esperar();
            UsarEscafoides();
            yield return p.Esperar();
            if (!w.MiniArcoVertical) yield return p.Clic(bConfig);
            if (!w.CirujanoLadoDetector) yield return p.Clic(bLado);
            if (w.GuantePlomado) yield return p.Clic(bGuante);
            for (int i = 0; i < 4 && w.PinzaCm < MunecaMiniArco.PinzaMinimaCm; i++) yield return p.Clic(bPinza);
            DispararMiniArco();
            yield return p.Esperar();
        }
    }
}
