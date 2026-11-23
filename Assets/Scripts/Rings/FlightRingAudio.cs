using UnityEngine;

namespace Wildwing.Rings
{
    /// <summary>
    /// Generador procedural de efectos de sonido para los aros de vuelo.
    /// No requiere archivos .wav externos: sintetiza campanas y fanfarrias agradables en tiempo real.
    /// </summary>
    public static class FlightRingAudio
    {
        private static AudioSource audioSource;
        private static AudioClip startClip;
        private static AudioClip passClip;
        private static AudioClip finishClip;
        private static AudioClip timeoutClip;

        private static void EnsureAudioSource()
        {
            if (audioSource != null) return;

            GameObject go = GameObject.Find("[FlightRingAudio]");
            if (go == null)
            {
                go = new GameObject("[FlightRingAudio]");
                Object.DontDestroyOnLoad(go);
            }
            audioSource = go.GetComponent<AudioSource>();
            if (audioSource == null)
            {
                audioSource = go.AddComponent<AudioSource>();
                audioSource.playOnAwake = false;
                audioSource.spatialBlend = 0f; // 2D global sound
                audioSource.volume = 0.85f;
            }
        }

        public static void PlayStartChime()
        {
            EnsureAudioSource();
            if (startClip == null)
            {
                startClip = CreateChimeClip("StartChime", new float[] { 523.25f, 659.25f, 783.99f }, 0.45f); // C5 - E5 - G5
            }
            audioSource.PlayOneShot(startClip, 0.9f);
        }

        public static void PlayRingPass(float pitch = 1f)
        {
            EnsureAudioSource();
            if (passClip == null)
            {
                passClip = CreateChimeClip("PassChime", new float[] { 880f, 1318.5f }, 0.35f); // A5 - E6
            }
            audioSource.pitch = pitch;
            audioSource.PlayOneShot(passClip, 0.85f);
            audioSource.pitch = 1f;
        }

        public static void PlayFinishFanfare()
        {
            EnsureAudioSource();
            if (finishClip == null)
            {
                finishClip = CreateFanfareClip("FinishFanfare", 0.95f);
            }
            audioSource.PlayOneShot(finishClip, 1.0f);
        }

        public static void PlayTimeoutWarning()
        {
            EnsureAudioSource();
            if (timeoutClip == null)
            {
                timeoutClip = CreateToneClip("TimeoutTone", 260f, 180f, 0.4f);
            }
            audioSource.PlayOneShot(timeoutClip, 0.8f);
        }

        private static AudioClip CreateChimeClip(string name, float[] frequencies, float duration)
        {
            int sampleRate = 44100;
            int samples = Mathf.CeilToInt(sampleRate * duration);
            float[] data = new float[samples];

            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / sampleRate;
                float envelope = Mathf.Exp(-t * 6f); // Decaimiento exponencial agradable

                float wave = 0f;
                for (int f = 0; f < frequencies.Length; f++)
                {
                    wave += Mathf.Sin(2f * Mathf.PI * frequencies[f] * t);
                }
                wave /= frequencies.Length;

                data[i] = wave * envelope * 0.7f;
            }

            AudioClip clip = AudioClip.Create(name, samples, 1, sampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip CreateFanfareClip(string name, float duration)
        {
            int sampleRate = 44100;
            int samples = Mathf.CeilToInt(sampleRate * duration);
            float[] data = new float[samples];

            // Secuencia de tres notas arpegiadas C5 -> E5 -> G5 -> C6
            float[] notes = new float[] { 523.25f, 659.25f, 783.99f, 1046.50f };
            float stepTime = duration / (notes.Length + 0.5f);

            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / sampleRate;
                int currentNote = Mathf.Min(Mathf.FloorToInt(t / stepTime), notes.Length - 1);
                float noteFreq = notes[currentNote];
                float noteT = t - currentNote * stepTime;

                float envelope = Mathf.Exp(-noteT * 4.5f);
                float wave = Mathf.Sin(2f * Mathf.PI * noteFreq * t) + 0.3f * Mathf.Sin(4f * Mathf.PI * noteFreq * t);

                data[i] = wave * envelope * 0.6f;
            }

            AudioClip clip = AudioClip.Create(name, samples, 1, sampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip CreateToneClip(string name, float freqStart, float freqEnd, float duration)
        {
            int sampleRate = 44100;
            int samples = Mathf.CeilToInt(sampleRate * duration);
            float[] data = new float[samples];

            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / sampleRate;
                float progress = t / duration;
                float currentFreq = Mathf.Lerp(freqStart, freqEnd, progress);
                float envelope = 1f - progress;

                data[i] = Mathf.Sin(2f * Mathf.PI * currentFreq * t) * envelope * 0.5f;
            }

            AudioClip clip = AudioClip.Create(name, samples, 1, sampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
