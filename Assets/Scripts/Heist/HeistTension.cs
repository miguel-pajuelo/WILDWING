using UnityEngine;
using Wildwing.Falcon;

namespace Wildwing.Heist
{
    /// <summary>
    /// Angustia: cuanto más cerca está un halcón que te persigue, más rápido y más fuerte se oye latir el corazón.
    /// Escondido entre los estorninos, se calma.
    /// </summary>
    [RequireComponent(typeof(HeistGame), typeof(AudioSource))]
    public class HeistTension : MonoBehaviour
    {
        private const int SampleRate = 22050;

        [Tooltip("Distancia a la que se empieza a notar (m).")] [SerializeField] private float farDistance = 170f;
        [Tooltip("Distancia a la que es máxima (m).")] [SerializeField] private float nearDistance = 25f;
        [Tooltip("Segundos entre latidos: tranquilo y al máximo.")] [SerializeField] private Vector2 beatInterval = new Vector2(1.05f, 0.42f);
        [SerializeField, Range(0f, 1f)] private float volume = 0.85f;

        private HeistGame game;
        private AudioSource source;
        private AudioClip heartbeat;
        private float nextBeat;

        /// <summary>0 = tranquilo, 1 = tiene uno encima.</summary>
        public float Level { get; private set; }

        private void Awake()
        {
            game = GetComponent<HeistGame>();
            source = GetComponent<AudioSource>();
            heartbeat = BuildHeartbeat();
        }

        private void Update()
        {
            Level = Mathf.MoveTowards(Level, TargetLevel(), Time.deltaTime * 1.2f);
            if (Level < 0.05f || Time.time < nextBeat) return;

            nextBeat = Time.time + Mathf.Lerp(beatInterval.x, beatInterval.y, Level);
            source.PlayOneShot(heartbeat, volume * Mathf.Lerp(0.25f, 1f, Level));
        }

        private float TargetLevel()
        {
            if (game.Phase is not PlayingState || game.Thief.IsHidden) return 0f;

            float nearest = float.MaxValue;
            foreach (FalconController falcon in game.Falcons.Falcons)
                if (falcon.IsHunting) nearest = Mathf.Min(nearest, Vector3.Distance(falcon.Flight.Position, game.Thief.Body.position));
            return Mathf.InverseLerp(farDistance, nearDistance, nearest);
        }

        /// <summary>Dos golpes graves seguidos: «pum-pum».</summary>
        private static AudioClip BuildHeartbeat()
        {
            var data = new float[(int)(SampleRate * 0.4f)];
            for (int i = 0; i < data.Length; i++)
            {
                float time = i / (float)SampleRate;
                data[i] = Thump(time, 62f) + 0.7f * Thump(time - 0.17f, 52f);
            }
            AudioClip clip = AudioClip.Create("Latido", data.Length, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static float Thump(float time, float frequency)
        {
            if (time < 0f) return 0f;
            float envelope = Mathf.Min(time * 200f, 1f) * Mathf.Exp(-time * 22f);
            // Con el segundo armónico se oye también en los altavoces de un portátil.
            return envelope * (0.7f * Mathf.Sin(2f * Mathf.PI * frequency * time) + 0.3f * Mathf.Sin(4f * Mathf.PI * frequency * time));
        }
    }
}
