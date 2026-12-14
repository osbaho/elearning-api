using System.Collections;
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
    /// <summary>
    /// M2 MG2 «Escáner de Blindaje» (m2_s2; docs/rediseno_minijuegos.md). Reglas en Logica/LogicaM2M3.
    ///
    /// Tres estaciones: (1) radioscopia de cada delantal, donde para retirar hay que tocar la grieta; (2) vestir
    /// a la persona del caso arrastrando las prendas, con el gesto sostenido de frotar el collar; (3) colocar la
    /// tela DRF arrastrando piezas a los lados del paciente. Ningún botón nombra la respuesta.
    ///
    /// Casos: banco del servidor ArcoC/server/config/simulatorCases/m2_s2.json.
    /// </summary>
    public class JuegoEscannerBlindaje : JuegoBase, IJugableEnPruebas
    {
        [Serializable] private class DelantalJson { public string label; public bool cracked; public float crackX, crackY, crackAngle; public bool subtle; }
        [Serializable] private class Caso : CasoBase { public bool pregnantStaff; public DelantalJson[] aprons; }
        [Serializable] private class Lista { public Caso[] cases; }

        private Caso[] casos;
        private Caso caso;
        private EscannerBlindaje escanner;
        private int estacion; // 0 radioscopia, 1 vestir, 2 DRF

        private MonitorFluoroscopico monitor;
        private TMP_Text txtEstado, txtEstacion, txtIndicacion;
        private GameObject panelQc, panelVestir, panelDrf, bandejaVestir, bandejaDrf;
        private RectTransform capaArrastre;
        private readonly List<ZonaDeSoltar> zonasVestir = new List<ZonaDeSoltar>();
        private readonly List<ZonaDeSoltar> zonasDrf = new List<ZonaDeSoltar>();
        private readonly List<PiezaArrastrable> prendas = new List<PiezaArrastrable>();
        private readonly List<PiezaArrastrable> telas = new List<PiezaArrastrable>();
        private BotonSostenido frotar;
        private bool pausa = true;
        private int ultimoIrradiado = -1;
        private readonly float[] buffer = new float[MonitorFluoroscopico.Resolucion * MonitorFluoroscopico.Resolucion];

        public override string Titulo => "Escáner de Blindaje";
        public override string Mision =>
            "Alista la protección para la cirugía.\n\n" +
            "1. Revisa los cuatro delantales en la radioscopia: cuelga los que estén bien y retira los dañados, señalando el daño en la imagen.\n" +
            "2. Viste a la persona del caso con lo que necesita.\n" +
            "3. Coloca la tela DRF alrededor del paciente.";

        public override int CargarCasos(string json)
        {
            var todos = JsonUtility.FromJson<Lista>(json)?.cases ?? Array.Empty<Caso>();
            var validos = new List<Caso>();
            foreach (var c in todos) if (c != null && c.aprons != null && c.aprons.Length >= 4) validos.Add(c);
            casos = validos.ToArray();
            return Mathf.Min(casos.Length, 3);
        }

        public override (string titulo, string contexto) DescribirCaso(int i) => (casos[i].title, casos[i].context);

        // ── Pantalla ─────────────────────────────────────────────────────────

        public override void Construir(RectTransform area)
        {
            // Teléfono (Kit/Pantalla.cs): la columna derecha ocupa todo el alto y cada estación muestra solo lo suyo, en
            // renglones de alto fijo, con piezas, «Frotar» y «Listo» de 44 px o más. Las zonas de la silueta crecen.
            bool c = Pantalla.Compacta;
            const float T = Pantalla.Tactil, debajoDelTexto = 150f;
            capaArrastre = Ui.Rect("CapaArrastre", area, Vector2.zero, Vector2.one);

            txtEstado = Ui.Texto("Estado", area, "", Pantalla.Letra(17, 24), Ui.Claro, TextAlignmentOptions.MidlineLeft,
                new Vector2(0.02f, 0.02f), new Vector2(0.54f, 0.10f), negrita: true);
            // Los controles de cada estación van en su panel, para ocultarse con él, con anclas del área: así siguen en su
            // lugar si cambia el tamaño del lienzo, como al entrar en pantalla completa
            var colMin = new Vector2(0.56f, c ? 0.02f : 0.30f);
            var colMax = new Vector2(0.98f, 0.98f);
            var bajoTexto = c ? colMax : new Vector2(0.98f, colMin.y + 0.68f * (colMax.y - colMin.y));
            var der = Ui.Caja("Controles", area, Ui.Panel, colMin, colMax).transform;
            if (c)
            {
                txtEstacion = Pantalla.Texto("Estacion", der, "", 24, Ui.Cian, TextAlignmentOptions.TopLeft, 0.03f, 0.97f, 12f, 36f, negrita: true);
                txtIndicacion = Pantalla.Texto("Indicacion", der, "", 22, Ui.Claro, TextAlignmentOptions.TopLeft, 0.03f, 0.97f, 52f, 84f);
            }
            else
            {
                txtEstacion = Ui.Texto("Estacion", der, "", 16, Ui.Cian, TextAlignmentOptions.TopLeft, new Vector2(0.03f, 0.91f), new Vector2(0.97f, 0.98f), negrita: true);
                txtIndicacion = Ui.Texto("Indicacion", der, "", 17, Ui.Claro, TextAlignmentOptions.TopLeft, new Vector2(0.03f, 0.70f), new Vector2(0.97f, 0.90f));
            }

            // 1. Radioscopia
            panelQc = Ui.Rect("Qc", area, Vector2.zero, Vector2.one).gameObject;
            monitor = MonitorFluoroscopico.Crear(panelQc.transform, new Vector2(0.02f, 0.12f), new Vector2(0.54f, 0.98f));
            monitor.AlTocar += TocarMonitor;
            var qcBotones = Ui.Rect("QcBotones", panelQc.transform, colMin, bajoTexto);
            if (c)
            {
                Pantalla.Boton("Colgar", qcBotones, "COLGAR EN LA PERCHA", Ui.Boton, () => Decidir(false), 0.03f, 0.97f, debajoDelTexto);
                Pantalla.Boton("Retirar", qcBotones, "RETIRAR DE SERVICIO", Ui.Boton, () => Decidir(true), 0.03f, 0.97f, debajoDelTexto + T + 12f);
            }
            else
            {
                Ui.BotonAnclado("Colgar", qcBotones, "COLGAR EN LA PERCHA", Ui.Boton, () => Decidir(false),
                    new Vector2(0.03f, 0.55f), new Vector2(0.97f, 0.85f), Vector2.zero, Vector2.zero, 18);
                Ui.BotonAnclado("Retirar", qcBotones, "RETIRAR DE SERVICIO", Ui.Boton, () => Decidir(true),
                    new Vector2(0.03f, 0.15f), new Vector2(0.97f, 0.45f), Vector2.zero, Vector2.zero, 18);
            }

            // 2. Vestir: silueta a la izquierda, bandeja a la derecha. En el teléfono, los ojos y el cuello miden un 19 % de
            // la silueta: 120 unidades aun con el iframe en la página, donde la silueta mide unas 636
            panelVestir = Ui.Rect("Vestir", area, Vector2.zero, Vector2.one).gameObject;
            var silueta = Ui.Caja("Silueta", panelVestir.transform, new Color(0.04f, 0.12f, 0.16f, 1f), new Vector2(0.02f, 0.12f), new Vector2(0.54f, 0.98f)).transform;
            if (c)
            {
                Zona(zonasVestir, silueta, EscannerBlindaje.Ojos, "OJOS", 0.30f, 0.70f, 0.80f, 0.99f);
                Zona(zonasVestir, silueta, EscannerBlindaje.Cuello, "CUELLO", 0.30f, 0.70f, 0.60f, 0.79f);
                Zona(zonasVestir, silueta, EscannerBlindaje.Solapa, "SOLAPA\n(sobre el delantal)", 0.03f, 0.28f, 0.40f, 0.79f);
                Zona(zonasVestir, silueta, EscannerBlindaje.Tronco, "TRONCO", 0.30f, 0.70f, 0.31f, 0.59f);
                Zona(zonasVestir, silueta, EscannerBlindaje.AbdomenBajo, "ABDOMEN\n(bajo el delantal)", 0.30f, 0.70f, 0.01f, 0.30f);
            }
            else
            {
                Zona(zonasVestir, silueta, EscannerBlindaje.Ojos, "OJOS", 0.30f, 0.70f, 0.84f, 0.97f);
                Zona(zonasVestir, silueta, EscannerBlindaje.Cuello, "CUELLO", 0.30f, 0.70f, 0.70f, 0.82f);
                Zona(zonasVestir, silueta, EscannerBlindaje.Solapa, "SOLAPA\n(sobre el delantal)", 0.03f, 0.28f, 0.48f, 0.80f);
                Zona(zonasVestir, silueta, EscannerBlindaje.Tronco, "TRONCO", 0.30f, 0.70f, 0.40f, 0.68f);
                Zona(zonasVestir, silueta, EscannerBlindaje.AbdomenBajo, "ABDOMEN\n(bajo el delantal)", 0.30f, 0.70f, 0.08f, 0.38f);
            }
            bandejaVestir = Ui.Rect("BandejaVestir", panelVestir.transform, colMin, bajoTexto).gameObject;
            var piezas = new (string id, string rot)[]
            {
                (EscannerBlindaje.Collar, "Collar tiroideo"), (EscannerBlindaje.DelantalExtra, "Delantal adicional"),
                (EscannerBlindaje.Gafas, "Gafas plomadas"), (EscannerBlindaje.Dosimetro1, "Dosímetro"), (EscannerBlindaje.Dosimetro2, "Dosímetro"),
            };
            for (int i = 0; i < piezas.Length; i++)
            {
                PiezaArrastrable p;
                if (c)
                {
                    float x0 = 0.03f + (i % 3) * 0.32f, arriba = debajoDelTexto + (i / 3) * (T + 12f);
                    p = PiezaArrastrable.Crear(bandejaVestir.transform, capaArrastre, zonasVestir, piezas[i].id, piezas[i].rot, x0, x0 + 0.30f, arriba, T);
                }
                else
                {
                    float x0 = i % 2 == 0 ? 0.03f : 0.51f, y1 = 0.97f - (i / 2) * 0.17f;
                    p = PiezaArrastrable.Crear(bandejaVestir.transform, capaArrastre, zonasVestir, piezas[i].id, piezas[i].rot,
                        new Vector2(x0, y1 - 0.15f), new Vector2(x0 + 0.46f, y1));
                }
                p.FijarBandeja(bandejaVestir.transform);
                p.AlSoltar += (_, __) => Ctx.Audio.Toque();
                prendas.Add(p);
            }
            if (c)
            {
                frotar = BotonSostenido.Crear(bandejaVestir.transform, "FROTAR EL COLLAR CON TOALLITA (mantener)", 2.5f, Vector2.zero, Vector2.one, 22);
                Ui.Anclar((RectTransform)frotar.transform, new Vector2(0.03f, 0f), new Vector2(0.97f, 0f), new Vector2(0f, 24f + T), new Vector2(0f, 24f + 2f * T));
                Pantalla.BotonAbajo("ListoVestir", bandejaVestir.transform, "LISTO", Ui.Accion, EvaluarVestido, 0.03f, 0.97f);
            }
            else
            {
                frotar = BotonSostenido.Crear(bandejaVestir.transform, "FROTAR EL COLLAR CON TOALLITA (mantener)", 2.5f,
                    new Vector2(0.03f, 0.24f), new Vector2(0.97f, 0.40f), 15);
                Ui.BotonAnclado("ListoVestir", bandejaVestir.transform, "LISTO", Ui.Accion, EvaluarVestido,
                    new Vector2(0.03f, 0.03f), new Vector2(0.97f, 0.20f), Vector2.zero, Vector2.zero, 18);
            }
            frotar.AlCompletar += () => { Ctx.Audio.Toque(); frotar.Rotular("COLLAR FROTADO CON TOALLITA"); };

            // 3. Tela DRF: corte del paciente con la zona de interés al centro
            panelDrf = Ui.Rect("Drf", area, Vector2.zero, Vector2.one).gameObject;
            var mesa = Ui.Caja("Mesa", panelDrf.transform, new Color(0.04f, 0.12f, 0.16f, 1f), new Vector2(0.02f, 0.12f), new Vector2(0.54f, 0.98f)).transform;
            Ui.Texto("Haz", mesa, "TUBO (abajo) · el haz sube", Pantalla.Letra(15, 20), Ui.Ambar, TextAlignmentOptions.Center, new Vector2(0f, 0.01f), new Vector2(1f, 0.07f), negrita: true);
            Ui.Texto("Det", mesa, "DETECTOR (arriba)", Pantalla.Letra(15, 20), Ui.Cian, TextAlignmentOptions.Center, new Vector2(0f, 0.93f), new Vector2(1f, 0.99f), negrita: true);
            var paciente = Ui.Caja("Paciente", mesa, new Color(0.55f, 0.66f, 0.70f, 0.35f), new Vector2(0.08f, 0.40f), new Vector2(0.92f, 0.60f));
            Ui.Caja("Roi", paciente.transform, new Color(Ui.Ambar.r, Ui.Ambar.g, Ui.Ambar.b, 0.45f), new Vector2(0.38f, 0f), new Vector2(0.62f, 1f));
            Ui.Texto("RoiT", paciente.transform, "PACIENTE · zona de interés al centro", Pantalla.Letra(14, 20), Ui.Claro, TextAlignmentOptions.Center, Vector2.zero, Vector2.one, negrita: true);
            // Adelante = hacia el detector (arriba); detrás = hacia el tubo (abajo)
            Zona(zonasDrf, mesa, EscannerBlindaje.AdelanteFuera, "ADELANTE · fuera de la zona", 0.04f, 0.36f, 0.62f, 0.90f);
            Zona(zonasDrf, mesa, EscannerBlindaje.AdelanteRoi, "ADELANTE · sobre la zona", 0.37f, 0.63f, 0.62f, 0.90f);
            Zona(zonasDrf, mesa, EscannerBlindaje.DetrasFuera, "DETRÁS · fuera de la zona", 0.64f, 0.96f, 0.10f, 0.38f);
            Zona(zonasDrf, mesa, EscannerBlindaje.DetrasRoi, "DETRÁS · bajo la zona", 0.37f, 0.63f, 0.10f, 0.38f);
            bandejaDrf = Ui.Rect("BandejaDrf", panelDrf.transform, colMin, bajoTexto).gameObject;
            for (int i = 0; i < 4; i++)
            {
                PiezaArrastrable p;
                float x0 = i % 2 == 0 ? 0.03f : 0.51f;
                if (c)
                {
                    p = PiezaArrastrable.Crear(bandejaDrf.transform, capaArrastre, zonasDrf, "tela_" + i, "Tela DRF",
                        x0, x0 + 0.46f, debajoDelTexto + (i / 2) * (T + 12f), T);
                }
                else
                {
                    float y1 = 0.97f - (i / 2) * 0.2f;
                    p = PiezaArrastrable.Crear(bandejaDrf.transform, capaArrastre, zonasDrf, "tela_" + i, "Tela DRF",
                        new Vector2(x0, y1 - 0.17f), new Vector2(x0 + 0.46f, y1));
                }
                p.FijarBandeja(bandejaDrf.transform);
                p.AlSoltar += (_, __) => Ctx.Audio.Toque();
                telas.Add(p);
            }
            if (c) Pantalla.BotonAbajo("ListoDrf", bandejaDrf.transform, "LISTO", Ui.Accion, EvaluarDrf, 0.03f, 0.97f);
            else Ui.BotonAnclado("ListoDrf", bandejaDrf.transform, "LISTO", Ui.Accion, EvaluarDrf,
                new Vector2(0.03f, 0.03f), new Vector2(0.97f, 0.20f), Vector2.zero, Vector2.zero, 18);

            capaArrastre.SetAsLastSibling();
        }

        private static void Zona(List<ZonaDeSoltar> lista, Transform padre, string id, string rotulo, float x0, float x1, float y0, float y1) =>
            lista.Add(ZonaDeSoltar.Crear(padre, id, rotulo, new Color(1f, 1f, 1f, 0.05f), new Vector2(x0, y0), new Vector2(x1, y1)));

        public override void EmpezarCaso(int indice)
        {
            caso = casos[indice];
            var qc = new DelantalQc[caso.aprons.Length];
            for (int i = 0; i < qc.Length; i++)
            {
                var a = caso.aprons[i];
                qc[i] = new DelantalQc(a.cracked, a.crackX, a.crackY, a.crackAngle, a.subtle);
            }
            escanner = new EscannerBlindaje(qc, caso.pregnantStaff);
            Sesion.IniciarCaso(caso.id, caso.title, EscannerBlindaje.Referencia());
            foreach (var p in prendas) p.VolverABandeja(bandejaVestir.transform);
            foreach (var p in telas) p.VolverABandeja(bandejaDrf.transform);
            frotar.Reiniciar();
            frotar.Rotular("FROTAR EL COLLAR CON TOALLITA (mantener)");
            estacion = 0;
            ultimoIrradiado = -1;
            Radioscopia();
            Pintar();
        }

        public override void Pausar(bool p)
        {
            pausa = p;
            foreach (var x in prendas) x.Habilitada = !p;
            foreach (var x in telas) x.Habilitada = !p;
            if (frotar != null) frotar.Habilitado = !p;
        }

        // ── Tutor y cierre ───────────────────────────────────────────────────

        public override string TextoTutor() => estacion switch
        {
            0 => $"{caso.title}.\nLa grieta es una línea oscura que corta el plomo{(escanner.Actual.Sutil ? " (en este delantal es fina: mira con calma)" : "")}. " +
                 "Tócala y luego RETIRAR; si el plomo es parejo, COLGAR. " +
                 $"Este delantal está {(escanner.Actual.Fisurado ? "dañado" : "sano")}.",
            1 => "Collar en el CUELLO, frotado antes de ponerlo. " + (caso.pregnantStaff
                ? "Gestación: delantal adicional en el TRONCO, un dosímetro en la SOLAPA y otro en el ABDOMEN bajo el delantal."
                : "Sin gestación: un solo dosímetro, en la SOLAPA. El segundo queda en la bandeja."),
            _ => "Tela DRF: DETRÁS bajo la zona de interés y FUERA de la zona en las dos caras (adelante y detrás). Nunca adelante sobre la zona: una pieza sobra.",
        };

        public override string ConceptoDe(string codigo) => codigo switch
        {
            EscannerBlindaje.GrietaOmitida => "Control de calidad: una grieta en el plomo se ve en la radioscopia y obliga a retirar el delantal.",
            EscannerBlindaje.SanoDescartado => "Un delantal íntegro se cuelga en percha curva, sin doblar: retirarlo sin daño deja al equipo sin protección.",
            EscannerBlindaje.TiroidesSinDesinfectar => "El protector tiroideo compartido se desinfecta entre usos y va en el cuello.",
            EscannerBlindaje.DosimetroFetalMal => "Dosímetro en la solapa sobre el delantal; con gestación, un segundo en el abdomen bajo el delantal.",
            EscannerBlindaje.SinDobleDelantal => "Con gestación: doble delantal (o 1 mm Pb) sobre el abdomen.",
            EscannerBlindaje.DrfMalUbicada => "Tela DRF (Cha 2020): detrás en la zona de interés y fuera de ella en ambas caras.",
            _ => codigo,
        };

        // ── 1. Radioscopia ───────────────────────────────────────────────────

        private void TocarMonitor(Vector2 p)
        {
            if (pausa || estacion != 0) return;
            escanner.Marcar(p.x, p.y);
            Ctx.Audio.Toque();
            Radioscopia();
        }

        private void Decidir(bool retirar)
        {
            if (pausa || estacion != 0) return;
            var r = retirar ? escanner.Retirar() : escanner.Colgar();
            if (!r.ok && r.codigo == null)
            {
                Ctx.Nova.Consecuencia("Señala el daño", new[] { r.mensaje }, Tono.Info, 3f);
                return;
            }
            if (!r.ok)
            {
                Ctx.Audio.Error();
                Sesion.AnotarIntentoFallido(new[] { (r.codigo, r.mensaje) });
                Ctx.Nova.Consecuencia("Revisa ese delantal", new[] { r.mensaje }, Tono.Peligro);
                Radioscopia();
                return;
            }
            Ctx.Audio.Toque();
            Ctx.Nova.Consecuencia(retirar ? "Retirado" : "Colgado", new[] { r.mensaje }, Tono.Exito, 2f);
            if (escanner.ControlCalidadTerminado) estacion = 1;
            else Radioscopia();
            Pintar();
        }

        private void Radioscopia()
        {
            if (escanner.ControlCalidadTerminado) return;
            if (escanner.IndiceDelantal != ultimoIrradiado)
            {
                ultimoIrradiado = escanner.IndiceDelantal;
                Sesion.SumarDosis(EscannerBlindaje.DosisPorRadioscopiaMsv, 0);
                Ctx.Disparo();
            }
            var d = escanner.Actual;
            var marca = escanner.Marca;
            int semilla = escanner.IndiceDelantal * 7919 + 17;
            float a = d.AnguloDeg * Mathf.Deg2Rad;
            float cx = Mathf.Cos(a), cy = Mathf.Sin(a);
            MonitorComun.Renderizar(monitor, buffer, (x, y) =>
            {
                // Delantal: plomo casi opaco (blanco) con textura de pliegues y costuras
                float v = 0.10f;
                if (Mathf.Abs(x) < 0.5f && Mathf.Abs(y) < 0.75f)
                {
                    v = 0.72f + 0.04f * Mathf.Sin(x * 9f + semilla) + 0.03f * Mathf.Sin(y * 13f + semilla * 0.3f);
                    if (Mathf.Abs(x) > 0.46f || Mathf.Abs(y) > 0.71f) v = 0.6f;
                }
                if (d.Fisurado)
                {
                    // Distancia a la grieta: línea oscura (fina y de poco contraste si es sutil)
                    float px = x - d.X, py = y - d.Y;
                    float t = px * cx + py * cy, n = Mathf.Abs(-px * cy + py * cx);
                    if (Mathf.Abs(t) < DelantalQc.LargoGrieta / 2f && n < (d.Sutil ? 0.008f : 0.016f))
                        v -= d.Sutil ? 0.16f : 0.45f;
                }
                if (marca != null)
                {
                    float mx = x - marca.Value.x, my = y - marca.Value.y;
                    float r = Mathf.Sqrt(mx * mx + my * my);
                    if (r > 0.045f && r < 0.06f) v = 1f;
                }
                return v;
            }, $"DELANTAL {escanner.IndiceDelantal + 1}/{escanner.Delantales.Length}");
            Pintar();
        }

        // ── 2. Vestir ────────────────────────────────────────────────────────

        private void EvaluarVestido()
        {
            if (pausa || estacion != 1) return;
            var mapa = new Dictionary<string, string>();
            foreach (var p in prendas) if (p.ZonaActual != null) mapa[p.Id] = p.ZonaActual;
            var err = escanner.EvaluarVestido(frotar.Completo, mapa);
            if (Fallo(err, "Falta protección")) return;
            Ctx.Audio.Toque();
            Ctx.Nova.Consecuencia("Protección completa", new[] { caso.pregnantStaff ? "Doble delantal, collar limpio y dos dosímetros: solapa y abdomen." : "Collar limpio y dosímetro en la solapa." }, Tono.Exito, 2.5f);
            estacion = 2;
            Pintar();
        }

        // ── 3. Tela DRF ──────────────────────────────────────────────────────

        private void EvaluarDrf()
        {
            if (pausa || estacion != 2) return;
            var zonas = new List<string>();
            foreach (var p in telas) if (p.ZonaActual != null) zonas.Add(p.ZonaActual);
            if (Fallo(EscannerBlindaje.EvaluarDrf(zonas), "La tela no quedó donde protege")) return;
            Ctx.Audio.Acierto();
            Ctx.Nova.Consecuencia("Blindaje listo", new[] { "Delantales revisados, persona protegida y tela DRF donde atenúa sin tapar la imagen." }, Tono.Exito, 2.5f);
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

        private void Pintar()
        {
            panelQc.SetActive(estacion == 0);
            panelVestir.SetActive(estacion == 1);
            panelDrf.SetActive(estacion == 2);
            txtEstacion.text = estacion switch { 0 => "ESTACIÓN 1 DE 3 · CONTROL DE CALIDAD", 1 => "ESTACIÓN 2 DE 3 · PROTECCIÓN PERSONAL", _ => "ESTACIÓN 3 DE 3 · TELA DRF" };
            txtIndicacion.text = estacion switch
            {
                0 => "Si ves daño en el plomo, tócalo en la imagen antes de retirar el delantal.",
                1 => caso.pregnantStaff ? "Vistes a la integrante del equipo en gestación. Arrastra cada prenda a su lugar; lo que no haga falta queda en la bandeja." : "Te vistes tú. Arrastra cada prenda a su lugar; lo que no haga falta queda en la bandeja.",
                _ => "Arrastra piezas de tela a los lados del paciente. No hace falta usarlas todas.",
            };
            txtEstado.text = estacion == 0
                ? $"{caso.aprons[Mathf.Min(escanner.IndiceDelantal, caso.aprons.Length - 1)].label}" + (escanner.Marca != null ? " · marca puesta" : "")
                : estacion == 1 ? "Silueta: arrastra las prendas desde la bandeja" : "Corte del paciente sobre la mesa";
        }

        // ── Pruebas automatizadas (PuenteDePruebas; solo editor y builds de desarrollo) ──

        public IEnumerator JugarCaso(PuenteDePruebas p)
        {
            for (int n = 0; n < 8 && !escanner.ControlCalidadTerminado; n++)
            {
                var d = escanner.Actual;
                if (d.Fisurado) yield return p.Toque(monitor, new Vector2(d.X, d.Y));
                Decidir(d.Fisurado);
                yield return p.Esperar();
            }
            yield return p.Soltar(prendas, EscannerBlindaje.Collar, zonasVestir, EscannerBlindaje.Cuello);
            yield return p.Soltar(prendas, EscannerBlindaje.Dosimetro1, zonasVestir, EscannerBlindaje.Solapa);
            if (caso.pregnantStaff)
            {
                yield return p.Soltar(prendas, EscannerBlindaje.DelantalExtra, zonasVestir, EscannerBlindaje.Tronco);
                yield return p.Soltar(prendas, EscannerBlindaje.Dosimetro2, zonasVestir, EscannerBlindaje.AbdomenBajo);
            }
            yield return p.Sostener(frotar, 2.8f);
            EvaluarVestido();
            yield return p.Esperar();
            yield return p.Soltar(telas, "tela_0", zonasDrf, EscannerBlindaje.DetrasRoi);
            yield return p.Soltar(telas, "tela_1", zonasDrf, EscannerBlindaje.DetrasFuera);
            yield return p.Soltar(telas, "tela_2", zonasDrf, EscannerBlindaje.AdelanteFuera);
            EvaluarDrf();
            yield return p.Esperar();
        }
    }
}
