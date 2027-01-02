using System;
using UnityEngine;

namespace Wildwing.Rings
{
    /// <summary>
    /// Sonidos de los aros y de la partida: campanas y fanfarrias generadas por código, sin archivos de audio.
    /// Cada uno se crea la primera vez que suena.
    /// </summary>
    public static class FlightRingAudio
    {
        private const int SampleRate = 44100;
        private const float Tau = 2f * Mathf.PI;

        private static AudioSource source;
        private static AudioClip startClip;
        private static AudioClip passClip;
        private static AudioClip finishClip;
        private static AudioClip timeoutClip;

        public static void PlayStartChime()
        {
            if (startClip == null) startClip = Chime("StartChime", 0.45f, 523.25f, 659.25f, 783.99f); // Do5, Mi5, Sol5
            Source.PlayOneShot(startClip, 0.9f);
        }

        public static void PlayRingPass(float pitch = 1f)
        {
            if (passClip == null) passClip = Chime("PassChime", 0.35f, 880f, 1318.5f); // La5, Mi6
            Source.pitch = pitch;
            Source.PlayOneShot(passClip, 0.85f);
            Source.pitch = 1f;
        }

        public static void PlayFinishFanfare()
        {
            if (finishClip == null) finishClip = Fanfare("FinishFanfare", 0.95f, 523.25f, 659.25f, 783.99f, 1046.50f); // Do5, Mi5, Sol5, Do6
            Source.PlayOneShot(finishClip, 1f);
        }

        public static void PlayTimeoutWarning()
        {
            if (timeoutClip == null) timeoutClip = FallingTone("TimeoutTone", 0.4f, 260f, 180f);
            Source.PlayOneShot(timeoutClip, 0.8f);
        }

        private static AudioSource Source
        {
            get
            {
                if (source != null) return source;
                var go = new GameObject("[FlightRingAudio]");
                UnityEngine.Object.DontDestroyOnLoad(go);
                source = go.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.spatialBlend = 0f; // se oye igual en todas partes
                source.volume = 0.85f;
                return source;
            }
        }

        /// <summary>Varias notas a la vez que se apagan poco a poco.</summary>
        private static AudioClip Chime(string name, float duration, params float[] frequencies) => Synthesize(name, duration, t =>
        {
            float wave = 0f;
            foreach (float frequency in frequencies) wave += Mathf.Sin(Tau * frequency * t);
            return wave / frequencies.Length * Mathf.Exp(-t * 6f) * 0.7f;
        });

        /// <summary>Las notas una detrás de otra.</summary>
        private static AudioClip Fanfare(string name, float duration, params float[] notes)
        {
            float noteTime = duration / (notes.Length + 0.5f);
            return Synthesize(name, duration, t =>
            {
                int note = Mathf.Min(Mathf.FloorToInt(t / noteTime), notes.Length - 1);
                float angle = Tau * notes[note] * t;
                return (Mathf.Sin(angle) + 0.3f * Mathf.Sin(2f * angle)) * Mathf.Exp(-(t - note * noteTime) * 4.5f) * 0.6f;
            });
        }

        private static AudioClip FallingTone(string name, float duration, float from, float to) => Synthesize(name, duration, t =>
            Mathf.Sin(Tau * Mathf.Lerp(from, to, t / duration) * t) * (1f - t / duration) * 0.5f);

        /// <param name="wave">Valor de la onda (-1..1) en cada instante (s).</param>
        private static AudioClip Synthesize(string name, float duration, Func<float, float> wave)
        {
            var data = new float[Mathf.CeilToInt(SampleRate * duration)];
            for (int i = 0; i < data.Length; i++) data[i] = wave((float)i / SampleRate);
            AudioClip clip = AudioClip.Create(name, data.Length, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
