using System.Collections.Generic;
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
    ///
    /// Mezcla (2026-12-13): los efectos no suenan al pedirlos, sino al final del cuadro (<see cref="LateUpdate"/>),
    /// para ordenar los que llegan juntos:
    /// - Un mismo efecto pedido dos veces seguidas suena una vez. Los juegos piden <see cref="Error"/> y el cascarón
    ///   también (al anotar el intento fallido): antes sonaba doble y era el sonido más fuerte del simulador.
    /// - Si el caso se resolvió en ese cuadro, suena solo la campana del caso y no el <see cref="Acierto"/>.
    /// - El toque de un control no suena si en el mismo cuadro hay un veredicto, y como mucho cada 45 ms (una perilla
    ///   arrastrada suena como un trinquete, no como un zumbido).
    /// - Un veredicto que llega con el pitido de un disparo suena 0,12 s después: primero se oye el disparo y luego
    ///   el resultado, en vez de tres sonidos a la vez.
    /// </summary>
    public class AudioSimulador : MonoBehaviour
    {
        private const int Frecuencia = 22050;

        public static AudioSimulador Instancia { get; private set; }

        [Range(0f, 1f)] public float volumen = 0.8f;

        private const string ClaveSilencio = "arcoc.sonido.silenciado";

        /// <summary>
        /// Silencio que elige el jugador con el botón de la barra superior (se juega en clase o en el hospital). Apaga
        /// todo el sonido del juego con <see cref="AudioListener.volume"/>, también la exposición en curso, y se
        /// recuerda en este navegador entre sesiones (PlayerPrefs; en WebGL vive en IndexedDB).
        /// </summary>
        public bool Silenciado { get; private set; }

        public void Silenciar(bool si)
        {
            Silenciado = si;
            AudioListener.volume = si ? 0f : 1f;
            PlayerPrefs.SetInt(ClaveSilencio, si ? 1 : 0);
            PlayerPrefs.Save();
        }

        private AudioSource fuenteEfectos;
        private AudioSource fuenteExposicion;
        private AudioSource fuenteClics;

        // ── Mezcla ──
        private enum Efecto { Toque, Acierto, Error, CasoResuelto, Tutor, Aprobado, NoAprobado, DisparoCorto }
        private const int CantidadEfectos = 8;
        private const float RetrasoTrasDisparo = 0.12f;

        private struct Pedido { public Efecto efecto; public float volumen; }
        private struct Diferido { public AudioClip clip; public float volumen; public float cuando; }

        private readonly List<Pedido> pedidos = new List<Pedido>(8);
        private readonly List<Diferido> diferidos = new List<Diferido>(4);
        private readonly float[] ultimaVez = new float[CantidadEfectos];
        private AudioClip[] clipDe;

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
            Silenciado = PlayerPrefs.GetInt(ClaveSilencio, 0) == 1;
            AudioListener.volume = Silenciado ? 0f : 1f;
            fuenteEfectos = NuevaFuente(false);
            fuenteExposicion = NuevaFuente(true);
            fuenteClics = NuevaFuente(false);

            exposicionContinua = Tono("ExposicionContinua", 1.0f, t => 0.22f * Onda(880f, t) + 0.08f * Onda(1760f, t));
            // 8 pulsos por segundo: 60 ms de tono y 65 ms de silencio, en bucle
            // Cada pulso entra y sale en 2 ms: cortado en seco, el final de cada pulso chasqueaba (8 chasquidos por segundo)
            exposicionPulsada = Tono("ExposicionPulsada", 1.0f, t =>
            {
                float fase = t % 0.125f;
                if (fase >= 0.06f) return 0f;
                return Mathf.Clamp01(Mathf.Min(fase, 0.06f - fase) / 0.002f) * (0.22f * Onda(880f, t) + 0.08f * Onda(1760f, t));
            });
            // Disparo de un toque (botón DISPARAR): 0,25 s del mismo tono, con un final suave para que no chasquee
            exposicionCorta = Tono("ExposicionCorta", 0.25f, t => (0.22f * Onda(880f, t) + 0.08f * Onda(1760f, t)) * Mathf.Clamp01((0.25f - t) / 0.03f));
            clic = Ruido("Clic", 0.012f, 0.5f);
            toque = Tono("Toque", 0.035f, t => 0.25f * Onda(2200f, t) * Caida(t, 0.035f));
            acierto = Tono("Acierto", 0.16f, t => 0.3f * Onda(Mathf.Lerp(880f, 1320f, t / 0.16f), t) * Caida(t, 0.16f));
            // Zumbido grave con solo 4 armónicos: la onda cuadrada perfecta (Mathf.Sign) saltaba de golpe 280 veces por
            // segundo, sonaba áspera y era 3 dB más fuerte que el acierto
            error = Tono("Error", 0.28f, t => (0.13f * Zumbido(140f, t) + 0.12f * Onda(70f, t)) * Caida(t, 0.28f));
            casoResuelto = Arpegio("CasoResuelto", new[] { 659.25f, 987.77f }, 0.13f);
            tutor = Arpegio("Tutor", new[] { 587.33f, 739.99f, 587.33f }, 0.14f);
            aprobado = Arpegio("Aprobado", new[] { 523.25f, 659.25f, 783.99f, 1046.5f }, 0.12f);
            noAprobado = Arpegio("NoAprobado", new[] { 440f, 369.99f, 293.66f }, 0.17f);

            clipDe = new[] { toque, acierto, error, casoResuelto, tutor, aprobado, noAprobado, exposicionCorta };
            for (int i = 0; i < CantidadEfectos; i++) ultimaVez[i] = -10f;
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
            Pedir(Efecto.DisparoCorto, volumen * 0.8f);
        }

        // Los clics del dosímetro van aparte y sin mezcla: su ritmo es la tasa de dosis
        public void Clic() => fuenteClics.PlayOneShot(clic, volumen * 0.7f);
        public void Toque() => Pedir(Efecto.Toque, volumen * 0.6f);
        public void Acierto() => Pedir(Efecto.Acierto, volumen);
        public void Error() => Pedir(Efecto.Error, volumen);
        public void CasoResuelto() => Pedir(Efecto.CasoResuelto, volumen);
        public void Tutor() => Pedir(Efecto.Tutor, volumen);
        public void Cierre(bool aprobo) => Pedir(aprobo ? Efecto.Aprobado : Efecto.NoAprobado, volumen);

        // ── Mezcla ────────────────────────────────────────────────────────────

        private void Pedir(Efecto e, float vol) => pedidos.Add(new Pedido { efecto = e, volumen = vol });

        private static bool EsVeredicto(Efecto e) => e != Efecto.Toque && e != Efecto.DisparoCorto;

        // Cada disparo se oye, aunque sean dos seguidos (como antes de la mezcla): el disparo no se descarta como repetido
        private static float SeparacionMinima(Efecto e) => e == Efecto.Toque ? 0.045f : e == Efecto.DisparoCorto ? 0f : 0.12f;

        private void Update()
        {
            float ahora = Time.unscaledTime;
            for (int i = diferidos.Count - 1; i >= 0; i--)
            {
                if (diferidos[i].cuando > ahora) continue;
                fuenteEfectos.PlayOneShot(diferidos[i].clip, diferidos[i].volumen);
                diferidos.RemoveAt(i);
            }
        }

        private void LateUpdate()
        {
            if (pedidos.Count == 0) return;
            float ahora = Time.unscaledTime;

            bool hayCaso = false, hayVeredicto = false;
            // El veredicto suena 0,12 s después del disparo, no de su propio pedido: si llega 0,10 s después del
            // pitido, espera 0,02 s más, no 0,12 s
            float instanteDisparo = ultimaVez[(int)Efecto.DisparoCorto];
            bool hayDisparo = ahora - instanteDisparo < RetrasoTrasDisparo;
            foreach (var p in pedidos)
            {
                // Solo cuenta lo que va a sonar: un veredicto repetido, que se descarta, no tapa un toque
                if (ahora - ultimaVez[(int)p.efecto] < SeparacionMinima(p.efecto)) continue;
                if (p.efecto == Efecto.CasoResuelto) hayCaso = true;
                if (p.efecto == Efecto.DisparoCorto) { hayDisparo = true; instanteDisparo = ahora; }
                if (EsVeredicto(p.efecto)) hayVeredicto = true;
            }

            foreach (var p in pedidos)
            {
                int i = (int)p.efecto;
                if (ahora - ultimaVez[i] < SeparacionMinima(p.efecto)) continue; // repetido (también dentro del cuadro)
                if (p.efecto == Efecto.Acierto && hayCaso) continue;
                if (p.efecto == Efecto.Toque && hayVeredicto) continue;
                ultimaVez[i] = ahora;
                if (EsVeredicto(p.efecto) && hayDisparo)
                    diferidos.Add(new Diferido { clip = clipDe[i], volumen = p.volumen, cuando = instanteDisparo + RetrasoTrasDisparo });
                else
                    fuenteEfectos.PlayOneShot(clipDe[i], p.volumen);
            }
            pedidos.Clear();
        }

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

        /// <summary>Onda cuadrada con los armónicos 1, 3, 5 y 7: grave y sin aspereza.</summary>
        private static float Zumbido(float hz, float t) =>
            1.2732395f * (Onda(hz, t) + Onda(3f * hz, t) / 3f + Onda(5f * hz, t) / 5f + Onda(7f * hz, t) / 7f);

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
