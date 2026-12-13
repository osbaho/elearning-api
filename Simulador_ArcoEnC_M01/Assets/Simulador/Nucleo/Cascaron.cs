using System;
using System.Collections;
using ArcoC.Simulador.Kit;
using ArcoC.Simulador.Logica;
using CArmSimulator.UI;
using CArmSimulator.Web;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace ArcoC.Simulador.Nucleo
{
    /// <summary>
    /// Escena única del simulador nuevo (docs/rediseno_minijuegos.md, etapa F0).
    ///
    /// Al arrancar decide qué abrir:
    /// - Lanzado por la plataforma con un paso registrado → lo juega aquí.
    /// - Lanzado por la plataforma con un paso que este build no tiene → un aviso (las escenas ModuloNN ya no existen).
    /// - Sin plataforma: en el editor y en builds de desarrollo, un menú de pruebas; en producción, un aviso.
    ///
    /// Durante la partida arma la barra superior, el área del minijuego, la Dra. Nova, el juice y el cierre,
    /// aplica las reglas comunes (SesionDeJuego) y envía el resultado con el contrato de siempre.
    /// </summary>
    public class Cascaron : MonoBehaviour
    {
        public const string NombreEscena = "Simulador";
        private const float LecturaTutorSegundos = 15f;

        private RectTransform raiz;
        private RectTransform area;
        private RectTransform menu;
        private TMP_Text barraTitulo, barraCaso, barraTiempo, barraPuntaje, barraDosis;
        // Tamaño máximo del título del juego y del caso en la barra (Ui.EnUnaLinea los achica si no caben). En el
        // diseño compacto para teléfono, más grandes (Kit/Pantalla.cs)
        private static int TamanoTitulo => Pantalla.Letra(26, 34);
        private static int TamanoCaso => Pantalla.Letra(22, 28);
        private bool dosisSucia;
        private float proximaDosis;
        private int disparosPintados;
        private HudJuice juice;
        private TarjetaNova nova;
        private Cierre cierre;
        private AudioSimulador audioSim;
        private Button botonSonido;

        private RegistroDeJuegos.Entrada entrada;
        private JuegoBase juego;
        private SesionDeJuego sesion;
        private bool jugando;
        private int ultimoSegundo = -1;

        // Para PuenteDePruebas (solo editor y builds de desarrollo)
        public JuegoBase JuegoActual => juego;
        public SesionDeJuego SesionActual => sesion;
        public TarjetaNova NovaActual => nova;

        private void Start()
        {
            AsegurarEventSystem();
            ConstruirLienzo();
            PuenteDePruebas.Crear(this);

            if (WebLaunchContext.IsPlatformLaunch)
            {
                var e = RegistroDeJuegos.Buscar(WebLaunchContext.StepId);
                if (e != null) Lanzar(e);
                else PasoSinMinijuego();
                return;
            }
            MostrarMenu();
        }

        private void OnDestroy()
        {
            if (PuentePlataforma.Instance != null) PuentePlataforma.Instance.PhaseAcknowledged -= AlConfirmarPlataforma;
        }

        private void Update()
        {
            if (sesion == null) return;
            if (jugando && !nova.ModalAbierto) sesion.Avanzar(Time.deltaTime);
            int s = Mathf.FloorToInt((float)sesion.Segundos);
            if (s != ultimoSegundo)
            {
                ultimoSegundo = s;
                barraTiempo.text = Ui.Tiempo(sesion.Segundos);
            }
            if (dosisSucia && Time.unscaledTime >= proximaDosis) PintarDosis();
        }

        /// <summary>
        /// Botón de la barra superior para silenciar el juego. Dice el estado en palabras («Sonido: no»), porque la
        /// fuente no trae íconos. Suelta la selección al pulsarlo: si quedara seleccionado, la barra espaciadora del
        /// pedal también lo activaría.
        /// </summary>
        private void AlternarSonido()
        {
            audioSim.Silenciar(!audioSim.Silenciado);
            PintarBotonSonido();
            if (!audioSim.Silenciado) audioSim.Toque();
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
        }

        private void PintarBotonSonido() => Ui.EtiquetaDe(botonSonido, audioSim.Silenciado ? "Sonido: no" : "Sonido: sí");

        /// <summary>
        /// Dosis y disparos siempre a la vista (pilar 3), también en los juegos sin dosímetro propio. Se repinta como
        /// mucho cuatro veces por segundo: en la cirugía continua (Centinela) la dosis cambia en cada cuadro.
        /// </summary>
        private void PintarDosis()
        {
            dosisSucia = false;
            proximaDosis = Time.unscaledTime + 0.25f;
            if (sesion == null) { barraDosis.text = ""; return; }
            int n = sesion.DisparosTotales;
            barraDosis.text = $"Tu dosis: {Cierre.FormatoDosis(sesion.DosisOperadorMsv)} · {n} {(n == 1 ? "disparo" : "disparos")}";
            if (n > disparosPintados) juice.Pulso(barraDosis.rectTransform);
            disparosPintados = n;
        }

        // ── Enrutamiento ─────────────────────────────────────────────────────

        /// <summary>
        /// La plataforma pidió un paso que este build no tiene registrado (por ejemplo, un build viejo con una
        /// malla nueva). Desde F5 no hay escenas antiguas a las que volver: se avisa y no se juega.
        /// </summary>
        private void PasoSinMinijuego()
        {
            CArmSimulator.Core.Log.Warn($"[Cascaron] El paso {WebLaunchContext.StepId} no está en RegistroDeJuegos.");
            nova.Modal("No se pudo abrir el minijuego",
                $"El paso {WebLaunchContext.StepId} no tiene minijuego en este build. Vuelve al curso e inténtalo de nuevo; si sigue igual, avisa a soporte.",
                "", null, Tono.Peligro);
        }

        private void MostrarMenu()
        {
            // Con Ui.EnUnaLinea y no con .text: el título del juego anterior pudo dejar un máximo más chico
            Ui.EnUnaLinea(barraTitulo, "SIMULADOR ARCO EN C", TamanoTitulo);
            Ui.EnUnaLinea(barraCaso, "", TamanoCaso);
            barraDosis.text = "";
            menu.gameObject.SetActive(true);
            bool desarrollo = Application.isEditor || Debug.isDebugBuild;
            if (!desarrollo)
            {
                Ui.Texto("Aviso", menu, "Abre el simulador desde el curso de la plataforma: cada partida recibe sus casos clínicos al empezar.",
                    28, Ui.Claro, TextAlignmentOptions.Center, new Vector2(0.15f, 0.3f), new Vector2(0.85f, 0.7f));
                return;
            }

            Ui.Texto("Titulo", menu, "MENÚ DE PRUEBAS (solo editor y builds de desarrollo)", 26, Ui.Cian, TextAlignmentOptions.TopLeft,
                new Vector2(0.1f, 0.82f), new Vector2(0.9f, 0.92f), negrita: true);
            // Dos columnas de 8: caben los 15 pasos
            var juegos = new System.Collections.Generic.List<RegistroDeJuegos.Entrada>(RegistroDeJuegos.Disponibles());
            juegos.Sort((a, b) => string.CompareOrdinal(a.Paso, b.Paso));
            for (int i = 0; i < juegos.Count; i++)
            {
                var capturada = juegos[i];
                float x0 = i < 8 ? 0.05f : 0.52f, y1 = 0.80f - (i % 8) * 0.095f;
                Ui.BotonAnclado("Juego_" + capturada.Paso, menu, $"{capturada.Paso} · {capturada.Nombre}", Ui.Accion, () => Lanzar(capturada),
                    new Vector2(x0, y1 - 0.08f), new Vector2(x0 + 0.43f, y1), Vector2.zero, Vector2.zero, 18);
            }
        }

        // ── Partida ──────────────────────────────────────────────────────────

        private void Lanzar(RegistroDeJuegos.Entrada e)
        {
            entrada = e;
            menu.gameObject.SetActive(false);
            var go = new GameObject("Juego_" + e.Paso);
            go.transform.SetParent(transform, false);
            juego = e.Crear(go);
            Ui.EnUnaLinea(barraTitulo, juego.Titulo.ToUpperInvariant(), TamanoTitulo);
            Ui.EnUnaLinea(barraCaso, "Preparando los casos…", TamanoCaso);

            if (!string.IsNullOrEmpty(juego.CasosIncorporados))
            {
                Iniciar(juego.CasosIncorporados);
                return;
            }
            CaseSession.Require(e.Paso, Iniciar, motivo =>
                nova.Modal("No hay casos para esta partida", motivo, "", null, Tono.Peligro));
        }

        private void Iniciar(string casosJson)
        {
            int n;
            try { n = juego.CargarCasos(casosJson); }
            catch (Exception ex)
            {
                Debug.LogError($"[Cascaron] Casos inválidos para {entrada.Paso}: {ex}");
                n = 0;
            }
            if (n < 1)
            {
                nova.Modal("Casos inválidos", "La partida no trae casos que este minijuego pueda leer. Vuelve al curso e inténtalo de nuevo.", "", null, Tono.Peligro);
                return;
            }

            sesion = new SesionDeJuego(n);
            sesion.DosisCambio += (_, __) => dosisSucia = true;
            sesion.PuntajeCambio += (nuevo, _) => juice.ScoreChanged(nuevo, ReglasDePuntaje.PuntajeMaximo);
            sesion.IntentoFallido += (_, penalizacion) =>
            {
                juice.ErrorRecorded(penalizacion);
                audioSim.Error();
            };
            sesion.TutorSolicitado += () => StartCoroutine(MostrarTutor());

            juego.Preparar(new ContextoDeJuego(sesion, nova, audioSim, ResolverCaso, () => { juice.XRayShot(); dosisSucia = true; }));
            juego.Construir(area);
            // Las chispas del disparo salen del monitor del juego; sin monitor (juegos de sala), la dispersión basta
            var monitor = area.GetComponentInChildren<MonitorFluoroscopico>(true);
            juice.ApuntarDisparo(monitor != null ? (RectTransform)monitor.transform : null);
            juice.ResetScore(0, ReglasDePuntaje.PuntajeMaximo);
            disparosPintados = 0;
            PintarDosis();
            juego.Pausar(true);

            string reglas =
                $"Son {n} casos. Cada disparo suma dosis al paciente y a ti: resuelve con los disparos justos.\n" +
                $"Un intento fallido resta {ReglasDePuntaje.Penalizacion} puntos; al tercero en un mismo caso te acompaña el tutor.\n" +
                $"Apruebas con {ReglasDePuntaje.PuntajeAprobacion} de {ReglasDePuntaje.PuntajeMaximo}.";
            nova.Modal(juego.Titulo, juego.Mision + "\n\n" + reglas, "EMPEZAR", () => PresentarCaso(0));
        }

        private void PresentarCaso(int i)
        {
            var (titulo, contexto) = juego.DescribirCaso(i);
            Ui.EnUnaLinea(barraCaso, $"CASO {i + 1}/{sesion.TotalCasos} · {titulo}", TamanoCaso);
            nova.Modal($"Caso {i + 1} de {sesion.TotalCasos}: {titulo}", contexto, "ATENDER EL CASO", () =>
            {
                juego.EmpezarCaso(i);
                if (sesion.IndiceCaso != i) Debug.LogError($"[Cascaron] {entrada.Paso}: EmpezarCaso({i}) no llamó a Sesion.IniciarCaso.");
                jugando = true;
                juego.Pausar(false);
            });
        }

        private void ResolverCaso()
        {
            if (!jugando) return;
            jugando = false;
            // Sin más acciones del caso mientras se ve el acierto (un disparo extra no debe contar como error)
            juego.Pausar(true);
            var r = sesion.ResolverCaso();
            audioSim.CasoResuelto();
            StartCoroutine(TrasCasoResuelto(r));
        }

        private IEnumerator TrasCasoResuelto(ResultadoCaso r)
        {
            // Que se vea el acierto en la escena antes de tapar con la tarjeta
            yield return new WaitForSecondsRealtime(juego.SegundosParaVerResultado);
            string referencia = r.Referencia.Disparos > 0
                ? $"\nDisparos: {r.Disparos} (un experto usa {r.Referencia.Disparos})."
                : $"\nDisparos: {r.Disparos}.";
            string cuerpo = $"Bien resuelto.{referencia}\nBono de eficiencia: +{r.Bono} de {ReglasDePuntaje.BonoMaximo}.";
            if (sesion.QuedanCasos)
                nova.Modal("Caso resuelto", cuerpo, "SIGUIENTE CASO", () => PresentarCaso(sesion.IndiceCaso + 1), Tono.Exito);
            else
                nova.Modal("Caso resuelto", cuerpo, "VER RESULTADO", Finalizar, Tono.Exito);
        }

        private IEnumerator MostrarTutor()
        {
            // Primero la consecuencia del tercer error; luego el tutor
            yield return new WaitForSecondsRealtime(1.6f);
            if (!jugando) yield break;
            juego.Pausar(true);
            sesion.CongelarTiempo(true);
            audioSim.Tutor();
            nova.Tutor("Tutor: repasemos este caso", juego.TextoTutor(), LecturaTutorSegundos, () =>
            {
                sesion.CongelarTiempo(false);
                juego.AlActivarTutor();
                juego.Pausar(false);
            });
        }

        private void Finalizar()
        {
            sesion.Terminar();
            audioSim.Cierre(sesion.Aprobada);
            juice.PhaseCompleted(sesion.Aprobada, sesion.Puntaje, ReglasDePuntaje.PuntajeMaximo);
            Reportar();
            StartCoroutine(MostrarCierre());
        }

        private IEnumerator MostrarCierre()
        {
            yield return new WaitForSecondsRealtime(2.0f);
            Action volver = WebLaunchContext.IsPlatformLaunch ? null : (Action)(() => SceneManager.LoadScene(NombreEscena));
            cierre.Mostrar(sesion, juego.Titulo, juego.ConceptoDe, volver);
            if (ultimoEstado.texto != null) cierre.EstadoPlataforma(ultimoEstado.texto, ultimoEstado.tono);
        }

        private (string texto, Tono tono) ultimoEstado;

        private void Reportar()
        {
            if (!WebLaunchContext.IsPlatformLaunch)
            {
                ultimoEstado = ("Modo local: el resultado no se registra en la plataforma.", Tono.Info);
                return;
            }
            var bridge = PuentePlataforma.Instance;
            if (bridge == null)
            {
                ultimoEstado = ("No se pudo contactar a la plataforma: el resultado no se registró.", Tono.Peligro);
                return;
            }
            bridge.PhaseAcknowledged -= AlConfirmarPlataforma;
            bridge.PhaseAcknowledged += AlConfirmarPlataforma;
            bridge.NotifyPhaseResult(ReportePlataforma.Construir(sesion, WebLaunchContext.StepId, WebLaunchContext.Phase));
            ultimoEstado = ("Enviando tu resultado a la plataforma…", Tono.Info);
        }

        private void AlConfirmarPlataforma(HostMessage ack)
        {
            if (ack == null || ack.attemptId != WebLaunchContext.AttemptId) return;
            ultimoEstado = ReportePlataforma.DescribirConfirmacion(ack);
            cierre.EstadoPlataforma(ultimoEstado.texto, ultimoEstado.tono);
        }

        // ── Construcción ─────────────────────────────────────────────────────

        private static void AsegurarEventSystem()
        {
            if (EventSystem.current != null || FindAnyObjectByType<EventSystem>() != null) return;
            new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
        }

        private void ConstruirLienzo()
        {
            var lienzoGo = new GameObject("Lienzo", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            lienzoGo.transform.SetParent(transform, false);
            var lienzo = lienzoGo.GetComponent<Canvas>();
            lienzo.renderMode = RenderMode.ScreenSpaceOverlay;
            var escalador = lienzoGo.GetComponent<CanvasScaler>();
            escalador.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            escalador.referenceResolution = new Vector2(1920f, 1080f);
            escalador.matchWidthOrHeight = 0.5f;
            raiz = (RectTransform)lienzoGo.transform;

            Ui.Caja("Fondo", raiz, new Color(0.02f, 0.06f, 0.09f, 1f), Vector2.zero, Vector2.one);

            // En el teléfono la barra es más alta: cabe el botón de sonido de 44 px o más (Kit/Pantalla.cs)
            bool compacta = Pantalla.Compacta;
            float altoBarra = compacta ? Pantalla.AltoBarraCompacta : 72f;
            var barra = Ui.Caja("Barra", raiz, Ui.Fondo, new Vector2(0f, 1f), Vector2.one, new Vector2(0f, -altoBarra), Vector2.zero);
            Ui.Caja("Linea", barra.transform, new Color(Ui.Cian.r, Ui.Cian.g, Ui.Cian.b, 0.45f), Vector2.zero, new Vector2(1f, 0f), Vector2.zero, new Vector2(0f, 2f));
            barraTitulo = Ui.Texto("Titulo", barra.transform, "", TamanoTitulo, Ui.Cian, TextAlignmentOptions.MidlineLeft,
                Vector2.zero, new Vector2(0.24f, 1f), new Vector2(28f, 0f), Vector2.zero, negrita: true);
            // En una línea: con el botón de sonido el título tiene menos ancho, y «MUÑECA Y MANOS FUERA DEL HAZ» se partía
            // en dos pegadas al borde. Sin corte de línea, el tamaño automático lo achica (hasta 18)
            barraTitulo.textWrappingMode = TextWrappingModes.NoWrap;
            // En el teléfono empieza en 34: sin bajar el mínimo, «MUÑECA Y MANOS FUERA DEL HAZ» no cabía en 26 y se cortaba
            if (compacta) barraTitulo.fontSizeMin = 20;
            // 16 de margen a cada lado: un título largo y el caso se tocaban («…DEL HAZCASO 1/3…»), y el caso con la dosis,
            // sobre todo con las letras del teléfono. EnUnaLinea mide la caja con el margen
            barraCaso = Ui.Texto("Caso", barra.transform, "", TamanoCaso, Ui.Claro, TextAlignmentOptions.Center,
                new Vector2(0.24f, 0f), new Vector2(0.57f, 1f), new Vector2(16f, 0f), new Vector2(-16f, 0f));
            // Igual que el título: con el ancho de ahora, los casos de títulos largos (los de Hombro y Codo y uno de
            // Desafío Espinal) no caben en 22 y se partían en dos. En una línea, el tamaño automático los achica un poco
            barraCaso.textWrappingMode = TextWrappingModes.NoWrap;
            if (compacta) barraCaso.fontSizeMin = 16;
            barraDosis = Ui.Texto("Dosis", barra.transform, "", Pantalla.Letra(20, 26), Ui.Claro, TextAlignmentOptions.MidlineRight,
                new Vector2(0.57f, 0f), new Vector2(0.74f, 1f));
            barraTiempo = Ui.Texto("Tiempo", barra.transform, "00:00", Pantalla.Letra(24, 30), Ui.TextoTenue, TextAlignmentOptions.MidlineRight,
                new Vector2(0.74f, 0f), new Vector2(0.80f, 1f));
            barraPuntaje = Ui.Texto("Puntaje", barra.transform, "", Pantalla.Letra(26, 34), Ui.Claro, TextAlignmentOptions.MidlineRight,
                new Vector2(0.80f, 0f), new Vector2(0.905f, 1f), Vector2.zero, Vector2.zero, negrita: true);
            barraPuntaje.enableAutoSizing = false;

            area = Ui.Rect("Area", raiz, Vector2.zero, Vector2.one, Vector2.zero, new Vector2(0f, -altoBarra));
            menu = Ui.Rect("Menu", raiz, Vector2.zero, Vector2.one, Vector2.zero, new Vector2(0f, -altoBarra));
            menu.gameObject.SetActive(false);

            audioSim = AudioSimulador.Crear(transform);
            float margenSonido = compacta ? (altoBarra - Pantalla.Tactil) / 2f : 13f;
            botonSonido = Ui.BotonAnclado("Sonido", barra.transform, "", Ui.Boton, AlternarSonido,
                new Vector2(0.905f, 0f), Vector2.one, new Vector2(12f, margenSonido), new Vector2(compacta ? -12f : -28f, -margenSonido),
                compacta ? 24 : 18);
            PintarBotonSonido();
            juice = raiz.gameObject.AddComponent<HudJuice>();
            juice.Setup(raiz, barraPuntaje, area, area);
            nova = TarjetaNova.Crear(raiz);
            cierre = Cierre.Crear(raiz);
        }
    }
}
