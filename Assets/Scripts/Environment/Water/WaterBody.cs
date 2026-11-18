using UnityEngine;

namespace Wildwing.Environment
{
    [AddComponentMenu("Wildwing/Environment/Water Body")]
    public class WaterBody : MonoBehaviour
    {
        [Header("Water Settings")]
        [Tooltip("World Y elevation representing sea / river level.")]
        public float waterLevel = 55.0f;

        [Tooltip("True if this body represents ocean / main river network.")]
        public bool isMainWaterNetwork = true;

        [Header("Flight Interaction")]
        [Tooltip("Minimum distance above water to trigger aerodynamic ground effect / skim.")]
        public float skimSurfaceThreshold = 5.0f;

        public static WaterBody Instance { get; private set; }

        private void OnEnable()
        {
            if (Instance == null) Instance = this;
        }

        private void OnDisable()
        {
            // Evita que quede una referencia a un objeto destruido (p. ej. con Domain Reload desactivado).
            if (Instance == this) Instance = null;
        }

        private void OnValidate()
        {
            // Keep transform Y aligned to water level if moved (solo si cambia, para no ensuciar la escena)
            Vector3 pos = transform.position;
            if (!Mathf.Approximately(pos.y, waterLevel))
            {
                pos.y = waterLevel;
                transform.position = pos;
            }
        }

        public bool IsUnderwater(Vector3 worldPosition)
        {
            return worldPosition.y < waterLevel;
        }

        public float GetAltitudeAboveWater(Vector3 worldPosition)
        {
            return worldPosition.y - waterLevel;
        }
        // La interacción del pájaro con el agua la gestiona BirdController (UpdateWaterSurface).
    }
}
