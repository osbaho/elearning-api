using System;
using System.Collections;
using ArcoC.Simulador.Kit;
using ArcoC.Simulador.Logica;
using CArmSimulator.Scorm;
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
    /// - Lanzado por la plataforma y el paso tiene minijuego nuevo → lo juega aquí.
    /// - Lanzado por la plataforma y el paso aún no migró → abre su escena antigua (ModuloNN).
    /// - Sin plataforma: en el editor y en builds de desarrollo, un menú de pruebas; en producción, un aviso.
    ///
    /// Durante la partida arma la barra superior, el área del minijuego, la Dra. Nova, el juice y el cierre,
    /// aplica las reglas comunes (SesionDeJuego) y envía el resultado con el contrato de siempre.
    /// </summary>
    public class Cascaron : MonoBehaviour
    {
        public const string NombreEscena = "Simulador";
        private const float LecturaTutorSegundos = 15f;
        private static readonly string[] EscenasAntiguas = { "Modulo01", "Modulo02", "Modulo03", "Modulo04", "Modulo05" };

        private RectTransform raiz;
        private RectTransform area;
        private RectTransform menu;
        private TMP_Text barraTitulo, barraCaso, barraTiempo, barraPuntaje;
        private HudJuice juice;
        private TarjetaNova nova;
        private Cierre cierre;
        private AudioSimulador audioSim;

        private RegistroDeJuegos.Entrada entrada;
        private JuegoBase juego;
        private SesionDeJuego sesion;
        private bool jugando;
        private int ultimoSegundo = -1;

        private void Start()
        {
            AsegurarEventSystem();
            ConstruirLienzo();

            if (WebLaunchContext.IsPlatformLaunch)
            {
                var e = RegistroDeJuegos.Buscar(WebLaunchContext.StepId);
                if (e != null)
                {
                    ScormBridge.Instance?.ReportInitialize();
                    Lanzar(e);
                }
                else AbrirEscenaAntigua(WebLaunchContext.SceneName);
                return;
            }
            MostrarMenu();
        }

        private void OnDestroy()
        {
            if (ScormBridge.Instance != null) ScormBridge.Instance.PhaseAcknowledged -= AlConfirmarPlataforma;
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
        }

        // ── Enrutamiento ─────────────────────────────────────────────────────

        private void AbrirEscenaAntigua(string escena)
        {
            if (!string.IsNullOrEmpty(escena) && escena != NombreEscena && Application.CanStreamedLevelBeLoaded(escena))
            {
                CArmSimulator.Core.Log.Info($"[Cascaron] {WebLaunchContext.StepId} aún no migró: se abre la escena {escena}.");
                SceneManager.LoadScene(escena);
                return;
            }
            nova.Modal("No se pudo abrir el minijuego",
                $"El paso {WebLaunchContext.StepId} no tiene minijuego en este build. Vuelve al curso e inténtalo de nuevo; si sigue igual, avisa a soporte.",
                "", null, Tono.Peligro);
        }

        private void MostrarMenu()
        {
            barraTitulo.text = "SIMULADOR ARCO EN C";
            barraCaso.text = "";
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
            float y = 0.74f;
            foreach (var e in RegistroDeJuegos.Disponibles())
            {
                var capturada = e;
                Ui.BotonAnclado("Juego_" + e.Paso, menu, $"{e.Nombre}  ·  {e.Paso}", Ui.Accion, () => Lanzar(capturada),
                    new Vector2(0.1f, y - 0.07f), new Vector2(0.6f, y), Vector2.zero, Vector2.zero, 22);
                y -= 0.09f;
            }
            Ui.Texto("Antiguas", menu, "Escenas anteriores (pasos aún sin migrar):", 22, Ui.TextoTenue, TextAlignmentOptions.MidlineLeft,
                new Vector2(0.1f, y - 0.06f), new Vector2(0.9f, y));
            y -= 0.08f;
            float x = 0.1f;
            foreach (var escena in EscenasAntiguas)
            {
                string nombre = escena;
                Ui.BotonAnclado("Escena_" + escena, menu, escena, Ui.Boton, () => SceneManager.LoadScene(nombre),
                    new Vector2(x, y - 0.07f), new Vector2(x + 0.15f, y), Vector2.zero, Vector2.zero, 20);
                x += 0.16f;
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
            barraTitulo.text = juego.Titulo.ToUpperInvariant();
            barraCaso.text = "Preparando los casos…";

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
            sesion.PuntajeCambio += (nuevo, _) => juice.ScoreChanged(nuevo, ReglasDePuntaje.PuntajeMaximo);
            sesion.IntentoFallido += (_, penalizacion) =>
            {
                juice.ErrorRecorded(penalizacion);
                audioSim.Error();
            };
            sesion.TutorSolicitado += () => StartCoroutine(MostrarTutor());

            juego.Preparar(new ContextoDeJuego(sesion, nova, audioSim, ResolverCaso, () => juice.XRayShot()));
            juego.Construir(area);
            juice.ResetScore(0, ReglasDePuntaje.PuntajeMaximo);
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
            barraCaso.text = $"CASO {i + 1}/{sesion.TotalCasos} · {titulo}";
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
            var bridge = ScormBridge.Instance;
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

            const float altoBarra = 72f;
            var barra = Ui.Caja("Barra", raiz, Ui.Fondo, new Vector2(0f, 1f), Vector2.one, new Vector2(0f, -altoBarra), Vector2.zero);
            Ui.Caja("Linea", barra.transform, new Color(Ui.Cian.r, Ui.Cian.g, Ui.Cian.b, 0.45f), Vector2.zero, new Vector2(1f, 0f), Vector2.zero, new Vector2(0f, 2f));
            barraTitulo = Ui.Texto("Titulo", barra.transform, "", 26, Ui.Cian, TextAlignmentOptions.MidlineLeft,
                Vector2.zero, new Vector2(0.32f, 1f), new Vector2(28f, 0f), Vector2.zero, negrita: true);
            barraCaso = Ui.Texto("Caso", barra.transform, "", 22, Ui.Claro, TextAlignmentOptions.Center,
                new Vector2(0.32f, 0f), new Vector2(0.74f, 1f));
            barraTiempo = Ui.Texto("Tiempo", barra.transform, "00:00", 24, Ui.TextoTenue, TextAlignmentOptions.MidlineRight,
                new Vector2(0.74f, 0f), new Vector2(0.85f, 1f));
            barraPuntaje = Ui.Texto("Puntaje", barra.transform, "", 26, Ui.Claro, TextAlignmentOptions.MidlineRight,
                new Vector2(0.85f, 0f), Vector2.one, Vector2.zero, new Vector2(-28f, 0f), negrita: true);
            barraPuntaje.enableAutoSizing = false;

            area = Ui.Rect("Area", raiz, Vector2.zero, Vector2.one, Vector2.zero, new Vector2(0f, -altoBarra));
            menu = Ui.Rect("Menu", raiz, Vector2.zero, Vector2.one, Vector2.zero, new Vector2(0f, -altoBarra));
            menu.gameObject.SetActive(false);

            audioSim = AudioSimulador.Crear(transform);
            juice = raiz.gameObject.AddComponent<HudJuice>();
            juice.Setup(raiz, barraPuntaje, area, area);
            nova = TarjetaNova.Crear(raiz);
            cierre = Cierre.Crear(raiz);
        }
    }
}
