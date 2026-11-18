using UnityEngine;

/// <summary>
/// Marcador espacial de trayectoria (Prograde Marker) para VR y pantalla plana.
/// Proyecta una bola y flecha traslúcidas delante del pájaro en la dirección real de su vector de velocidad
/// (rb.linearVelocity). Permite al jugador saber exactamente hacia dónde vuela aunque mire a otro lado en VR.
///
/// Detalles de implementación:
///  - Solo se suaviza la DIRECCIÓN (para absorber los tirones de cada aletazo). La posición se calcula
///    exacta cada frame (pájaro + dirección · distancia), así el marcador no se queda atrás a alta velocidad.
///  - El suavizado es exponencial respecto al tiempo: se comporta igual a cualquier tasa de FPS.
///  - Tamaño aparente constante en pantalla (opcional): no cambia con el zoom de la cámara ni con el FOV dinámico.
///  - El núcleo se dibuja siempre después de la esfera exterior (cola de render distinta) para que no parpadeen.
/// </summary>
[DefaultExecutionOrder(-50)] // antes que BirdCameraFollow, que usa su posición en modo guía
public class FlightPathMarker : MonoBehaviour
{
    [Header("Objetivo")]
    [Tooltip("Controlador del pájaro. Si no se asigna, se busca automáticamente.")]
    [SerializeField] private BirdController bird;
    [Tooltip("Cámara para el tamaño constante en pantalla. Si no se asigna, se usa Camera.main.")]
    [SerializeField] private Camera viewCamera;

    [Header("Proyección")]
    [Tooltip("Distancia por delante del pájaro donde flota el marcador (metros).")]
    [SerializeField] private float projectionDistance = 18f;
    [Tooltip("Tiempo (s) de filtrado de la dirección de vuelo para absorber los tirones de los aletazos.")]
    [SerializeField] private float directionSmoothTime = 0.15f;
    [Tooltip("Por debajo de esta velocidad (m/s) se usa el morro del pájaro en vez del vector de velocidad.")]
    [SerializeField] private float minSpeedForVelocity = 1.5f;

    [Header("Aspecto")]
    [Tooltip("Color traslúcido del marcador.")]
    [SerializeField] private Color markerColor = new Color(0.2f, 0.85f, 1f, 0.45f);
    [Tooltip("Color del núcleo y la flecha.")]
    [SerializeField] private Color coreColor = new Color(1f, 1f, 1f, 0.85f);
    [Tooltip("Escala base del marcador (metros si el tamaño no es constante en pantalla).")]
    [SerializeField] private float baseScale = 0.65f;
    [Tooltip("Mantener el mismo tamaño en pantalla sea cual sea la distancia a la cámara, el zoom o el FOV.")]
    [SerializeField] private bool constantScreenSize = true;
    [Tooltip("Tamaño en pantalla (fracción de la altura de la pantalla) cuando el tamaño es constante.")]
    [Range(0.005f, 0.1f)] [SerializeField] private float screenSize = 0.025f;
    [Tooltip("Si es true, la escala pulsa suavemente.")]
    [SerializeField] private bool enablePulsing = true;

    private Rigidbody birdRb;
    private Transform visualContainer;
    private Material markerMaterial;
    private Material coreMaterial;
    private Vector3 smoothedDirection;

    /// <summary>Dirección de vuelo filtrada (normalizada). La usa la cámara en modo guía.</summary>
    public Vector3 FlightDirection => smoothedDirection;

    private void Awake()
    {
        if (bird == null) bird = FindAnyObjectByType<BirdController>();
        if (bird != null) birdRb = bird.GetComponent<Rigidbody>();

        CreateVisualsIfNeeded();
    }

