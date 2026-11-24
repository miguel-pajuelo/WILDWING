using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Serialization;

/// <summary>
/// Cámara de seguimiento en tercera persona desacoplada para simulación de vuelo y VR.
///  - Enfoque garantizado: la cámara SIEMPRE enfoca y encuadra al pájaro en el centro de la pantalla.
///  - Distancia cercana y cinematográfica (3.6m por defecto) con zoom en tiempo real con la rueda del ratón.
///  - Modo Guía (followGuide): coloca la cámara detrás del vector de trayectoria real (flight path) manteniendo
///    el pájaro perfectamente enfocado en todo momento.
///  - Control de mirada libre (Head Tracking): ratón en PC (mantener clic derecho) y giroscopio New Input System.
///  - Auto-recentrado suave hacia el pájaro tras soltar la vista.
///  - FOV dinámico: el campo de visión se abre con la velocidad.
/// </summary>
public class BirdCameraFollow : MonoBehaviour
{
    [SerializeField] private Transform target;

    [Header("Posición respecto al pájaro")]
    [FormerlySerializedAs("distanceBehind")]
    [Tooltip("Distancia real (en línea recta) de la cámara al pájaro, en metros. Empieza a 6 m; la rueda del ratón la ajusta entre Min y Max.")]
    [SerializeField] private float distance = 6f;

    [FormerlySerializedAs("heightAboveBird")]
    [Tooltip("Altura por encima del pájaro (metros).")]
    [SerializeField] private float height = 2f;

    [Tooltip("Punto al que mira, relativo al pájaro (en metros). Con Y ≈ 0.35 el pájaro queda centrado.")]
    [SerializeField] private Vector3 lookOffset = new Vector3(0f, 0.35f, 0f);

    [Tooltip("Velocidad de suavizado del rumbo al virar (más alto = más reactivo).")]
    [SerializeField] private float yawSmoothing = 6f;

    [Header("Zoom con rueda del ratón (en juego)")]
    [Tooltip("Permite ajustar la distancia en tiempo real con la rueda del ratón.")]
    [SerializeField] private bool enableScrollZoom = true;
    [SerializeField] private float minDistance = 1.8f;
    [SerializeField] private float maxDistance = 8.0f;
    [SerializeField] private float zoomSpeed = 0.5f;

    [Header("Ajustes dinámicos según subida / picado")]
    [Tooltip("Ajuste de altura de la cámara al subir a tope (metros).")]
    [SerializeField] private float climbingHeightOffset = -0.35f;
    [Tooltip("Cuánto más arriba (metros) mira la cámara al subir a tope para ver montañas delante.")]
    [SerializeField] private float climbLookAbove = 0.3f;
    [Tooltip("Ángulo de morro hacia arriba (grados) para el efecto máximo.")]
    [SerializeField] private float climbAngleForMaxCameraShift = 50f;
    [Tooltip("Ajuste de altura de la cámara en picado a tope (metros).")]
    [SerializeField] private float divingHeightOffset = 0.5f;
    [Tooltip("Ángulo de morro hacia abajo (grados) para el efecto máximo.")]
    [SerializeField] private float diveAngleForFullEffect = 40f;
    [Tooltip("Tiempo (s) que tarda la cámara en cambiar de altura al subir/picar.")]
    [SerializeField] private float pitchEffectSmoothTime = 0.25f;

    [Header("Seguimiento de Guía / Trayectoria")]
    [Tooltip("Si se activa, la posición de la cámara se coloca detrás de la trayectoria de vuelo (guía) en vez del cuerpo, pero SIEMPRE enfocando al pájaro.")]
    [SerializeField] private bool followGuide = false;
    [Tooltip("Intensidad de acompañamiento del rumbo de la guía (0 = cuerpo, 1 = trayectoria de vuelo).")]
    [Range(0f, 1f)] [SerializeField] private float guideLookWeight = 0.85f;
    [Tooltip("Referencia al marcador de rumbo (si se deja vacío se busca solo).")]
    [SerializeField] private FlightPathMarker guideMarker;

