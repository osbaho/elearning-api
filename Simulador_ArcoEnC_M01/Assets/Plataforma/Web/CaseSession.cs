using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace CArmSimulator.Web
{
    /// <summary>
    /// Casos clínicos de la partida en curso (decisión del 2026-12-02).
    ///
    /// La API sortea 3 de los 6 casos del banco de cada fase al crear el intento; la página de práctica
    /// se los envía al build ({ type: 'attempt-cases', attemptId, casesJson }) cuando Unity avisa que
    /// cargó, o cuando Unity los pide ('request-cases'). El build no trae casos propios: abierto fuera de
    /// la plataforma no hay nada que jugar, y así no se pueden ver las fases siguientes por adelantado.
    ///
    /// En el editor (QA), los casos se leen del mismo banco del servidor en el monorepo
    /// (ArcoC/server/config/simulatorCases/&lt;paso&gt;.json), con 3 casos al azar.
    /// </summary>
    public static class CaseSession
    {
        public const int CasesPerGame = 3;

        /// <summary>JSON { "cases": [ … ] } de la partida, o null si aún no llegó.</summary>
        public static string CasesJson { get; private set; }

        private static Action<string> pendingReady;

        /// <summary>Reinicia el estado (cada carga del build es una partida).</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            CasesJson = null;
            pendingReady = null;
        }

        /// <summary>Mensaje de la plataforma con los casos del intento.</summary>
        public static void Receive(string attemptId, string casesJson)
        {
            if (string.IsNullOrEmpty(casesJson)) return;
            if (WebLaunchContext.IsPlatformLaunch && attemptId != WebLaunchContext.AttemptId)
            {
                Debug.LogWarning($"[CaseSession] Casos de otro intento ({attemptId}); se ignoran.");
                return;
            }
            if (CasesJson != null) return; // la partida ya los tiene: no cambian a mitad de juego
            CasesJson = casesJson;
            Debug.Log($"[CaseSession] Casos recibidos para el intento {attemptId}.");
            var callback = pendingReady;
            pendingReady = null;
            callback?.Invoke(casesJson);
        }

        /// <summary>
        /// Entrega los casos de la partida: de inmediato si ya llegaron; si no, los pide a la plataforma
        /// y llama a onReady al recibirlos. Fuera de la plataforma (y fuera del editor) no hay casos.
        /// </summary>
        public static void Require(string stepId, Action<string> onReady, Action<string> onUnavailable)
        {
            // En la plataforma, los casos son los del intento. En el editor, cada partida del menú de pruebas sortea
            // los suyos: antes, la segunda partida tras «Volver» recibía los casos de la primera (otro banco).
            if (CasesJson != null && WebLaunchContext.IsPlatformLaunch)
            {
                onReady?.Invoke(CasesJson);
                return;
            }

            if (WebLaunchContext.IsPlatformLaunch)
            {
                pendingReady = onReady;
                PuentePlataforma.Instance?.RequestCases();
                return;
            }

#if UNITY_EDITOR
            string editorJson = LoadEditorCases(stepId);
            if (editorJson != null)
            {
                CasesJson = editorJson;
                onReady?.Invoke(editorJson);
                return;
            }
            onUnavailable?.Invoke($"No se encontró el banco de casos de {stepId} en ArcoC/server/config/simulatorCases.");
#else
            onUnavailable?.Invoke("Abre el simulador desde el curso de la plataforma: cada partida recibe sus casos clínicos al empezar.");
#endif
        }

#if UNITY_EDITOR
        private static string LoadEditorCases(string stepId)
        {
            if (string.IsNullOrEmpty(stepId)) return null;
            string path = System.IO.Path.GetFullPath(System.IO.Path.Combine(
                Application.dataPath, "..", "..", "ArcoC", "server", "config", "simulatorCases", stepId + ".json"));
            if (!System.IO.File.Exists(path)) return null;
            string pool = System.IO.File.ReadAllText(path, Encoding.UTF8);
            List<string> items = SplitCasesArray(pool);
            if (items.Count == 0) return null;
            // 3 al azar, como hace el servidor
            for (int i = items.Count - 1; i > 0; i--)
            {
                int j = UnityEngine.Random.Range(0, i + 1);
                (items[i], items[j]) = (items[j], items[i]);
            }
            int n = Mathf.Min(CasesPerGame, items.Count);
            Debug.Log($"[CaseSession] (Editor) {n} casos al azar de {path}");
            return "{\"cases\":[" + string.Join(",", items.GetRange(0, n)) + "]}";
        }

        /// <summary>Elementos (texto JSON) del arreglo "cases" de un banco, respetando cadenas y anidación.</summary>
        private static List<string> SplitCasesArray(string json)
        {
            var result = new List<string>();
            int key = json.IndexOf("\"cases\"", StringComparison.Ordinal);
            if (key < 0) return result;
            int i = json.IndexOf('[', key);
            if (i < 0) return result;
            int depth = 0, start = -1;
            bool inString = false, escape = false;
            for (i = i + 1; i < json.Length; i++)
            {
                char c = json[i];
                if (inString)
                {
                    if (escape) escape = false;
                    else if (c == '\\') escape = true;
                    else if (c == '"') inString = false;
                    continue;
                }
                if (c == '"') { inString = true; continue; }
                if (c == '{') { if (depth == 0) start = i; depth++; }
                else if (c == '}') { depth--; if (depth == 0 && start >= 0) { result.Add(json.Substring(start, i - start + 1)); start = -1; } }
                else if (c == ']' && depth == 0) break;
            }
            return result;
        }
#endif
    }
}
