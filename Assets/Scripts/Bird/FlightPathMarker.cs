using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Indicador de dirección de vuelo: una flecha 3D blanca y algo traslúcida que flota junto al pájaro (un poco por delante y
/// por encima) y apunta hacia donde vuela de verdad. Sirve para saber hacia dónde va aunque la cámara mire a otro lado.
/// Su posición se calcula exacta en cada fotograma, sin quedarse atrás: es un puntero, no un látigo.
/// </summary>
[DefaultExecutionOrder(-50)] // antes que BirdCameraFollow, que usa su dirección en modo guía
public class FlightPathMarker : MonoBehaviour
{
    [Tooltip("Controlador del pájaro. Si no se asigna, se busca automáticamente.")]
    [SerializeField] private BirdController bird;
    [SerializeField] private FlightDirectionFilter direction = new FlightDirectionFilter();

    [Header("Colocación")]
    [Tooltip("Distancia (m) por delante del pájaro, en la dirección de vuelo, a la que flota la flecha.")]
    [SerializeField] private float distanceAhead = 2.2f;
    [Tooltip("Altura (m) por encima del pájaro, para que no tape el modelo.")]
    [SerializeField] private float heightAbove = 0.45f;
    [Tooltip("Por debajo de esta velocidad (m/s) se usa el morro del pájaro en vez del vector de velocidad.")]
    [SerializeField] private float minSpeedForVelocity = 1.5f;

    [Header("Aspecto")]
    [Tooltip("Color de la flecha (alfa = transparencia).")]
    [SerializeField] private Color arrowColor = new Color(1f, 1f, 1f, 0.9f);
    [Tooltip("Longitud total de la flecha (m), del final del cuerpo a la punta.")]
    [SerializeField] private float arrowLength = 0.45f;
    [Tooltip("Parte de la longitud que ocupa la punta (cono). El resto es el cuerpo cilíndrico.")]
    [Range(0.2f, 0.8f)] [SerializeField] private float headLengthRatio = 0.45f;
    [Tooltip("Radio de la base de la punta respecto a la longitud total.")]
    [Range(0.05f, 0.4f)] [SerializeField] private float headRadiusRatio = 0.2f;
    [Tooltip("Radio del cuerpo cilíndrico respecto a la longitud total.")]
    [Range(0.02f, 0.3f)] [SerializeField] private float shaftRadiusRatio = 0.08f;
    [Tooltip("Lo oscura que es la cara en sombra (0 = negra, 1 = sin sombreado).")]
    [Range(0f, 1f)] [SerializeField] private float shadowBrightness = 0.55f;
    [Tooltip("Cuánto cambia de tamaño con el pulso suave (0 = nada).")]
    [Range(0f, 0.3f)] [SerializeField] private float pulse = 0.05f;

    private Rigidbody birdBody;
    private Transform arrow;
    private Material material;
    private Texture2D shading;
    private Mesh mesh;

    /// <summary>Dirección de vuelo filtrada (normalizada). La usa la cámara en modo guía.</summary>
    public Vector3 FlightDirection => direction.Direction;

    private void Awake()
    {
        if (bird == null) bird = FindAnyObjectByType<BirdController>();
        if (bird != null) birdBody = bird.GetComponent<Rigidbody>();
        CreateArrow();
    }

    private void CreateArrow()
    {
        shading = ArrowMeshBuilder.BuildShadingRamp(shadowBrightness);
        material = UrpMaterialUtil.CreateTransparentUnlit(arrowColor, shading);
        mesh = ArrowMeshBuilder.Build(headLengthRatio, headRadiusRatio, Mathf.Min(shaftRadiusRatio, headRadiusRatio * 0.9f));

        arrow = new GameObject("DirectionArrow").transform;
        arrow.SetParent(transform, false);
        arrow.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
        var arrowRenderer = arrow.gameObject.AddComponent<MeshRenderer>();
        arrowRenderer.sharedMaterial = material;
        arrowRenderer.shadowCastingMode = ShadowCastingMode.Off;
        arrowRenderer.receiveShadows = false;
        arrowRenderer.lightProbeUsage = LightProbeUsage.Off;
        arrowRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
    }

    private void LateUpdate()
    {
        if (bird == null) return;

        // El rumbo sale de la rotación INTERPOLADA del pájaro: se actualiza cada fotograma a la vez que el modelo,
        // sin los saltos de 50 Hz del vector de velocidad. (La velocidad horizontal siempre sigue el rumbo del cuerpo.)
        direction.Update(bird.transform.forward, Trajectory(), Time.deltaTime);

        Vector3 position = bird.transform.position + FlightDirection * distanceAhead + Vector3.up * heightAbove;
        transform.SetPositionAndRotation(position, Quaternion.LookRotation(FlightDirection, Vector3.up));

        arrow.gameObject.SetActive(bird.Pilot == null); // solo le sirve al jugador
        arrow.localScale = Vector3.one * (arrowLength * (1f + pulse * Mathf.Sin(Time.time * 3.5f)));
    }

    private Vector3 Trajectory()
    {
        Vector3 velocity = birdBody.linearVelocity;
        return velocity.sqrMagnitude > minSpeedForVelocity * minSpeedForVelocity ? velocity.normalized : bird.transform.forward;
    }

    private void OnDestroy()
    {
        Destroy(material);
        Destroy(shading);
        Destroy(mesh);
    }
}
