using System.Collections;
using System.Collections.Generic;
using ArcoC.Simulador.Kit;
using ArcoC.Simulador.Logica;
using UnityEngine;
using UnityEngine.EventSystems;

namespace ArcoC.Simulador.Nucleo
{
    /// <summary>
    /// Un minijuego que sabe jugar su caso en curso como un experto, a través de los mismos controles que usa
    /// el estudiante (botones, perillas, pedal, toques y arrastres). Solo lo usa <see cref="PuenteDePruebas"/>.
    /// </summary>
    public interface IJugableEnPruebas
    {
        IEnumerator JugarCaso(PuenteDePruebas puente);
    }

    /// <summary>
    /// Puente para jugar partidas completas de forma automatizada en el navegador, con la plataforma real
    /// (script ArcoC/scripts/jugar-minijuegos.mjs). <b>Solo existe en el editor y en builds de desarrollo</b>:
    /// el Cascarón no lo crea en producción, y la plantilla web solo expone la instancia de Unity
    /// (window.__carmUnity) en builds de desarrollo.
    ///
    /// Desde la página: window.__carmUnity.SendMessage("PuenteDePruebas", "Jugar", "").
    /// Pulsa los botones de los modales de la Dra. Nova (empezar, presentar caso, siguiente caso, tutor) y pide
    /// a cada juego que resuelva su caso. Informa por consola con el prefijo [Puente].
    /// </summary>
    public class PuenteDePruebas : MonoBehaviour
    {
        public const string NombreObjeto = "PuenteDePruebas";
        public const float Pausa = 0.35f;

        private Cascaron cascaron;
        private bool jugando;

        /// <summary>
        /// El Profiler de un build de desarrollo captura la pantalla cada 15 cuadros aunque no haya un editor
        /// conectado: lee el cuadro completo de la GPU (AsyncGPUReadback), unas 4 veces por segundo a 60 fps. En el
        /// navegador eso frena la GPU, infla lo que mide profile:webgl --jugar y llena la consola de avisos de WebGL.
        /// Se apaga antes de cargar la escena, para que no capture ni el primer cuadro. Con un Profiler conectado,
        /// el intervalo de Preferences → Analysis → Profiler («Override default screenshot frame interval») vuelve
        /// a fijarlo. En el editor no se toca, y el build de producción no trae Profiler.
        /// </summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void SinCapturasDelProfiler()
        {
            if (!Application.isEditor && Debug.isDebugBuild)
                UnityEngine.Profiling.Profiler.SetScreenshotCaptureFrameInterval(int.MaxValue);
        }

        public static void Crear(Cascaron c)
        {
            if (!(Application.isEditor || Debug.isDebugBuild)) return;
            var go = new GameObject(NombreObjeto);
            var p = go.AddComponent<PuenteDePruebas>();
            p.cascaron = c;
            Debug.Log("[Puente] listo");
        }

        /// <summary>Llamado desde JavaScript con SendMessage.</summary>
        public void Jugar(string _)
        {
            if (jugando) return;
            StartCoroutine(JugarPartida());
        }