    [Header("Mirada libre / Head Tracking (Ratón y Giroscopio)")]
    [Tooltip("Permite girar la cabeza de forma independiente con el ratón o el giroscopio del móvil.")]
    [SerializeField] private bool enableFreeLook = true;
    [Tooltip("Sensibilidad de mirada con el ratón.")]
    [SerializeField] private float mouseSensitivity = 2f;
    [Tooltip("Si es true, se mantiene el clic derecho para mirar alrededor con el ratón. Si es false, el ratón mira siempre libre.")]
    [SerializeField] private bool requireRightClickToLook = true;
    [Tooltip("Límite vertical de la cabeza (grados arriba / abajo).")]
    [SerializeField] private Vector2 pitchLookLimits = new Vector2(-75f, 75f);
    [Tooltip("Límite horizontal de la cabeza respecto al pájaro (grados izquierda / derecha).")]
    [SerializeField] private Vector2 yawLookLimits = new Vector2(-140f, 140f);
    [Tooltip("Recentrar suavemente la mirada hacia el pájaro si no se mueve la vista.")]
    [SerializeField] private bool autoRecenter = true;
    [Tooltip("Segundos de inactividad antes de iniciar el recentrado suave.")]
    [SerializeField] private float recenterDelay = 1.0f;
    [Tooltip("Velocidad de recentrado.")]
    [SerializeField] private float recenterSpeed = 3.5f;

    [Header("Colisión de cámara (no atravesar terreno ni árboles)")]
    [Tooltip("Acerca la cámara al pájaro si hay terreno, rocas o árboles entre ambos.")]
    [SerializeField] private bool avoidObstacles = true;
    [Tooltip("Capas que bloquean la cámara.")]
    [SerializeField] private LayerMask obstacleLayers = ~0;
    [Tooltip("Radio de la esfera de comprobación (m): margen para que el plano cercano no corte la geometría.")]
    [SerializeField] private float collisionRadius = 0.25f;
    [Tooltip("Distancia mínima al pájaro aunque haya obstáculos (m).")]
    [SerializeField] private float minCollisionDistance = 0.6f;
    [Tooltip("Tiempo (s) para volver a la distancia normal cuando desaparece el obstáculo. Al acercarse es instantáneo.")]
    [SerializeField] private float collisionRecoverTime = 0.3f;

    [Header("Campo de visión dinámico (FOV)")]
    [Tooltip("Si se activa, el campo de visión se abre con la velocidad (sensación de rapidez y efecto túnel).")]
    [SerializeField] private bool widenFovWithSpeed = true;
    [FormerlySerializedAs("baseFov")]
    [Tooltip("FOV base a velocidad mínima.")]
    [SerializeField] private float fieldOfView = 65f;
    [Tooltip("FOV máximo alcanzado en picados a máxima velocidad.")]
    [SerializeField] private float maxSpeedFov = 85f;
    [Tooltip("Suavizado de la transición del FOV.")]
    [SerializeField] private float fovSmoothing = 4f;

    private Camera cam;
    private BirdController bird;
    private float currentYaw;
    private float currentHeight;
    private float currentLookUp;
    private float heightVelocity, lookUpVelocity;
    private float collisionDistanceFactor = 1f; // 1 = sin obstáculo; < 1 = acercada por colisión
    private float collisionFactorVelocity;
    private readonly RaycastHit[] collisionHits = new RaycastHit[16];

    // Mirada libre
    private float lookYaw;
    private float lookPitch;
    private float timeSinceLastLookInput;
    private bool hasGyro;

