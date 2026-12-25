using UnityEngine;

namespace Wildwing.Falcon
{
    /// <summary>Chillido al lanzarse en picado y viento de sus alas al acercarse. Sonidos generados por código.</summary>
    [RequireComponent(typeof(FalconController), typeof(AudioSource))]
    public class FalconAudio : MonoBehaviour
    {
        private const int SampleRate = 22050;

        [SerializeField, Range(0f, 1f)] private float screechVolume = 0.9f;

        private FalconController falcon;
        private AudioSource source;
        private AudioClip screech;

        private void Awake()
        {
            falcon = GetComponent<FalconController>();
            source = GetComponent<AudioSource>();
            screech = BuildScreech();
            source.clip = BuildWind();
            source.loop = true;
            source.volume = 0f;
            source.Play();
        }

        private void OnEnable() => falcon.StoopStarted += Screech;
        private void OnDisable() => falcon.StoopStarted -= Screech;

        /// <summary>El viento crece con la velocidad; la distancia la resuelve el sonido 3D.</summary>
        private void Update()
        {
            float effort = Mathf.InverseLerp(40f, 120f, falcon.Flight.Speed);
            source.volume = Mathf.Lerp(0.1f, 0.8f, effort) * Mathf.Min(Time.timeScale, 1f);
            source.pitch = Mathf.Lerp(0.7f, 1.5f, effort);
        }

        // En 2D: el aviso de ataque tiene que oírse siempre, venga de donde venga.
        private void Screech() => AudioSource.PlayClipAtPoint(screech, Camera.main != null ? Camera.main.transform.position : transform.position, screechVolume);

        private static AudioClip BuildScreech()
        {
            var data = new float[(int)(SampleRate * 0.9f)];
            float phase = 0f;
            for (int i = 0; i < data.Length; i++)
            {
                float t = i / (float)data.Length;
                float call = Mathf.Repeat(t * 3f, 1f); // tres gritos seguidos
                float frequency = Mathf.Lerp(3000f, 1900f, call) + 120f * Mathf.Sin(t * 190f);
                phase += 2f * Mathf.PI * frequency / SampleRate;
                float envelope = Mathf.Sin(Mathf.PI * Mathf.Pow(call, 0.6f)) * (1f - 0.4f * t);
                data[i] = (0.6f * Mathf.Sin(phase) + 0.25f * Mathf.Sin(2f * phase) + 0.15f * (Random.value * 2f - 1f)) * envelope * 0.6f;
            }
            return Create("Chillido", data);
        }

        private static AudioClip BuildWind()
        {
            var data = new float[SampleRate * 2];
            float smooth = 0f;
            for (int i = 0; i < data.Length; i++)
            {
                smooth += ((Random.value * 2f - 1f) - smooth) * 0.12f;
                // Fundido en los extremos para que el bucle no haga clic.
                float edge = Mathf.Clamp01(Mathf.Min(i, data.Length - i) / (SampleRate * 0.1f));
                data[i] = smooth * 1.6f * edge;
            }
            return Create("Viento", data);
        }

        private static AudioClip Create(string clipName, float[] data)
        {
            AudioClip clip = AudioClip.Create(clipName, data.Length, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
