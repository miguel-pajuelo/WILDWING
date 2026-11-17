using UnityEngine;

namespace Wildwing.CameraControl
{
    [RequireComponent(typeof(Camera))]
    [AddComponentMenu("Wildwing/Camera/Camera Distance Culler")]
    public class CameraDistanceCuller : MonoBehaviour
    {
        [Header("Distancias Máximas de Renderizado (Culling en Metros)")]
        [Tooltip("Distancia máxima para renderizar árboles y vegetación.")]
        [Range(100f, 1000f)]
        public float treeCullDistance = 350.0f;

        [Tooltip("Distancia máxima para renderizar rocas.")]
        [Range(100f, 1000f)]
        public float rockCullDistance = 450.0f;

        private Camera targetCamera;

        private void Awake()
        {
            targetCamera = GetComponent<Camera>();
            ApplyCullDistances();
        }

        private void Start()
        {
            ApplyCullDistances();
        }

        public void ApplyCullDistances()
        {
            if (targetCamera == null) targetCamera = GetComponent<Camera>();
            if (targetCamera == null) return;

            float[] distances = new float[32];

            int vegLayer = LayerMask.NameToLayer("Vegetation");
            if (vegLayer != -1)
            {
                distances[vegLayer] = treeCullDistance;
            }

            int rockLayer = LayerMask.NameToLayer("Rocks");
            if (rockLayer != -1)
            {
                distances[rockLayer] = rockCullDistance;
            }

            targetCamera.layerCullDistances = distances;
        }

        private void OnValidate()
        {
            if (targetCamera != null)
            {
                ApplyCullDistances();
            }
        }
    }
}