    private void Awake()
    {
        cam = GetComponent<Camera>();

        distance = 6f; // siempre arranca a 6 m detrás del pájaro (ignora el valor serializado)
        Debug.Log("[BirdCameraFollow] distance forzada a 6 m");
        if (height <= 0.05f) height = 0.9f;
        if (lookOffset == Vector3.zero) lookOffset = new Vector3(0f, 0.35f, 0f);

        if (target == null)
        {
            BirdController found = FindAnyObjectByType<BirdController>();
            if (found != null) target = found.transform;
        }

        if (target != null) bird = target.GetComponent<BirdController>();
        if (target == null) Debug.LogWarning("BirdCameraFollow: falta asignar el Target (arrastra el Player).", this);

        // Habilitar giroscopio solo en móvil / Cardboard vía New Input System.
        // En PC/Editor no se activa para evitar derivas o que un mando bloquee el auto-recentrado.
        if (Application.isMobilePlatform && UnityEngine.InputSystem.Gyroscope.current != null)
        {
            InputSystem.EnableDevice(UnityEngine.InputSystem.Gyroscope.current);
            hasGyro = true;
        }
    }

    private void Start()
    {
        SnapToTarget();
        EnsureVisualHelpers();
    }

    /// <summary>Garantiza que el señalador de rumbo, las partículas de aire y el HUD existan automáticamente.</summary>
    private void EnsureVisualHelpers()
    {
        if (FindAnyObjectByType<FlightPathMarker>() == null)
        {
            GameObject markerObj = new GameObject("FlightPathMarker");
            markerObj.AddComponent<FlightPathMarker>();
        }

        if (FindAnyObjectByType<AirFlowParticles>() == null)
        {
            GameObject airflowObj = new GameObject("AirFlowParticles");
            airflowObj.AddComponent<AirFlowParticles>();
        }

        if (FindAnyObjectByType<FlightDebugHUD>() == null)
        {
            GameObject hudObj = new GameObject("FlightDebugHUD");
            hudObj.AddComponent<FlightDebugHUD>();
        }

        // Culling por distancia de árboles/rocas (si la escena no lo tiene ya en la cámara).
        if (cam != null && GetComponent<Wildwing.CameraControl.CameraDistanceCuller>() == null)
            gameObject.AddComponent<Wildwing.CameraControl.CameraDistanceCuller>();
    }

    [ContextMenu("Snap To Target")]
    public void SnapToTarget()
    {
        if (target == null)
        {
            BirdController found = FindAnyObjectByType<BirdController>();
            if (found != null) target = found.transform;
        }
        if (target == null) return;
        if (bird == null) bird = target.GetComponent<BirdController>();

        currentYaw = TargetYaw();
        currentHeight = height;
        currentLookUp = 0f;
        heightVelocity = lookUpVelocity = 0f;
        lookYaw = 0f;
        lookPitch = 0f;
        timeSinceLastLookInput = 999f;
        ApplyTransform();
        if (cam != null) cam.fieldOfView = fieldOfView;
    }

    private float TargetYaw()
    {
        if (target == null) return currentYaw;

        // Rumbo horizontal natural del pájaro
        float baseYaw = target.eulerAngles.y;

        // Si se activa seguir la guía, la cámara se coloca detrás de la trayectoria real de vuelo
        if (followGuide)
        {
            if (guideMarker == null) guideMarker = FindAnyObjectByType<FlightPathMarker>();

            Vector3 flightDir = Vector3.zero;
            if (guideMarker != null)
            {
                flightDir = guideMarker.FlightDirection;
            }
            else if (bird != null)
            {
                Rigidbody rb = bird.GetComponent<Rigidbody>();
                if (rb != null && rb.linearVelocity.sqrMagnitude > 1.5f)
                    flightDir = rb.linearVelocity;
            }

            Vector3 flatFlight = Vector3.ProjectOnPlane(flightDir, Vector3.up);
            // flightDir puede ser unitario (marcador) o la velocidad: basta con que tenga algo de componente horizontal.
            if (flatFlight.sqrMagnitude > 0.0025f)
            {
                float guideYaw = Quaternion.LookRotation(flatFlight).eulerAngles.y;
                return Mathf.LerpAngle(baseYaw, guideYaw, guideLookWeight);
            }
        }

        return baseYaw;
    }

