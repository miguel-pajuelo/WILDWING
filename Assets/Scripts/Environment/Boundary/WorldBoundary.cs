using UnityEngine;
using UnityEngine.Rendering;

namespace Wildwing.Environment
{
    /// <summary>
    /// Borde del mapa: al acercarse, un viento en contra devuelve al pájaro hacia el centro mientras la niebla se espesa y sale
    /// un aviso. Un banco de nubes (CloudWallMesh) alrededor tapa el vacío de fuera.
    /// </summary>
    [ExecuteInEditMode]
    [AddComponentMenu("Wildwing/Environment/World Boundary")]
    public class WorldBoundary : MonoBehaviour
    {
        private const string CloudWallName = "VisualCloudWall";

        [Header("Contorno")]
        [Tooltip("Centro del mapa en coordenadas de mundo.")]
        [SerializeField] private Vector3 center = new Vector3(1000f, 0f, 1000f);
        [Tooltip("Distancia del centro al límite (m).")]
        [Range(400f, 1500f)] [SerializeField] private float radius = 980f;
        [Tooltip("Centrar automáticamente en el Terreno activo si existe.")]
        [SerializeField] private bool autoCenterOnTerrain = true;

        [Header("Banco de nubes")]
        [SerializeField] private bool generateCloudWall = true;
        [SerializeField] private Color cloudWallColor = new Color(0.88f, 0.93f, 0.98f, 0.85f);
        [SerializeField] private float cloudTopHeight = 850f;
        [SerializeField] private float cloudBottomHeight = -50f;

        [Header("Viento en contra")]
        [Tooltip("Ancho de la zona de viento antes del borde (metros).")]
        [Range(20f, 150f)] [SerializeField] private float headwindZoneWidth = 65f;
        [Tooltip("Intensidad del viento que guía al pájaro de vuelta.")]
        [Range(1f, 15f)] [SerializeField] private float returnForce = 5.5f;

        private readonly BoundaryWarning warning = new BoundaryWarning();
        private BoundaryFog fog;
        private BirdController bird;
        private Rigidbody birdBody;
        private float headwind; // 0 fuera de la zona de viento, 1 en el borde

        private void OnEnable()
        {
            if (autoCenterOnTerrain && Terrain.activeTerrain != null)
            {
                center = Terrain.activeTerrain.transform.position + Terrain.activeTerrain.terrainData.size * 0.5f;
                center.y = 0f;
            }
            if (generateCloudWall) BuildCloudWall();
            if (Application.isPlaying) fog = new BoundaryFog();
        }

        private void OnDisable() => fog?.Thicken(0f);

        private void Start()
        {
            bird = FindAnyObjectByType<BirdController>();
            if (bird != null) birdBody = bird.GetComponent<Rigidbody>();
        }

        private void Update()
        {
            if (!Application.isPlaying || bird == null) return;

            Vector3 fromCenter = bird.transform.position - center;
            float distance = radius - new Vector2(fromCenter.x, fromCenter.z).magnitude; // negativa si ya está fuera
            if (distance <= headwindZoneWidth)
            {
                headwind = Mathf.Clamp01(1f - distance / headwindZoneWidth);
                fog.Thicken(headwind);
                PushBack(isOutside: distance <= 0f);
            }
            else if (headwind > 0f)
            {
                headwind = Mathf.MoveTowards(headwind, 0f, Time.deltaTime * 1.5f);
                fog.Thicken(headwind);
            }
        }

        /// <summary>Empuja hacia el centro, más fuerte cuanto más cerca del borde, y va girando el vuelo hacia allí.</summary>
        private void PushBack(bool isOutside)
        {
            Vector3 inwards = center - bird.transform.position;
            inwards.y = 0f;
            inwards.Normalize();

            float push = isOutside ? returnForce * 18f : returnForce * headwind * 12f;
            birdBody.AddForce(inwards * push, ForceMode.Acceleration);

            Vector3 velocity = birdBody.linearVelocity;
            if (velocity.sqrMagnitude <= 1f) return;
            float maxTurn = Mathf.Lerp(0.8f, 2.5f, headwind) * Time.deltaTime;
            birdBody.linearVelocity = Vector3.RotateTowards(velocity, inwards * velocity.magnitude, maxTurn, 0f);
        }

        private void OnGUI()
        {
            if (headwind <= 0.15f || bird == null || bird.Pilot != null) return; // en la presentación no lo maneja nadie
            warning.Draw(headwind);
        }

        private void BuildCloudWall()
        {
            Transform wall = transform.Find(CloudWallName);
            if (wall == null)
            {
                wall = new GameObject(CloudWallName, typeof(MeshFilter), typeof(MeshRenderer)).transform;
                wall.SetParent(transform, false);
            }
            wall.position = center;
            wall.GetComponent<MeshFilter>().sharedMesh = CloudWallMesh.Build(radius, cloudBottomHeight, cloudTopHeight);

            Material material = UrpMaterialUtil.CreateTransparentUnlit(cloudWallColor);
            material.name = "M_BoundaryCloudWall_Runtime";
            material.SetFloat("_Cull", (float)CullMode.Off); // se ve por los dos lados
            var wallRenderer = wall.GetComponent<MeshRenderer>();
            wallRenderer.sharedMaterial = material;
            wallRenderer.shadowCastingMode = ShadowCastingMode.Off;
            wallRenderer.receiveShadows = false;
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.15f, 0.95f, 0.65f, 0.85f);
            DrawCircle(radius);
            Gizmos.color = new Color(1f, 0.65f, 0.15f, 0.9f);
            DrawCircle(radius - headwindZoneWidth);
        }

        private void DrawCircle(float circleRadius)
        {
            const float step = 360f / 128f;
            Vector3 middle = center + Vector3.up * 50f;
            for (float angle = 0f; angle < 360f; angle += step)
                Gizmos.DrawLine(middle + Quaternion.Euler(0f, angle, 0f) * Vector3.forward * circleRadius,
                                middle + Quaternion.Euler(0f, angle + step, 0f) * Vector3.forward * circleRadius);
        }
    }
}
