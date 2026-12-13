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
    /// M3 MG3 «Navegador del Arco» (paso m3_s3; docs/rediseno_minijuegos.md).
    ///
    /// Cuatro etapas:
    /// 1. Liberar el freno según la leyenda del equipo del caso (cada fabricante usa otros colores).
    /// 2. Rodear la mesa auxiliar sin chocar en el plano superior (K3).
    /// 3. Angular el haz para sacar las manos del cirujano del cono manteniendo la fractura (K1).
    /// 4. Dictar la orden final en bucle cerrado (K4) dentro del presupuesto de disparos.
    ///
    /// Casos: banco del servidor ArcoC/server/config/simulatorCases/m3_s3.json.
    /// </summary>
    public class JuegoNavegadorDelArco : JuegoBase, IJugableEnPruebas
    {
        [Serializable]
        private class Caso : CasoBase
        {
            public string fabricante;
            public string requiredAxis;
            public string axisNeed;
            public string handsSide;
            public string targetOffset;
            public string finalMovement;
            public string finalDirection;
            public float finalMagnitude;
            public FrenoLeyenda[] leyendaFrenos;
        }

        [Serializable] private class Lista { public Caso[] cases; }

        private Caso[] casos;
        private Caso caso;
        private NavegadorDelArco nav;

        private SalaVista sala;
        private MonitorFluoroscopico monitor;
        private VistaFrenos frenos;
        // Mientras se mueve el eje del freno liberado: la tarjeta y la etapa siguiente esperan al final (regla R4)
        private bool animando;
        private TMP_Text txtEtapa, txtLeyenda;
        private GameObject panelFrenos, panelManos;
        private readonly Button[] botonesFreno = new Button[4];
        private readonly TMP_Text[] textosFreno = new TMP_Text[4];
        private Perilla perillaAngulo;
        private Button bVerificarManos;
        private DictadoOrdenes dictado;

        private bool pausa = true;
        private readonly float[] buffer = new float[MonitorFluoroscopico.Resolucion * MonitorFluoroscopico.Resolucion];

        public override string Titulo => "Navegador del Arco";

        public override string Mision =>
            "Conduce el arco en 4 etapas:\n" +
            "1. Libera el freno consultando la leyenda del equipo de este caso (los colores cambian por fabricante).\n" +
            "2. Arrastra el arco en la vista superior rodeando la mesa auxiliar sin chocar.\n" +
            "3. Angula el haz para sacar los dedos del cirujano del cono primario.\n" +
            "4. Dicta la orden final en bucle cerrado.";

        public override int CargarCasos(string json)
        {
            var todos = JsonUtility.FromJson<Lista>(json)?.cases ?? Array.Empty<Caso>();
            var validos = new List<Caso>();
            foreach (var c in todos)
                if (c != null && !string.IsNullOrEmpty(c.requiredAxis) && c.leyendaFrenos != null && c.leyendaFrenos.Length >= 4)
                    validos.Add(c);
            casos = validos.ToArray();
            return Mathf.Min(casos.Length, 3);
        }

        public override (string titulo, string contexto) DescribirCaso(int i) =>
            (casos[i].title, $"{casos[i].context}\n\nEquipo en sala: {casos[i].fabricante}.");

        public override void Construir(RectTransform area)
        {
            txtEtapa = Ui.Texto("Etapa", area, "", Pantalla.Letra(18, 24), Ui.Cian, TextAlignmentOptions.MidlineLeft,
                new Vector2(0.02f, 0.92f), new Vector2(0.98f, 0.99f), negrita: true);

            // Izquierda: el arco con sus frenos (etapa 1), SalaVista (etapa 2) y MonitorFluoroscopico (etapas 3 y 4)
            sala = SalaVista.Crear(area, new Vector2(0.02f, 0.04f), new Vector2(0.54f, 0.90f));
            sala.PrepararFichas(3); // arco, mesa auxiliar y zona de trabajo
            monitor = MonitorFluoroscopico.Crear(area, new Vector2(0.02f, 0.04f), new Vector2(0.54f, 0.90f));
            frenos = VistaFrenos.Crear(area, new Vector2(0.02f, 0.04f), new Vector2(0.54f, 0.90f));

            if (Pantalla.Compacta)
            {
                ConstruirCompacto(area);
                return;
            }

            // Derecha arriba: Etapa 1 (Frenos) o Etapa 3 (Manos)
            panelFrenos = Ui.Caja("PanelFrenos", area, Ui.Panel, new Vector2(0.56f, 0.48f), new Vector2(0.98f, 0.90f)).gameObject;
            txtLeyenda = Ui.Texto("Leyenda", panelFrenos.transform, "", 15, Ui.Claro, TextAlignmentOptions.TopLeft,
                new Vector2(0.04f, 0.56f), new Vector2(0.96f, 0.96f));
            for (int i = 0; i < 4; i++)
            {
                int idx = i;
                float y0 = 0.04f + (i / 2) * 0.25f;
                float x0 = (i % 2) * 0.48f + 0.04f;
                botonesFreno[i] = Ui.BotonAnclado("Freno" + i, panelFrenos.transform, "", Ui.Boton, () => TocarFreno(idx),
                    new Vector2(x0, y0), new Vector2(x0 + 0.44f, y0 + 0.22f), Vector2.zero, Vector2.zero, 16);
                textosFreno[i] = botonesFreno[i].GetComponentInChildren<TMP_Text>();
            }

            panelManos = Ui.Caja("PanelManos", area, Ui.Panel, new Vector2(0.56f, 0.48f), new Vector2(0.98f, 0.90f)).gameObject;
            Ui.Texto("TitManos", panelManos.transform, "PROTECCIÓN DE MANOS (ANGULACIÓN)", 17, Ui.Cian, TextAlignmentOptions.TopLeft,
                new Vector2(0.04f, 0.78f), new Vector2(0.96f, 0.96f), negrita: true);
            perillaAngulo = Perilla.Crear(panelManos.transform, "Angulación del haz", -25f, 25f, 0f, 5f, v => $"{v:+0;-0;0}°",
                new Vector2(0.04f, 0.32f), new Vector2(0.96f, 0.76f));
            perillaAngulo.AlCambiar += v => { nav?.FijarAnguloManos(v); DibujarMonitorManos(); };
            bVerificarManos = Ui.BotonAnclado("VerificarManos", panelManos.transform, "DISPARAR Y VERIFICAR MANOS", Ui.Accion, VerificarManos,
                new Vector2(0.04f, 0.06f), new Vector2(0.96f, 0.28f), Vector2.zero, Vector2.zero, 18);

            // Derecha abajo: Etapa 4 (Dictado K4)
            dictado = DictadoOrdenes.Crear(area, "ETAPA 4 · DICTADO FINAL", new Vector2(0.56f, 0.04f), new Vector2(0.98f, 0.46f));
            dictado.AlDictar += DictarFinal;
        }

        /// <summary>
        /// Teléfono (Kit/Pantalla.cs): cada etapa tiene toda la columna derecha, con controles de 44 px o más. Los frenos
        /// van debajo de la leyenda; la perilla y el disparo de las manos, solos; el dictado, en la etapa 4.
        /// </summary>
        private void ConstruirCompacto(RectTransform area)
        {
            const float T = Pantalla.Tactil;
            var aMin = new Vector2(0.56f, 0.02f);
            var aMax = new Vector2(0.98f, 0.90f);

            panelFrenos = Ui.Caja("PanelFrenos", area, Ui.Panel, aMin, aMax).gameObject;
            txtLeyenda = Ui.Texto("Leyenda", panelFrenos.transform, "", 26, Ui.Claro, TextAlignmentOptions.TopLeft,
                new Vector2(0.04f, 0f), new Vector2(0.96f, 1f), new Vector2(0f, 2f * T + 48f), new Vector2(0f, -14f));
            for (int i = 0; i < 4; i++)
            {
                int idx = i;
                float abajo = 16f + (i / 2) * (T + 12f);
                float x0 = (i % 2) * 0.48f + 0.04f;
                botonesFreno[i] = Pantalla.BotonAbajo("Freno" + i, panelFrenos.transform, "", Ui.Boton, () => TocarFreno(idx), x0, x0 + 0.44f, abajo);
                textosFreno[i] = botonesFreno[i].GetComponentInChildren<TMP_Text>();
            }

            panelManos = Ui.Caja("PanelManos", area, Ui.Panel, aMin, aMax).gameObject;
            Pantalla.Texto("TitManos", panelManos.transform, "PROTECCIÓN DE MANOS (ANGULACIÓN)", 26, Ui.Cian, TextAlignmentOptions.TopLeft,
                0.04f, 0.96f, 14f, 44f, negrita: true);
            perillaAngulo = Perilla.CrearCompacta(panelManos.transform, "Angulación del haz", -25f, 25f, 0f, 5f, v => $"{v:+0;-0;0}°",
                0.04f, 0.96f, 90f, 200f);
            perillaAngulo.AlCambiar += v => { nav?.FijarAnguloManos(v); DibujarMonitorManos(); };
            bVerificarManos = Pantalla.BotonAbajo("VerificarManos", panelManos.transform, "DISPARAR Y VERIFICAR MANOS", Ui.Accion, VerificarManos, 0.04f, 0.96f, 16f);

            dictado = DictadoOrdenes.Crear(area, "ETAPA 4 · DICTADO FINAL", aMin, aMax, compacta: true);
            dictado.AlDictar += DictarFinal;
        }

        public override void EmpezarCaso(int indice)
        {
            caso = casos[indice];
            bool manosDer = string.Equals(caso.handsSide, "derecha", StringComparison.OrdinalIgnoreCase);
            nav = new NavegadorDelArco(
                caso.requiredAxis,
                manosDer,
                OrdenDictada.ParsearMovimiento(caso.finalMovement),
                OrdenDictada.ParsearDireccion(caso.finalDirection),
                caso.finalMagnitude > 0 ? caso.finalMagnitude : 5);
            Sesion.IniciarCaso(caso.id, caso.title, NavegadorDelArco.Referencia());
            animando = false;
            // El banco trae primero el freno que se necesita, y un orden fijo por eje dejaría aprender el lugar de cada
            // botón sin leer la leyenda: la leyenda y los botones se barajan en cada caso (pilar 4)
            for (int i = caso.leyendaFrenos.Length - 1; i > 0; i--)
            {
                int j = UnityEngine.Random.Range(0, i + 1);
                (caso.leyendaFrenos[i], caso.leyendaFrenos[j]) = (caso.leyendaFrenos[j], caso.leyendaFrenos[i]);
            }

            ArmarLeyenda();
            ArmarSalaRodeo();
            perillaAngulo.Fijar(0f);
            perillaAngulo.OcultarMeta();
            dictado.Reiniciar();
            ActualizarEtapa();
        }

        private void ArmarLeyenda()
        {
            var sb = $"LEYENDA DEL EQUIPO ({caso.fabricante}):\n";
            for (int i = 0; i < 4 && i < caso.leyendaFrenos.Length; i++)
            {
                var f = caso.leyendaFrenos[i];
                sb += $"• {f.colorNombre}: {f.etiqueta}\n";
                Ui.EtiquetaDe(botonesFreno[i], "FRENO " + f.colorNombre.ToUpperInvariant()); // «freno» concuerda con todos los colores; el eje se busca en la leyenda
            }
            sb += $"\nNecesitas: {caso.axisNeed}";
            txtLeyenda.text = sb;
            frenos.Leyenda(caso.leyendaFrenos);
        }

        private void ArmarSalaRodeo()
        {
            sala.QuitarFichas();
            var fArco = sala.AgregarFicha("arco", "ARCO", "Arco en C", nav.PosicionArco, Ui.Cian, arrastrable: true);
            fArco.AlMover += ArrastrarArco;
            fArco.AlSoltar += ArrastrarArco;
            sala.AgregarFicha("mesa_aux", "MESA", "Mesa auxiliar estéril", nav.ObstaculoMesa, Ui.Ambar, arrastrable: false);
            sala.AgregarFicha("meta", "META", "Zona de trabajo", nav.MetaArco, Ui.Verde, arrastrable: false);
            sala.PintarArco(new ArcoEnSala { Colimacion = 0.5 });
        }

        public override void Pausar(bool p)
        {
            pausa = p;
            ActualizarEtapa();
        }

        public override string TextoTutor()
        {
            if (nav == null) return "";
            return nav.Etapa switch
            {
                EtapaNavegador.Freno => $"Etapa 1: busca «{caso.axisNeed}» en la leyenda de {caso.fabricante} y toca ese freno.",
                EtapaNavegador.Rodeo => "Etapa 2: arrastra la ficha ARCO hasta la ficha verde META rodeando la mesa auxiliar ámbar sin tocarla.",
                EtapaNavegador.Manos => $"Etapa 3: las manos están a la {caso.handsSide}; angula hacia {(nav.ManosALaDerecha ? "-15° (izquierda)" : "+15° (derecha)")} para sacarlas del cono.",
                _ => $"Etapa 4: {caso.targetOffset} Dicta {OrdenDictada.NombreMovimiento(nav.DictadoFinal.MovimientoObjetivo)}, {OrdenDictada.NombreDireccion(nav.DictadoFinal.DireccionObjetivo)}, {nav.DictadoFinal.MagnitudObjetivo:0} {OrdenDictada.Unidad(nav.DictadoFinal.MovimientoObjetivo)}.",
            };
        }

        public override void AlActivarTutor()
        {
            if (nav.Etapa == EtapaNavegador.Manos)
            {
                if (nav.ManosALaDerecha) perillaAngulo.MostrarMeta(-25f, -12f);
                else perillaAngulo.MostrarMeta(12f, 25f);
            }
            if (nav.Etapa == EtapaNavegador.Dictado)
            {
                var d = nav.DictadoFinal;
                dictado.MostrarMeta($"Meta: {OrdenDictada.NombreMovimiento(d.MovimientoObjetivo)} · {OrdenDictada.NombreDireccion(d.DireccionObjetivo)} · {d.MagnitudObjetivo:0} {OrdenDictada.Unidad(d.MovimientoObjetivo)}");
            }
        }

        public override string ConceptoDe(string codigo) => codigo switch
        {
            NavegadorDelArco.FrenoIncorrecto => "Frenos del arco: los colores cambian según el fabricante; lee siempre la leyenda del equipo en sala.",
            NavegadorDelArco.ColisionEsteril => "Navegación en sala: rodea la mesa auxiliar estéril sin invadir su perímetro.",
            NavegadorDelArco.ManosEnElHaz => "Manos fuera del haz primario: angular el cono lejos de los dedos reduce al menos 20 veces la dosis directa.",
            NavegadorDelArco.OrdenAmbigua => "Protocolo verbal: dicta movimiento, dirección anatómica y magnitud exacta.",
            _ => codigo,
        };

        private void TocarFreno(int idx)
        {
            if (pausa || animando || nav.Etapa != EtapaNavegador.Freno || idx >= caso.leyendaFrenos.Length) return;
            var freno = caso.leyendaFrenos[idx];
            var res = nav.LiberarFreno(freno.ejeId);
            Ctx.Audio.Toque();
            // R4: primero se mueve el eje que libera esa palanca, el correcto o el equivocado; después la tarjeta
            animando = true;
            ActualizarEtapa();
            frenos.Liberar(freno.ejeId, freno.colorNombre, () =>
            {
                animando = false;
                if (res.ok)
                    Ctx.Nova.Consecuencia("Freno liberado", new[] { res.mensaje }, Tono.Exito, 2.5f);
                else
                {
                    Ctx.Audio.Error();
                    Sesion.AnotarIntentoFallido(new[] { (res.codigo, res.mensaje) });
                    Ctx.Nova.Consecuencia("Freno equivocado", new[] { res.mensaje }, Tono.Peligro);
                }
                ActualizarEtapa();
            });
        }

        private void ArrastrarArco(Ficha f, Pos p)
        {
            if (pausa || nav.Etapa != EtapaNavegador.Rodeo) { f.Mover(nav.PosicionArco); return; }
            var res = nav.MoverArco(p);
            if (res.choco)
            {
                f.Mover(nav.PosicionArco);
                f.Golpe();
                Ctx.Audio.Error();
                Sesion.AnotarIntentoFallido(new[] { (NavegadorDelArco.ColisionEsteril, res.mensaje) });
                Ctx.Nova.Consecuencia("Colisión con campo estéril", new[] { res.mensaje }, Tono.Peligro);
                return;
            }
            if (res.llego)
            {
                Ctx.Audio.Acierto();
                Ctx.Nova.Consecuencia("Arco en posición", new[] { res.mensaje }, Tono.Exito, 2.5f);
                ActualizarEtapa();
            }
        }

        private void VerificarManos()
        {
            if (pausa || nav.Etapa != EtapaNavegador.Manos) return;
            Ctx.Disparo();
            Sesion.SumarDosis(0.0002d, 0.8d);
            var res = nav.VerificarManos();
            DibujarMonitorManos();
            if (res.ok)
            {
                Ctx.Audio.Acierto();
                Ctx.Nova.Consecuencia("Manos fuera del haz", new[] { res.mensaje }, Tono.Exito, 2.5f);
                ActualizarEtapa();
                return;
            }
            Sesion.AnotarIntentoFallido(new[] { (res.codigo, res.mensaje) });
            Ctx.Nova.Consecuencia("Manos en el haz primario", new[] { res.mensaje }, Tono.Peligro);
        }

        private void DictarFinal(OrdenDictada orden)
        {
            if (pausa || nav.Etapa != EtapaNavegador.Dictado) return;
            dictado.MostrarRespuestaTecnologo(orden.TextoTecnologo(), orden.EsVaga);
            Ctx.Disparo();
            Sesion.SumarDosis(0.0002d, 0.8d);
            var err = nav.DictarFinal(orden);
            DibujarMonitorManos();

            if (nav.Etapa == EtapaNavegador.Completado)
            {
                Ctx.Audio.Acierto();
                Ctx.Nova.Consecuencia("Navegación completa", new[] { "Freno, rodeo estéril, manos fuera del haz y orden cerrada logrados." }, Tono.Exito, 2.5f);
                Ctx.ResolverCaso();
                return;
            }
            if (err.Count > 0)
            {
                Sesion.AnotarIntentoFallido(err);
                var msgs = new List<string>();
                foreach (var (_, m) in err) msgs.Add(m);
                Ctx.Nova.Consecuencia("Orden final imprecisa", msgs, Tono.Peligro);
                if (nav.DictadoFinal.Disparos >= nav.DictadoFinal.PresupuestoDisparos)
                {
                    nav.DictadoFinal.Reiniciar();
                    dictado.Reiniciar();
                }
            }
        }

        private void ActualizarEtapa()
        {
            if (nav == null) return;
            // Mientras se mueve el eje del freno liberado se sigue viendo la etapa 1, aunque el freno fuera el correcto
            var etapa = animando ? EtapaNavegador.Freno : nav.Etapa;
            bool esFreno = etapa == EtapaNavegador.Freno, esRodeo = etapa == EtapaNavegador.Rodeo;
            frenos.Raiz.SetActive(esFreno);
            sala.gameObject.SetActive(esRodeo);
            monitor.gameObject.SetActive(!esFreno && !esRodeo);
            panelFrenos.SetActive(etapa <= EtapaNavegador.Rodeo);
            // En el teléfono, una etapa a la vez en la columna derecha: las manos solo en la 3 y el dictado desde la 4
            panelManos.SetActive(Pantalla.Compacta ? etapa == EtapaNavegador.Manos : etapa >= EtapaNavegador.Manos);
            if (Pantalla.Compacta) dictado.gameObject.SetActive(etapa >= EtapaNavegador.Dictado);

            foreach (var b in botonesFreno) if (b != null) b.interactable = !pausa && !animando && esFreno;
            perillaAngulo.Habilitar(!pausa && etapa == EtapaNavegador.Manos);
            bVerificarManos.interactable = !pausa && etapa == EtapaNavegador.Manos;
            dictado.Habilitar(!pausa && etapa == EtapaNavegador.Dictado);

            txtEtapa.text = etapa switch
            {
                EtapaNavegador.Freno => $"ETAPA 1/4 · LIBERAR FRENO ({caso.fabricante})",
                EtapaNavegador.Rodeo => "ETAPA 2/4 · RODEAR MESA AUXILIAR EN EL PLANO",
                EtapaNavegador.Manos => $"ETAPA 3/4 · ANGULAR HAZ (MANOS A LA {caso.handsSide.ToUpperInvariant()})",
                EtapaNavegador.Dictado => $"ETAPA 4/4 · DICTADO FINAL · {caso.targetOffset}",
                _ => "COMPLETADO",
            };
            if (!esFreno && !esRodeo) DibujarMonitorManos();
        }

        private void DibujarMonitorManos()
        {
            const int N = MonitorFluoroscopico.Resolucion;
            float handSide = nav.ManosALaDerecha ? 0.45f : -0.45f;
            float shift = (float)(nav.AnguloManosGrados / 25d) * 0.45f;
            float handX = handSide + shift;

            for (int y = 0; y < N; y++)
            {
                float ny = (y / (N - 1f)) * 2f - 1f;
                for (int x = 0; x < N; x++)
                {
                    float nx = (x / (N - 1f)) * 2f - 1f;
                    if (nx * nx + ny * ny > 0.96f) { buffer[y * N + x] = 0.02f; continue; }
                    float v = 0.14f;
                    // Fractura centrada
                    if (Mathf.Abs(ny) < 0.12f && Mathf.Abs(nx) < 0.65f) v = 0.70f;
                    if (Mathf.Abs(nx) < 0.025f && Mathf.Abs(ny) < 0.14f) v = 0.22f;
                    // Dedos del cirujano desplazándose fuera del círculo al angular
                    float dx = nx - handX;
                    if (Mathf.Abs(dx) < 0.16f && ny > 0.10f && ny < 0.65f) v = Mathf.Max(v, 0.85f);
                    buffer[y * N + x] = v;
                }
            }
            monitor.Exponer(buffer);
            monitor.Revelar(1f);
            monitor.Retener(nav.ManosFueraDelHaz ? "LIH · MANOS FUERA DEL HAZ" : "LIH · MANOS EN EL CONO");
        }

        // ── Pruebas automatizadas (PuenteDePruebas; solo editor y builds de desarrollo) ──

        public IEnumerator JugarCaso(PuenteDePruebas p)
        {
            int idx = System.Array.FindIndex(caso.leyendaFrenos, f => f.ejeId == caso.requiredAxis);
            yield return p.Clic(botonesFreno[idx]);
            while (animando) yield return null; // el eje se mueve antes de la tarjeta
            var arco = sala.FichaDe("arco");
            foreach (var punto in new[] { new Pos(-0.7, -1.2), new Pos(0.3, -0.6), new Pos(0, 0) })
                yield return p.Arrastre(arco, punto);
            yield return p.Perilla(perillaAngulo, nav.ManosALaDerecha ? -15f : 15f);
            yield return p.Clic(bVerificarManos);
            yield return dictado.SimularDictado(OrdenDictada.ParsearMovimiento(caso.finalMovement),
                OrdenDictada.ParsearDireccion(caso.finalDirection), caso.finalMagnitude);
            yield return p.Esperar();
        }
    }
}
