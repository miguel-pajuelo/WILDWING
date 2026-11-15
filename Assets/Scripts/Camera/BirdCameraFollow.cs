using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Cámara de seguimiento en tercera persona desacoplada para simulación de vuelo y VR.
///  - Desacople total: la cámara sigue la posición y el rumbo horizontal del pájaro, pero NO hereda su alabeo (roll),
///    evitando mareos en VR.
///  - Control de mirada libre (Head Tracking): conectada al ratón en PC (clic derecho para mirar libremente)
///    y al giroscopio del móvil para cascos VR (Cardboard).
///  - Auto-recentrado suave hacia el frente tras soltar la vista.
///  - FOV dinámico: el campo de visión se abre de forma inmersiva con la velocidad.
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
    [Tooltip("Cuánto más arriba (metros) mira la cámara al subir a tope.")]
    [SerializeField] private float climbLookAbove = 1.5f;
    [Tooltip("Ángulo de morro hacia arriba (grados) con el que la cámara llega a su cambio máximo.")]
    [SerializeField] private float climbAngleForMaxCameraShift = 55f;
    [Tooltip("Altura de la cámara respecto al pájaro en PICADO a tope.")]
    [SerializeField] private float divingCameraHeight = 8f;
    [Tooltip("Ángulo de morro hacia abajo (grados) con el que el efecto de picado es completo.")]
    [SerializeField] private float diveAngleForFullEffect = 40f;
    [Tooltip("Tiempo (s) que tarda la cámara en cambiar de altura al subir/picar.")]
    [SerializeField] private float pitchEffectSmoothTime = 0.35f;

    [Header("Seguimiento de Guía / Trayectoria")]
    [Tooltip("Si se activa, la cámara orienta su rumbo y punto de mira hacia el marcador de rumbo (FlightPathMarker) en vez de al pájaro.")]
    [SerializeField] private bool followGuide = false;
    [Tooltip("Intensidad de mezcla con la guía (0 = 100% pájaro, 1 = 100% marcador de rumbo).")]
    [Range(0f, 1f)] [SerializeField] private float guideLookWeight = 0.85f;
    [Tooltip("Tiempo de suavizado al enfocar la guía para evitar tirones y stutters durante el aleteo (segundos).")]
    [SerializeField] private float guideSmoothingTime = 0.12f;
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
    [Tooltip("Recentrar suavemente la mirada hacia delante si no se mueve la vista.")]
    [SerializeField] private bool autoRecenter = true;
    [Tooltip("Segundos de inactividad antes de iniciar el recentrado suave.")]
    [SerializeField] private float recenterDelay = 1.2f;
    [Tooltip("Velocidad de recentrado.")]
    [SerializeField] private float recenterSpeed = 3f;

    [Header("Campo de visión dinámico (FOV)")]
    [Tooltip("Si se activa, el campo de visión se abre con la velocidad (sensación de rapidez y efecto túnel).")]
    [SerializeField] private bool widenFovWithSpeed = true;
    [Tooltip("FOV base a velocidad mínima.")]
    [SerializeField] private float fieldOfView = 65f;
    [Tooltip("FOV máximo alcanzado en picados a máxima velocidad.")]
    [SerializeField] private float maxSpeedFov = 88f;
    [Tooltip("Suavizado de la transición del FOV.")]
    [SerializeField] private float fovSmoothing = 4f;

    private Camera cam;
    private BirdController bird;
    private float currentYaw;
    private float currentHeight;
    private float currentLookUp;
    private float heightVelocity, lookUpVelocity;
    private Vector3 smoothedLookPoint;
    private Vector3 lookPointVelocity;

    // Mirada libre
    private float lookYaw;
    private float lookPitch;
    private float timeSinceLastLookInput;
    private bool hasGyro;

    private void Awake()
    {
        cam = GetComponent<Camera>();

        if (target == null)
        {
            BirdController found = FindAnyObjectByType<BirdController>();
            if (found != null) target = found.transform;
        }

        if (target != null) bird = target.GetComponent<BirdController>();
        if (target == null) Debug.LogWarning("BirdCameraFollow: falta asignar el Target (arrastra el Player).", this);

        // Habilitar giroscopio del móvil si está disponible (Cardboard / smartphone)
        if (SystemInfo.supportsGyroscope)
        {
            Input.gyro.enabled = true;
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
    }

    [ContextMenu("Snap To Target")]
    public void SnapToTarget()
    {
        if (target == null) return;
        smoothedLookPoint = target.position + lookOffset;
        lookPointVelocity = Vector3.zero;
        currentYaw = TargetYaw();
        currentHeight = heightAboveBird;
        currentLookUp = 0f;
        heightVelocity = lookUpVelocity = 0f;
        lookYaw = 0f;
        lookPitch = 0f;
        ApplyTransform();
        if (cam != null) cam.fieldOfView = fieldOfView;
    }

    private float TargetYaw()
    {
        // Usamos directamente el eje Y de rotación del pájaro (rumbo horizontal),
        // el cual nunca se invierte sin importar cuán empinado sea el cabeceo.
        float baseYaw = target.eulerAngles.y;

        // Si se activa seguir la guía, la cámara acompaña el rumbo de la trayectoria real
        if (followGuide)
        {
            if (guideMarker == null) guideMarker = FindAnyObjectByType<FlightPathMarker>();
            if (guideMarker != null)
            {
                Vector3 guidePos = smoothedLookPoint != Vector3.zero ? smoothedLookPoint : guideMarker.transform.position;
                Vector3 toGuide = guidePos - target.position;
                Vector3 flatGuide = Vector3.ProjectOnPlane(toGuide, Vector3.up);
                if (flatGuide.sqrMagnitude > 0.5f)
                {
                    float guideYaw = Quaternion.LookRotation(flatGuide).eulerAngles.y;
                    return Mathf.LerpAngle(baseYaw, guideYaw, guideLookWeight);
                }
            }
        }

        return baseYaw;
    }

    private void Update()
    {
        if (!enableFreeLook) return;

        bool hasLookInput = false;

        // 1) Giroscopio móvil (Cardboard)
        if (hasGyro && Input.gyro.enabled)
        {
            // Lectura de rotación angular del giroscopio
            Vector3 gyroDelta = Input.gyro.rotationRateUnbiased;
            if (gyroDelta.sqrMagnitude > 0.02f)
            {
                lookPitch -= gyroDelta.x * Time.deltaTime * Mathf.Rad2Deg;
                lookYaw -= gyroDelta.y * Time.deltaTime * Mathf.Rad2Deg;
                hasLookInput = true;
            }
        }

        // 2) Ratón en PC (clic derecho mantenido o libre)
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

        // 3) Auto-recentrado suave si no hay interacción
        if (hasLookInput)
        {
            timeSinceLastLookInput = 0f;
        }
        else
        {
            timeSinceLastLookInput += Time.deltaTime;
            if (autoRecenter && timeSinceLastLookInput > recenterDelay && (!hasGyro || !Input.gyro.enabled))
            {
                lookYaw = Mathf.MoveTowards(lookYaw, 0f, recenterSpeed * 20f * Time.deltaTime);
                lookPitch = Mathf.MoveTowards(lookPitch, 0f, recenterSpeed * 20f * Time.deltaTime);
            }
        }
    }

    private void ApplyTransform()
    {
        Quaternion yawRotation = Quaternion.Euler(0f, currentYaw, 0f);

        // Posición de la cámara en el mundo detrás del pájaro
        transform.position = target.position + yawRotation * new Vector3(0f, currentHeight, -distanceBehind);

        // Rotación base hacia el punto de mira (con Roll = 0 siempre para evitar mareos en VR)
        Vector3 birdLookPoint = target.position + lookOffset + Vector3.up * currentLookUp;
        Vector3 targetLookPoint = birdLookPoint;

        // Si sigue la guía, el punto de mira enfoca hacia el marcador de rumbo con suavizado anti-stutter
        if (followGuide)
        {
            if (guideMarker == null) guideMarker = FindAnyObjectByType<FlightPathMarker>();
            if (guideMarker != null)
                targetLookPoint = Vector3.Lerp(birdLookPoint, guideMarker.transform.position, guideLookWeight);
        }

        if (smoothedLookPoint == Vector3.zero) smoothedLookPoint = targetLookPoint;
        smoothedLookPoint = Vector3.SmoothDamp(smoothedLookPoint, targetLookPoint, ref lookPointVelocity, followGuide ? guideSmoothingTime : 0.04f);

        Vector3 lookDir = smoothedLookPoint - transform.position;
        if (lookDir.sqrMagnitude < 0.01f) lookDir = transform.forward;
        Quaternion baseLookRotation = Quaternion.LookRotation(lookDir, Vector3.up);

        // Aplicar la mirada libre de la cabeza sobre la orientación base
        Quaternion headLook = Quaternion.Euler(lookPitch, lookYaw, 0f);
        transform.rotation = baseLookRotation * headLook;
    }

    private void LateUpdate()
    {
        if (target == null) return;

        // Suavizado del rumbo horizontal (la cámara acompaña suavemente los virajes)
        float t = 1f - Mathf.Exp(-yawSmoothing * Time.deltaTime);
        currentYaw = Mathf.LerpAngle(currentYaw, TargetYaw(), t);

        // Altura y cabeceo según subida / picado / freno
        float targetHeight = heightAboveBird;
        float targetLookUp = 0f;
        if (bird != null)
        {
            float bodyPitch = bird.BodyPitch + bird.BrakePitch;
            float climb = Mathf.Clamp01(-bodyPitch / Mathf.Max(1f, climbAngleForMaxCameraShift));
            float dive = Mathf.Clamp01(bodyPitch / Mathf.Max(1f, diveAngleForFullEffect));
            targetHeight = Mathf.Lerp(heightAboveBird, climbingCameraHeight, climb);
            targetHeight = Mathf.Lerp(targetHeight, divingCameraHeight, dive);
            targetLookUp = climbLookAbove * climb;

            if (bird.IsBraking)
                targetHeight = Mathf.Lerp(targetHeight, heightAboveBird + 0.8f, bird.CurrentInput.Brake);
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