    private void Update()
    {
        // 1) Zoom con rueda del ratón en tiempo real
        if (enableScrollZoom && Mouse.current != null)
        {
            float scroll = Mouse.current.scroll.ReadValue().y;
            if (Mathf.Abs(scroll) > 0.05f)
            {
                distance = Mathf.Clamp(distance - Mathf.Sign(scroll) * zoomSpeed, minDistance, maxDistance);
            }
        }

        if (!enableFreeLook) return;

        bool hasLookInput = false;

        // 2) Giroscopio móvil (Cardboard) vía New Input System
        var gyro = UnityEngine.InputSystem.Gyroscope.current;
        if (hasGyro && gyro != null && gyro.enabled)
        {
            Vector3 gyroDelta = gyro.angularVelocity.ReadValue();
            if (gyroDelta.sqrMagnitude > 0.02f)
            {
                lookPitch -= gyroDelta.x * Time.deltaTime * Mathf.Rad2Deg;
                lookYaw -= gyroDelta.y * Time.deltaTime * Mathf.Rad2Deg;
                hasLookInput = true;
            }
        }

        // 3) Ratón en PC (clic derecho mantenido o libre)
        Mouse mouse = Mouse.current;
        bool isLookingWithMouse = !requireRightClickToLook || (mouse != null && mouse.rightButton.isPressed);

        if (isLookingWithMouse && mouse != null)
        {
            Vector2 delta = mouse.delta.ReadValue();
            if (delta.sqrMagnitude > 0.01f)
            {
                lookYaw += delta.x * mouseSensitivity * 0.1f;
                lookPitch -= delta.y * mouseSensitivity * 0.1f;
                hasLookInput = true;
            }
        }

        // Clamping de límites de cabeza
        lookPitch = Mathf.Clamp(lookPitch, pitchLookLimits.x, pitchLookLimits.y);
        lookYaw = Mathf.Clamp(lookYaw, yawLookLimits.x, yawLookLimits.y);

        // 4) Auto-recentrado suave si no hay interacción
        if (hasLookInput)
        {
            timeSinceLastLookInput = 0f;
        }
        else
        {
            timeSinceLastLookInput += Time.deltaTime;
            var currentGyro = UnityEngine.InputSystem.Gyroscope.current;
            bool gyroActive = hasGyro && currentGyro != null && currentGyro.enabled;
            if (autoRecenter && timeSinceLastLookInput > recenterDelay && !gyroActive)
            {
                lookYaw = Mathf.MoveTowards(lookYaw, 0f, recenterSpeed * 25f * Time.deltaTime);
                lookPitch = Mathf.MoveTowards(lookPitch, 0f, recenterSpeed * 25f * Time.deltaTime);
            }
        }
    }

    private void ApplyTransform()
    {
        if (target == null) return;

        // Posición de la cámara en el mundo detrás del pájaro
        Quaternion yawRotation = Quaternion.Euler(0f, currentYaw, 0f);
        // 'distance' es la distancia REAL (en línea recta) de la cámara al pájaro: la componente hacia atrás
        // se calcula para que, sumada a la altura, el total sea exactamente 'distance' (6 m por defecto).
        float backDistance = Mathf.Sqrt(Mathf.Max(distance * distance - currentHeight * currentHeight, 0.25f));
        Vector3 desiredPosition = target.position + yawRotation * new Vector3(0f, currentHeight, -backDistance);

        // Punto de enfoque: la cámara enfoca SIEMPRE al pájaro
        Vector3 birdFocusPoint = target.position + lookOffset + Vector3.up * currentLookUp;

        transform.position = ResolveCameraCollision(birdFocusPoint, desiredPosition);

        Vector3 lookDir = birdFocusPoint - transform.position;
        if (lookDir.sqrMagnitude < 0.001f) lookDir = transform.forward;
        Quaternion baseLookRotation = Quaternion.LookRotation(lookDir, Vector3.up);

        // Aplicar la mirada libre de la cabeza sobre la orientación base
        Quaternion headLook = Quaternion.Euler(lookPitch, lookYaw, 0f);
        transform.rotation = baseLookRotation * headLook;
    }

