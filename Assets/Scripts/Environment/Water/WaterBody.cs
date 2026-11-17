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

        private void Awake()
        {
            if (Instance == null)
            {
                Instance = this;
            }
        }

        private void OnValidate()
        {
            // Keep transform Y aligned to water level if moved
            Vector3 pos = transform.position;
            pos.y = waterLevel;
            transform.position = pos;
        }

        public bool IsUnderwater(Vector3 worldPosition)
        {
            return worldPosition.y < waterLevel;
        }

        public float GetAltitudeAboveWater(Vector3 worldPosition)
        {
            return worldPosition.y - waterLevel;
        }

        private void OnTriggerEnter(Collider other)
        {
            // Will be used for bird splashdown / flight feedback
        }
    }
}
