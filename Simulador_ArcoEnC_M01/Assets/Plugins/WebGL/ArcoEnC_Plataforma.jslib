/**
 * ArcoEnC_Plataforma.jslib
 * Plugin WebGL de Unity: puente entre C# (Plataforma/Web/PuentePlataforma.cs) y la plataforma ArcoC,
 * que contiene el build en un iframe del mismo origen. Los resultados de cada fase y los pedidos de
 * casos viajan al iframe padre con postMessage (contrato { source: "carm-sim", v: 1, type, ... }).
 * La respuesta de la plataforma vuelve por la plantilla CArmEmbed con SendMessage.
 *
 * Hasta el 2026-12-11 el archivo se llamaba ArcoEnC_SCORM.jslib y también hablaba con un LMS por
 * SCORM 2004; esa parte nunca se usó con la plataforma y se retiró.
 */

mergeInto(LibraryManager.library, {

    // ── Resultado de fase → plataforma ArcoC ───────────────────────────────────
    // jsonPtr: PhaseResultMessage serializado por JsonUtility en PuentePlataforma.NotifyPhaseResult.
    WebGL_NotifyPhaseResult: function (jsonPtr) {
        try {
            var json = UTF8ToString(jsonPtr);
            var payload = JSON.parse(json);
            console.log("[WebBridge] phase-result:", json);

            // Evento local, útil para depurar el build abierto directamente en el navegador.
            if (typeof window.dispatchEvent === "function" && typeof CustomEvent === "function") {
                window.dispatchEvent(new CustomEvent("carm:phase-result", { detail: payload }));
            }

            // targetOrigin = el propio origen: la plataforma sirve el build desde su mismo dominio.
            // Si alguien embebe el build desde otro dominio, el navegador no le entrega el mensaje.
            if (window.parent && window.parent !== window) {
                window.parent.postMessage(payload, window.location.origin);
            }
        } catch (e) {
            console.error("[WebBridge] Error en WebGL_NotifyPhaseResult:", e);
        }
    },

    // ── Mensaje genérico a la plataforma (p. ej. { type: "request-cases" }) ────
    WebGL_NotifyHost: function (jsonPtr) {
        try {
            var payload = JSON.parse(UTF8ToString(jsonPtr));
            payload.source = "carm-sim";
            payload.v = 1;
            if (window.parent && window.parent !== window) {
                window.parent.postMessage(payload, window.location.origin);
            }
        } catch (e) {
            console.error("[WebBridge] Error en WebGL_NotifyHost:", e);
        }
    }
});
