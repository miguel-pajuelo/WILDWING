using UnityEngine;

/// <summary>
/// Marcador espacial de trayectoria (Prograde Marker) para VR y pantalla plana.
/// Proyecta una bola y flecha traslúcidas delante del pájaro en la dirección real de su vector de velocidad
/// (rb.linearVelocity). Permite al jugador saber exactamente hacia dónde vuela aunque mire a otro lado en VR.
/// </summary>
public class FlightPathMarker : MonoBehaviour
{
    [Header("Objetivo")]
    [Tooltip("Controlador del pájaro. Si no se asigna, se busca automáticamente.")]
    [SerializeField] private BirdController bird;

    [Header("Proyección")]
    [Tooltip("Distancia por delante del pájaro donde flota el marcador (metros).")]
    [SerializeField] private float projectionDistance = 18f;
    [Tooltip("Tiempo de suavizado para absorber impulsos de aleteo (segundos).")]
    [SerializeField] private float positionSmoothTime = 0.12f;
    [Tooltip("Tiempo de filtrado de dirección de vuelo para evitar vibraciones en la cámara (segundos).")]
    [SerializeField] private float directionSmoothTime = 0.20f;

    [Header("Aspecto")]
    [Tooltip("Color traslúcido del marcador.")]
    [SerializeField] private Color markerColor = new Color(0.2f, 0.85f, 1f, 0.45f);
    [Tooltip("Escala base del marcador.")]
    [SerializeField] private float baseScale = 0.65f;
    [Tooltip("Si es true, la escala pulsa suavemente.")]
    [SerializeField] private bool enablePulsing = true;

    private Rigidbody birdRb;
    private Transform visualContainer;
    private Material markerMaterial;
    private Vector3 smoothedDirection;
    private Vector3 dirVelocity;
    private Vector3 posVelocity;

    private void Awake()
    {
        if (bird == null) bird = FindAnyObjectByType<BirdController>();
        if (bird != null) birdRb = bird.GetComponent<Rigidbody>();

        CreateVisualsIfNeeded();
    }

    private void CreateVisualsIfNeeded()
    {
        // Si no hay hijos visuales, creamos la esfera y flecha traslúcidas proceduralmente
        if (transform.childCount == 0)
        {
            GameObject container = new GameObject("ProgradeVisual");
            container.transform.SetParent(transform, false);
            visualContainer = container.transform;

            // Material traslúcido URP / Unlit
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            markerMaterial = new Material(shader)
            {
                color = markerColor
            };
            // Configurar para transparencia en URP
            markerMaterial.SetFloat("_Surface", 1); // Transparent
            markerMaterial.SetFloat("_Blend", 0);   // Alpha
            markerMaterial.SetInt("_ZWrite", 0);
            markerMaterial.renderQueue = 3000;

            // 1) Esfera exterior traslúcida
            GameObject sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            sphere.name = "TranslucentSphere";
            sphere.transform.SetParent(visualContainer, false);
            sphere.transform.localScale = Vector3.one * 0.9f;
            DestroyImmediate(sphere.GetComponent<Collider>());
            sphere.GetComponent<Renderer>().sharedMaterial = markerMaterial;

            // 2) Núcleo interior brillante
            GameObject core = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            core.name = "InnerCore";
            core.transform.SetParent(visualContainer, false);
            core.transform.localScale = Vector3.one * 0.35f;
            DestroyImmediate(core.GetComponent<Collider>());
            Material coreMat = new Material(markerMaterial)
            {
                color = new Color(1f, 1f, 1f, 0.85f)
            };
            core.GetComponent<Renderer>().sharedMaterial = coreMat;

            // 3) Flecha / Cono indicador en la dirección de avance
            GameObject arrow = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            arrow.name = "ArrowDirection";
            arrow.transform.SetParent(visualContainer, false);
            arrow.transform.localScale = new Vector3(0.12f, 0.45f, 0.12f);
            arrow.transform.localPosition = new Vector3(0f, 0f, 0.6f);
            arrow.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            DestroyImmediate(arrow.GetComponent<Collider>());
            arrow.GetComponent<Renderer>().sharedMaterial = coreMat;
        }
        else
        {
            visualContainer = transform.GetChild(0);
        }
    }

    private void LateUpdate()
    {
        if (bird == null) return;

        // Vector de velocidad real del pájaro
        Vector3 rawVelocity = birdRb != null ? birdRb.linearVelocity : Vector3.zero;
        Vector3 rawDirection = (rawVelocity.sqrMagnitude > 1.5f) ? rawVelocity.normalized : bird.transform.forward;

        if (smoothedDirection == Vector3.zero) smoothedDirection = rawDirection;
        smoothedDirection = Vector3.SmoothDamp(smoothedDirection, rawDirection, ref dirVelocity, directionSmoothTime);
        if (smoothedDirection.sqrMagnitude > 0.001f) smoothedDirection.Normalize();

        // Posición proyectada en el espacio 3D por delante del pájaro con filtrado de impulsos
        Vector3 targetPosition = bird.transform.position + smoothedDirection * projectionDistance;
        transform.position = Vector3.SmoothDamp(transform.position, targetPosition, ref posVelocity, positionSmoothTime);

        // Orientar la flecha y marcador hacia la trayectoria de vuelo filtrada
        if (smoothedDirection.sqrMagnitude > 0.001f)
        {
            Quaternion targetRot = Quaternion.LookRotation(smoothedDirection);
            transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, 1f - Mathf.Exp(-12f * Time.deltaTime));
        }

        // Efecto de pulsación suave para que sea fácilmente distinguible
        if (visualContainer != null && enablePulsing)
        {
            float pulse = 1f + 0.08f * Mathf.Sin(Time.time * 3.5f);
            visualContainer.localScale = Vector3.one * (baseScale * pulse);
        }
    }

    private void OnDestroy()
    {
        if (markerMaterial != null) Destroy(markerMaterial);
    }
}
