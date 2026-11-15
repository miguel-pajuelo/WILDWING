using UnityEngine;

/// <summary>
/// Cámara en tercera persona que sigue al pájaro desde detrás y algo por encima.
///  - La distancia detrás del pájaro es siempre la misma: frenazos o choques no cambian la perspectiva.
///  - Se suaviza el giro horizontal (la cámara rodea al pájaro con un poco de retraso al girar).
///  - Según el morro del pájaro cambia la altura: al SUBIR baja por debajo del pájaro y mira hacia arriba
///    (para ver montañas que tienes delante); en PICADO sube para que se sienta la caída.
///
/// Va en la "Main Camera". Arrastra el objeto "Player" al campo Target (si no, lo busca solo).
/// </summary>
public class BirdCameraFollow : MonoBehaviour
{
    [SerializeField] private Transform target;

    [Header("Posición respecto al pájaro")]
    [Tooltip("Distancia detrás del pájaro (metros).")]
    [SerializeField] private float distanceBehind = 9f;
    [Tooltip("Altura por encima del pájaro (metros).")]
    [SerializeField] private float heightAboveBird = 3.75f;
    [Tooltip("Punto al que mira, relativo al pájaro. Con Y > 0 el pájaro queda en la parte baja de la pantalla.")]
    [SerializeField] private Vector3 lookOffset = new Vector3(0f, 1f, 0f);
    [Tooltip("Lo rápido que la cámara se recoloca detrás del pájaro al girar (más alto = menos retraso).")]
    [SerializeField] private float yawSmoothing = 5f;

    [Header("Cámara según subida / picado")]
    [Tooltip("Altura de la cámara respecto al pájaro al SUBIR a tope (negativo = por debajo, para ver hacia arriba).")]
    [SerializeField] private float climbingCameraHeight = -1.5f;
    [Tooltip("Cuánto más arriba (metros) mira la cámara al subir a tope. Moderado, para que el pájaro no se salga por abajo.")]
    [SerializeField] private float climbLookAbove = 1.5f;
    [Tooltip("Ángulo de morro hacia arriba (grados) con el que la cámara llega a su cambio máximo. " +
             "≈55° corresponde más o menos al 3.er aletazo seguido; a partir de ahí la cámara ya no cambia más.")]
    [SerializeField] private float climbAngleForMaxCameraShift = 55f;
    [Tooltip("Altura de la cámara respecto al pájaro en PICADO a tope (más alto = se siente más la caída).")]
    [SerializeField] private float divingCameraHeight = 8f;
    [Tooltip("Ángulo de morro hacia abajo (grados) con el que el efecto de picado es completo.")]
    [SerializeField] private float diveAngleForFullEffect = 40f;
    [Tooltip("Tiempo (s) que tarda la cámara en cambiar de altura al subir/picar. Más bajo = más reactivo a los aletazos.")]
    [SerializeField] private float pitchEffectSmoothTime = 0.35f;

    [Header("Campo de visión")]
    [SerializeField] private float fieldOfView = 65f;
    [Tooltip("Si se activa, el campo de visión se abre con la velocidad (sensación de rapidez). Cambia la perspectiva.")]
    [SerializeField] private bool widenFovWithSpeed = false;
    [SerializeField] private float maxSpeedFov = 75f;
    [SerializeField] private float fovSmoothing = 3f;

    private Camera cam;
    private BirdController bird;
    private float currentYaw;
    private float currentHeight;
    private float currentLookUp;
    private float heightVelocity, lookUpVelocity;

    private void Awake()
    {
        cam = GetComponent<Camera>();

        // Si no se ha asignado Target, buscar el pájaro en la escena automáticamente.
        if (target == null)
        {
            BirdController found = FindAnyObjectByType<BirdController>();
            if (found != null) target = found.transform;
        }

        if (target != null) bird = target.GetComponent<BirdController>();
        if (target == null) Debug.LogWarning("BirdCameraFollow: falta asignar el Target (arrastra el Player).", this);
    }

