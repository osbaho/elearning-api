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
    /// M4 MG3 «Mortaja y Barrido 3D» (m4_s3; docs/rediseno_minijuegos.md). Reglas en Logica/LogicaM4.
    ///
    /// 1. Mortaja: se rota el tobillo con una perilla sin número y se dispara hasta ver el espacio claro abierto.
    /// 2. Despeje: se arrastran los obstáculos fuera del radio de giro antes del barrido 3D.
    /// 3. Cortes MPR: se recorren los seis cortes; el tornillo que cruza la línea articular se toca. Hay tornillos
    ///    subcondrales en todos los cortes, así que tocar cualquiera no sirve, y el corte cambia con el caso.
    ///
    /// Casos: banco del servidor ArcoC/server/config/simulatorCases/m4_s3.json.
    /// </summary>
    public class JuegoMortajaBarrido3D : JuegoBase, IJugableEnPruebas
    {
        [Serializable] private class Caso : CasoBase { public string mprFinding; public string invadedJoint; }
        [Serializable] private class Lista { public Caso[] cases; }

        private const double DosisDisparoMsv = 0.0001d, DosisBarridoMsv = 0.0002d;
        private const string FueraDelRadio = "fuera_radio";
        private static readonly Vector2 PuntaIntraarticular = new Vector2(0.05f, -0.03f);

        private Caso[] casos;
        private Caso caso;
        private MortajaBarrido3D mortaja;
        private int etapa; // 0 mortaja, 1 despeje, 2 MPR

        private MonitorFluoroscopico monitor;
        private GameObject panelDespeje, panelMortaja, panelMpr, sala;
        private RectTransform capaArrastre;
        private readonly List<ZonaDeSoltar> zonas = new List<ZonaDeSoltar>();
        private readonly List<PiezaArrastrable> obstaculos = new List<PiezaArrastrable>();
        private Transform radioDeGiro;
        private Perilla pRotacion, pCortes;
        private TMP_Text txtEstado;
        private bool pausa = true;
        private int? rotacionDisparada;
        private bool silencio;
        private readonly float[] buffer = new float[MonitorFluoroscopico.Resolucion * MonitorFluoroscopico.Resolucion];

        public override string Titulo => "Mortaja y Barrido 3D";
        public override string Mision =>
            "Fractura de tobillo con control 3D.\n\n" +
            "1. Consigue una proyección de mortaja verdadera.\n" +
            "2. Prepara la sala para el barrido 3D.\n" +
            "3. Revisa los cortes MPR y señala cualquier tornillo que entre en una articulación.";

        public override int CargarCasos(string json)
        {
            var todos = JsonUtility.FromJson<Lista>(json)?.cases ?? Array.Empty<Caso>();
            var validos = new List<Caso>();
            foreach (var c in todos) if (c != null && !string.IsNullOrEmpty(c.invadedJoint)) validos.Add(c);
            casos = validos.ToArray();
            return Mathf.Min(casos.Length, 3);
        }

        public override (string titulo, string contexto) DescribirCaso(int i) => (casos[i].title, casos[i].context);

        // ── Pantalla ─────────────────────────────────────────────────────────

        public override void Construir(RectTransform area)
        {
            // Teléfono (Kit/Pantalla.cs): la columna derecha ocupa todo el alto y cada etapa muestra solo lo suyo, con
            // perillas compactas y botones de 44 px o más. Los obstáculos del plano miden 120 de alto.
            bool c = Pantalla.Compacta;
            const float T = Pantalla.Tactil;
            capaArrastre = Ui.Rect("CapaArrastre", area, Vector2.zero, Vector2.one);
            monitor = MonitorFluoroscopico.Crear(area, new Vector2(0.02f, 0.12f), new Vector2(0.54f, 0.98f));
            monitor.AlTocar += TocarMonitor;
            txtEstado = Ui.Texto("Estado", area, "", Pantalla.Letra(16, 24), Ui.Claro, TextAlignmentOptions.MidlineLeft,
                new Vector2(0.02f, 0.02f), new Vector2(0.54f, 0.10f), negrita: true);

            // Plano del arco para el barrido: el radio de giro es la bandeja de los obstáculos
            sala = Ui.Caja("PlanoBarrido", area, new Color(0.04f, 0.12f, 0.16f, 1f), new Vector2(0.02f, 0.12f), new Vector2(0.54f, 0.98f)).gameObject;
            var radio = Ui.Caja("RadioDeGiro", sala.transform, new Color(Ui.Ambar.r, Ui.Ambar.g, Ui.Ambar.b, 0.12f), new Vector2(0.08f, 0.30f), new Vector2(0.62f, 0.92f));
            Ui.Texto("RadioT", radio.transform, "RADIO DE GIRO DEL ARCO", Pantalla.Letra(15, 20), Ui.Ambar, TextAlignmentOptions.Top, Vector2.zero, Vector2.one, new Vector2(4f, 4f), new Vector2(-4f, -6f), negrita: true);
            Ui.Caja("Pierna", radio.transform, new Color(0.55f, 0.66f, 0.70f, 0.6f), new Vector2(0.42f, 0.05f), new Vector2(0.58f, 0.80f));
            radioDeGiro = radio.transform;
            zonas.Add(ZonaDeSoltar.Crear(sala.transform, FueraDelRadio, "FUERA DEL RADIO DE GIRO", new Color(1f, 1f, 1f, 0.05f), new Vector2(0.66f, 0.30f), new Vector2(0.97f, 0.92f)));
            var nombres = new[] { "Cable del pedal", "Soporte de pierna", "Mesa de Mayo" };
            for (int i = 0; i < nombres.Length; i++)
            {
                PiezaArrastrable p;
                float x0 = i % 2 == 0 ? 0.04f : 0.60f, x1 = i % 2 == 0 ? 0.40f : 0.96f;
                if (c)
                {
                    // Debajo del rótulo: los dos de la izquierda, uno sobre otro, y el de la derecha, a media altura.
                    // Terminan a 296 del borde del radio, que mide unas 394 aun con el iframe en la página
                    p = PiezaArrastrable.Crear(radioDeGiro, capaArrastre, zonas, "obst_" + i, nombres[i], x0, x1, 44f + i * (T + 12f) / 2f, T);
                }
                else
                {
                    float y1 = 0.70f - i * 0.22f;
                    p = PiezaArrastrable.Crear(radioDeGiro, capaArrastre, zonas, "obst_" + i, nombres[i],
                        new Vector2(x0, y1 - 0.12f), new Vector2(x1, y1));
                }
                p.FijarBandeja(radioDeGiro);
                p.AlSoltar += (_, __) => { Ctx.Audio.Toque(); Pintar(); };
                obstaculos.Add(p);
            }

            var der = Ui.Caja("Controles", area, Ui.Panel, new Vector2(0.56f, c ? 0.02f : 0.30f), new Vector2(0.98f, 0.98f)).transform;
            panelMortaja = Ui.Rect("Mortaja", der, Vector2.zero, Vector2.one).gameObject;
            var pm = panelMortaja.transform;
            panelDespeje = Ui.Rect("Despeje", der, Vector2.zero, Vector2.one).gameObject;
            var pd = panelDespeje.transform;
            panelMpr = Ui.Rect("Mpr", der, Vector2.zero, Vector2.one).gameObject;
            var pr = panelMpr.transform;
            const string ayudaDespeje = "El arco gira 190° alrededor de la pierna. Arrastra en el plano lo que haga falta y ejecuta el barrido.";
            const string ayudaMpr = "Si un tornillo cruza una línea articular, tócalo en la imagen.";
            System.Func<float, string> formatoCorte = v => $"Corte {v:0}/{MortajaBarrido3D.Cortes}";
            if (c)
            {
                pRotacion = Perilla.CrearCompacta(pm, "1. Rotación interna del tobillo", 0f, 30f, 0f, 3f, _ => "ajustar en la imagen", 0.03f, 0.97f, 12f, 180f);
                Pantalla.BotonAbajo("Disp", pm, "DISPARAR", Ui.Accion, DispararMortaja, 0.03f, 0.49f);
                Pantalla.BotonAbajo("Usar", pm, "USAR ESTA PROYECCIÓN", Ui.Boton, UsarMortaja, 0.51f, 0.97f);

                Pantalla.Texto("TDesp", pd, "2. ANTES DEL BARRIDO 3D", 24, Ui.Cian, TextAlignmentOptions.TopLeft, 0.03f, 0.97f, 12f, 36f, negrita: true);
                Pantalla.Texto("ADesp", pd, ayudaDespeje, 22, Ui.Claro, TextAlignmentOptions.TopLeft, 0.03f, 0.97f, 52f, 110f);
                Pantalla.BotonAbajo("Barrido", pd, "EJECUTAR BARRIDO 3D", Ui.Accion, EjecutarBarrido, 0.03f, 0.97f);

                pCortes = Perilla.CrearCompacta(pr, "3. Cortes MPR", 1f, MortajaBarrido3D.Cortes, 1f, 1f, formatoCorte, 0.03f, 0.97f, 12f, 180f);
                Pantalla.Texto("AMpr", pr, ayudaMpr, 22, Ui.TextoTenue, TextAlignmentOptions.TopLeft, 0.03f, 0.97f, 204f, 60f);
                Pantalla.BotonAbajo("Nada", pr, "NADA QUE SEÑALAR EN LOS CORTES", Ui.Boton, () => Cerrar(false, false), 0.03f, 0.97f);
            }
            else
            {
                pRotacion = Perilla.Crear(pm, "1. Rotación interna del tobillo", 0f, 30f, 0f, 3f, _ => "ajustar en la imagen",
                    new Vector2(0.03f, 0.70f), new Vector2(0.97f, 0.96f));
                Ui.BotonAnclado("Disp", pm, "DISPARAR", Ui.Accion, DispararMortaja, new Vector2(0.03f, 0.52f), new Vector2(0.49f, 0.66f), Vector2.zero, Vector2.zero, 16);
                Ui.BotonAnclado("Usar", pm, "USAR ESTA PROYECCIÓN", Ui.Boton, UsarMortaja, new Vector2(0.51f, 0.52f), new Vector2(0.97f, 0.66f), Vector2.zero, Vector2.zero, 15);

                Ui.Texto("TDesp", pd, "2. ANTES DEL BARRIDO 3D", 16, Ui.Cian, TextAlignmentOptions.TopLeft, new Vector2(0.03f, 0.88f), new Vector2(0.97f, 0.97f), negrita: true);
                Ui.Texto("ADesp", pd, ayudaDespeje, 16, Ui.Claro, TextAlignmentOptions.TopLeft, new Vector2(0.03f, 0.62f), new Vector2(0.97f, 0.86f));
                Ui.BotonAnclado("Barrido", pd, "EJECUTAR BARRIDO 3D", Ui.Accion, EjecutarBarrido, new Vector2(0.03f, 0.44f), new Vector2(0.97f, 0.58f), Vector2.zero, Vector2.zero, 17);

                pCortes = Perilla.Crear(pr, "3. Cortes MPR", 1f, MortajaBarrido3D.Cortes, 1f, 1f, formatoCorte,
                    new Vector2(0.03f, 0.70f), new Vector2(0.97f, 0.96f));
                Ui.Texto("AMpr", pr, ayudaMpr, 15, Ui.TextoTenue, TextAlignmentOptions.MidlineLeft, new Vector2(0.03f, 0.56f), new Vector2(0.97f, 0.68f));
                Ui.BotonAnclado("Nada", pr, "NADA QUE SEÑALAR EN LOS CORTES", Ui.Boton, () => Cerrar(false, false), new Vector2(0.03f, 0.40f), new Vector2(0.97f, 0.54f), Vector2.zero, Vector2.zero, 15);
            }
            pCortes.AlCambiar += v => { if (silencio || mortaja == null) return; mortaja.VerCorte(Mathf.RoundToInt(v)); PintarMpr(); Pintar(); };

            capaArrastre.SetAsLastSibling();
        }

        public override void EmpezarCaso(int indice)
        {
            caso = casos[indice];
            mortaja = new MortajaBarrido3D(caso.invadedJoint, MortajaBarrido3D.CorteDelCaso(caso.id));
            Sesion.IniciarCaso(caso.id, caso.title, MortajaBarrido3D.Referencia());
            etapa = 0;
            rotacionDisparada = null;
            silencio = true;
            pRotacion.Fijar(0f);
            pCortes.Fijar(1f);
            silencio = false;
            pRotacion.OcultarMeta();
            foreach (var o in obstaculos)
            {
                o.VolverABandeja(radioDeGiro);
                o.GetComponent<Image>().color = Ui.Boton;
            }
            monitor.Limpiar();
            Pintar();
        }

        public override void Pausar(bool p)
        {
            pausa = p;
            foreach (var o in obstaculos) o.Habilitada = !p;
        }

        // ── Tutor y cierre ───────────────────────────────────────────────────

        public override string TextoTutor() =>
            $"{caso.title}.\n1. Rotación interna de 15 a 20° (la franja verde): el espacio claro tibioperoneo se abre.\n" +
            "2. Los tres obstáculos están dentro del radio de giro: arrástralos fuera.\n" +
            $"3. Recorre los {MortajaBarrido3D.Cortes} cortes. {(mortaja.CorteConTornillo > 0 ? $"En el corte {mortaja.CorteConTornillo} un tornillo cruza la línea articular: tócalo." : "Ningún tornillo cruza la línea articular.")} {caso.mprFinding}";

        public override void AlActivarTutor() => pRotacion.MostrarMeta(15f, 22f);

        public override string ConceptoDe(string codigo) => codigo switch
        {
            MortajaBarrido3D.MortajaInvalida => "Mortaja verdadera: rotación interna del tobillo hasta abrir el espacio claro tibioperoneo.",
            MortajaBarrido3D.ColisionBarrido => "Antes de un barrido 3D se despeja el radio de giro: cables, soportes y mesas.",
            MortajaBarrido3D.TornilloOmitido => "Se recorren todos los cortes MPR: un tornillo intraarticular puede verse en uno solo.",
            MortajaBarrido3D.FalsoTornillo => "Los tornillos subcondrales que no cruzan la línea articular están bien: no se reportan.",
            _ => codigo,
        };

        // ── Mecánica ─────────────────────────────────────────────────────────

        private void DispararMortaja()
        {
            if (pausa || etapa != 0) return;
            Ctx.Disparo();
            Sesion.SumarDosis(DosisDisparoMsv, 0.4d);
            rotacionDisparada = Mathf.RoundToInt(pRotacion.Valor);
            mortaja.RotacionInternaDeg = rotacionDisparada.Value;
            bool abierta = mortaja.MortajaAbierta;
            float claro = abierta ? 0.12f : 0.02f;
            MonitorComun.Renderizar(monitor, buffer, (x, y) =>
            {
                float v = Mathf.Abs(x) < 0.35f && Mathf.Abs(y) < 0.55f ? 0.68f : 0.14f;
                if (MonitorComun.Capsula(x, y, -0.45f - claro, -0.55f, -0.45f - claro, 0.45f, 0.08f) < 0f) v = 0.6f; // peroné
                if (Mathf.Abs(x + 0.35f + claro * 0.5f) < claro * 0.5f && y > -0.3f && y < 0.4f) v = 0.10f;      // espacio claro
                return v;
            }, "TOBILLO");
            Pintar();
        }

        private void UsarMortaja()
        {
            if (pausa || etapa != 0) return;
            if (rotacionDisparada == null) { Ctx.Nova.Consecuencia("Sin imagen", new[] { "Dispara antes de decidir." }, Tono.Info, 3f); return; }
            var m = mortaja.VerificarMortaja();
            if (!m.ok) { Fallo(m.codigo, m.mensaje, "Mortaja superpuesta"); return; }
            Ctx.Audio.Toque();
            Ctx.Nova.Consecuencia("Mortaja", new[] { m.mensaje }, Tono.Exito, 2.5f);
            etapa = 1;
            Pintar();
        }

        private void EjecutarBarrido()
        {
            if (pausa || etapa != 1) return;
            mortaja.ObstaculoDespejado = obstaculos.TrueForAll(o => o.ZonaActual == FueraDelRadio);
            var b = mortaja.IniciarBarrido3D();
            if (!b.ok)
            {
                foreach (var o in obstaculos) if (o.ZonaActual != FueraDelRadio) o.GetComponent<Image>().color = Ui.Rojo;
                Fallo(b.codigo, "El arco golpeó lo que quedó en su radio de giro y el barrido se detuvo. " + b.mensaje, "Colisión en el barrido 3D");
                return;
            }
            Ctx.Disparo();
            Sesion.SumarDosis(DosisBarridoMsv, 1.0d);
            etapa = 2;
            mortaja.VerCorte(1);
            PintarMpr();
            Pintar();
        }

        private void TocarMonitor(Vector2 p)
        {
            if (pausa || etapa != 2) return;
            bool enEsteCorte = mortaja.CorteMprActual == mortaja.CorteConTornillo;
            bool tocoIntra = enEsteCorte && Vector2.Distance(p, PuntaIntraarticular) <= 0.14f;
            bool tocoAlgo = tocoIntra || (Mathf.Abs(p.y - 0.2f) < 0.15f && Mathf.Abs(p.x) < 0.6f);
            if (!tocoAlgo)
            {
                Ctx.Nova.Consecuencia("Nada señalado", new[] { "Toca sobre el tornillo que te preocupa." }, Tono.Info, 3f);
                return;
            }
            Cerrar(true, tocoIntra);
        }

        private void Cerrar(bool reporta, bool tocoIntra)
        {
            if (pausa || etapa != 2) return;
            if (!reporta && !mortaja.TodosLosCortesVistos)
            {
                Ctx.Nova.Consecuencia("Faltan cortes", new[] { "Recorre los seis cortes antes de dar la articulación por libre." }, Tono.Info, 3f);
                return;
            }
            var res = mortaja.EvaluarMpr(reporta && tocoIntra, tocoIntra);
            if (reporta && !tocoIntra && res.ok)
                res = (false, MortajaBarrido3D.FalsoTornillo, "Ese tornillo queda subcondral, sin cruzar la línea articular.");
            if (res.ok)
            {
                Ctx.Audio.Acierto();
                Ctx.Nova.Consecuencia("Lectura MPR", new[] { res.mensaje }, Tono.Exito, 2.5f);
                Ctx.ResolverCaso();
                return;
            }
            Fallo(res.codigo, res.mensaje, "Lectura MPR");
        }

        private void Fallo(string codigo, string mensaje, string titulo)
        {
            Ctx.Audio.Error();
            Sesion.AnotarIntentoFallido(new[] { (codigo, mensaje) });
            Ctx.Nova.Consecuencia(titulo, new[] { mensaje }, Tono.Peligro);
        }

        // ── Pintura ──────────────────────────────────────────────────────────

        private void PintarMpr()
        {
            int corte = mortaja.CorteMprActual;
            bool intra = corte == mortaja.CorteConTornillo;
            float desplaz = (corte - 3.5f) * 0.05f;
            MonitorComun.Renderizar(monitor, buffer, (x, y) =>
            {
                float v = Mathf.Abs(y) < 0.35f && Mathf.Abs(x) < 0.65f ? 0.62f : 0.14f;
                if (Mathf.Abs(y + desplaz * 0.3f) < 0.035f && Mathf.Abs(x) < 0.55f) v = 0.10f; // línea articular
                // Tornillos subcondrales en todos los cortes (no cruzan la línea)
                for (int i = 0; i < 2; i++)
                {
                    float sx = -0.3f + i * 0.55f + desplaz;
                    if (MonitorComun.Capsula(x, y, sx, 0.32f, sx + 0.08f, 0.1f, 0.03f) < 0f) v = 0.95f;
                }
                if (intra && MonitorComun.Capsula(x, y, -0.25f, 0.3f, PuntaIntraarticular.x, PuntaIntraarticular.y, 0.035f) < 0f) v = 0.96f;
                return v;
            }, $"MPR · CORTE {corte}/{MortajaBarrido3D.Cortes}");
        }

        private void Pintar()
        {
            monitor.gameObject.SetActive(etapa != 1);
            sala.SetActive(etapa == 1);
            panelMortaja.SetActive(etapa == 0);
            panelDespeje.SetActive(etapa == 1);
            panelMpr.SetActive(etapa == 2);
            int vistos = 0;
            for (int i = 1; i <= MortajaBarrido3D.Cortes; i++) if (mortaja.CortesVistos[i]) vistos++;
            txtEstado.text = etapa switch
            {
                0 => "Etapa 1 de 3: mortaja" + (rotacionDisparada != null ? " · hay una imagen para evaluar" : ""),
                1 => "Etapa 2 de 3: despeje del radio de giro",
                _ => $"Etapa 3 de 3: cortes MPR · revisados {vistos} de {MortajaBarrido3D.Cortes}",
            };
        }

        // ── Pruebas automatizadas (PuenteDePruebas; solo editor y builds de desarrollo) ──

        public IEnumerator JugarCaso(PuenteDePruebas p)
        {
            yield return p.Perilla(pRotacion, 18f);
            DispararMortaja();
            yield return p.Esperar();
            UsarMortaja();
            yield return p.Esperar();
            for (int i = 0; i < obstaculos.Count; i++)
                yield return p.Soltar(obstaculos, "obst_" + i, zonas, FueraDelRadio);
            EjecutarBarrido();
            yield return p.Esperar();
            for (int c = 1; c <= MortajaBarrido3D.Cortes; c++) yield return p.Perilla(pCortes, c);
            if (mortaja.CorteConTornillo > 0)
            {
                yield return p.Perilla(pCortes, mortaja.CorteConTornillo);
                yield return p.Toque(monitor, PuntaIntraarticular);
            }
            else Cerrar(false, false);
            yield return p.Esperar();
        }
    }
}
