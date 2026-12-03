using UnityEngine;

namespace CArmSimulator.Audio
{
    /// <summary>
    /// Procedural Surgical & Medical Sound Effects Manager.
    /// Synthesizes clean audio clips in memory using AudioClip.Create and mathematical oscillators,
    /// avoiding external WAV/MP3 dependencies and ensuring 100% reliable execution in WebGL and Editor.
    /// </summary>
    public class AudioSFXManager : MonoBehaviour
    {
        public static AudioSFXManager Instance { get; private set; }

        [Header("Volume Configuration")]
        [Range(0f, 1f)] public float masterVolume = 0.85f;
        [Range(0f, 1f)] public float sfxVolume = 0.9f;

        private AudioSource audioSource;

        // Cached synthesized clips
        private AudioClip clipBeepXRay;
        private AudioClip clipWarningScatter;
        private AudioClip clipMotorMove;
        private AudioClip clipUIClick;
        // Respuesta al estudiante (craft-game-floors: game-audio): acierto, cierre de fase y ambiente
        private AudioClip clipSuccess;
        private AudioClip clipPhasePassed;
        private AudioClip clipPhaseFailed;
        private AudioClip clipAmbientBed;

        [Range(0f, 1f)] public float ambientVolume = 0.16f;
        // Fuente aparte para variar el tono del acierto (±8 %) sin afectar a los demás sonidos
        private AudioSource accentSource;
        private AudioSource ambientSource;

        private const int SAMPLE_RATE = 44100;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            DontDestroyOnLoad(gameObject);

            audioSource = GetComponent<AudioSource>();
            if (audioSource == null)
            {
                audioSource = gameObject.AddComponent<AudioSource>();
            }

            audioSource.playOnAwake = false;
            audioSource.spatialBlend = 0f; // 2D clean UI & medical sound
            audioSource.volume = masterVolume * sfxVolume;

            accentSource = gameObject.AddComponent<AudioSource>();
            accentSource.playOnAwake = false;
            accentSource.spatialBlend = 0f;

            ambientSource = gameObject.AddComponent<AudioSource>();
            ambientSource.playOnAwake = false;
            ambientSource.spatialBlend = 0f;
            ambientSource.loop = true;

            SynthesizeAllClips();
        }

        /// <summary>
        /// Guarantees that an AudioSFXManager exists in the current scene.
        /// </summary>
        public static AudioSFXManager EnsureInstance()
        {
            if (Instance != null) return Instance;

            var existing = FindAnyObjectByType<AudioSFXManager>();
            if (existing != null)
            {
                Instance = existing;
                return Instance;
            }

            var go = new GameObject("AudioSFXManager");
            Instance = go.AddComponent<AudioSFXManager>();
            return Instance;
        }

        private void SynthesizeAllClips()
        {
            clipBeepXRay = GenerateBeepClip(1850f, 0.22f);
            clipWarningScatter = GenerateWarningClip();
            clipMotorMove = GenerateMotorClip(130f, 0.85f);
            clipUIClick = GenerateClickClip(2200f, 0.04f);
            clipSuccess = GenerateGlideClip(880f, 1320f, 0.11f, "SFX_Success");
            clipPhasePassed = GenerateArpeggioClip(new[] { 523.25f, 659.25f, 783.99f, 1046.5f }, 0.12f, "SFX_PhasePassed");
            clipPhaseFailed = GenerateArpeggioClip(new[] { 440f, 369.99f, 293.66f }, 0.16f, "SFX_PhaseFailed");
            clipAmbientBed = GenerateAmbientBed(6.0f);
        }

        // ════════════════════════════════════════════════════════════════════
        // Public Sound Trigger Methods
        // ════════════════════════════════════════════════════════════════════

        /// <summary>High-pitched medical beep indicating active X-Ray fluoroscopic exposure.</summary>
        public void PlayBeepXRay()
        {
            PlayClip(clipBeepXRay, 0.95f);
        }

