using System;
using UnityEngine;

namespace Wildwing.Rings
{
    public enum RingRole
    {
        Start,     // Verde: se puede cruzar ya, aunque no sea el siguiente
        Next,      // Naranja: el siguiente aro a cruzar
        Future,    // Gris: aros futuros en la ruta (no detectan el cruce)
        Finish     // Dorado: último aro
    }

    /// <summary>
    /// Un aro de la ruta: qué papel tiene en ella y cuándo lo cruza el pájaro, en cualquier sentido.
    /// Cómo se ve cada papel lo decide FlightRingVisuals.
    /// </summary>
    [SelectionBase]
    [RequireComponent(typeof(BoxCollider))]
    public class FlightRing : MonoBehaviour
    {
        [Tooltip("Papel del aro dentro de la ruta.")]
        [SerializeField] private RingRole role = RingRole.Future;
        [Tooltip("Distancia al centro (m) a la que cuenta como cruzado. Algo mayor que el aro, para dar margen.")]
        [Range(2f, 30f)]
        [SerializeField] private float detectionRadius = 12f;

        private BoxCollider trigger;
        private BirdController bird;
        private Vector3 previousPosition;  // del pájaro, en el fotograma anterior
        private bool hasPreviousPosition;

        /// <summary>El pájaro del jugador acaba de cruzar este aro.</summary>
        public event Action<FlightRing> Crossed;
        /// <summary>Se ha encendido, apagado o cambiado de papel.</summary>
        public event Action Changed;

        public RingRole Role => role;
        public bool IsVisible { get; private set; } = true;
        /// <summary>¿Está encendido? Los grises solo marcan el recorrido.</summary>
        public bool IsLit => IsVisible && role != RingRole.Future;

        private void Awake()
        {
            trigger = GetComponent<BoxCollider>();
            trigger.isTrigger = true;
            trigger.size = new Vector3(detectionRadius * 2f, detectionRadius * 2f, 6f);
        }

        /// <summary>A quién tiene que detectar.</summary>
        public void Track(BirdController target) => bird = target;

        public void Show(RingRole newRole)
        {
            if (!IsVisible || newRole != role) Change(newRole, true);
        }

        public void Hide()
        {
            if (IsVisible) Change(role, false);
        }

        private void Change(RingRole newRole, bool visible)
        {
            role = newRole;
            IsVisible = visible;
            trigger.enabled = visible;
            hasPreviousPosition = false; // una posición antigua, de cuando no se comprobaba, daría un falso cruce
            Changed?.Invoke();
        }

        private void Update()
        {
            if (IsLit && bird != null) CheckPlaneCrossing();
        }

        /// <summary>A mucha velocidad el pájaro puede saltarse el trigger: se mira si ha pasado de un lado al otro del aro.</summary>
        private void CheckPlaneCrossing()
        {
            Vector3 position = bird.transform.position;
            bool canCompare = hasPreviousPosition;
            Vector3 before = transform.InverseTransformPoint(previousPosition);
            Vector3 after = transform.InverseTransformPoint(position);
            previousPosition = position;
            hasPreviousPosition = true;
            if (!canCompare) return;

            bool crossesPlane = (before.z < 0f && after.z >= 0f) || (before.z > 0f && after.z <= 0f);
            if (!crossesPlane) return;

            float t = Mathf.Abs(before.z) / (Mathf.Abs(before.z) + Mathf.Abs(after.z) + 1e-5f);
            Vector2 crossing = Vector3.Lerp(before, after, t);
            if (crossing.magnitude <= detectionRadius) Crossed?.Invoke(this);
        }

        private void OnTriggerEnter(Collider other)
        {
            if (IsLit && other.GetComponentInParent<BirdController>() != null) Crossed?.Invoke(this);
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.color = new Color(0.2f, 0.85f, 1f, 0.45f);
            Gizmos.DrawWireSphere(Vector3.zero, detectionRadius);
        }
    }
}