    private void CreateVisualsIfNeeded()
    {
        if (transform.childCount > 0)
        {
            visualContainer = transform.GetChild(0);
            return;
        }

        // Si no hay hijos visuales, creamos la esfera y flecha traslúcidas proceduralmente
        GameObject container = new GameObject("ProgradeVisual");
        container.transform.SetParent(transform, false);
        visualContainer = container.transform;

        // Materiales traslúcidos URP / Unlit (keyword + blend correctos; incluidos en builds).
        markerMaterial = UrpMaterialUtil.CreateTransparentUnlit(markerColor);
        coreMaterial = UrpMaterialUtil.CreateTransparentUnlit(coreColor);
        if (markerMaterial == null || coreMaterial == null) return;
        markerMaterial.renderQueue = 3000;
        coreMaterial.renderQueue = 3001; // siempre después de la esfera exterior: sin parpadeo entre ambos

        // 1) Esfera exterior traslúcida
        CreatePart(PrimitiveType.Sphere, "TranslucentSphere", Vector3.one * 0.9f, Vector3.zero, Quaternion.identity, markerMaterial);
        // 2) Núcleo interior brillante
        CreatePart(PrimitiveType.Sphere, "InnerCore", Vector3.one * 0.35f, Vector3.zero, Quaternion.identity, coreMaterial);
        // 3) Flecha indicadora en la dirección de avance (cilindro tumbado sobre el eje Z)
        CreatePart(PrimitiveType.Cylinder, "ArrowDirection", new Vector3(0.12f, 0.45f, 0.12f),
                   new Vector3(0f, 0f, 0.6f), Quaternion.Euler(90f, 0f, 0f), coreMaterial);
    }

    private void CreatePart(PrimitiveType type, string partName, Vector3 scale, Vector3 localPos, Quaternion localRot, Material mat)
    {
        GameObject part = GameObject.CreatePrimitive(type);
        part.name = partName;
        // Quitar el collider en el acto (Destroy esperaría al final del frame y el pájaro o la cámara podrían chocar con él).
        DestroyImmediate(part.GetComponent<Collider>());
        part.transform.SetParent(visualContainer, false);
        part.transform.localScale = scale;
        part.transform.localPosition = localPos;
        part.transform.localRotation = localRot;

        Renderer r = part.GetComponent<Renderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
    }

    private Vector3 RawDirection()
    {
        Vector3 v = birdRb != null ? birdRb.linearVelocity : Vector3.zero;
        return v.sqrMagnitude > minSpeedForVelocity * minSpeedForVelocity ? v.normalized : bird.transform.forward;
    }

    private void LateUpdate()
    {
        if (bird == null) return;

        // 1) Dirección de vuelo filtrada (independiente de los FPS).
        Vector3 rawDirection = RawDirection();
        if (smoothedDirection.sqrMagnitude < 0.5f)
        {
            smoothedDirection = rawDirection;
        }
        else
        {
            float t = 1f - Mathf.Exp(-Time.deltaTime / Mathf.Max(0.001f, directionSmoothTime));
            smoothedDirection = Vector3.Slerp(smoothedDirection, rawDirection, t).normalized;
        }

        // 2) Posición exacta delante del pájaro (sin retraso, aunque vaya a 140 m/s).
        transform.SetPositionAndRotation(bird.transform.position + smoothedDirection * projectionDistance,
                                         Quaternion.LookRotation(smoothedDirection, Vector3.up));

        // 3) Escala: constante en pantalla (opcional) + pulsación suave.
        if (visualContainer == null) return;

        float scale = baseScale;
        if (constantScreenSize)
        {
            if (viewCamera == null) viewCamera = Camera.main;
            if (viewCamera != null)
            {
                float dist = Vector3.Distance(viewCamera.transform.position, transform.position);
                float worldHeightAtDist = 2f * dist * Mathf.Tan(viewCamera.fieldOfView * 0.5f * Mathf.Deg2Rad);
                scale = worldHeightAtDist * screenSize;
            }
        }
        if (enablePulsing) scale *= 1f + 0.08f * Mathf.Sin(Time.time * 3.5f);

        visualContainer.localScale = Vector3.one * scale;
    }

    private void OnDestroy()
    {
        if (markerMaterial != null) Destroy(markerMaterial);
        if (coreMaterial != null) Destroy(coreMaterial);
    }
}