        /// <summary>Pulsed acoustic alarm indicating radiation hazard (inverted tube, missing PPE, thermal overload).</summary>
        public void PlayWarningScatter()
        {
            PlayClip(clipWarningScatter, 1.0f);
        }

        /// <summary>Low electric stepper/servo motor hum during C-Arm translation or orbital rotation.</summary>
        public void PlayMotorMove()
        {
            PlayClip(clipMotorMove, 0.75f);
        }

        /// <summary>Crisp tactile metallic switch click on console button press.</summary>
        public void PlayUIClick()
        {
            PlayClip(clipUIClick, 0.65f);
        }

        /// <summary>Acierto: tono ascendente corto, con el tono variado ±8 % para que no canse al repetirse.</summary>
        public void PlaySuccess()
        {
            if (clipSuccess == null || accentSource == null) return;
            accentSource.pitch = Random.Range(0.92f, 1.08f);
            accentSource.PlayOneShot(clipSuccess, 0.55f * masterVolume * sfxVolume);
        }

        /// <summary>Fase superada: arpegio mayor ascendente.</summary>
        public void PlayPhasePassed()
        {
            PlayClip(clipPhasePassed, 0.7f);
        }

        /// <summary>Fase no superada: arpegio descendente, más suave.</summary>
        public void PlayPhaseFailed()
        {
            PlayClip(clipPhaseFailed, 0.55f);
        }

        /// <summary>
        /// Ambiente de quirófano en bucle (zumbido bajo de equipos + monitor de signos a ~70 lpm), muy
        /// bajo. En WebGL suena desde la primera interacción, cuando el navegador habilita el audio.
        /// </summary>
        public void StartAmbient()
        {
            if (ambientSource == null || clipAmbientBed == null || ambientSource.isPlaying) return;
            ambientSource.clip = clipAmbientBed;
            ambientSource.volume = ambientVolume * masterVolume;
            ambientSource.Play();
        }

        private void PlayClip(AudioClip clip, float volumeScale)
        {
            if (clip == null) return;
            if (audioSource == null)
            {
                audioSource = GetComponent<AudioSource>();
                if (audioSource == null) audioSource = gameObject.AddComponent<AudioSource>();
            }

            audioSource.PlayOneShot(clip, volumeScale * masterVolume * sfxVolume);
        }

        // ════════════════════════════════════════════════════════════════════
        // Mathematical Sound Synthesis (Zero Assets / In-Memory AudioClips)
        // ════════════════════════════════════════════════════════════════════

        private AudioClip GenerateBeepClip(float frequency, float duration)
        {
            int totalSamples = Mathf.FloorToInt(SAMPLE_RATE * duration);
            float[] data = new float[totalSamples];

            float attackSamples = SAMPLE_RATE * 0.008f;
            float releaseSamples = SAMPLE_RATE * 0.035f;

            for (int i = 0; i < totalSamples; i++)
            {
                float t = (float)i / SAMPLE_RATE;
                float envelope = 1f;

                if (i < attackSamples)
                    envelope = i / attackSamples;
                else if (i > totalSamples - releaseSamples)
                    envelope = (totalSamples - i) / releaseSamples;

                // Pure sine tone with slight 2nd harmonic (warm fluoroscopy chime)
                float wave = Mathf.Sin(2f * Mathf.PI * frequency * t) * 0.85f +
                             Mathf.Sin(2f * Mathf.PI * frequency * 2f * t) * 0.15f;

                data[i] = wave * envelope * 0.75f;
            }

            var clip = AudioClip.Create("SFX_BeepXRay", totalSamples, 1, SAMPLE_RATE, false);
            clip.SetData(data, 0);
            return clip;
        }

