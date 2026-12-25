using UnityEngine;
using Wildwing.Falcon;

namespace Wildwing.Heist
{
    /// <summary>El jugador visto por la partida: si lleva un huevo y si se le puede golpear.</summary>
    [RequireComponent(typeof(BirdController), typeof(Rigidbody))]
    public class PlayerThief : MonoBehaviour, IFalconPrey
    {
        [Tooltip("Modelo del huevo que lleva colgando.")]
        [SerializeField] private GameObject carriedEgg;
        [Tooltip("Modelo del pájaro: parpadea mientras es invulnerable.")]
        [SerializeField] private Renderer body;

        private float invulnerableUntil;

        public BirdController Bird { get; private set; }
        public Rigidbody Body { get; private set; }
        public bool HasEgg { get; private set; }
        public bool IsVulnerable => Time.time >= invulnerableUntil;
        /// <summary>Va dentro de una bandada de estorninos: los halcones no lo distinguen.</summary>
        public bool IsHidden { get; set; }

        private void Awake()
        {
            Bird = GetComponent<BirdController>();
            Body = GetComponent<Rigidbody>();
            DropEgg();
        }

        public void TakeEgg(float drag)
        {
            HasEgg = true;
            Bird.CargoDrag = drag;
            carriedEgg.SetActive(true);
        }

        public void DropEgg()
        {
            HasEgg = false;
            Bird.CargoDrag = 0f;
            carriedEgg.SetActive(false);
        }

        public void Protect(float seconds) => invulnerableUntil = Time.time + seconds;

        /// <summary>Vuelve al punto de salida sin huevo ni efectos.</summary>
        public void Respawn(Vector3 position, float yaw)
        {
            DropEgg();
            invulnerableUntil = 0f;
            Bird.TeleportTo(position, yaw);
            if (BirdCameraFollow.Instance != null) BirdCameraFollow.Instance.SnapToTarget();
        }

        private void Update() => body.enabled = IsVulnerable || Mathf.Repeat(Time.time * 8f, 1f) < 0.6f;
    }
}
