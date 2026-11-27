using System;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.Universal;
using UnityEngine.Serialization;
using UnityEngine.XR;

/// <summary>
/// Cámara de seguimiento en tercera persona desacoplada para simulación de vuelo y VR.
///  - Enfoque garantizado: la cámara SIEMPRE enfoca y encuadra al pájaro en el centro de la pantalla.
///  - Distancia cercana y cinematográfica (6m por defecto) con zoom en tiempo real con la rueda del ratón.
///  - Modo VR Estereoscópico (Side-by-Side): divide la pantalla en ojo izquierdo y derecho con IPD ajustable,
///    compatible al 100% con gafas VR de smartphone (VR KIX, Cardboard, VR Box) y streaming por USB/LAN.
///  - Modo Primera Persona / Cabina: tecla 'C' para situarse en la cabeza del pájaro con vista inmersiva.
///  - Modo Guía (followGuide): coloca la cámara detrás del vector de trayectoria real (flight path) manteniendo
///    el pájaro perfectamente enfocado en todo momento.
///  - Control de mirada libre (Head Tracking): ratón en PC, giroscopio en móvil y sensores HMD nativos (SteamVR / iVRy).
///  - Auto-recentrado suave hacia el pájaro tras soltar la vista (o tecla 'R' / Backspace para recentrado instantáneo).
///  - FOV dinámico: el campo de visión se abre con la velocidad.
/// </summary>
public class BirdCameraFollow : MonoBehaviour
{
    [SerializeField] private Transform target;

    [Header("Modo VR Estereoscópico (Gafas de móvil / VR KIX / SBS)")]
    [Tooltip("Activa la división de pantalla en dos ojos (Side-by-Side) para gafas VR de móvil. Alternable con la tecla 'V'.")]
    [SerializeField] private bool sideBySideVR = false;

    [Tooltip("Distancia interpupilar en metros (IPD). Media humana: 0.064 m (64 mm). Ajustable con las teclas '[' y ']'.")]
    [Range(0.045f, 0.085f)]
    [SerializeField] private float ipd = 0.064f;

    [Tooltip("Permite alternar el modo VR pulsando la tecla 'V'.")]
    [SerializeField] private bool enableVRToggleKey = true;

    [Tooltip("Modo primera persona / vista de cabina (cámara situada en la cabeza del pájaro). Alternable con la tecla 'C'.")]
    [SerializeField] private bool firstPersonMode = false;

    [Tooltip("Offset relativo al pájaro en modo primera persona (metros).")]
    [SerializeField] private Vector3 firstPersonOffset = new Vector3(0f, 0.22f, 0.38f);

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

    [Header("Mirada libre / Head Tracking (Ratón, Giroscopio y VR HMD)")]
    [Tooltip("Permite girar la cabeza de forma independiente con el ratón, el giroscopio del móvil o el visor VR.")]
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

    [Header("Head Tracking Móvil en 2º Plano (HyperIMU UDP)")]
    [Tooltip("Escucha paquetes UDP de la app HyperIMU del móvil para mover la cabeza en tiempo real mientras el móvil está en las gafas.")]
    [SerializeField] private bool enableHyperIMU = true;
    [Tooltip("Puerto UDP en el que escucha los sensores de HyperIMU.")]
    [SerializeField] private int hyperImuPort = 5555;
    [Tooltip("Sensibilidad del giroscopio de HyperIMU.")]
    [SerializeField] private float hyperImuSensitivity = 1.0f;
    [Tooltip("Invertir el giro horizontal (mirar izquierda / derecha).")]
    [SerializeField] private bool invertHyperImuYaw = false;
    [Tooltip("Invertir el cabeceo vertical (mirar arriba / abajo).")]
    [SerializeField] private bool invertHyperImuPitch = false;
    [Tooltip("Intercambiar ejes (necesario si el móvil va en horizontal / landscape dentro del visor).")]
    [SerializeField] private bool swapHyperImuLandscape = true;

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

    public bool IsSideBySideVR => sideBySideVR;
    public bool IsFirstPersonMode => firstPersonMode;
    public float IPD => ipd;
    public float LookYaw => lookYaw;
    public float LookPitch => lookPitch;
    public Vector3 LatestHyperImuReading => latestHyperImuReading;
    public bool IsReceivingHyperIMU => (hyperImuPacketCount > 0 && timeSinceLastLookInput < 1.0f);
    public static BirdCameraFollow Instance { get; private set; }