        private AudioClip GenerateWarningClip()
        {
            float duration = 0.52f;
            int totalSamples = Mathf.FloorToInt(SAMPLE_RATE * duration);
            float[] data = new float[totalSamples];

            for (int i = 0; i < totalSamples; i++)
            {
                float t = (float)i / SAMPLE_RATE;
                float sample = 0f;

                // Tone 1: 880 Hz for 0.0s - 0.20s
                if (t >= 0f && t < 0.20f)
                {
                    float localT = t;
                    float env = Mathf.Sin(localT / 0.20f * Mathf.PI);
                    sample = Mathf.Sin(2f * Mathf.PI * 880f * localT) * env;
                }
                // Tone 2: 1200 Hz for 0.26s - 0.50s (urgent high alarm)
                else if (t >= 0.26f && t < 0.50f)
                {
                    float localT = t - 0.26f;
                    float env = Mathf.Sin(localT / 0.24f * Mathf.PI);
                    // Add slight triangular grit
                    sample = (Mathf.Sin(2f * Mathf.PI * 1200f * localT) * 0.8f +
                              Mathf.Sin(2f * Mathf.PI * 2400f * localT) * 0.2f) * env;
                }

                data[i] = sample * 0.8f;
            }

            var clip = AudioClip.Create("SFX_WarningScatter", totalSamples, 1, SAMPLE_RATE, false);
            clip.SetData(data, 0);
            return clip;
        }

        private AudioClip GenerateMotorClip(float baseFreq, float duration)
        {
            int totalSamples = Mathf.FloorToInt(SAMPLE_RATE * duration);
            float[] data = new float[totalSamples];

            float rampSamples = SAMPLE_RATE * 0.12f;

            for (int i = 0; i < totalSamples; i++)
            {
                float t = (float)i / SAMPLE_RATE;
                float env = 1f;

                if (i < rampSamples) env = i / rampSamples;
                else if (i > totalSamples - rampSamples) env = (totalSamples - i) / rampSamples;

                // Subtle motor speed flutter (6 Hz LFO)
                float freq = baseFreq + Mathf.Sin(2f * Mathf.PI * 6f * t) * 4f;

                float wave = Mathf.Sin(2f * Mathf.PI * freq * t) * 0.6f +
                             Mathf.Sin(2f * Mathf.PI * freq * 2f * t) * 0.28f +
                             Mathf.Sin(2f * Mathf.PI * freq * 3f * t) * 0.12f;

                // Subtle mechanical friction noise
                float noise = (Random.value * 2f - 1f) * 0.05f;

                data[i] = (wave + noise) * env * 0.7f;
            }

            var clip = AudioClip.Create("SFX_MotorMove", totalSamples, 1, SAMPLE_RATE, false);
            clip.SetData(data, 0);
            return clip;
        }