    /// <summary>
    /// Lanza una esfera desde el pájaro hacia la posición deseada de la cámara. Si choca con algo (terreno,
    /// árbol, roca) la cámara se coloca justo delante del obstáculo. Se acerca al instante (nunca se ve a través)
    /// y se aleja suavemente cuando el obstáculo desaparece. Ignora los colliders del propio pájaro y los triggers.
    /// </summary>
    private Vector3 ResolveCameraCollision(Vector3 focusPoint, Vector3 desiredPosition)
    {
        Vector3 offset = desiredPosition - focusPoint;
        float fullDistance = offset.magnitude;
        if (!avoidObstacles || fullDistance < 0.001f)
        {
            collisionDistanceFactor = 1f;
            return desiredPosition;
        }

        Vector3 dir = offset / fullDistance;
        float allowed = fullDistance;
        int count = Physics.SphereCastNonAlloc(focusPoint, collisionRadius, dir, collisionHits, fullDistance,
                                               obstacleLayers, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = collisionHits[i];
            if (hit.collider.transform.IsChildOf(target)) continue; // el propio pájaro
            if (hit.distance <= 0f) continue;                       // ya solapado al empezar
            allowed = Mathf.Min(allowed, hit.distance);
        }

        float targetFactor = Mathf.Clamp01(Mathf.Max(minCollisionDistance, allowed) / fullDistance);
        if (targetFactor < collisionDistanceFactor)
        {
            collisionDistanceFactor = targetFactor; // acercar inmediatamente
            collisionFactorVelocity = 0f;
        }
        else
        {
            collisionDistanceFactor = Mathf.SmoothDamp(collisionDistanceFactor, targetFactor,
                                                       ref collisionFactorVelocity, collisionRecoverTime);
        }

        Vector3 result = focusPoint + offset * collisionDistanceFactor;

        // El agua solo tiene un trigger (ignorado arriba): no dejar que la cámara se meta bajo la superficie.
        var water = Wildwing.Environment.WaterBody.Instance;
        if (water != null) result.y = Mathf.Max(result.y, water.waterLevel + collisionRadius);

        return result;
    }

    private void LateUpdate()
    {
        if (target == null) return;

        // Suavizado del rumbo horizontal (la cámara acompaña suavemente los virajes)
        float t = 1f - Mathf.Exp(-yawSmoothing * Time.deltaTime);
        currentYaw = Mathf.LerpAngle(currentYaw, TargetYaw(), t);

        // Altura y cabeceo según subida / picado / freno
        float targetHeight = height;
        float targetLookUp = 0f;
        if (bird != null)
        {
            float bodyPitch = bird.BodyPitch + bird.BrakePitch;
            float climb = Mathf.Clamp01(-bodyPitch / Mathf.Max(1f, climbAngleForMaxCameraShift));
            float dive = Mathf.Clamp01(bodyPitch / Mathf.Max(1f, diveAngleForFullEffect));

            // Ajustes moderados para mantener siempre al pájaro centrado
            targetHeight = Mathf.Lerp(height, height + climbingHeightOffset, climb);
            targetHeight = Mathf.Lerp(targetHeight, height + divingHeightOffset, dive);
            targetLookUp = climbLookAbove * climb;

            if (bird.IsBraking)
                targetHeight = Mathf.Lerp(targetHeight, height + 0.35f, bird.CurrentInput.Brake);
        }

        currentHeight = Mathf.SmoothDamp(currentHeight, targetHeight, ref heightVelocity, pitchEffectSmoothTime);
        currentLookUp = Mathf.SmoothDamp(currentLookUp, targetLookUp, ref lookUpVelocity, pitchEffectSmoothTime);

        ApplyTransform();

        // FOV Dinámico: se ensancha con la velocidad para sensación de velocidad/túnel de viento
        if (cam != null)
        {
            float targetFov = fieldOfView;
            if (widenFovWithSpeed && bird != null)
            {
                targetFov = Mathf.Lerp(fieldOfView, maxSpeedFov, bird.NormalizedSpeed);
            }
            cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, targetFov, 1f - Mathf.Exp(-fovSmoothing * Time.deltaTime));
        }
    }
}
