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
    /// <summary>
    /// M3 MG1 «Arquitecto del Haz» (m3_s1; docs/rediseno_minijuegos.md). Reglas en Logica/LogicaM2M3.
    ///
    /// 1. Bloques: arrastrar las piezas al camino del haz (sobra una).
    /// 2. II o FPD: tocar, entre dos imágenes del mismo clavo recto, la que viene de un intensificador.
    /// 3. LIH: cerrar el colimador sobre la fractura y medir el trazo tocando sus bordes en la imagen retenida.
    ///    Volver a pisar el pedal es posible, pero es el error que el juego enseña.
    ///
    /// Casos: banco del servidor ArcoC/server/config/simulatorCases/m3_s1.json.
    /// </summary>
    public class JuegoArquitectoDelHaz : JuegoBase, IJugableEnPruebas
    {
        [Serializable] private class Caso : CasoBase { public string receptor; }
        [Serializable] private class Lista { public Caso[] cases; }

        private const double DosisDisparoMsv = 0.0001d;
        private Vector2 BordeA = new Vector2(-0.06f, 0.05f), BordeB = new Vector2(0.10f, 0.05f); // los ubica UbicarTrazo

        private Caso[] casos;
        private Caso caso;
        private ArquitectoDelHaz arq;
        private int etapa; // 0 bloques, 1 receptor, 2 LIH

        private MonitorFluoroscopico monitor;
        private GameObject diagrama, panelBloques, panelReceptor, panelLih, bandeja;
        private RectTransform capaArrastre;
        private readonly List<ZonaDeSoltar> posiciones = new List<ZonaDeSoltar>();
        private readonly List<PiezaArrastrable> piezas = new List<PiezaArrastrable>();
        private Perilla pColimacion;
        private TMP_Text txtInfo;
        private bool pausa = true;
        private bool medidoA, medidoB; // bordes del trazo ya tocados, en cualquier orden
        private int toquesMedicion => (medidoA ? 1 : 0) + (medidoB ? 1 : 0);
        private bool silencio;
        private readonly float[] buffer = new float[MonitorFluoroscopico.Resolucion * MonitorFluoroscopico.Resolucion];

        public override string Titulo => "Arquitecto del Haz";
        public override string Mision =>
            "Conoce el equipo antes de usarlo.\n\n" +
            "1. Arma el camino del haz con las piezas del arco.\n" +
            "2. Reconoce qué tipo de receptor produjo cada imagen.\n" +
            "3. Prepara el siguiente disparo sobre la última imagen retenida: colima y mide la fractura.";

        public override int CargarCasos(string json)
        {
            var todos = JsonUtility.FromJson<Lista>(json)?.cases ?? Array.Empty<Caso>();
            var validos = new List<Caso>();
            foreach (var c in todos) if (c != null && (c.receptor == "II" || c.receptor == "FPD")) validos.Add(c);
            casos = validos.ToArray();
            return Mathf.Min(casos.Length, 3);
        }

        // El contexto no incluye la descripción de la imagen del receptor: esa es la respuesta de la etapa 2
        public override (string titulo, string contexto) DescribirCaso(int i) => (casos[i].title, casos[i].context);

        // ── Pantalla ─────────────────────────────────────────────────────────

        public override void Construir(RectTransform area)
        {
            capaArrastre = Ui.Rect("CapaArrastre", area, Vector2.zero, Vector2.one);
            monitor = MonitorFluoroscopico.Crear(area, new Vector2(0.02f, 0.12f), new Vector2(0.54f, 0.98f));
            monitor.AlTocar += TocarMonitor;
            txtInfo = Ui.Texto("Info", area, "", Pantalla.Letra(16, 24), Ui.Claro, TextAlignmentOptions.MidlineLeft,
                new Vector2(0.02f, 0.02f), new Vector2(0.54f, 0.10f), negrita: true);

            // Diagrama del arco: cuatro posiciones a lo largo del haz, de abajo arriba
            diagrama = Ui.Caja("Diagrama", area, new Color(0.04f, 0.12f, 0.16f, 1f), new Vector2(0.02f, 0.12f), new Vector2(0.54f, 0.98f)).gameObject;
            Ui.Caja("Haz", diagrama.transform, new Color(Ui.Cian.r, Ui.Cian.g, Ui.Cian.b, 0.12f), new Vector2(0.42f, 0.06f), new Vector2(0.58f, 0.94f));
            Ui.Texto("HazT", diagrama.transform, "HAZ", Pantalla.Letra(15, 20), Ui.Cian, TextAlignmentOptions.Center, new Vector2(0.60f, 0.45f), new Vector2(0.75f, 0.55f), negrita: true);
            for (int i = 0; i < ArquitectoDelHaz.CaminoDelHaz.Length; i++)
            {
                float y0 = 0.06f + i * 0.22f;
                posiciones.Add(ZonaDeSoltar.Crear(diagrama.transform, "pos" + i, $"POSICIÓN {i + 1}", new Color(1f, 1f, 1f, 0.05f),
                    new Vector2(0.20f, y0), new Vector2(0.80f, y0 + 0.18f)));
            }

            var der = Ui.Caja("Controles", area, Ui.Panel, new Vector2(0.56f, Pantalla.Compacta ? 0.02f : 0.30f), new Vector2(0.98f, 0.98f)).transform;
            if (Pantalla.Compacta)
            {
                ConstruirCompacto(der);
                capaArrastre.SetAsLastSibling();
                return;
            }

            panelBloques = Ui.Rect("Bloques", der, Vector2.zero, Vector2.one).gameObject;
            Ui.Texto("TB", panelBloques.transform, TituloBloques, 16, Ui.Cian, TextAlignmentOptions.TopLeft, new Vector2(0.03f, 0.90f), new Vector2(0.97f, 0.98f), negrita: true);
            bandeja = Ui.Rect("Bandeja", panelBloques.transform, new Vector2(0f, 0.22f), new Vector2(1f, 0.88f)).gameObject;
            for (int i = 0; i < Bloques.Length; i++)
            {
                float x0 = i % 2 == 0 ? 0.03f : 0.51f, y1 = 0.97f - (i / 2) * 0.32f;
                var p = PiezaArrastrable.Crear(bandeja.transform, capaArrastre, posiciones, Bloques[i].id, Bloques[i].rot,
                    new Vector2(x0, y1 - 0.26f), new Vector2(x0 + 0.46f, y1));
                p.FijarBandeja(bandeja.transform);
                p.AlSoltar += (_, __) => Ctx.Audio.Toque();
                piezas.Add(p);
            }
            Ui.BotonAnclado("ListoB", panelBloques.transform, "LISTO", Ui.Accion, EvaluarBloques, new Vector2(0.03f, 0.04f), new Vector2(0.97f, 0.18f), Vector2.zero, Vector2.zero, 18);

            panelReceptor = Ui.Rect("Receptor", der, Vector2.zero, Vector2.one).gameObject;
            Ui.Texto("TR", panelReceptor.transform, TituloReceptor, 16, Ui.Cian, TextAlignmentOptions.TopLeft, new Vector2(0.03f, 0.88f), new Vector2(0.97f, 0.98f), negrita: true);
            Ui.Texto("AR", panelReceptor.transform, AyudaReceptor, 16, Ui.Claro, TextAlignmentOptions.TopLeft, new Vector2(0.03f, 0.55f), new Vector2(0.97f, 0.86f));

            panelLih = Ui.Rect("Lih", der, Vector2.zero, Vector2.one).gameObject;
            Ui.Texto("TL", panelLih.transform, TituloLih, 16, Ui.Cian, TextAlignmentOptions.TopLeft, new Vector2(0.03f, 0.90f), new Vector2(0.97f, 0.98f), negrita: true);
            pColimacion = Perilla.Crear(panelLih.transform, "Colimador (iris)", 0.3f, 1.0f, 1.0f, 0.05f, v => $"{v * 100f:0} %", new Vector2(0.03f, 0.64f), new Vector2(0.97f, 0.88f));
            pColimacion.AlCambiar += Colimar;
            Ui.Texto("AL", panelLih.transform, AyudaLih, 15, Ui.TextoTenue, TextAlignmentOptions.MidlineLeft, new Vector2(0.03f, 0.52f), new Vector2(0.97f, 0.62f));
            Ui.BotonAnclado("Pedal", panelLih.transform, "PISAR EL PEDAL DE NUEVO", Ui.Boton, PisarPedal, new Vector2(0.03f, 0.22f), new Vector2(0.97f, 0.36f), Vector2.zero, Vector2.zero, 15);
            Ui.BotonAnclado("ListoL", panelLih.transform, "PLANIFICACIÓN LISTA", Ui.Boton, EvaluarLih, new Vector2(0.03f, 0.04f), new Vector2(0.97f, 0.18f), Vector2.zero, Vector2.zero, 16);

            capaArrastre.SetAsLastSibling();
        }

        private static readonly (string id, string rot)[] Bloques =
            { ("receptor", "Receptor de imagen"), ("monitor", "Monitor"), ("tubo", "Tubo de rayos X"), ("paciente", "Paciente"), ("colimador", "Colimador") };
        private const string TituloBloques = "1. EL CAMINO DEL HAZ (de abajo arriba)";
        private const string TituloReceptor = "2. ¿QUÉ IMAGEN VIENE DE UN INTENSIFICADOR (II)?";
        private const string AyudaReceptor = "En el monitor está el mismo clavo recto visto con dos equipos distintos. Toca la imagen del intensificador.";
        private const string TituloLih = "3. SOBRE LA ÚLTIMA IMAGEN RETENIDA";
        private const string AyudaLih = "Para medir el trazo, toca sus dos bordes en la imagen.";

        private void Colimar(float v)
        {
            if (silencio || arq == null) return;
            arq.ColimacionLih = v;
            monitor.MarcoColimacion(v);
        }

        /// <summary>
        /// Teléfono (Kit/Pantalla.cs): la columna derecha ocupa todo el alto y cada etapa muestra solo lo suyo, en renglones
        /// de alto fijo, con piezas, perilla y botones de 44 px o más.
        /// </summary>
        private void ConstruirCompacto(Transform der)
        {
            const float T = Pantalla.Tactil;
            panelBloques = Ui.Rect("Bloques", der, Vector2.zero, Vector2.one).gameObject;
            var pb = panelBloques.transform;
            Pantalla.Texto("TB", pb, TituloBloques, 24, Ui.Cian, TextAlignmentOptions.TopLeft, 0.03f, 0.97f, 12f, 36f, negrita: true);
            bandeja = Ui.Rect("Bandeja", pb, Vector2.zero, Vector2.one).gameObject;
            for (int i = 0; i < Bloques.Length; i++)
            {
                // Tres renglones de dos: terminan a 444 del borde, y «Listo» empieza a 578 aun con el iframe en la página
                float x0 = i % 2 == 0 ? 0.03f : 0.51f;
                var p = PiezaArrastrable.Crear(bandeja.transform, capaArrastre, posiciones, Bloques[i].id, Bloques[i].rot,
                    x0, x0 + 0.46f, 60f + (i / 2) * (T + 12f), T);
                p.FijarBandeja(bandeja.transform);
                p.AlSoltar += (_, __) => Ctx.Audio.Toque();
                piezas.Add(p);
            }
            Pantalla.BotonAbajo("ListoB", pb, "LISTO", Ui.Accion, EvaluarBloques, 0.03f, 0.97f);

            panelReceptor = Ui.Rect("Receptor", der, Vector2.zero, Vector2.one).gameObject;
            var pr = panelReceptor.transform;
            Pantalla.Texto("TR", pr, TituloReceptor, 24, Ui.Cian, TextAlignmentOptions.TopLeft, 0.03f, 0.97f, 12f, 36f, negrita: true);
            Pantalla.Texto("AR", pr, AyudaReceptor, 22, Ui.Claro, TextAlignmentOptions.TopLeft, 0.03f, 0.97f, 52f, 110f);

            panelLih = Ui.Rect("Lih", der, Vector2.zero, Vector2.one).gameObject;
            var pl = panelLih.transform;
            Pantalla.Texto("TL", pl, TituloLih, 24, Ui.Cian, TextAlignmentOptions.TopLeft, 0.03f, 0.97f, 12f, 36f, negrita: true);
            pColimacion = Perilla.CrearCompacta(pl, "Colimador (iris)", 0.3f, 1.0f, 1.0f, 0.05f, v => $"{v * 100f:0} %", 0.03f, 0.97f, 52f, 180f);
            pColimacion.AlCambiar += Colimar;
            Pantalla.Texto("AL", pl, AyudaLih, 22, Ui.TextoTenue, TextAlignmentOptions.TopLeft, 0.03f, 0.97f, 244f, 60f);
            Pantalla.BotonAbajo("Pedal", pl, "PISAR EL PEDAL DE NUEVO", Ui.Boton, PisarPedal, 0.03f, 0.97f, 24f + T);
            Pantalla.BotonAbajo("ListoL", pl, "PLANIFICACIÓN LISTA", Ui.Boton, EvaluarLih, 0.03f, 0.97f);
        }

        public override void EmpezarCaso(int indice)
        {
            caso = casos[indice];
            UbicarTrazo(caso.id);
            arq = new ArquitectoDelHaz(caso.receptor);
            Sesion.IniciarCaso(caso.id, caso.title, ArquitectoDelHaz.Referencia());
            etapa = 0;
            medidoA = medidoB = false;
            foreach (var p in piezas) p.VolverABandeja(bandeja.transform);
            silencio = true;
            pColimacion.Fijar(1f);
            silencio = false;
            pColimacion.OcultarMeta();
            monitor.MarcoColimacion(1f);
            Pintar();
        }

        public override void Pausar(bool p)
        {
            pausa = p;
            foreach (var x in piezas) x.Habilitada = !p;
        }

        // ── Tutor y cierre ───────────────────────────────────────────────────

        public override string TextoTutor() => etapa switch
        {
            0 => $"{caso.title}.\nDe abajo arriba: tubo de rayos X (1), colimador (2), paciente (3) y receptor de imagen (4). El monitor no está en el camino del haz.",
            1 => $"El intensificador tiene campo circular y deforma la periferia: el clavo recto se curva hacia los bordes. En este caso es la imagen de la {(arq.IntensificadorALaIzquierda ? "izquierda" : "derecha")}.",
            _ => "Cierra el colimador al 60 % o menos (la franja verde), toca los dos bordes del trazo y confirma. No hace falta pisar el pedal: la LIH sirve.",
        };

        public override void AlActivarTutor()
        {
            if (etapa == 2) pColimacion.MostrarMeta(0.3f, (float)ArquitectoDelHaz.ColimacionMaxima);
        }

        public override string ConceptoDe(string codigo) => codigo switch
        {
            ArquitectoDelHaz.ComponenteIncorrecto => "El haz sale del tubo, pasa por el colimador, atraviesa al paciente y llega al receptor.",
            ArquitectoDelHaz.ReceptorIncorrecto => "II frente a FPD: el intensificador tiene campo circular con distorsión en corsé; el panel plano es cuadrado y recto.",
            ArquitectoDelHaz.DisparoSinColimar => "Colimar sobre la LIH antes del siguiente disparo reduce la dispersión y mejora el contraste.",
            ArquitectoDelHaz.FluoroInnecesaria => "LIH (última imagen retenida): se planifica y se mide sobre la imagen congelada, sin volver a pisar el pedal.",
            _ => codigo,
        };

        // ── Mecánica ─────────────────────────────────────────────────────────

        private void EvaluarBloques()
        {
            if (pausa || etapa != 0) return;
            var mapa = new Dictionary<string, string>();
            foreach (var p in piezas) if (p.ZonaActual != null) mapa[p.ZonaActual] = p.Id;
            var err = arq.EvaluarBloques(mapa);
            if (Fallo(err, "El haz no sigue ese camino")) return;
            Ctx.Audio.Toque();
            Ctx.Nova.Consecuencia("Camino del haz", new[] { "Tubo, colimador, paciente y receptor: el monitor solo muestra la imagen." }, Tono.Exito, 2.5f);
            etapa = 1;
            PintarReceptores();
            Pintar();
        }

        private void TocarMonitor(Vector2 p)
        {
            if (pausa) return;
            if (etapa == 1)
            {
                var r = arq.ElegirIntensificador(p.x < 0f);
                if (!r.ok) { Fallo(new List<(string, string)> { (r.codigo, r.mensaje) }, "Ese no es el intensificador"); return; }
                Ctx.Audio.Toque();
                Ctx.Nova.Consecuencia("Receptor", new[] { r.mensaje }, Tono.Exito, 3f);
                etapa = 2;
                Ctx.Disparo();
                Sesion.SumarDosis(DosisDisparoMsv, 0.4d);
                PintarLih();
                Pintar();
                return;
            }
            if (etapa == 2 && toquesMedicion < 2)
            {
                // El toque mide el borde más cercano si cae a menos de 3/8 del ancho del trazo: tocar el centro
                // del hueco o dos veces el mismo borde no completa la medición
                float dA = Vector2.Distance(p, BordeA), dB = Vector2.Distance(p, BordeB);
                bool esA = dA <= dB;
                if ((esA ? dA : dB) > (BordeB.x - BordeA.x) * 0.375f)
                {
                    Ctx.Nova.Consecuencia("Medición", new[] { "Toca justo en un borde del trazo de fractura." }, Tono.Info, 3f);
                    return;
                }
                if (esA ? medidoA : medidoB)
                {
                    Ctx.Nova.Consecuencia("Medición", new[] { "Ese borde ya está marcado: falta el del otro fragmento." }, Tono.Info, 3f);
                    return;
                }
                if (esA) medidoA = true; else medidoB = true;
                Ctx.Audio.Toque();
                PintarLih();
                Pintar();
            }
        }

        private void PisarPedal()
        {
            if (pausa || etapa != 2) return;
            arq.PedalPisadoEnLih = true;
            Ctx.Disparo();
            Sesion.SumarDosis(DosisDisparoMsv, 0.4d);
            Ctx.Audio.Toque();
            PintarLih();
        }

        private void EvaluarLih()
        {
            if (pausa || etapa != 2) return;
            var err = arq.EvaluarLih(toquesMedicion >= 2);
            arq.PedalPisadoEnLih = false;
            if (Fallo(err, "La planificación no está lista")) return;
            Ctx.Audio.Acierto();
            Ctx.Nova.Consecuencia("Planificación sobre la LIH", new[] { $"Colimado al {arq.ColimacionLih * 100:0} % y trazo medido sin un disparo de más." }, Tono.Exito, 2.5f);
            Ctx.ResolverCaso();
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

        private void PintarReceptores()
        {
            bool iiIzq = arq.IntensificadorALaIzquierda;
            MonitorComun.Renderizar(monitor, buffer, (x, y) =>
            {
                bool izq = x < 0f;
                if (Mathf.Abs(x) < 0.03f) return 0.02f; // separador entre las dos imágenes
                float cx = izq ? -0.5f : 0.5f, lx = x - cx;
                bool esIi = izq == iiIzq;
                if (esIi && lx * lx + y * y > 0.42f * 0.42f) return 0.02f;            // campo circular
                if (!esIi && (Mathf.Abs(lx) > 0.4f || Mathf.Abs(y) > 0.4f)) return 0.02f; // campo cuadrado
                // Distorsión en corsé del II: la periferia se magnifica más que el centro, así que dos clavos
                // rectos y paralelos se curvan hacia afuera en los extremos. En el FPD siguen rectos.
                float u = esIi ? lx / (1f + 2.2f * (lx * lx + y * y)) : lx;
                float v = 0.18f + (esIi ? 0.25f * (lx * lx + y * y) : 0f);                // bordes más brillantes en el II
                if (Mathf.Abs(Mathf.Abs(u) - (esIi ? 0.15f : 0.22f)) < (esIi ? 0.022f : 0.03f)) v = 0.9f; // dos clavos rectos
                return v;
            }, "DOS EQUIPOS");
        }

        /// <summary>
        /// El trazo de la fractura de la etapa 3 cambia de sitio y de ancho con el caso (pilar 6): con un trazo fijo,
        /// desde el segundo caso se podía tocar de memoria. Queda dentro del campo más cerrado (±0,3): centro a
        /// ±0,10, medio trazo de 0,09 a 0,13 y el anillo de la medición (0,05).
        /// </summary>
        private void UbicarTrazo(string id)
        {
            // FNV-1a + mezcla final: los id solo difieren en el último carácter y un hash lineal
            // dejaba la misma altura y el mismo ancho en los seis casos
            uint h = 2166136261;
            unchecked
            {
                foreach (char c in id ?? "") h = (h ^ c) * 16777619;
                h ^= h >> 16; h *= 0x7feb352d; h ^= h >> 15; h *= 0x846ca68b; h ^= h >> 16;
            }
            float cx = -0.10f + (h % 5) * 0.05f;
            float cy = -0.12f + (h / 5 % 5) * 0.06f;
            float medio = 0.09f + (h / 25 % 3) * 0.02f;
            BordeA = new Vector2(cx - medio, cy);
            BordeB = new Vector2(cx + medio, cy);
        }

        private void PintarLih()
        {
            bool a = medidoA, b = medidoB;
            MonitorComun.Renderizar(monitor, buffer, (x, y) =>
            {
                var q = new Vector2(x, y);
                float v = 0.14f;
                // Dos fragmentos con un trazo oblicuo entre ellos: el hueco se ve y sus bordes son los de la medición.
                // (Con extremos redondeados de radio 0,13 los fragmentos se tapaban el hueco: solo quedaba una muesca.)
                float dy = y - BordeA.y;
                if (Mathf.Abs(dy) < 0.13f && (x <= BordeA.x + dy * 0.35f || x >= BordeB.x + dy * 0.35f)) v = 0.66f;
                if (a && Mathf.Abs(Vector2.Distance(q, BordeA) - 0.05f) < 0.008f) v = 1f;
                if (b && Mathf.Abs(Vector2.Distance(q, BordeB) - 0.05f) < 0.008f) v = 1f;
                if (a && b && Mathf.Abs(y - BordeA.y) < 0.006f && x > BordeA.x && x < BordeB.x) v = 1f;
                return v;
            }, "LIH · ÚLTIMA IMAGEN RETENIDA");
            monitor.MarcoColimacion((float)arq.ColimacionLih);
        }

        private void Pintar()
        {
            diagrama.SetActive(etapa == 0);
            monitor.gameObject.SetActive(etapa != 0);
            panelBloques.SetActive(etapa == 0);
            panelReceptor.SetActive(etapa == 1);
            panelLih.SetActive(etapa == 2);
            txtInfo.text = etapa switch
            {
                0 => "Etapa 1 de 3: arrastra las piezas al camino del haz",
                1 => "Etapa 2 de 3: toca una de las dos imágenes",
                _ => toquesMedicion >= 2 ? "Etapa 3 de 3: trazo medido" : $"Etapa 3 de 3: medición del trazo ({toquesMedicion} de 2 bordes)",
            };
        }

        // ── Pruebas automatizadas (PuenteDePruebas; solo editor y builds de desarrollo) ──

        public IEnumerator JugarCaso(PuenteDePruebas p)
        {
            for (int i = 0; i < ArquitectoDelHaz.CaminoDelHaz.Length; i++)
                yield return p.Soltar(piezas, ArquitectoDelHaz.CaminoDelHaz[i], posiciones, "pos" + i);
            EvaluarBloques();
            yield return p.Esperar();
            yield return p.Toque(monitor, new Vector2(arq.IntensificadorALaIzquierda ? -0.5f : 0.5f, 0f));
            yield return p.Perilla(pColimacion, 0.5f);
            yield return p.Toque(monitor, BordeA);
            yield return p.Toque(monitor, BordeB);
            EvaluarLih();
            yield return p.Esperar();
        }
    }
}