        private AudioClip GenerateClickClip(float frequency, float duration)
        {
            int totalSamples = Mathf.FloorToInt(SAMPLE_RATE * duration);
            float[] data = new float[totalSamples];

            for (int i = 0; i < totalSamples; i++)
            {
                float t = (float)i / SAMPLE_RATE;
                // Fast exponential decay
                float env = Mathf.Exp(-t * 110f);

                float wave = Mathf.Sin(2f * Mathf.PI * frequency * t) * 0.8f +
                             (Random.value * 2f - 1f) * 0.2f;

                data[i] = wave * env * 0.9f;
            }

            var clip = AudioClip.Create("SFX_UIClick", totalSamples, 1, SAMPLE_RATE, false);
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>Envolvente de 5 ms al inicio y al final: sin ella el borde del clip suena como un clic.</summary>
        private static float EdgeFade(int i, int total)
        {
            float edge = SAMPLE_RATE * 0.005f;
            return Mathf.Min(1f, i / edge, (total - i) / edge);
        }

        /// <summary>Seno que sube de <paramref name="from"/> a <paramref name="to"/> Hz con caída rápida.</summary>
        private AudioClip GenerateGlideClip(float from, float to, float duration, string name)
        {
            int total = Mathf.FloorToInt(SAMPLE_RATE * duration);
            float[] data = new float[total];
            float phase = 0f;
            for (int i = 0; i < total; i++)
            {
                float k = (float)i / total;
                float freq = Mathf.Lerp(from, to, Mathf.Sqrt(k));
                phase += 2f * Mathf.PI * freq / SAMPLE_RATE;
                float env = Mathf.Exp(-k * 3.2f) * EdgeFade(i, total);
                data[i] = (Mathf.Sin(phase) * 0.8f + Mathf.Sin(phase * 2f) * 0.12f) * env;
            }
            var clip = AudioClip.Create(name, total, 1, SAMPLE_RATE, false);
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>Notas encadenadas con leve solapamiento (seno + algo de cuadrada suave).</summary>
        private AudioClip GenerateArpeggioClip(float[] notes, float noteDuration, string name)
        {
            float tail = 0.25f;
            int noteSamples = Mathf.FloorToInt(SAMPLE_RATE * noteDuration);
            int total = noteSamples * notes.Length + Mathf.FloorToInt(SAMPLE_RATE * tail);
            float[] data = new float[total];
            for (int n = 0; n < notes.Length; n++)
            {
                int start = n * noteSamples;
                int length = Mathf.Min(total - start, Mathf.FloorToInt(noteSamples * 1.6f) + (n == notes.Length - 1 ? Mathf.FloorToInt(SAMPLE_RATE * tail) : 0));
                for (int i = 0; i < length; i++)
                {
                    float t = (float)i / SAMPLE_RATE;
                    float env = Mathf.Exp(-t * 7f) * EdgeFade(i, length);
                    float w = Mathf.Sin(2f * Mathf.PI * notes[n] * t);
                    float square = Mathf.Sign(w) * 0.12f;
                    data[start + i] += (w * 0.55f + square) * env;
                }
            }
            for (int i = 0; i < total; i++) data[i] = Mathf.Clamp(data[i], -1f, 1f) * EdgeFade(i, total);
            var clip = AudioClip.Create(name, total, 1, SAMPLE_RATE, false);
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>
        /// Ambiente en bucle: ruido marrón filtrado (sala), zumbido de 100 Hz de los equipos y el pitido
        /// suave de un monitor de signos cada 0,857 s (70 lpm). La duración es múltiplo exacto del
        /// pitido para que el bucle no se note.
        /// </summary>
        private AudioClip GenerateAmbientBed(float approxSeconds)
        {
            const float beatPeriod = 60f / 70f;
            int beats = Mathf.Max(1, Mathf.RoundToInt(approxSeconds / beatPeriod));
            int total = Mathf.FloorToInt(SAMPLE_RATE * beatPeriod * beats);
            float[] data = new float[total];
            float brown = 0f, lowpass = 0f;
            var rng = new System.Random(1234);
            int beatSamples = Mathf.FloorToInt(SAMPLE_RATE * beatPeriod);
            int beepSamples = Mathf.FloorToInt(SAMPLE_RATE * 0.07f);
            for (int i = 0; i < total; i++)
            {
                float t = (float)i / SAMPLE_RATE;
                brown = Mathf.Clamp(brown + ((float)rng.NextDouble() * 2f - 1f) * 0.02f, -1f, 1f);
                lowpass += (brown - lowpass) * 0.05f;
                float hum = Mathf.Sin(2f * Mathf.PI * 100f * t) * 0.10f + Mathf.Sin(2f * Mathf.PI * 200f * t) * 0.03f;
                float room = lowpass * 0.9f + hum;

                int inBeat = i % beatSamples;
                float beep = 0f;
                if (inBeat < beepSamples)
                {
                    float bt = (float)inBeat / SAMPLE_RATE;
                    beep = Mathf.Sin(2f * Mathf.PI * 1046.5f * bt) * Mathf.Exp(-bt * 40f) * EdgeFade(inBeat, beepSamples) * 0.22f;
                }
                data[i] = Mathf.Clamp(room + beep, -1f, 1f) * 0.8f;
            }
            // Cruce suave entre el final y el principio del ruido para que el bucle no haga clic
            int xf = Mathf.FloorToInt(SAMPLE_RATE * 0.05f);
            for (int i = 0; i < xf; i++)
            {
                float k = (float)i / xf;
                data[i] = Mathf.Lerp(data[total - xf + i], data[i], k);
            }
            var clip = AudioClip.Create("SFX_AmbientOR", total, 1, SAMPLE_RATE, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