    // Al empezar, colocarse directamente detrás del pájaro.
    private void Start() => SnapToTarget();

    [ContextMenu("Snap To Target")]
    public void SnapToTarget()
    {
        if (target == null) return;
        currentYaw = TargetYaw();
        currentHeight = heightAboveBird;
        currentLookUp = 0f;
        heightVelocity = lookUpVelocity = 0f;
        ApplyTransform();
        if (cam != null) cam.fieldOfView = fieldOfView;
    }

    /// <summary>Hacia dónde mira el pájaro en horizontal (no se ve afectado por el cabeceo).</summary>
    private float TargetYaw()
    {
        Vector3 flatForward = Vector3.ProjectOnPlane(target.forward, Vector3.up);
        if (flatForward.sqrMagnitude < 0.0001f) return currentYaw; // mirando justo arriba/abajo
        return Quaternion.LookRotation(flatForward).eulerAngles.y;
    }

    private void ApplyTransform()
    {
        Quaternion yawRotation = Quaternion.Euler(0f, currentYaw, 0f);
        // La cámara va pegada al pájaro (sin retraso): el pájaro siempre queda en el mismo sitio de la pantalla.
        transform.position = target.position + yawRotation * new Vector3(0f, currentHeight, -distanceBehind);
        Vector3 lookPoint = target.position + lookOffset + Vector3.up * currentLookUp;
        transform.rotation = Quaternion.LookRotation(lookPoint - transform.position);
    }

    private void LateUpdate()
    {
        if (target == null) return;

        // El giro horizontal se suaviza; la distancia detrás no cambia nunca.
        float t = 1f - Mathf.Exp(-yawSmoothing * Time.deltaTime);
        currentYaw = Mathf.LerpAngle(currentYaw, TargetYaw(), t);

        // Altura según el morro: subiendo -> cámara por debajo mirando hacia arriba; picado -> más alta.
        float targetHeight = heightAboveBird;
        float targetLookUp = 0f;
        if (bird != null)
        {
            // Para la perspectiva de cámara se usa la inclinación de trayectoria/subida, evitando
            // que la maniobra de freno (que pone el morro a 75°) hunda la cámara bajo tierra.
            float bodyPitch = bird.BodyPitch + bird.BrakePitch; // negativo = morro arriba, positivo = abajo
            float climb = Mathf.Clamp01(-bodyPitch / Mathf.Max(1f, climbAngleForMaxCameraShift));
            float dive = Mathf.Clamp01(bodyPitch / Mathf.Max(1f, diveAngleForFullEffect));
            targetHeight = Mathf.Lerp(heightAboveBird, climbingCameraHeight, climb);
            targetHeight = Mathf.Lerp(targetHeight, divingCameraHeight, dive);
            targetLookUp = climbLookAbove * climb;

            // Al frenar, elevamos ligeramente la perspectiva para ver con claridad sobre las alas perpendiculares
            if (bird.IsBraking)
                targetHeight = Mathf.Lerp(targetHeight, heightAboveBird + 0.8f, bird.CurrentInput.Brake);
        }
        // SmoothDamp: arranca y frena suave (sin tirones), así los vaivenes de cada aletazo no se notan.
        currentHeight = Mathf.SmoothDamp(currentHeight, targetHeight, ref heightVelocity, pitchEffectSmoothTime);
        currentLookUp = Mathf.SmoothDamp(currentLookUp, targetLookUp, ref lookUpVelocity, pitchEffectSmoothTime);

        ApplyTransform();

        if (cam != null)
        {
            float targetFov = fieldOfView;
            if (widenFovWithSpeed && bird != null)
                targetFov = Mathf.Lerp(fieldOfView, maxSpeedFov, bird.NormalizedSpeed);
            cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, targetFov, 1f - Mathf.Exp(-fovSmoothing * Time.deltaTime));
        }
    }
}