    private Camera cam;
    private Camera rightEyeCam;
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

    // HyperIMU UDP
    private UdpClient hyperImuClient;
    private Thread hyperImuThread;
    private volatile bool hyperImuRunning;
    private Vector3 latestHyperImuReading;
    private bool hasNewHyperImuData;
    private readonly object hyperImuLock = new object();
    private bool hyperImuHasOrigin = false;
    private Vector3 hyperImuOrigin = Vector3.zero;
    private int hyperImuPacketCount = 0;
    private float nextHyperImuLogTime = 0f;
    private bool firstPacketLogged = false;

    public bool IsReceivingHyperIMU => (hyperImuPacketCount > 0 && timeSinceLastLookInput < 1.0f);

    private void Awake()
    {
        Instance = this;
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

        enableHyperIMU = true;
        if (hyperImuPort <= 0) hyperImuPort = 5555;

        if (sideBySideVR)
        {
            SetSideBySideVR(true);
        }

        StartHyperIMU();
    }

    private void OnEnable()
    {
        StartHyperIMU();
    }

    private void OnDestroy()
    {
        StopHyperIMU();
        if (Instance == this) Instance = null;
    }

    private void StartHyperIMU()
    {
        enableHyperIMU = true;
        if (hyperImuPort <= 0) hyperImuPort = 5555;
        if (hyperImuRunning) return;
        try
        {
            hyperImuClient = new UdpClient();
            hyperImuClient.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            hyperImuClient.Client.Bind(new IPEndPoint(IPAddress.Any, hyperImuPort));
            hyperImuRunning = true;
            hyperImuThread = new Thread(HyperImuReceiveLoop)
            {
                IsBackground = true,
                Name = "HyperIMU_Receiver"
            };
            hyperImuThread.Start();
            Debug.Log($"<color=#00FF88><b>[BirdCameraFollow] Escuchando giroscopio de HyperIMU en UDP puerto {hyperImuPort}...</b></color>");
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[BirdCameraFollow] No se pudo abrir el puerto UDP {hyperImuPort} para HyperIMU: {ex.Message}");
        }
    }

    private void StopHyperIMU()
    {
        hyperImuRunning = false;
        if (hyperImuClient != null)
        {
            try { hyperImuClient.Close(); } catch { }
            hyperImuClient = null;
        }
        if (hyperImuThread != null && hyperImuThread.IsAlive)
        {
            hyperImuThread.Join(150);
            hyperImuThread = null;
        }
    }

