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
    /// M5 MG1 «Hombro y Codo» (m5_s1; docs/rediseno_minijuegos.md). Reglas en Logica/LogicaM5.
    ///
    /// 1. Grashey: se angula el arco y se dispara; la interlínea glenohumeral se abre solo en el ángulo del
    ///    caso. Se usa la proyección de la última imagen.
    /// 2. Calcar: rotación dinámica del húmero bajo fluoroscopia (cada paso cuesta dosis); si el tornillo asoma,
    ///    se toca en la imagen; si no, "nada que señalar". Tocar donde no asoma ningún tornillo es una falsa alarma
    ///    (desde el 2026-12-12, F7 decisión D2).
    /// 3. Lateral de codo: flexionar el codo o retirar la mesa y rotar el arco, según el caso. Las dos opciones
    ///    tienen el mismo peso.
    ///
    /// Casos: banco del servidor ArcoC/server/config/simulatorCases/m5_s1.json.
    /// </summary>
    public class JuegoHombroYCodo : JuegoBase, IJugableEnPruebas
    {
        [Serializable] private class Caso : CasoBase { public int glenoidTiltDeg; public bool calcarBreach; public string rotationFinding; public bool elbowCanFlex; }
        [Serializable] private class Lista { public Caso[] cases; }

        private const double DosisDisparoMsv = 0.0001d, DosisPasoRotacionMsv = 0.00002d;
        private const int RotacionMinimaRevisada = 25;
        private static readonly Vector2 PuntaCalcar = new Vector2(HombroYCodo.PosPuntaCalcar.x, HombroYCodo.PosPuntaCalcar.y);
        private static readonly Vector2 BaseCalcar = new Vector2(HombroYCodo.PosBaseCalcar.x, HombroYCodo.PosBaseCalcar.y);

        private Caso[] casos;
        private Caso caso;
        private HombroYCodo hc;

        private MonitorFluoroscopico monitor;
        private VistaCodo vistaCodo;
        private Perilla pGrashey, pRotacion;
        private TMP_Text txtEstado;
        private bool pausa = true;
        private bool grasheyOk, calcarOk;
        private GameObject panelGrashey, panelRotacion, panelCodo; // solo en el teléfono: una etapa a la vez
        // Mientras se ve lo que pasa con la elección del codo: la tarjeta espera al final (regla R4)
        private bool animando;
        private int? anguloDisparado;
        private int rotacionMaxima;
        private bool silencioPerilla;
        private readonly float[] buffer = new float[MonitorFluoroscopico.Resolucion * MonitorFluoroscopico.Resolucion];

        public override string Titulo => "Hombro y Codo";
        public override string Mision =>
            "Controles de un húmero proximal y de un codo.\n\n" +
            "1. Consigue una proyección de Grashey verdadera del hombro.\n" +
            "2. Revisa los tornillos del calcar rotando el húmero y señala en la imagen cualquiera que asome. Ojo: tocar " +
            "donde no asoma ningún tornillo es una falsa alarma.\n" +
            "3. Elige cómo tomar la lateral del codo sin chocar con la mesa auxiliar.";

        public override int CargarCasos(string json)
        {
            var todos = JsonUtility.FromJson<Lista>(json)?.cases ?? Array.Empty<Caso>();
            var validos = new List<Caso>();
            foreach (var c in todos) if (c != null && c.glenoidTiltDeg >= 30) validos.Add(c);
            casos = validos.ToArray();
            return Mathf.Min(casos.Length, 3);
        }

        public override (string titulo, string contexto) DescribirCaso(int i) => (casos[i].title, casos[i].context);

        // ── Pantalla ─────────────────────────────────────────────────────────

        public override void Construir(RectTransform area)
        {
            monitor = MonitorFluoroscopico.Crear(area, new Vector2(0.02f, 0.12f), new Vector2(0.54f, 0.98f));
            monitor.AlTocar += TocarMonitor;
            // Etapa 3: el codo visto desde los pies ocupa el lugar del monitor (F7)
            vistaCodo = VistaCodo.Crear(area, new Vector2(0.02f, 0.12f), new Vector2(0.54f, 0.98f));
            txtEstado = Ui.Texto("Estado", area, "", Pantalla.Letra(16, 24), Ui.Claro, TextAlignmentOptions.MidlineLeft,
                new Vector2(0.02f, 0.02f), new Vector2(0.54f, 0.10f), negrita: true);

            if (Pantalla.Compacta)
            {
                ConstruirCompacto(area);
                return;
            }

            var der = Ui.Caja("Controles", area, Ui.Panel, new Vector2(0.56f, 0.30f), new Vector2(0.98f, 0.98f)).transform;
            pGrashey = Perilla.Crear(der, "1. Angulación del arco", 10f, 50f, 10f, 3f, v => $"{v:0}°", new Vector2(0.03f, 0.78f), new Vector2(0.97f, 0.98f));
            Ui.BotonAnclado("DispGrashey", der, "DISPARAR", Ui.Accion, DispararGrashey, new Vector2(0.03f, 0.67f), new Vector2(0.49f, 0.77f), Vector2.zero, Vector2.zero, 16);
            Ui.BotonAnclado("UsarGrashey", der, "USAR ESTA PROYECCIÓN", Ui.Boton, UsarGrashey, new Vector2(0.51f, 0.67f), new Vector2(0.97f, 0.77f), Vector2.zero, Vector2.zero, 15);

            pRotacion = Perilla.Crear(der, "2. Rotación del húmero (fluoroscopia en vivo)", -40f, 40f, 0f, 5f, v => $"{v:+0;-0;0}°", new Vector2(0.03f, 0.43f), new Vector2(0.97f, 0.63f));
            pRotacion.AlCambiar += RotarHumero;
            Ui.Texto("AyudaCalcar", der, AyudaCalcar, 14, Ui.TextoTenue, TextAlignmentOptions.MidlineLeft, new Vector2(0.03f, 0.35f), new Vector2(0.97f, 0.42f));
            Ui.BotonAnclado("CalcarNada", der, "NADA QUE SEÑALAR EN LA ROTACIÓN", Ui.Boton, () => ConfirmarCalcar(false), new Vector2(0.03f, 0.25f), new Vector2(0.97f, 0.34f), Vector2.zero, Vector2.zero, 15);

            Ui.Texto("Tit3", der, "3. LATERAL DE CODO", 15, Ui.Cian, TextAlignmentOptions.TopLeft, new Vector2(0.03f, 0.16f), new Vector2(0.97f, 0.23f), negrita: true);
            Ui.BotonAnclado("Flex", der, "FLEXIONAR EL CODO", Ui.Boton, () => ConfirmarCodo(LateralCodo.FlexionarCodo), new Vector2(0.03f, 0.03f), new Vector2(0.33f, 0.15f), Vector2.zero, Vector2.zero, 14);
            Ui.BotonAnclado("RotarArco", der, "ROTAR EL ARCO 90°", Ui.Boton, () => ConfirmarCodo(LateralCodo.RotarArco), new Vector2(0.35f, 0.03f), new Vector2(0.65f, 0.15f), Vector2.zero, Vector2.zero, 14);
            Ui.BotonAnclado("ArcCodo", der, "RETIRAR LA MESA Y ROTAR EL ARCO", Ui.Boton, () => ConfirmarCodo(LateralCodo.RetirarMesaYRotar), new Vector2(0.67f, 0.03f), new Vector2(0.97f, 0.15f), Vector2.zero, Vector2.zero, 14);
        }

        private const string AyudaCalcar = "Si un tornillo asoma, tócalo en la imagen. Tocar donde no asoma es una falsa alarma.";

        /// <summary>
        /// Teléfono (Kit/Pantalla.cs): cada etapa tiene toda la columna derecha, con perillas compactas y botones de 44 px
        /// o más. <see cref="Pintar"/> muestra la de la etapa en curso.
        /// </summary>
        private void ConstruirCompacto(RectTransform area)
        {
            const float T = Pantalla.Tactil;
            var der = Ui.Caja("Controles", area, Ui.Panel, new Vector2(0.56f, 0.02f), new Vector2(0.98f, 0.98f)).transform;

            panelGrashey = Ui.Rect("Grashey", der, Vector2.zero, Vector2.one).gameObject;
            var pg = panelGrashey.transform;
            pGrashey = Perilla.CrearCompacta(pg, "1. Angulación del arco", 10f, 50f, 10f, 3f, v => $"{v:0}°", 0.03f, 0.97f, 12f, 180f);
            Pantalla.BotonAbajo("DispGrashey", pg, "DISPARAR", Ui.Accion, DispararGrashey, 0.03f, 0.49f);
            Pantalla.BotonAbajo("UsarGrashey", pg, "USAR ESTA PROYECCIÓN", Ui.Boton, UsarGrashey, 0.51f, 0.97f);

            panelRotacion = Ui.Rect("Rotacion", der, Vector2.zero, Vector2.one).gameObject;
            var pr = panelRotacion.transform;
            pRotacion = Perilla.CrearCompacta(pr, "2. Rotación del húmero (fluoroscopia en vivo)", -40f, 40f, 0f, 5f, v => $"{v:+0;-0;0}°",
                0.03f, 0.97f, 12f, 180f);
            pRotacion.AlCambiar += RotarHumero;
            Pantalla.Texto("AyudaCalcar", pr, AyudaCalcar, 22, Ui.TextoTenue, TextAlignmentOptions.TopLeft, 0.03f, 0.97f, 204f, 84f);
            Pantalla.BotonAbajo("CalcarNada", pr, "NADA QUE SEÑALAR EN LA ROTACIÓN", Ui.Boton, () => ConfirmarCalcar(false), 0.03f, 0.97f);

            // Las tres opciones, una debajo de otra: terminan a 444 del borde
            panelCodo = Ui.Rect("Codo", der, Vector2.zero, Vector2.one).gameObject;
            var pc = panelCodo.transform;
            Pantalla.Texto("Tit3", pc, "3. LATERAL DE CODO", 24, Ui.Cian, TextAlignmentOptions.TopLeft, 0.03f, 0.97f, 12f, 36f, negrita: true);
            Pantalla.Boton("Flex", pc, "FLEXIONAR EL CODO", Ui.Boton, () => ConfirmarCodo(LateralCodo.FlexionarCodo), 0.03f, 0.97f, 60f);
            Pantalla.Boton("RotarArco", pc, "ROTAR EL ARCO 90°", Ui.Boton, () => ConfirmarCodo(LateralCodo.RotarArco), 0.03f, 0.97f, 72f + T);
            Pantalla.Boton("ArcCodo", pc, "RETIRAR LA MESA Y ROTAR EL ARCO", Ui.Boton, () => ConfirmarCodo(LateralCodo.RetirarMesaYRotar),
                0.03f, 0.97f, 84f + 2f * T);
        }

        public override void EmpezarCaso(int indice)
        {
            caso = casos[indice];
            hc = new HombroYCodo(caso.glenoidTiltDeg, caso.calcarBreach, caso.elbowCanFlex);
            Sesion.IniciarCaso(caso.id, caso.title, HombroYCodo.Referencia());
            grasheyOk = calcarOk = animando = false;
            vistaCodo.Reiniciar();
            anguloDisparado = null;
            rotacionMaxima = 0;
            silencioPerilla = true;
            pGrashey.Fijar(10f);
            pRotacion.Fijar(0f);
            silencioPerilla = false;
            pGrashey.OcultarMeta();
            monitor.Limpiar();
            Pintar();
        }

        public override void Pausar(bool p) { pausa = p; }

        // ── Tutor y cierre ───────────────────────────────────────────────────

        public override string TextoTutor() =>
            $"{caso.title}.\n1. Grashey: angula a ~{caso.glenoidTiltDeg}° (la franja verde), dispara y usa la proyección cuando la interlínea se vea abierta.\n" +
            $"2. Rota el húmero al menos ±{RotacionMinimaRevisada}°: {caso.rotationFinding}\n" +
            $"3. Codo: {(caso.elbowCanFlex ? "se puede flexionar: flexiónalo y deja el arco quieto" : "no se puede flexionar: retira la mesa y rota el arco")}. Rotar el arco con la mesa puesta choca.";

        public override void AlActivarTutor() => pGrashey.MostrarMeta(caso.glenoidTiltDeg - 5f, caso.glenoidTiltDeg + 5f);

        public override string ConceptoDe(string codigo) => codigo switch
        {
            HombroYCodo.FalsoApHombro => "Grashey verdadera: angula hasta abrir la interlínea glenohumeral (30–45° según la inclinación de la glena).",
            HombroYCodo.CalcarOmitido => "Rotación dinámica: los tornillos del calcar se comprueban rotando el húmero; el que asoma solo se ve en algún ángulo.",
            HombroYCodo.ColisionCodo => "Lateral de codo: si es seguro, se flexiona el codo; si no, se retira la mesa auxiliar antes de rotar el arco.",
            HombroYCodo.FalsaAlarma => "Criterio, no toques al azar: se señala solo la punta que se ve salir de la cabeza humeral; los tornillos dentro del hueso están bien.",
            _ => codigo,
        };

        // ── Mecánica ─────────────────────────────────────────────────────────

        private void DispararGrashey()
        {
            if (pausa || grasheyOk) return;
            Ctx.Disparo();
            Sesion.SumarDosis(DosisDisparoMsv, 0.5d);
            anguloDisparado = Mathf.RoundToInt(pGrashey.Valor);
            PintarHombro(anguloDisparado.Value, 0);
            Pintar();
        }

        private void UsarGrashey()
        {
            if (pausa || grasheyOk) return;
            if (anguloDisparado == null)
            {
                Ctx.Nova.Consecuencia("Sin imagen", new[] { "Dispara antes de decidir: la proyección se juzga en la imagen." }, Tono.Info, 3f);
                return;
            }
            hc.AnguloGrasheyDeg = anguloDisparado.Value;
            var res = hc.VerificarGrashey();
            if (res.ok) { grasheyOk = true; Ctx.Audio.Toque(); Ctx.Nova.Consecuencia("Grashey", new[] { res.mensaje }, Tono.Exito, 2.5f); Pintar(); return; }
            Fallo(res.codigo, res.mensaje, "Grashey superpuesta");
        }

        private void RotarHumero(float v)
        {
            if (silencioPerilla || hc == null) return;
            if (pausa || !grasheyOk || calcarOk) return;
            hc.RotacionHumeroDeg = Mathf.RoundToInt(v);
            rotacionMaxima = Mathf.Max(rotacionMaxima, Mathf.Abs(hc.RotacionHumeroDeg));
            Sesion.SumarDosis(DosisPasoRotacionMsv, 0.1d);
            PintarHombro(hc.AnguloGrasheyDeg, hc.RotacionHumeroDeg);
            Pintar();
        }

        private void TocarMonitor(Vector2 p)
        {
            if (pausa || !grasheyOk || calcarOk) return;
            switch (hc.ClasificarToque(p.x, p.y))
            {
                case HombroYCodo.Toque.SobreLaPunta:
                    ConfirmarCalcar(true);
                    return;
                case HombroYCodo.Toque.CercaDeLaPunta:
                    Ctx.Nova.Consecuencia("Toque fuera de la punta", new[] { "Toca justo sobre la punta del tornillo que asoma." }, Tono.Info, 3f);
                    return;
                case HombroYCodo.Toque.FueraDelCampo:
                    return;
                default:
                    var res = HombroYCodo.EvaluarFalsaAlarma();
                    Fallo(res.codigo, res.mensaje, "Falsa alarma");
                    return;
            }
        }

        private void ConfirmarCalcar(bool senalo)
        {
            if (pausa || !grasheyOk || calcarOk) return;
            if (!senalo && rotacionMaxima < RotacionMinimaRevisada)
            {
                Ctx.Nova.Consecuencia("Rotación incompleta", new[] { "Rota el húmero en todo su rango antes de dar por revisado el calcar." }, Tono.Info, 3f);
                return;
            }
            Ctx.Disparo();
            var res = hc.EvaluarCalcar(senalo, senalo);
            if (res.ok) { calcarOk = true; Ctx.Audio.Toque(); Ctx.Nova.Consecuencia("Calcar", new[] { res.mensaje }, Tono.Exito, 2.5f); Pintar(); return; }
            Fallo(res.codigo, res.mensaje, "Tornillo del calcar");
        }

        private void ConfirmarCodo(LateralCodo eleccion)
        {
            if (pausa || animando || !calcarOk) return;
            var res = hc.EvaluarLateralCodo(eleccion);
            // Se dispara solo si se llega a tomar la imagen: no con el arco contra la mesa ni con el codo que no se flexiona
            bool hayImagen = eleccion == LateralCodo.RetirarMesaYRotar || (eleccion == LateralCodo.FlexionarCodo && hc.CodoPuedeFlexionar);
            Ctx.Audio.Toque();
            // R4: primero se ve lo que pasa (el codo que gira, el choque o la mesa que sale); después la tarjeta
            animando = true;
            vistaCodo.Mostrar(eleccion, hc.CodoPuedeFlexionar, () =>
            {
                animando = false;
                if (hayImagen)
                {
                    Ctx.Disparo();
                    Sesion.SumarDosis(DosisDisparoMsv, 0.5d);
                }
                if (res.ok)
                {
                    Ctx.Audio.Acierto();
                    Ctx.Nova.Consecuencia("Lateral de codo", new[] { res.mensaje }, Tono.Exito, 2.5f);
                    Ctx.ResolverCaso();
                    return;
                }
                Fallo(res.codigo, res.mensaje, "Lateral de codo");
            });
        }

        private void Fallo(string codigo, string mensaje, string titulo)
        {
            Ctx.Audio.Error();
            Sesion.AnotarIntentoFallido(new[] { (codigo, mensaje) });
            Ctx.Nova.Consecuencia(titulo, new[] { mensaje }, Tono.Peligro);
        }

        // ── Pintura ──────────────────────────────────────────────────────────

        private void PintarHombro(int angulo, int rotacion)
        {
            // La interlínea se abre cuando el ángulo coincide con la inclinación de la glena del caso
            float abierta = Mathf.Clamp01(1f - Mathf.Abs(angulo - hc.InclinacionGlenaDeg) / 12f);
            float sep = Mathf.Lerp(-0.06f, 0.14f, abierta);
            bool tornillo = hc.PerforacionCalcar && Mathf.Abs(rotacion) >= 25;
            MonitorComun.Renderizar(monitor, buffer, (x, y) =>
            {
                float cab = ((x - 0.15f) * (x - 0.15f) + y * y) < 0.18f ? 0.72f : 0.14f;
                float glena = Mathf.Abs(x + 0.35f + sep) < 0.08f && Mathf.Abs(y) < 0.45f ? 0.68f : 0f;
                float v = Mathf.Max(cab, glena);
                if (cab > 0.5f && glena > 0f) v = 0.85f; // superposición: banda más densa
                for (int i = 0; i < 3; i++)
                    if (MonitorComun.Capsula(x, y, 0.55f, -0.3f + i * 0.2f, 0.05f + rotacion * 0.002f, -0.2f + i * 0.18f, 0.03f) < 0f) v = 0.95f;
                if (tornillo && MonitorComun.Capsula(x, y, BaseCalcar.x, BaseCalcar.y, PuntaCalcar.x, PuntaCalcar.y, 0.035f) < 0f) v = 0.96f;
                return v;
            }, "HOMBRO AP");
        }

        private void Pintar()
        {
            string etapa = !grasheyOk ? "Etapa 1 de 3: Grashey" : !calcarOk ? $"Etapa 2 de 3: calcar (rotación revisada hasta {rotacionMaxima}°)" : "Etapa 3 de 3: lateral de codo";
            vistaCodo.Raiz.SetActive(calcarOk);
            monitor.gameObject.SetActive(!calcarOk);
            if (panelGrashey != null)
            {
                panelGrashey.SetActive(!grasheyOk);
                panelRotacion.SetActive(grasheyOk && !calcarOk);
                panelCodo.SetActive(calcarOk);
            }
            txtEstado.text = etapa + (anguloDisparado != null && !grasheyOk ? $" · última imagen a {anguloDisparado}°" : "");
        }

        // ── Pruebas automatizadas (PuenteDePruebas; solo editor y builds de desarrollo) ──

        public IEnumerator JugarCaso(PuenteDePruebas p)
        {
            yield return p.Perilla(pGrashey, caso.glenoidTiltDeg);
            DispararGrashey();
            yield return p.Esperar();
            UsarGrashey();
            yield return p.Esperar();
            yield return p.Perilla(pRotacion, -30f);
            yield return p.Perilla(pRotacion, 30f);
            if (hc.PerforacionCalcar) yield return p.Toque(monitor, PuntaCalcar);
            else ConfirmarCalcar(false);
            yield return p.Esperar();
            ConfirmarCodo(caso.elbowCanFlex ? LateralCodo.FlexionarCodo : LateralCodo.RetirarMesaYRotar);
            yield return p.Esperar();
        }
    }
}