        private IEnumerator JugarPartida()
        {
            jugando = true;
            var juego = cascaron.JuegoActual;
            Debug.Log($"[Puente] jugar {juego?.Titulo ?? "(sin juego)"}");
            float limite = Time.realtimeSinceStartup + 600f;
            int intentosCaso = 0, ultimoIndice = -2;

            while (Time.realtimeSinceStartup < limite)
            {
                var sesion = cascaron.SesionActual;
                var nova = cascaron.NovaActual;
                if (sesion != null && sesion.Terminada)
                {
                    Debug.Log($"[Puente] fin puntaje={sesion.Puntaje} aprobada={sesion.Aprobada.ToString().ToLowerInvariant()} " +
                              $"errores={sesion.Errores.Count} disparos={sesion.DisparosTotales} segundos={sesion.Segundos:0}");
                    jugando = false;
                    yield break;
                }
                if (nova != null && nova.ModalAbierto)
                {
                    string titulo = nova.TextoModal;
                    if (nova.SimularBotonModal()) Debug.Log($"[Puente] modal «{titulo}»");
                    yield return new WaitForSeconds(Pausa);
                    continue;
                }
                if (sesion != null && sesion.CasoEnCurso != null && !sesion.CasoEnCurso.Resuelto && juego is IJugableEnPruebas jugable)
                {
                    if (sesion.IndiceCaso != ultimoIndice) { ultimoIndice = sesion.IndiceCaso; intentosCaso = 0; }
                    if (++intentosCaso > 3)
                    {
                        Debug.LogError($"[Puente] el caso {sesion.CasoId} no se resolvió en 3 intentos");
                        jugando = false;
                        yield break;
                    }
                    Debug.Log($"[Puente] caso {sesion.IndiceCaso + 1}/{sesion.TotalCasos} {sesion.CasoId} (intento {intentosCaso})");
                    yield return StartCoroutine(jugable.JugarCaso(this));
                    // El cascarón deja ver el acierto y luego abre la tarjeta de caso resuelto
                    float espera = Time.realtimeSinceStartup + 8f;
                    while (Time.realtimeSinceStartup < espera && !(nova != null && nova.ModalAbierto) && !sesion.Terminada) yield return null;
                    if (sesion.CasoEnCurso != null && sesion.CasoEnCurso.Resuelto)
                        Debug.Log($"[Puente] caso resuelto {sesion.CasoId} puntaje={sesion.Puntaje} fallos={sesion.CasoEnCurso.IntentosFallidos}");
                    continue;
                }
                yield return new WaitForSeconds(Pausa);
            }
            Debug.LogError("[Puente] tiempo agotado");
            jugando = false;
        }

        // ── Gestos que usan los juegos ───────────────────────────────────────

        public IEnumerator Esperar(float s = Pausa) { yield return new WaitForSeconds(s); }

        public IEnumerator Perilla(Perilla p, float valor)
        {
            p.SimularValor(valor);
            yield return new WaitForSeconds(Pausa);
        }

        public IEnumerator Disparo(PedalDeExposicion pedal, float segundos)
        {
            pedal.SimularPresionar();
            yield return new WaitForSeconds(segundos);
            pedal.SimularSoltar();
            yield return new WaitForSeconds(Pausa);
        }

        public IEnumerator Toque(MonitorFluoroscopico monitor, Vector2 p)
        {
            monitor.SimularToque(p);
            yield return new WaitForSeconds(Pausa);
        }

        public IEnumerator Arrastre(Ficha f, Pos p)
        {
            f.SimularArrastre(p);
            yield return new WaitForSeconds(Pausa);
        }

        public IEnumerator Sostener(BotonSostenido b, float segundos)
        {
            var e = new PointerEventData(EventSystem.current);
            b.OnPointerDown(e);
            yield return new WaitForSeconds(segundos);
            b.OnPointerUp(e);
            yield return new WaitForSeconds(Pausa);
        }

        /// <summary>Arrastra una pieza (por su id, la primera libre) hasta la zona indicada y la suelta.</summary>
        public IEnumerator Soltar(IEnumerable<PiezaArrastrable> piezas, string piezaId, IEnumerable<ZonaDeSoltar> zonas, string zonaId)
        {
            PiezaArrastrable pieza = null;
            foreach (var p in piezas) if (p.Id == piezaId && p.ZonaActual == null) { pieza = p; break; }
            ZonaDeSoltar zona = null;
            foreach (var z in zonas) if (z.Id == zonaId) zona = z;
            if (pieza == null || zona == null)
            {
                Debug.LogError($"[Puente] no hay pieza {piezaId} libre o zona {zonaId}");
                yield break;
            }
            var pos = RectTransformUtility.WorldToScreenPoint(null, zona.Rect.TransformPoint(zona.Rect.rect.center));
            var e = new PointerEventData(EventSystem.current) { position = pos };
            pieza.OnBeginDrag(e);
            pieza.OnDrag(e);
            pieza.OnEndDrag(e);
            yield return new WaitForSeconds(Pausa);
        }

        public IEnumerator Clic(UnityEngine.UI.Button b)
        {
            if (b != null && b.gameObject.activeInHierarchy) b.onClick.Invoke();
            yield return new WaitForSeconds(Pausa);
        }
    }
}