    private void HyperImuReceiveLoop()
    {
        IPEndPoint remoteEP = new IPEndPoint(IPAddress.Any, 0);
        while (hyperImuRunning && hyperImuClient != null)
        {
            try
            {
                byte[] data = hyperImuClient.Receive(ref remoteEP);
                if (data == null || data.Length == 0) continue;

                hyperImuPacketCount++;
                string text = System.Text.Encoding.UTF8.GetString(data).Trim();

                if (!firstPacketLogged)
                {
                    firstPacketLogged = true;
                    Debug.Log($"<color=#00FF88><b>[HyperIMU] ¡Conexión establecida! Recibiendo datos del móvil ({remoteEP}):</b> {text}</color>");
                }

                string[] parts = text.Split(new char[] { ',', ';', ' ', '\t', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries);

                var floats = new System.Collections.Generic.List<float>();
                for (int i = 0; i < parts.Length; i++)
                {
                    if (float.TryParse(parts[i], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float f))
                    {
                        floats.Add(f);
                    }
                }

                if (floats.Count >= 3)
                {
                    // Si el primer número es un timestamp enorme (ej. timestamp UNIX milisegundos), lo saltamos
                    int offset = (floats[0] > 10000f && floats.Count >= 4) ? 1 : 0;
                    float x = floats[offset];
                    float y = floats[offset + 1];
                    float z = floats[offset + 2];

                    lock (hyperImuLock)
                    {
                        latestHyperImuReading = new Vector3(x, y, z);
                        hasNewHyperImuData = true;
                    }
                }
                else if (floats.Count >= 2)
                {
                    lock (hyperImuLock)
                    {
                        latestHyperImuReading = new Vector3(floats[0], floats[1], 0f);
                        hasNewHyperImuData = true;
                    }
                }
            }
            catch (SocketException)
            {
                break;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[HyperIMU] Error al procesar paquete: {ex.Message}");
            }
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

    public void SetSideBySideVR(bool enable)
    {
        sideBySideVR = enable;
        if (cam == null) cam = GetComponent<Camera>();

        if (enable)
        {
            EnsureRightEyeCamera();
            if (cam != null)
            {
                cam.rect = new Rect(0f, 0f, 0.5f, 1f);
            }
            if (rightEyeCam != null)
            {
                rightEyeCam.rect = new Rect(0.5f, 0f, 0.5f, 1f);
                rightEyeCam.gameObject.SetActive(true);
                SyncRightEyeCameraProperties();
            }
            Debug.Log($"[BirdCameraFollow] Modo VR Estereoscópico ACTIVADO (IPD: {ipd * 1000f:F1} mm)");
        }
        else
        {
            if (cam != null)
            {
                cam.rect = new Rect(0f, 0f, 1f, 1f);
            }
            if (rightEyeCam != null)
            {
                rightEyeCam.gameObject.SetActive(false);
            }
            Debug.Log("[BirdCameraFollow] Modo VR Estereoscópico DESACTIVADO (Pantalla completa normal)");
        }
    }

    public void SetFirstPersonMode(bool enable)
    {
        firstPersonMode = enable;
        Debug.Log($"[BirdCameraFollow] Modo Primera Persona (Cabina): {(firstPersonMode ? "ACTIVADO" : "DESACTIVADO")}");
    }

    [ContextMenu("Recenter Head View")]
    public void RecenterHeadView()
    {
        lookYaw = 0f;
        lookPitch = 0f;
        timeSinceLastLookInput = 999f;
        hyperImuHasOrigin = false;
        var subsystems = new System.Collections.Generic.List<UnityEngine.XR.XRInputSubsystem>();
        SubsystemManager.GetSubsystems(subsystems);
        for (int i = 0; i < subsystems.Count; i++)
        {
            subsystems[i].TryRecenter();
        }
        Debug.Log("[BirdCameraFollow] Orientación de mirada recentrada.");
    }

    private void EnsureRightEyeCamera()
    {
        if (rightEyeCam != null) return;

        Transform existing = transform.Find("VR_RightEyeCamera");
        GameObject rightCamObj;
        if (existing != null)
        {
            rightCamObj = existing.gameObject;
        }
        else
        {
            rightCamObj = new GameObject("VR_RightEyeCamera");
            rightCamObj.transform.SetParent(transform, false);
        }

        rightEyeCam = rightCamObj.GetComponent<Camera>();
        if (rightEyeCam == null)
            rightEyeCam = rightCamObj.AddComponent<Camera>();

        SyncRightEyeCameraProperties();
    }

    private void SyncRightEyeCameraProperties()
    {
        if (cam == null || rightEyeCam == null) return;

        rightEyeCam.CopyFrom(cam);
        rightEyeCam.rect = new Rect(0.5f, 0f, 0.5f, 1f);
        rightEyeCam.depth = cam.depth;

        // NUNCA tener dos AudioListener en la misma escena (evitar advertencias de Unity y distorsión de audio)
        AudioListener audio = rightEyeCam.GetComponent<AudioListener>();
        if (audio != null) Destroy(audio);

        // Copiar culling distances si existen
        if (cam.layerCullDistances != null && cam.layerCullDistances.Length > 0)
        {
            rightEyeCam.layerCullDistances = (float[])cam.layerCullDistances.Clone();
        }

        // Configuración URP de la cámara del ojo derecho
        var leftUrp = cam.GetComponent<UniversalAdditionalCameraData>();
        if (leftUrp != null)
        {
            var rightUrp = rightEyeCam.GetComponent<UniversalAdditionalCameraData>();
            if (rightUrp == null)
                rightUrp = rightEyeCam.gameObject.AddComponent<UniversalAdditionalCameraData>();
            rightUrp.renderPostProcessing = leftUrp.renderPostProcessing;
            rightUrp.renderShadows = leftUrp.renderShadows;
            rightUrp.antialiasing = leftUrp.antialiasing;
        }
    }

    private bool TryGetXRHeadRotation(out Quaternion rotation)
    {
        var headDevice = UnityEngine.XR.InputDevices.GetDeviceAtXRNode(UnityEngine.XR.XRNode.Head);
        if (headDevice.isValid && headDevice.TryGetFeatureValue(UnityEngine.XR.CommonUsages.deviceRotation, out rotation))
        {
            return true;
        }
        rotation = Quaternion.identity;
        return false;
    }

    private static float NormalizeAngle(float angle)
    {
        while (angle > 180f) angle -= 360f;
        while (angle < -180f) angle += 360f;
        return angle;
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
        Keyboard kb = Keyboard.current;
        if (kb != null)
        {
            // 1) Alternar VR Side-by-Side con la tecla 'V'
            if (enableVRToggleKey && kb.vKey.wasPressedThisFrame)
            {
                SetSideBySideVR(!sideBySideVR);
            }

            // 2) Alternar vista de cabina (primera persona) con la tecla 'C'
            if (kb.cKey.wasPressedThisFrame)
            {
                SetFirstPersonMode(!firstPersonMode);
            }

            // 3) Ajuste de IPD en tiempo real con '[' y ']' (o coma y punto)
            if (kb.leftBracketKey.wasPressedThisFrame || kb.commaKey.wasPressedThisFrame)
            {
                ipd = Mathf.Max(0.045f, ipd - 0.002f);
                Debug.Log($"[BirdCameraFollow] IPD ajustado a {ipd * 1000f:F1} mm");
            }
            if (kb.rightBracketKey.wasPressedThisFrame || kb.periodKey.wasPressedThisFrame)
            {
                ipd = Mathf.Min(0.085f, ipd + 0.002f);
                Debug.Log($"[BirdCameraFollow] IPD ajustado a {ipd * 1000f:F1} mm");
            }

            // 4) Recentrar mirada con tecla 'R' o Backspace
            if (kb.rKey.wasPressedThisFrame || kb.backspaceKey.wasPressedThisFrame)
            {
                RecenterHeadView();
            }
        }

        // 5) Zoom con rueda del ratón en tiempo real (solo en tercera persona)
        if (!firstPersonMode && enableScrollZoom && Mouse.current != null)
        {
            float scroll = Mouse.current.scroll.ReadValue().y;
            if (Mathf.Abs(scroll) > 0.05f)
            {
                distance = Mathf.Clamp(distance - Mathf.Sign(scroll) * zoomSpeed, minDistance, maxDistance);
            }
        }

        if (!enableFreeLook) return;

        bool hasLookInput = false;

        // Comprobar si hay orientación / giroscopio desde HyperIMU (UDP en 2º plano desde el móvil)
        bool hasHyperImu = false;
        Vector3 imuReading = Vector3.zero;
        lock (hyperImuLock)
        {
            if (hasNewHyperImuData)
            {
                imuReading = latestHyperImuReading;
                hasHyperImu = true;
                hasNewHyperImuData = false;
            }
        }

        if (hasHyperImu)
        {
            float rawYaw = swapHyperImuLandscape ? imuReading.x : imuReading.y;
            float rawPitch = swapHyperImuLandscape ? imuReading.y : imuReading.x;

            if (invertHyperImuYaw) rawYaw = -rawYaw;
            if (invertHyperImuPitch) rawPitch = -rawPitch;

            // Detección automática: si los valores son grandes (> 10) es orientación absoluta (grados)
            if (Mathf.Abs(rawPitch) > 10f || Mathf.Abs(rawYaw) > 10f)
            {
                if (!hyperImuHasOrigin)
                {
                    hyperImuOrigin = new Vector3(rawPitch, rawYaw, 0f);
                    hyperImuHasOrigin = true;
                }
                float deltaY = Mathf.DeltaAngle(hyperImuOrigin.y, rawYaw);
                float deltaP = Mathf.DeltaAngle(hyperImuOrigin.x, rawPitch);
                lookYaw = Mathf.Clamp(deltaY * hyperImuSensitivity, yawLookLimits.x, yawLookLimits.y);
                lookPitch = Mathf.Clamp(deltaP * hyperImuSensitivity, pitchLookLimits.x, pitchLookLimits.y);
            }
            else
            {
                // Velocidad angular en rad/s
                lookYaw += rawYaw * Time.deltaTime * Mathf.Rad2Deg * hyperImuSensitivity;
                lookPitch -= rawPitch * Time.deltaTime * Mathf.Rad2Deg * hyperImuSensitivity;
                lookPitch = Mathf.Clamp(lookPitch, pitchLookLimits.x, pitchLookLimits.y);
                lookYaw = Mathf.Clamp(lookYaw, yawLookLimits.x, yawLookLimits.y);
            }
            hasLookInput = true;

            // Log en consola para confirmar la recepción
            if (hyperImuPacketCount <= 5 || Time.time >= nextHyperImuLogTime)
            {
                nextHyperImuLogTime = Time.time + 1.0f;
                Debug.Log($"<color=#00FF88><b>[HyperIMU] Giro activo (#{hyperImuPacketCount}) -> Mirada: Yaw={lookYaw:F1}°, Pitch={lookPitch:F1}° | Móvil: (Yaw={rawYaw:F1}°, Pitch={rawPitch:F1}°)</b></color>");
            }
        }
        else if (TryGetXRHeadRotation(out Quaternion xrHeadRot))
        {
            Vector3 euler = xrHeadRot.eulerAngles;
            lookPitch = NormalizeAngle(euler.x);
            lookYaw = NormalizeAngle(euler.y);
            hasLookInput = true;
        }
        else
        {
            // 6) Giroscopio móvil (Cardboard / smartphone) vía New Input System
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

            // 7) Ratón en PC (clic derecho mantenido o libre)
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

            // 8) Auto-recentrado suave si no hay interacción (y no estamos usando giroscopio)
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
    }

    private void ApplyTransform()
    {
        if (target == null) return;

        Vector3 rigCenter;
        Quaternion rigRotation;
        Quaternion headLook = Quaternion.Euler(lookPitch, lookYaw, 0f);

        if (firstPersonMode)
        {
            // Vista de cabina / primera persona en la cabeza del pájaro
            rigCenter = target.TransformPoint(firstPersonOffset);
            Quaternion baseLookRotation = target.rotation;
            rigRotation = baseLookRotation * headLook;
        }
        else
        {
            // Vista de seguimiento en tercera persona desacoplada con enfoque centrado al pájaro
            Quaternion yawRotation = Quaternion.Euler(0f, currentYaw, 0f);
            float backDistance = Mathf.Sqrt(Mathf.Max(distance * distance - currentHeight * currentHeight, 0.25f));
            Vector3 desiredPosition = target.position + yawRotation * new Vector3(0f, currentHeight, -backDistance);

            // Punto de enfoque: la cámara enfoca SIEMPRE al pájaro
            Vector3 birdFocusPoint = target.position + lookOffset + Vector3.up * currentLookUp;

            rigCenter = ResolveCameraCollision(birdFocusPoint, desiredPosition);

            Vector3 lookDir = birdFocusPoint - rigCenter;
            if (lookDir.sqrMagnitude < 0.001f) lookDir = transform.forward;
            Quaternion baseLookRotation = Quaternion.LookRotation(lookDir, Vector3.up);

            // Aplicar la mirada libre de la cabeza sobre la orientación base
            rigRotation = baseLookRotation * headLook;
        }

        if (sideBySideVR && rightEyeCam != null && rightEyeCam.gameObject.activeSelf)
        {
            // Modo VR Estereoscópico:
            // Desplazar ojo izquierdo -halfIPD y ojo derecho +halfIPD
            Vector3 eyeOffset = rigRotation * (Vector3.right * (ipd * 0.5f));
            transform.position = rigCenter - eyeOffset;
            transform.rotation = rigRotation;

            // Ojo derecho posicionado a +ipd en espacio local del ojo izquierdo
            rightEyeCam.transform.localPosition = new Vector3(ipd, 0f, 0f);
            rightEyeCam.transform.localRotation = Quaternion.identity;

            if (cam != null)
            {
                rightEyeCam.fieldOfView = cam.fieldOfView;
                rightEyeCam.nearClipPlane = cam.nearClipPlane;
                rightEyeCam.farClipPlane = cam.farClipPlane;
            }
        }
        else
        {
            // Modo monoscópico estándar
            transform.position = rigCenter;
            transform.rotation = rigRotation;
        }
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

        ApplyTransform();
    }
}
