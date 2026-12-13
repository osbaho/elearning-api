using System.Collections;
using System;
using System.Collections.Generic;
using ArcoC.Simulador.Kit;
using ArcoC.Simulador.Logica;
using ArcoC.Simulador.Nucleo;
using TMPro;
using UnityEngine;

namespace ArcoC.Simulador.Juegos.M1
{
    /// <summary>
    /// M1 MG3 «Comando Isocentro» (paso m1_s3; docs/rediseno_minijuegos.md).
    ///
    /// Verbo: dictar órdenes en bucle cerrado (K4). Cada disparo muestra la imagen fluoroscópica resultante
    /// (el trazo de fractura desplazado o superpuesto, o centrado si la orden fue exacta) y el tecnólogo
    /// repite la orden. Una orden vaga mueve el arco poco y en dirección impredecible, gastando un disparo.
    ///
    /// Casos: banco del servidor ArcoC/server/config/simulatorCases/m1_s3.json.
    /// </summary>
    public class JuegoComandoIsocentro : JuegoBase, IJugableEnPruebas
    {
        [Serializable]
        private class Caso : CasoBase
        {
            public string group;
            public string requiredMovement;
            public string requiredDirection;
            public float requiredMagnitude;
            public bool pacienteCabezaDerecha;
            public int presupuestoDisparos = 4;
        }

        [Serializable] private class Lista { public Caso[] cases; }

        private Caso[] casos;
        private Caso caso;
        private ComandoIsocentro comando;

        private MonitorFluoroscopico monitor;
        private DictadoOrdenes dictado;
        private Dosimetro dosimetro;
        private TMP_Text txtDisparos, txtOrientacion;

        private bool pausa = true;
        private readonly float[] buffer = new float[MonitorFluoroscopico.Resolucion * MonitorFluoroscopico.Resolucion];

        public override string Titulo => "Comando Isocentro";

        public override string Mision =>
            "Dicta órdenes exactas en bucle cerrado (movimiento, dirección anatómica y magnitud) para centrar " +
            "la fractura o lograr la proyección pedida dentro del presupuesto de disparos.\n\n" +
            "Las expresiones vagas («moverlo un poco», «un pelo») producen movimientos imprecisos y desperdician disparos.";

        public override float SegundosParaVerResultado => 2.2f;

        public override int CargarCasos(string json)
        {
            var todos = JsonUtility.FromJson<Lista>(json)?.cases ?? Array.Empty<Caso>();
            var validos = new List<Caso>();
            foreach (var c in todos)
                if (c != null && !string.IsNullOrEmpty(c.requiredMovement) && c.requiredMagnitude > 0) validos.Add(c);
            casos = validos.ToArray();
            return Mathf.Min(casos.Length, 3);
        }

        public override (string titulo, string contexto) DescribirCaso(int i) => (casos[i].title, casos[i].context);

        public override void Construir(RectTransform area)
        {
            // En el teléfono (Kit/Pantalla.cs) el dictado ocupa toda la columna derecha, con controles de 44 px o más, y el
            // estado y el dosímetro del paciente van debajo del monitor
            bool c = Pantalla.Compacta;
            monitor = MonitorFluoroscopico.Crear(area, new Vector2(0.02f, c ? 0.20f : 0.16f), new Vector2(0.54f, 0.98f));

            var barra = Ui.Caja("EstadoIsocentro", area, Ui.Panel, new Vector2(0.02f, 0.03f), new Vector2(c ? 0.27f : 0.54f, c ? 0.18f : 0.14f));
            if (c)
            {
                txtOrientacion = Ui.Texto("Orientacion", barra.transform, "", 24, Ui.Cian, TextAlignmentOptions.MidlineLeft,
                    new Vector2(0.04f, 0.5f), new Vector2(0.97f, 1f), negrita: true);
                txtDisparos = Ui.Texto("Disparos", barra.transform, "", 24, Ui.Claro, TextAlignmentOptions.MidlineLeft,
                    new Vector2(0.04f, 0f), new Vector2(0.97f, 0.5f), negrita: true);
            }
            else
            {
                txtOrientacion = Ui.Texto("Orientacion", barra.transform, "", 16, Ui.Cian, TextAlignmentOptions.MidlineLeft,
                    new Vector2(0.03f, 0f), new Vector2(0.60f, 1f), negrita: true);
                txtDisparos = Ui.Texto("Disparos", barra.transform, "", 18, Ui.Claro, TextAlignmentOptions.MidlineRight,
                    new Vector2(0.60f, 0f), new Vector2(0.97f, 1f), negrita: true);
            }

            dictado = DictadoOrdenes.Crear(area, "DICTADO EN BUCLE CERRADO", new Vector2(c ? 0.56f : 0.57f, c ? 0.02f : 0.24f), new Vector2(0.98f, 0.98f),
                compacta: c);
            dictado.AlDictar += AlDictar;

            dosimetro = Dosimetro.Crear(area, "DOSÍMETRO DEL PACIENTE", new Vector2(c ? 0.28f : 0.57f, 0.03f), new Vector2(c ? 0.54f : 0.98f, c ? 0.18f : 0.22f));
            dosimetro.AgregarPersona("pac", "Paciente", 10, "mGy", propia: true, tasaReferenciaClics: 0.4);
        }

