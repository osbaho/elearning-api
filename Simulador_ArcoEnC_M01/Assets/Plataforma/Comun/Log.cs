using System.Diagnostics;

namespace CArmSimulator.Core
{
    /// <summary>
    /// Mensajes de diagnóstico que solo existen en el editor y en los builds de desarrollo.
    ///
    /// Debug.Log y Debug.LogWarning se ejecutan también en el build de producción: arman el texto (con
    /// interpolación y asignaciones) y lo escriben en la consola del navegador. Con [Conditional] el
    /// compilador quita la llamada completa —incluida la evaluación de sus argumentos— cuando no está
    /// definido UNITY_EDITOR ni UNITY_INCLUDE_INSTRUMENTATION (2026-12-02). Unity 6.6 dejó obsoleto
    /// DEVELOPMENT_BUILD (aviso UAC0009): ahora decide la variante del código administrado. El build de
    /// producción va en Release, sin el símbolo; el de desarrollo, en Instrumented, que sí lo define
    /// (ArcoCWebGLBuilder fija la variante durante el build y la restaura).
    ///
    /// Los errores (Debug.LogError) se mantienen en producción. También se mantienen, con Debug.Log, los
    /// pocos mensajes del contrato con la plataforma ([WebLaunch], [WebBridge], [CaseSession]):
    /// ocurren una vez por partida y la prueba del build real (suite 19) los lee.
    /// </summary>
    public static class Log
    {
        [Conditional("UNITY_EDITOR"), Conditional("UNITY_INCLUDE_INSTRUMENTATION")]
        public static void Info(object message) => UnityEngine.Debug.Log(message);

        [Conditional("UNITY_EDITOR"), Conditional("UNITY_INCLUDE_INSTRUMENTATION")]
        public static void Info(object message, UnityEngine.Object context) => UnityEngine.Debug.Log(message, context);

        [Conditional("UNITY_EDITOR"), Conditional("UNITY_INCLUDE_INSTRUMENTATION")]
        public static void Warn(object message) => UnityEngine.Debug.LogWarning(message);

        [Conditional("UNITY_EDITOR"), Conditional("UNITY_INCLUDE_INSTRUMENTATION")]
        public static void Warn(object message, UnityEngine.Object context) => UnityEngine.Debug.LogWarning(message, context);
    }
}
