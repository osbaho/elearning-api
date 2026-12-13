using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace CArmSimulator.UI
{
    /// <summary>
    /// Respuesta visible a lo que hace el estudiante (craft-game-floors: game-feel + vfx). Los sonidos
    /// los pone Simulador/Kit/AudioSimulador (Ctx.Audio en cada juego y Cascaron).
    ///
    /// - Acierto (sube el puntaje): el puntaje cuenta hacia arriba, salta, sale un «+30» flotante y
    ///   una ráfaga de partículas verdes.
    /// - Error (baja el puntaje): «-10» rojo, destello rojo en el borde de la pantalla y sacudida corta
    ///   del panel de trabajo.
    /// - Fase terminada: destello, cartel «FASE SUPERADA» con rebote y confeti.
    /// - Disparo de rayos X: chispas cian sobre el monitor de fluoroscopia (el que indica <see cref="ApuntarDisparo"/>;
    ///   en los juegos sin monitor, la nube de dispersión de la sala ya es la respuesta y no salen chispas).
    ///
    /// Todo usa la paleta de CyanNeonUiFactory, dura menos de un segundo (el cartel, 1,5 s) y sale de
    /// grupos fijos de objetos: nada se crea ni se destruye por evento. Las animaciones usan tiempo sin
    /// escalar, así que siguen aunque el minijuego esté en pausa.
    /// </summary>
    public class HudJuice : MonoBehaviour
    {
        [Header("Tiempos (s)")]
        public float countUpDuration = 0.3f;
        public float popDuration = 0.18f;
        public float floatTextDuration = 0.7f;
        public float shakeDuration = 0.25f;
        public float bannerHold = 1.5f;

        [Header("Intensidades")]
        public float popScale = 1.25f;
        public float shakeAmplitude = 9f;
        public int burstCount = 12;
        public int confettiCount = 42;

        private const int ParticlePoolSize = 96;
        private const int FloatTextPoolSize = 4;

        private RectTransform root;
        private TMP_Text scoreText;
        private RectTransform shakeTarget;
        private RectTransform fluoroMonitor;

        private Image edgeFlash;
        private Image fullFlash;
        private RectTransform banner;
        private TMP_Text bannerTitle;
        private TMP_Text bannerSub;

        private struct Particle
        {
            public RectTransform rt;
            public Image img;
            public Vector2 velocity;
            public float life;
            public float age;
            public float spin;
            public float size;
            public bool gravity;
        }

        private readonly Particle[] particles = new Particle[ParticlePoolSize];
        private int nextParticle;
        // Partículas encendidas: sin ninguna, Update no recorre el grupo
        private int liveParticles;
        private readonly TMP_Text[] floatTexts = new TMP_Text[FloatTextPoolSize];
        private int nextFloatText;

        private int displayedScore;
        private int maxScore = 100;
        private Coroutine countRoutine, popRoutine, shakeRoutine, edgeRoutine, bannerRoutine, fullFlashRoutine;
        private Vector2 shakeBase;

        public void Setup(RectTransform canvasRoot, TMP_Text score, RectTransform workspacePanel, RectTransform monitor)
        {
            root = canvasRoot;
            scoreText = score;
            shakeTarget = workspacePanel;
            fluoroMonitor = monitor;
            if (shakeTarget != null) shakeBase = shakeTarget.anchoredPosition;

            edgeFlash = CreateOverlay("Juice_EdgeFlash", new Color(CyanNeonUiFactory.RedDanger.r, CyanNeonUiFactory.RedDanger.g, CyanNeonUiFactory.RedDanger.b, 0f));
            edgeFlash.gameObject.AddComponent<Outline>().effectDistance = new Vector2(18f, -18f);
            fullFlash = CreateOverlay("Juice_FullFlash", new Color(CyanNeonUiFactory.GreenSuccess.r, CyanNeonUiFactory.GreenSuccess.g, CyanNeonUiFactory.GreenSuccess.b, 0f));

            BuildBanner();
            BuildParticlePool();
            BuildFloatTextPool();
            if (isActiveAndEnabled) StartCoroutine(WarmUpFloatText());
        }

        /// <summary>
        /// El texto flotante del puntaje usa el material con contorno, otra variante del shader de TextMeshPro. El primer
        /// dibujo de una variante obliga al navegador a enlazar su programa de WebGL, y eso caía en el cuadro del primer
        /// puntaje: de 24 a 506 ms en el celular emulado (2026-12-13). Se dibuja una vez al armar el HUD, casi
        /// transparente, para que el enlace caiga en la carga.
        /// </summary>
        private IEnumerator WarmUpFloatText()
        {
            TMP_Text t = floatTexts[0];
            if (t == null) yield break;
            t.text = "+10";
            t.color = new Color(1f, 1f, 1f, 0.004f);
            t.rectTransform.anchoredPosition = Vector2.zero;
            t.gameObject.SetActive(true);
            // El lienzo lo dibuja al final del cuadro; dos cuadros por si el primero no llega a dibujarse
            yield return null;
            yield return null;
            // Si en esos dos cuadros ya se usó para un puntaje, queda en manos de FloatTextRoutine
            if (t.color.a < 0.01f) t.gameObject.SetActive(false);
        }

        // ─── API ──────────────────────────────────────────────────────────────

        /// <summary>Reinicia el contador sin animar (al empezar una fase).</summary>
        public void ResetScore(int score, int max)
        {
            maxScore = Mathf.Max(1, max);
            displayedScore = score;
            if (countRoutine != null) StopCoroutine(countRoutine);
            WriteScore(score);
        }

        /// <summary>El puntaje cambió: cuenta hacia el valor nuevo y responde según suba o baje.</summary>
        public void ScoreChanged(int newScore, int max)
        {
            maxScore = Mathf.Max(1, max);
            int delta = newScore - displayedScore;
            if (countRoutine != null) StopCoroutine(countRoutine);
            countRoutine = StartCoroutine(CountTo(displayedScore, newScore));
            displayedScore = newScore;
            if (delta == 0) return;

            // Sin marcador (módulo 1): arriba al centro, bajo la barra superior
            Vector2 at = scoreText != null ? ScreenPointOf(scoreText.rectTransform) : new Vector2(0f, root.rect.height * 0.36f);
            if (delta > 0)
            {
                Pop(scoreText != null ? scoreText.rectTransform : null);
                FloatText($"+{delta}", CyanNeonUiFactory.GreenSuccess, at);
                Burst(at, burstCount, CyanNeonUiFactory.GreenSuccess, CyanNeonUiFactory.CyanNeon, 260f, gravity: false);
            }
            // Las bajas las responde ErrorRecorded: con el puntaje en 0 el descuento queda como deuda
            // y el puntaje no cambia, pero el error igual debe notarse
        }

        /// <summary>Error registrado: «-10» rojo, destello del borde y sacudida del panel.</summary>
        public void ErrorRecorded(int penalty)
        {
            Vector2 at = scoreText != null ? ScreenPointOf(scoreText.rectTransform) : new Vector2(0f, root.rect.height * 0.36f);
            if (penalty > 0) FloatText($"-{penalty}", CyanNeonUiFactory.RedDanger, at);
            Burst(at, burstCount / 2, CyanNeonUiFactory.RedDanger, CyanNeonUiFactory.OrangeWarn, 180f, gravity: true);
            FlashEdge();
            Shake();
        }

        /// <summary>La fase terminó: el momento de cierre (o el de «no superada», más sobrio).</summary>
        public void PhaseCompleted(bool passed, int score, int max)
        {
            if (bannerRoutine != null) StopCoroutine(bannerRoutine);
            bannerRoutine = StartCoroutine(BannerMoment(passed, score, max));
        }

        /// <summary>
        /// Dónde salen las chispas del disparo: el monitor del juego, o null si no tiene. Hasta el 2026-12-12 el
        /// cascarón pasaba el área de trabajo entera y las chispas salían en el centro de la pantalla, lejos de la imagen.
        /// </summary>
        public void ApuntarDisparo(RectTransform monitor) => fluoroMonitor = monitor;

        /// <summary>Disparo de rayos X: chispas cian sobre el monitor.</summary>
        public void XRayShot()
        {
            // Sin mirar si el monitor está visible: Mortaja dispara el barrido 3D con el monitor oculto y lo muestra en
            // ese mismo cuadro con los cortes
            if (fluoroMonitor == null) return;
            Burst(ScreenPointOf(fluoroMonitor), 10, CyanNeonUiFactory.CyanHighContrast, CyanNeonUiFactory.TextLight, 320f, gravity: false);
        }

        /// <summary>Rebote corto de un texto que cambió (la dosis de la barra superior). Respeta el movimiento reducido.</summary>
        public void Pulso(RectTransform rt) => Pop(rt);

        /// <summary>Pequeño rebote al presionar un botón (lo usa ButtonPunch).</summary>
        public static IEnumerator Punch(RectTransform rt, float from = 0.93f, float duration = 0.14f)
        {
            if (rt == null) yield break;
            for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime / duration)
            {
                if (rt == null) yield break;
                rt.localScale = Vector3.one * Mathf.LerpUnclamped(from, 1f, EaseOutBack(t));
                yield return null;
            }
            if (rt != null) rt.localScale = Vector3.one;
        }

        // ─── Curvas ───────────────────────────────────────────────────────────

        private static float EaseOutCubic(float t) { t = Mathf.Clamp01(t); return 1f - Mathf.Pow(1f - t, 3f); }

        private static float EaseOutBack(float t)
        {
            t = Mathf.Clamp01(t);
            const float c1 = 1.70158f, c3 = c1 + 1f;
            return 1f + c3 * Mathf.Pow(t - 1f, 3f) + c1 * Mathf.Pow(t - 1f, 2f);
        }

        // ─── Puntaje ──────────────────────────────────────────────────────────

        private void WriteScore(int value)
        {
            if (scoreText != null) scoreText.text = $"{value}/{maxScore} pts";
        }

        private IEnumerator CountTo(int from, int to)
        {
            int last = int.MinValue;
            for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime / countUpDuration)
            {
                int v = Mathf.RoundToInt(Mathf.Lerp(from, to, EaseOutCubic(t)));
                if (v != last) { WriteScore(v); last = v; }
                yield return null;
            }
            WriteScore(to);
            countRoutine = null;
        }

        private void Pop(RectTransform rt)
        {
            if (rt == null || CArmSimulator.Web.WebLaunchContext.ReducedMotion) return;
            if (popRoutine != null) StopCoroutine(popRoutine);
            popRoutine = StartCoroutine(PopRoutine(rt));
        }

        private IEnumerator PopRoutine(RectTransform rt)
        {
            for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime / popDuration)
            {
                float k = t < 0.5f ? Mathf.Lerp(1f, popScale, EaseOutCubic(t * 2f)) : Mathf.Lerp(popScale, 1f, EaseOutBack((t - 0.5f) * 2f));
                rt.localScale = Vector3.one * k;
                yield return null;
            }
            rt.localScale = Vector3.one;
            popRoutine = null;
        }

        // ─── Error: borde rojo y sacudida ─────────────────────────────────────

        private void FlashEdge()
        {
            if (edgeFlash == null || CArmSimulator.Web.WebLaunchContext.ReducedMotion) return; // sin destellos
            if (edgeRoutine != null) StopCoroutine(edgeRoutine);
            edgeRoutine = StartCoroutine(FadeImage(edgeFlash, 0.13f, 0.3f));
        }

        private void Shake()
        {
            if (shakeTarget == null || CArmSimulator.Web.WebLaunchContext.ReducedMotion) return;
            if (shakeRoutine != null) { StopCoroutine(shakeRoutine); shakeTarget.anchoredPosition = shakeBase; }
            shakeRoutine = StartCoroutine(ShakeRoutine());
        }

        private IEnumerator ShakeRoutine()
        {
            for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime / shakeDuration)
            {
                float decay = 1f - t;
                shakeTarget.anchoredPosition = shakeBase + new Vector2(Mathf.Sin(t * 70f) * shakeAmplitude * decay, 0f);
                yield return null;
            }
            shakeTarget.anchoredPosition = shakeBase;
            shakeRoutine = null;
        }

        private static IEnumerator FadeImage(Image img, float fromAlpha, float duration)
        {
            Color c = img.color;
            for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime / duration)
            {
                c.a = Mathf.Lerp(fromAlpha, 0f, EaseOutCubic(t));
                img.color = c;
                yield return null;
            }
            c.a = 0f;
            img.color = c;
        }

        // ─── Cierre de fase ───────────────────────────────────────────────────

        private IEnumerator BannerMoment(bool passed, int score, int max)
        {
            Color accent = passed ? CyanNeonUiFactory.GreenSuccess : CyanNeonUiFactory.AmberTutor;
            bool quieto = CArmSimulator.Web.WebLaunchContext.ReducedMotion; // movimiento reducido: sin destello ni rebote

            if (fullFlash != null && !quieto)
            {
                fullFlash.color = new Color(accent.r, accent.g, accent.b, 0f);
                if (fullFlashRoutine != null) StopCoroutine(fullFlashRoutine);
                fullFlashRoutine = StartCoroutine(FadeImage(fullFlash, passed ? 0.35f : 0.2f, 0.15f));
            }

            bannerTitle.text = passed ? "FASE SUPERADA" : "FASE NO SUPERADA";
            bannerTitle.color = accent;
            bannerSub.text = $"{score}/{max} pts";
            banner.gameObject.SetActive(true);
            banner.SetAsLastSibling();

            yield return new WaitForSecondsRealtime(0.05f);
            if (passed) Burst(ScreenPointOf(banner) + new Vector2(0f, -20f), confettiCount, CyanNeonUiFactory.GreenSuccess, CyanNeonUiFactory.CyanNeon, 520f, gravity: true, confetti: true);

            for (float t = quieto ? 1f : 0f; t < 1f; t += Time.unscaledDeltaTime / 0.35f)
            {
                banner.localScale = Vector3.one * EaseOutBack(t);
                yield return null;
            }
            banner.localScale = Vector3.one;

            yield return new WaitForSecondsRealtime(bannerHold);

            for (float t = quieto ? 1f : 0f; t < 1f; t += Time.unscaledDeltaTime / 0.2f)
            {
                banner.localScale = Vector3.one * (1f - EaseOutCubic(t));
                yield return null;
            }
            banner.gameObject.SetActive(false);
            bannerRoutine = null;
        }

        // ─── Partículas de interfaz (pool fijo) ───────────────────────────────

        private void Burst(Vector2 at, int count, Color a, Color b, float speed, bool gravity, bool confetti = false)
        {
            if (CArmSimulator.Web.WebLaunchContext.ReducedMotion) return;
            for (int i = 0; i < count; i++)
            {
                ref Particle p = ref particles[nextParticle];
                nextParticle = (nextParticle + 1) % ParticlePoolSize;
                if (!p.rt.gameObject.activeSelf) liveParticles++; // si estaba en vuelo, se reutiliza y no suma

                float angle = confetti ? Random.Range(40f, 140f) : Random.Range(0f, 360f);
                float s = speed * Random.Range(0.55f, 1f);
                p.velocity = new Vector2(Mathf.Cos(angle * Mathf.Deg2Rad), Mathf.Sin(angle * Mathf.Deg2Rad)) * s;
                p.life = confetti ? Random.Range(0.9f, 1.3f) : Random.Range(0.35f, 0.6f);
                p.age = 0f;
                p.spin = Random.Range(-540f, 540f);
                p.size = confetti ? Random.Range(9f, 15f) : Random.Range(6f, 11f);
                p.gravity = gravity;
                p.img.color = Color.Lerp(a, b, Random.value);
                p.rt.anchoredPosition = at;
                p.rt.sizeDelta = new Vector2(p.size, confetti ? p.size * 0.55f : p.size);
                p.rt.localRotation = Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));
                p.rt.gameObject.SetActive(true);
                p.rt.SetAsLastSibling();
            }
        }

        private void Update()
        {
            if (liveParticles == 0) return;
            float dt = Time.unscaledDeltaTime;
            for (int i = 0; i < ParticlePoolSize; i++)
            {
                ref Particle p = ref particles[i];
                if (p.rt == null || !p.rt.gameObject.activeSelf) continue;
                p.age += dt;
                if (p.age >= p.life) { p.rt.gameObject.SetActive(false); liveParticles--; continue; }
                if (p.gravity) p.velocity.y -= 900f * dt;
                p.velocity *= 1f - 1.8f * dt;
                p.rt.anchoredPosition += p.velocity * dt;
                p.rt.localRotation *= Quaternion.Euler(0f, 0f, p.spin * dt);
                // Se encoge hasta cero: nada desaparece de golpe
                float k = 1f - p.age / p.life;
                p.rt.localScale = Vector3.one * k;
            }
        }

        private void FloatText(string text, Color color, Vector2 at)
        {
            TMP_Text t = floatTexts[nextFloatText];
            nextFloatText = (nextFloatText + 1) % FloatTextPoolSize;
            if (t == null) return;
            t.text = text;
            t.color = color;
            t.gameObject.SetActive(true);
            t.rectTransform.SetAsLastSibling();
            StartCoroutine(FloatTextRoutine(t, at));
        }

        private IEnumerator FloatTextRoutine(TMP_Text t, Vector2 at)
        {
            Color c = t.color;
            for (float k = 0f; k < 1f; k += Time.unscaledDeltaTime / floatTextDuration)
            {
                t.rectTransform.anchoredPosition = at + new Vector2(0f, -34f - 60f * EaseOutCubic(k));
                c.a = k < 0.6f ? 1f : Mathf.Lerp(1f, 0f, (k - 0.6f) / 0.4f);
                t.color = c;
                yield return null;
            }
            t.gameObject.SetActive(false);
        }

        // ─── Construcción ─────────────────────────────────────────────────────

        private Image CreateOverlay(string name, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            go.transform.SetParent(root, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
            var img = go.GetComponent<Image>();
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        private void BuildBanner()
        {
            var go = new GameObject("Juice_PhaseBanner", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            go.transform.SetParent(root, false);
            banner = go.GetComponent<RectTransform>();
            banner.anchorMin = banner.anchorMax = new Vector2(0.455f, 0.62f);
            banner.sizeDelta = new Vector2(560f, 150f);
            var bg = go.GetComponent<Image>();
            bg.color = CyanNeonUiFactory.BgDark;
            bg.raycastTarget = false;
            var outline = go.AddComponent<Outline>();
            outline.effectColor = CyanNeonUiFactory.CyanNeon;
            outline.effectDistance = new Vector2(3f, -3f);

            bannerTitle = CyanNeonUiFactory.CreateAnchoredText("Title", banner, "FASE SUPERADA", 44, CyanNeonUiFactory.GreenSuccess,
                TextAnchor.MiddleCenter, new Vector2(0f, 0.4f), new Vector2(1f, 0.95f), Vector2.zero, Vector2.zero);
            bannerSub = CyanNeonUiFactory.CreateAnchoredText("Score", banner, "100/100 pts", 26, CyanNeonUiFactory.TextLight,
                TextAnchor.MiddleCenter, new Vector2(0f, 0.08f), new Vector2(1f, 0.45f), Vector2.zero, Vector2.zero, bold: false);
            bannerTitle.raycastTarget = false;
            bannerSub.raycastTarget = false;
            go.SetActive(false);
        }

        private void BuildParticlePool()
        {
            var holder = new GameObject("Juice_Particles", typeof(RectTransform));
            holder.transform.SetParent(root, false);
            // Lienzo anidado: las partículas se mueven en cada cuadro y, sin él, uGUI rehacía todo el lienzo principal.
            // No reciben toques, así que no lleva GraphicRaycaster.
            holder.AddComponent<Canvas>();
            var hrt = holder.GetComponent<RectTransform>();
            hrt.anchorMin = hrt.anchorMax = new Vector2(0.5f, 0.5f);
            hrt.sizeDelta = Vector2.zero;
            for (int i = 0; i < ParticlePoolSize; i++)
            {
                var go = new GameObject("P", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
                go.transform.SetParent(holder.transform, false);
                var img = go.GetComponent<Image>();
                img.raycastTarget = false;
                particles[i].rt = go.GetComponent<RectTransform>();
                particles[i].img = img;
                go.SetActive(false);
            }
        }

        private void BuildFloatTextPool()
        {
            for (int i = 0; i < FloatTextPoolSize; i++)
            {
                var t = CyanNeonUiFactory.CreateAnchoredText("Juice_Float", root, "", 30, CyanNeonUiFactory.GreenSuccess,
                    TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
                t.rectTransform.sizeDelta = new Vector2(200f, 50f);
                t.raycastTarget = false;
                // Cada texto en su lienzo anidado, como las partículas: sube en cada cuadro. Uno por texto, y no un
                // contenedor, para que SetAsLastSibling lo siga poniendo encima de todo el lienzo principal.
                t.gameObject.AddComponent<Canvas>();
                t.enableAutoSizing = false;
                if (CyanNeonUiFactory.OutlineMaterial != null)
                {
                    t.fontSharedMaterial = CyanNeonUiFactory.OutlineMaterial;
                }
                t.gameObject.SetActive(false);
                floatTexts[i] = t;
            }
        }

        /// <summary>Centro de un elemento en coordenadas locales del lienzo (origen al centro).</summary>
        private Vector2 ScreenPointOf(RectTransform rt)
        {
            if (rt == null || root == null) return Vector2.zero;
            Vector3 world = rt.TransformPoint(rt.rect.center);
            return root.InverseTransformPoint(world);
        }
    }

    /// <summary>Rebote al presionar un botón (lo agrega CyanNeonUiFactory.CreateButton).</summary>
    public class ButtonPunch : MonoBehaviour, UnityEngine.EventSystems.IPointerDownHandler
    {
        private Coroutine routine;

        public void OnPointerDown(UnityEngine.EventSystems.PointerEventData eventData)
        {
            var button = GetComponent<Button>();
            if (button != null && !button.interactable) return;
            if (routine != null) StopCoroutine(routine);
            routine = StartCoroutine(HudJuice.Punch((RectTransform)transform));
        }

        private void OnDisable()
        {
            transform.localScale = Vector3.one;
        }
    }
}