        public override void EmpezarCaso(int indice)
        {
            caso = casos[indice];
            comando = new ComandoIsocentro(
                OrdenDictada.ParsearMovimiento(caso.requiredMovement),
                OrdenDictada.ParsearDireccion(caso.requiredDirection),
                caso.requiredMagnitude,
                caso.pacienteCabezaDerecha,
                caso.presupuestoDisparos > 0 ? caso.presupuestoDisparos : 4);
            Sesion.IniciarCaso(caso.id, caso.title, ComandoIsocentro.Referencia());
            dictado.Reiniciar();
            dosimetro.Reiniciar();
            Pintar(inicial: true);
        }

        public override void Pausar(bool p)
        {
            pausa = p;
            dictado?.Habilitar(!p);
        }

        public override string TextoTutor()
        {
            var mov = OrdenDictada.NombreMovimiento(comando.MovimientoObjetivo);
            var dir = OrdenDictada.NombreDireccion(comando.DireccionObjetivo);
            var uni = OrdenDictada.Unidad(comando.MovimientoObjetivo);
            return $"{caso.title}.\n" +
                   $"• Movimiento: {mov}\n" +
                   $"• Dirección anatómica: {dir}\n" +
                   $"• Magnitud: {comando.MagnitudObjetivo:0} {uni}\n" +
                   "Selecciona los tres campos y pulsa DICTAR Y DISPARAR.";
        }

        public override void AlActivarTutor()
        {
            var uni = OrdenDictada.Unidad(comando.MovimientoObjetivo);
            dictado?.MostrarMeta($"Meta: {OrdenDictada.NombreMovimiento(comando.MovimientoObjetivo)} · {OrdenDictada.NombreDireccion(comando.DireccionObjetivo)} · {comando.MagnitudObjetivo:0} {uni}");
        }

        public override string ConceptoDe(string codigo) => codigo switch
        {
            ComandoIsocentro.OrdenAmbigua => "Lenguaje estandarizado (Yeo 2014): las órdenes vagas («un pelo», «para allá») producen movimientos impredecibles y duplican los disparos.",
            ComandoIsocentro.DireccionErronea => "Dirección anatómica: cefálico, caudal, izquierda/derecha del paciente o AP→lateral evitan confusiones respecto al lado desde donde miras.",
            ComandoIsocentro.PresupuestoAgotado => "Presupuesto de disparos: planifica la magnitud antes de dictar para centrar en el menor número de exposiciones.",
            _ => codigo,
        };

        private void AlDictar(OrdenDictada orden)
        {
            if (pausa || comando == null) return;
            dictado.MostrarRespuestaTecnologo(orden.TextoTecnologo(), orden.EsVaga);
            Ctx.Disparo();
            Sesion.SumarDosis(0.0002d, 0.8d);
            dosimetro.FijarDosis("pac", Sesion.CasoEnCurso.DosisPacienteMGy);

            var errores = comando.DictarYDisparar(orden);
            Pintar(inicial: false);

            if (comando.Resuelto)
            {
                Ctx.Audio.Acierto();
                Ctx.Nova.Consecuencia("Proyección lograda",
                    new[] { $"Imagen centrada en {comando.Disparos} disparo(s) con orden cerrada." },
                    Tono.Exito, 2.2f);
                Ctx.ResolverCaso();
                return;
            }

            if (errores.Count > 0)
            {
                Sesion.AnotarIntentoFallido(errores);
                var msgs = new List<string>();
                foreach (var (_, m) in errores) msgs.Add(m);
                Ctx.Nova.Consecuencia("Orden imprecisa", msgs, Tono.Peligro);
                if (comando.Disparos >= comando.PresupuestoDisparos)
                {
                    comando.Reiniciar();
                    dictado.Reiniciar();
                    Pintar(inicial: true);
                }
            }
            else
            {
                Ctx.Audio.Toque();
                Ctx.Nova.Consecuencia("Acercándose",
                    new[] { $"Faltan aproximadamente {comando.ErrorActual:0.#} {OrdenDictada.Unidad(comando.MovimientoObjetivo)} para centrar." },
                    Tono.Info, 3f);
            }
        }

