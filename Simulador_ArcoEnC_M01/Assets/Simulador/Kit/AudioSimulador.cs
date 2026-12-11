using UnityEngine;

namespace ArcoC.Simulador.Kit
{
    /// <summary>
    /// Sonidos del simulador, sintetizados en memoria (sin archivos de audio). Es la única fuente de sonido:
    /// el AudioSFXManager del HUD 3D se retiró el 2026-12-11 (nunca se instanciaba en la escena nueva).
    ///
    /// - Exposición: tono continuo mientras el pedal está presionado. En pulsado se oye entrecortado, en
    ///   continuo es un tono sostenido: la diferencia se escucha (pilar «la dosis es la moneda»).
    /// - Clic del dosímetro: ruido muy corto; la frecuencia de clics la decide <see cref="Dosimetro"/>.
    /// - Acierto, error, caso resuelto, tutor y cierre: cortos y graves para el error, sin estridencias.
    /// </summary>
    public class AudioSimulador : MonoBehaviour
    {
        private const int Frecuencia = 22050;

        public static AudioSimulador Instancia { get; private set; }

        [Range(0f, 1f)] public float volumen = 0.8f;

        private AudioSource fuenteEfectos;
        private AudioSource fuenteExposicion;
        private AudioSource fuenteClics;

        private AudioClip exposicionContinua, exposicionPulsada, exposicionCorta, clic, acierto, error, casoResuelto, tutor, aprobado, noAprobado, toque;

        public static AudioSimulador Crear(Transform padre)
        {
            if (Instancia != null) return Instancia;
            var go = new GameObject("AudioSimulador");
            go.transform.SetParent(padre, false);
            return go.AddComponent<AudioSimulador>();
        }

        private void Awake()
        {
            Instancia = this;
            fuenteEfectos = NuevaFuente(false);
            fuenteExposicion = NuevaFuente(true);
            fuenteClics = NuevaFuente(false);

            exposicionContinua = Tono("ExposicionContinua", 1.0f, t => 0.22f * Onda(880f, t) + 0.08f * Onda(1760f, t));
            // 8 pulsos por segundo: 60 ms de tono y 65 ms de silencio, en bucle
            exposicionPulsada = Tono("ExposicionPulsada", 1.0f, t => (t % 0.125f) < 0.06f ? 0.22f * Onda(880f, t) + 0.08f * Onda(1760f, t) : 0f);
            // Disparo de un toque (botón DISPARAR): 0,25 s del mismo tono, con un final suave para que no chasquee
            exposicionCorta = Tono("ExposicionCorta", 0.25f, t => (0.22f * Onda(880f, t) + 0.08f * Onda(1760f, t)) * Mathf.Clamp01((0.25f - t) / 0.03f));
            clic = Ruido("Clic", 0.012f, 0.5f);
            toque = Tono("Toque", 0.035f, t => 0.25f * Onda(2200f, t) * Caida(t, 0.035f));
            acierto = Tono("Acierto", 0.16f, t => 0.3f * Onda(Mathf.Lerp(880f, 1320f, t / 0.16f), t) * Caida(t, 0.16f));
            error = Tono("Error", 0.28f, t => 0.32f * Mathf.Sign(Onda(140f, t)) * 0.6f * Caida(t, 0.28f) + 0.12f * Onda(70f, t) * Caida(t, 0.28f));
            casoResuelto = Arpegio("CasoResuelto", new[] { 659.25f, 987.77f }, 0.13f);
            tutor = Arpegio("Tutor", new[] { 587.33f, 739.99f, 587.33f }, 0.14f);
            aprobado = Arpegio("Aprobado", new[] { 523.25f, 659.25f, 783.99f, 1046.5f }, 0.12f);
            noAprobado = Arpegio("NoAprobado", new[] { 440f, 369.99f, 293.66f }, 0.17f);
        }

        private void OnDestroy()
        {
            if (Instancia == this) Instancia = null;
        }

        // ── API ───────────────────────────────────────────────────────────────

        public void EmpezarExposicion(bool pulsada)
        {
            fuenteExposicion.clip = pulsada ? exposicionPulsada : exposicionContinua;
            fuenteExposicion.volume = volumen;
            if (!fuenteExposicion.isPlaying) fuenteExposicion.Play();
        }

        public void TerminarExposicion()
        {
            fuenteExposicion.Stop();
            finExposicion = Time.unscaledTime;
        }

        private float finExposicion = -10f;

        /// <summary>
        /// Pitido corto para los disparos de un toque, para que todo disparo se oiga (pilar 3). No suena si el pedal
        /// está exponiendo o se acaba de soltar: ese disparo ya se oyó mientras duró.
        /// </summary>
        public void DisparoCorto()
        {
            if (fuenteExposicion.isPlaying || Time.unscaledTime - finExposicion < 0.3f) return;
            fuenteEfectos.PlayOneShot(exposicionCorta, volumen * 0.8f);
        }

        public void Clic() => fuenteClics.PlayOneShot(clic, volumen * 0.7f);
        public void Toque() => fuenteEfectos.PlayOneShot(toque, volumen * 0.6f);
        public void Acierto() => fuenteEfectos.PlayOneShot(acierto, volumen);
        public void Error() => fuenteEfectos.PlayOneShot(error, volumen);
        public void CasoResuelto() => fuenteEfectos.PlayOneShot(casoResuelto, volumen);
        public void Tutor() => fuenteEfectos.PlayOneShot(tutor, volumen);
        public void Cierre(bool aprobo) => fuenteEfectos.PlayOneShot(aprobo ? aprobado : noAprobado, volumen);

        // ── Síntesis ──────────────────────────────────────────────────────────

        private AudioSource NuevaFuente(bool bucle)
        {
            var f = gameObject.AddComponent<AudioSource>();
            f.playOnAwake = false;
            f.loop = bucle;
            f.spatialBlend = 0f;
            return f;
        }

        private static float Onda(float hz, float t) => Mathf.Sin(2f * Mathf.PI * hz * t);

        /// <summary>Ataque de 5 ms y caída exponencial: nada empieza ni termina con un chasquido.</summary>
        private static float Caida(float t, float duracion)
        {
            float ataque = Mathf.Clamp01(t / 0.005f);
            return ataque * Mathf.Exp(-4f * t / duracion);
        }

        private static AudioClip Tono(string nombre, float duracion, System.Func<float, float> muestra)
        {
            int n = Mathf.CeilToInt(duracion * Frecuencia);
            var datos = new float[n];
            for (int i = 0; i < n; i++) datos[i] = Mathf.Clamp(muestra(i / (float)Frecuencia), -1f, 1f);
            var clip = AudioClip.Create(nombre, n, 1, Frecuencia, false);
            clip.SetData(datos, 0);
            return clip;
        }

        private static AudioClip Ruido(string nombre, float duracion, float amplitud)
        {
            var azar = new System.Random(7);
            return Tono(nombre, duracion, t => amplitud * ((float)azar.NextDouble() * 2f - 1f) * (1f - t / duracion));
        }

        private static AudioClip Arpegio(string nombre, float[] notas, float porNota)
        {
            float total = porNota * notas.Length + 0.25f;
            return Tono(nombre, total, t =>
            {
                float suma = 0f;
                for (int k = 0; k < notas.Length; k++)
                {
                    float t0 = k * porNota;
                    if (t < t0) break;
                    float tl = t - t0;
                    suma += 0.18f * Onda(notas[k], tl) * Caida(tl, porNota * 3f);
                }
                return suma;
            });
        }
    }
}
