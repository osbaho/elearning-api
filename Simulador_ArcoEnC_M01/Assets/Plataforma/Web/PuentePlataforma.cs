using System;
using System.Runtime.InteropServices;
using UnityEngine;
using CArmSimulator.Data;

namespace CArmSimulator.Web
{
    /// <summary>
    /// Resultado de una fase tal como se envía a la plataforma ArcoC (postMessage al iframe padre).
    /// Los nombres de campo forman parte del contrato con la API: no renombrar.
    /// </summary>
    [Serializable]
    public class PhaseResultMessage
    {
        public string source = "carm-sim";
        public int v = 1;
        public string type = "phase-result";
        public string attemptId;
        public string stepId;
        public int phase;
        public int score;
        public int maxScore;
        public bool passed;
        public int errorCount;
        public float doseMsv;
        public float timeSeconds;
        /// <summary>Detalle de cada error (código, mensaje y segundo). Opcional para la API.</summary>
        public ErrorEntry[] errors;
    }

    /// <summary>
    /// Mensaje que la plataforma envía al simulador: los casos de la partida (type = "attempt-cases")
    /// o la confirmación del registro de un resultado (type = "phase-ack" o "phase-ack-error").
    /// </summary>
    [Serializable]
    public class HostMessage
    {
        public string source;
        public int v;
        public string type;
        public string attemptId;
        public string tier;
        public int pointsAwarded;
        public int reservePoints;
        public string error;
        // attempt-cases: { "cases": [ … ] } de la partida (Web/CaseSession.cs)
        public string casesJson;
    }

    /// <summary>
    /// Puente entre Unity WebGL y la plataforma ArcoC que lo contiene en un iframe: envía el resultado
    /// de cada fase y los pedidos de casos (Plugins/WebGL/ArcoEnC_Plataforma.jslib) y recibe los casos y
    /// las confirmaciones de la API. Se crea solo al arrancar (no hace falta colocarlo en la escena) con
    /// el nombre <see cref="HostObjectName"/>, que la plantilla CArmEmbed usa en SendMessage.
    ///
    /// Antes se llamaba ScormBridge y además hablaba con un LMS por SCORM 2004. Esa parte nunca se usó
    /// con la plataforma (solo se inicializaba y no reportaba nada) y se retiró el 2026-12-11.
    /// </summary>
    public class PuentePlataforma : MonoBehaviour
    {
        public const string HostObjectName = "PuentePlataforma";

        public static PuentePlataforma Instance { get; private set; }

        /// <summary>La plataforma confirmó (o rechazó) el registro de un resultado.</summary>
        public event Action<HostMessage> PhaseAcknowledged;

        // ── Interoperabilidad con JavaScript (solo en el build WebGL) ──────
#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")] private static extern void WebGL_NotifyPhaseResult(string json);
        [DllImport("__Internal")] private static extern void WebGL_NotifyHost(string json);
#else
        // En el editor no hay página que reciba los mensajes: se registran en la consola
        private static void WebGL_NotifyPhaseResult(string json) => Debug.Log($"[WebBridge] (Editor) phase-result: {json}");
        private static void WebGL_NotifyHost(string json) => Debug.Log($"[WebBridge] (Editor) host: {json}");
#endif

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Instance = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Bootstrap()
        {
            if (Instance != null) return;
            new GameObject(HostObjectName).AddComponent<PuentePlataforma>();
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            // La plantilla WebGL envía los mensajes de la plataforma a este nombre exacto.
            gameObject.name = HostObjectName;
            DontDestroyOnLoad(gameObject);

            // La primera vez que JsonUtility serializa un tipo arma sus metadatos: con el resultado de la fase eran
            // 12 ms dentro del cuadro en que termina la partida (perfil de CPU del 2026-12-12, celular emulado).
            // Aquí cae en la carga, que la plataforma ya cubre con su pantalla
            JsonUtility.ToJson(new PhaseResultMessage { errors = new[] { new ErrorEntry() } });
        }

        /// <summary>
        /// Envía a la plataforma el resultado de una fase. La plataforma lo registra en la API
        /// (que decide los Puntos de Reserva) y responde con <see cref="OnHostMessage"/>.
        /// </summary>
        public void NotifyPhaseResult(PhaseResultMessage message)
        {
            if (message == null) return;
            string json = JsonUtility.ToJson(message);
            WebGL_NotifyPhaseResult(json);
        }

        /// <summary>Pide a la plataforma los casos clínicos de la partida (responde con attempt-cases).</summary>
        public void RequestCases()
        {
            WebGL_NotifyHost("{\"type\":\"request-cases\"}");
        }

        /// <summary>
        /// Punto de entrada de los mensajes de la plataforma. Lo invoca la plantilla WebGL con
        /// unityInstance.SendMessage("PuentePlataforma", "OnHostMessage", json).
        /// </summary>
        public void OnHostMessage(string json)
        {
            HostMessage message;
            try
            {
                message = JsonUtility.FromJson<HostMessage>(json);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[WebBridge] Mensaje de la plataforma inválido: {ex.Message}");
                return;
            }
            if (message == null || message.source != "carm-host" || message.v != 1) return;

            if (message.type == "attempt-cases")
            {
                CaseSession.Receive(message.attemptId, message.casesJson);
                return;
            }

            if (message.type == "phase-ack" || message.type == "phase-ack-error")
            {
                Debug.Log($"[WebBridge] {message.type}: attempt={message.attemptId} tier={message.tier} +{message.pointsAwarded} pts");
                PhaseAcknowledged?.Invoke(message);
            }
        }
    }
}