        private void Pintar(bool inicial)
        {
            txtOrientacion.text = caso.pacienteCabezaDerecha
                ? "PACIENTE: CABEZA A LA DERECHA"
                : "PACIENTE: CABEZA A LA IZQUIERDA";
            txtDisparos.text = $"DISPAROS: {comando.Disparos} / {comando.PresupuestoDisparos}";
            txtDisparos.color = comando.Disparos >= comando.PresupuestoDisparos - 1 ? Ui.Ambar : Ui.Claro;

            DibujarMonitor();
            monitor.Exponer(buffer);
            monitor.Revelar(1f);
            monitor.Retener(inicial ? "IMAGEN PREVIA AL AJUSTE" : "LIH · ÚLTIMA IMAGEN");
        }

        private void DibujarMonitor()
        {
            const int N = MonitorFluoroscopico.Resolucion;
            float errNorm = Mathf.Clamp((float)(comando.ErrorActual / Math.Max(1d, comando.MagnitudObjetivo)), -1.5f, 1.5f);
            float dirSign = comando.PacienteCabezaDerecha ? -1f : 1f;
            float ox = comando.MovimientoObjetivo == MovimientoArco.TraslacionLongitudinal ? errNorm * 0.35f * dirSign : 0f;
            float oy = comando.MovimientoObjetivo != MovimientoArco.TraslacionLongitudinal ? errNorm * 0.28f : 0f;

            for (int y = 0; y < N; y++)
            {
                float ny = (y / (N - 1f)) * 2f - 1f;
                for (int x = 0; x < N; x++)
                {
                    float nx = (x / (N - 1f)) * 2f - 1f;
                    float r2 = nx * nx + ny * ny;
                    if (r2 > 0.96f) { buffer[y * N + x] = 0.02f; continue; }

                    float v = 0.14f;
                    // Hueso / diáfisis desplazada según el error actual
                    float dx = nx - ox, dy = ny - oy;
                    if (Mathf.Abs(dy) < 0.14f && Mathf.Abs(dx) < 0.75f) v = 0.72f;
                    // Trazo de fractura (línea oscura en el centro anatómico)
                    if (Mathf.Abs(dx) < 0.03f && Mathf.Abs(dy) < 0.16f) v = 0.22f;
                    // Doble contorno si falta angulación/rotación
                    if (comando.MovimientoObjetivo != MovimientoArco.TraslacionLongitudinal && errNorm > 0.05f)
                    {
                        float dy2 = ny - oy - errNorm * 0.18f;
                        if (Mathf.Abs(dy2) < 0.10f && Mathf.Abs(dx) < 0.65f) v = Mathf.Max(v, 0.45f);
                    }
                    // Retícula de isocentro
                    if ((Mathf.Abs(nx) < 0.012f && Mathf.Abs(ny) < 0.15f) || (Mathf.Abs(ny) < 0.012f && Mathf.Abs(nx) < 0.15f))
                        v = Mathf.Lerp(v, 0.95f, 0.45f);

                    buffer[y * N + x] = v;
                }
            }
        }

        // ── Pruebas automatizadas (PuenteDePruebas; solo editor y builds de desarrollo) ──

        public IEnumerator JugarCaso(PuenteDePruebas p)
        {
            yield return dictado.SimularDictado(OrdenDictada.ParsearMovimiento(caso.requiredMovement),
                OrdenDictada.ParsearDireccion(caso.requiredDirection), caso.requiredMagnitude);
            yield return p.Esperar();
        }
    }
}
