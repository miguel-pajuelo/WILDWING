using System;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using UnityEngine;
using UnityEngine.InputSystem;
using Debug = UnityEngine.Debug;

/// <summary>
/// Control por visión: recibe por UDP lo que calcula el programa de Python (vision/) y lo convierte en BirdInput.
/// Sigue el contrato de vision/docs/protocolo_udp.md (implementación de referencia: wildwing_vision/control/protocol.py).
///
/// Uso: no hace falta configurar nada. Al darle a Play, si el pájaro (BirdController) no tiene este componente,
/// se le añade solo y pasa a ser su fuente de control, con el teclado como respaldo mientras no lleguen datos.
/// Si se añade a mano en el Inspector, se respeta esa configuración (p. ej. otro puerto o otro "Fallback").
///
/// La recepción va en un hilo aparte para no bloquear el juego; ReadInput() solo lee el último estado.
/// </summary>
public class UdpBirdInputSource : BirdInputSource
{
    private const int ProtocolVersion = 1;
    private const long U32 = 1L << 32;
    private const long HalfU32 = 1L << 31;
    private const int MaxPacketBytes = 512;
    private const int MaxPendingFlaps = 3;
    private const int MaxPinLength = 8;
    private static readonly string[] SecurityStates = { "CALIB", "LOCKED", "HOLDING", "DENIED", "GRANTED" };

    /// <summary>Estado de la clave gestual que manda Python (campo "sec" del protocolo).</summary>
    public struct SecurityInfo
    {
        /// <summary>CALIB, LOCKED, HOLDING, DENIED, GRANTED, o vacío si Python no usa clave o no llegan datos.</summary>
        public string State;
        public int Entered;
        public int Length;
        public float Hold;

        public bool IsPresent => !string.IsNullOrEmpty(State);
        public bool IsGranted => State == "GRANTED";
    }

    /// <summary>Si es false, no se engancha solo al pájaro al darle a Play (queda solo el teclado).</summary>
    public static bool AutoAttach = true;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AttachToBirds()
    {
        if (!AutoAttach) return;
        BirdController[] birds = FindObjectsByType<BirdController>();
        if (birds.Length > 0) VisionProcessLauncher.EnsureExists(); // arranca run_control.py (VisionLaunchConfig)
        foreach (BirdController bird in birds)
        {
            UdpBirdInputSource udp = bird.GetComponent<UdpBirdInputSource>();
            if (udp == null)
            {
                // El teclado se queda como respaldo: UdpBirdInputSource lo usa mientras no llegan datos.
                if (bird.GetComponent<KeyboardBirdInput>() == null) bird.gameObject.AddComponent<KeyboardBirdInput>();
                udp = bird.gameObject.AddComponent<UdpBirdInputSource>();
            }
            bird.SetInputSource(udp);
            Debug.Log($"UdpBirdInputSource: '{bird.name}' se controla con la cámara (teclado de respaldo).", bird);
        }
    }

    [Header("Conexión")]
    [Tooltip("Puerto UDP en el que escucha (el emisor de Python envía a 127.0.0.1:5005).")]
    [SerializeField] private int port = 5005;
    [Tooltip("Aceptar solo paquetes del propio PC (127.0.0.1).")]
    [SerializeField] private bool localhostOnly = true;
    [Tooltip("Segundos sin paquetes válidos para considerar que la cámara se ha desconectado.")]
    [SerializeField] private float noDataTimeout = 0.5f;

    [Header("Respaldo")]
    [Tooltip("Control que se usa mientras no lleguen datos (p. ej. KeyboardBirdInput). Vacío = el pájaro vuela solo a velocidad de crucero.")]
    [SerializeField] private BirdInputSource fallback;

    [Header("Aletazo")]
    [Tooltip("Desactivado = aletazo binario: cada aletazo detectado tiene la misma fuerza y dirección que con el teclado, " +
             "sin importar cómo se mueva el brazo. Activado = usa flap_power y flap_aim que manda la visión.")]
    [SerializeField] private bool useArmMotionForFlap = false;

    [Header("Control Híbrido / Teclado")]
    [Tooltip("Permite que el teclado siempre funcione y tenga prioridad incluso cuando la cámara esté enviando datos.")]
    [SerializeField] private bool allowKeyboardOverride = true;
    [Tooltip("Fuerza el control por teclado exclusivo (desactiva las órdenes de la cámara). Alternable con la tecla K.")]
    [SerializeField] private bool keyboardOnlyMode = false;

    public bool IsKeyboardOnlyMode => keyboardOnlyMode;
    public void SetKeyboardOnlyMode(bool enabled) => keyboardOnlyMode = enabled;

    [Header("HUD")]
    [Tooltip("Muestra arriba a la derecha la cámara del jugador y la acción que hace (añade VisionHud si no está).")]
    [SerializeField] private bool showVisionHud = true;
    [Tooltip("Muestra abajo a la izquierda los datos técnicos de la conexión (paquetes, ejes).")]
    [SerializeField] private bool showPacketDebug = false;

    // ---- Estado compartido con el hilo de recepción (protegido por stateLock) ----
    private readonly object stateLock = new object();
    private BirdInput latestAxes;
    private bool latestTracking;
    private string latestGesture = "NONE";
    private float latestFlapPower = 1f;  // fuerza del último aletazo (0..1]
    private float latestFlapAim = -1f;   // 0 recto .. 1 vertical; < 0 = dirección normal
    private SecurityInfo latestSecurity;
    private float latestVisionFps;       // FPS que procesa Python; 0 = desconocido
    private long lastPacketTicks = -1;   // Stopwatch.ElapsedTicks del último paquete válido
    private int pendingFlaps;
    private bool hasSession;
    private long sessionId;
    private long lastSeq;
    private long lastFlaps;
    private long packetsAccepted;
    private long packetsRejected;
    private string lastError;

    private readonly Stopwatch clock = Stopwatch.StartNew();
    private UdpClient udp;
    private Thread receiveThread;
    private volatile bool running;

    /// <summary>True si han llegado paquetes válidos en los últimos noDataTimeout segundos.</summary>
    public bool IsReceiving
    {
        get { lock (stateLock) return HasFreshData(); }
    }

    /// <summary>Gesto dominante que informa Python (solo informativo).</summary>
    public string CurrentGesture
    {
        get { lock (stateLock) return latestGesture; }
    }

    /// <summary>True si la persona está siendo seguida por la cámara (último paquete).</summary>
    public bool IsTracking
    {
        get { lock (stateLock) return latestTracking; }
    }

    /// <summary>Fuerza (0..1] del último aletazo recibido.</summary>
    public float LastFlapPower
    {
        get { lock (stateLock) return latestFlapPower; }
    }

    /// <summary>Dirección del aletazo (0 recto .. 1 vertical) o -1 si no se ven las manos.</summary>
    public float FlapAim
    {
        get { lock (stateLock) return latestFlapAim; }
    }

    /// <summary>Estado de la clave gestual del último paquete (vacío si no llegan datos).</summary>
    public SecurityInfo Security
    {
        get { lock (stateLock) return HasFreshData() ? latestSecurity : default; }
    }

    /// <summary>Fotogramas por segundo que procesa la visión (Python), o 0 si no se sabe o no llegan datos.</summary>
    public float VisionFps
    {
        get { lock (stateLock) return HasFreshData() ? latestVisionFps : 0f; }
    }

    /// <summary>Últimos ejes recibidos (sin aletazo).</summary>
    public BirdInput LatestAxes
    {
        get { lock (stateLock) return latestAxes; }
    }

    private void Awake()
    {
        if (fallback == this) fallback = null;
        if (fallback == null) fallback = GetComponent<KeyboardBirdInput>();
        if (showVisionHud && GetComponent<VisionHud>() == null) gameObject.AddComponent<VisionHud>();
    }

    private void OnEnable() => StartListening();

    private void OnDisable() => StopListening();

    private void Update()
    {
        Keyboard kb = Keyboard.current;
        if (kb != null && kb.kKey.wasPressedThisFrame)
        {
            keyboardOnlyMode = !keyboardOnlyMode;
            Debug.Log($"<color=#00FF88><b>[UdpBirdInputSource] Modo de control: {(keyboardOnlyMode ? "SOLO TECLADO (cámara ignorada)" : "GESTOS DE CÁMARA + TECLADO (Híbrido)")}</b></color>");
        }
    }

    public override BirdInput ReadInput()
    {
        // El respaldo (teclado) se lee siempre para no acumular eventos
        BirdInput fallbackInput = fallback != null ? fallback.ReadInput() : BirdInput.None;

        if (keyboardOnlyMode)
        {
            return fallbackInput;
        }

        lock (stateLock)
        {
            // Si no hay datos de cámara o la cámara no detecta una postura válida, manda el teclado al 100%
            if (!HasFreshData() || !latestTracking)
            {
                pendingFlaps = 0;
                return fallbackInput;
            }

            // Empezamos con las órdenes de visión recibidas
            BirdInput result = latestAxes;
            if (pendingFlaps > 0)
            {
                result.Flap = true; // un aletazo por lectura
                result.FlapStrength = useArmMotionForFlap ? latestFlapPower : 1f;
                result.HasFlapAim = useArmMotionForFlap && latestFlapAim >= 0f;
                result.FlapAim = useArmMotionForFlap ? Mathf.Clamp01(latestFlapAim) : 0f;
                pendingFlaps--;
            }

            // Control Híbrido: Si el jugador pulsa teclas físicas, tienen efecto inmediato
            if (allowKeyboardOverride)
            {
                if (fallbackInput.Flap)
                {
                    result.Flap = true;
                    result.FlapStrength = Mathf.Max(result.FlapStrength, fallbackInput.FlapStrength);
                }
                if (fallbackInput.Forward > 0.05f)
                {
                    result.Forward = Mathf.Max(result.Forward, fallbackInput.Forward);
                }
                if (Mathf.Abs(fallbackInput.Turn) > 0.05f)
                {
                    result.Turn = fallbackInput.Turn;
                }
                if (fallbackInput.Dive > 0.05f)
                {
                    result.Dive = Mathf.Max(result.Dive, fallbackInput.Dive);
                }
                if (fallbackInput.Brake > 0.05f)
                {
                    result.Brake = Mathf.Max(result.Brake, fallbackInput.Brake);
                }
            }

            return result;
        }
    }

    // ------------------------------------------------------------------ Red

    private void StartListening()
    {
        if (running) return;
        try
        {
            IPAddress address = localhostOnly ? IPAddress.Loopback : IPAddress.Any;
            udp = new UdpClient(new IPEndPoint(address, port));
        }
        catch (SocketException e)
        {
            Debug.LogError($"UdpBirdInputSource: no se puede escuchar en el puerto {port} ({e.Message}). ¿Hay otro programa usándolo?", this);
            lock (stateLock) lastError = e.Message;
            return;
        }

        running = true;
        receiveThread = new Thread(ReceiveLoop) { IsBackground = true, Name = "UdpBirdInputSource" };
        receiveThread.Start();
        Debug.Log($"UdpBirdInputSource escuchando en {(localhostOnly ? "127.0.0.1" : "0.0.0.0")}:{port}.", this);
    }

    private void StopListening()
    {
        running = false;
        udp?.Close(); // desbloquea Receive()
        udp = null;
        if (receiveThread != null && receiveThread.IsAlive) receiveThread.Join(200);
        receiveThread = null;
        lock (stateLock)
        {
            hasSession = false;
            pendingFlaps = 0;
            lastPacketTicks = -1;
        }
    }

    private void ReceiveLoop()
    {
        IPEndPoint remote = new IPEndPoint(IPAddress.Any, 0);
        UdpClient client = udp;
        while (running && client != null)
        {
            byte[] data;
            try
            {
                data = client.Receive(ref remote);
            }
            catch (SocketException e)
            {
                // En Windows, un ICMP "puerto inalcanzable" previo hace fallar Receive con ConnectionReset: se ignora.
                if (e.SocketErrorCode == SocketError.ConnectionReset) continue;
                if (running) lock (stateLock) lastError = e.Message;
                break;
            }
            catch (ObjectDisposedException)
            {
                break; // socket cerrado al desactivar el componente
            }

            HandleDatagram(data);
        }
    }

    // ------------------------------------------------------------------ Protocolo (ver protocolo_udp.md)

    /// <summary>Campos del JSON. Los valores centinela permiten detectar campos que faltan.</summary>
    [Serializable]
    private class Packet
    {
        public int v = -1;
        public long sid = -1;
        public long seq = -1;
        public double t = double.NaN;
        public bool tracking;
        public float forward = float.NaN;
        public float turn = float.NaN;
        public float dive = float.NaN;
        public float brake = float.NaN;
        public long flaps = -1;
        public string gesture = "NONE";
        public float flap_power = float.NaN;  // opcional: si falta, aletazo a fuerza 1
        public float flap_aim = -1f;          // opcional: si falta, dirección normal
        public string sec = "";               // opcional: estado de la clave gestual (CALIB/LOCKED/HOLDING/DENIED/GRANTED)
        public int sec_n;                     // dígitos introducidos
        public int sec_len;                   // longitud de la clave
        public float sec_hold;                // progreso del dígito que se mantiene [0, 1]
        public float fps = 0f;                // opcional: FPS de la visión (0 = desconocido)
    }

    private void HandleDatagram(byte[] data)
    {
        if (!TryParse(data, out Packet p))
        {
            lock (stateLock) packetsRejected++;
            return;
        }

        lock (stateLock)
        {
            if (!hasSession || p.sid != sessionId)
            {
                // Emisor nuevo o reiniciado: se toma como referencia sin disparar aletazos.
                hasSession = true;
                sessionId = p.sid;
                pendingFlaps = 0;
            }
            else
            {
                long diff = Mod32(p.seq - lastSeq);
                if (diff == 0 || diff > HalfU32)
                {
                    packetsRejected++; // duplicado o fuera de orden
                    return;
                }
                long newFlaps = Mod32(p.flaps - lastFlaps);
                pendingFlaps = (int)Math.Min(MaxPendingFlaps, pendingFlaps + newFlaps);
            }

            lastSeq = p.seq;
            lastFlaps = p.flaps;
            latestTracking = p.tracking;
            latestAxes = new BirdInput
            {
                Forward = Mathf.Clamp01(p.forward),
                Turn = Mathf.Clamp(p.turn, -1f, 1f),
                Dive = Mathf.Clamp01(p.dive),
                Brake = Mathf.Clamp01(p.brake),
            };
            latestGesture = p.tracking ? p.gesture : "NONE";
            latestFlapPower = IsFinite(p.flap_power) ? Mathf.Clamp(p.flap_power, 0.01f, 1f) : 1f;
            latestFlapAim = p.tracking && IsFinite(p.flap_aim) && p.flap_aim >= 0f ? Mathf.Clamp01(p.flap_aim) : -1f;
            latestSecurity = new SecurityInfo
            {
                State = p.sec,
                Entered = p.sec_n,
                Length = p.sec_len,
                Hold = IsFinite(p.sec_hold) ? Mathf.Clamp01(p.sec_hold) : 0f,
            };
            latestVisionFps = IsFinite(p.fps) ? Mathf.Clamp(p.fps, 0f, 1000f) : 0f;
            lastPacketTicks = clock.ElapsedTicks;
            packetsAccepted++;
        }
    }

    private static bool TryParse(byte[] data, out Packet packet)
    {
        packet = null;
        if (data == null || data.Length == 0 || data.Length > MaxPacketBytes) return false;

        Packet p = new Packet();
        try
        {
            JsonUtility.FromJsonOverwrite(System.Text.Encoding.UTF8.GetString(data), p);
        }
        catch (Exception)
        {
            return false;
        }

        bool valid = p.v == ProtocolVersion
                     && p.sid >= 0 && p.sid < HalfU32
                     && p.seq >= 0 && p.seq < U32
                     && p.flaps >= 0 && p.flaps < U32
                     && !double.IsNaN(p.t)
                     && IsFinite(p.forward) && IsFinite(p.turn) && IsFinite(p.dive) && IsFinite(p.brake);
        if (!valid) return false;

        if (string.IsNullOrEmpty(p.gesture)) p.gesture = "NONE";
        if (string.IsNullOrEmpty(p.sec))
        {
            p.sec = "";
        }
        else if (Array.IndexOf(SecurityStates, p.sec) < 0
                 || p.sec_len < 1 || p.sec_len > MaxPinLength || p.sec_n < 0 || p.sec_n > p.sec_len)
        {
            return false;
        }
        packet = p;
        return true;
    }

    private static bool IsFinite(float x) => !float.IsNaN(x) && !float.IsInfinity(x);

    private static long Mod32(long x) => ((x % U32) + U32) % U32;

    private bool HasFreshData()
    {
        if (lastPacketTicks < 0) return false;
        double age = (clock.ElapsedTicks - lastPacketTicks) / (double)Stopwatch.Frequency;
        return age <= noDataTimeout;
    }

    // ------------------------------------------------------------------ Depuración

    private void OnGUI()
    {
        if (!showPacketDebug) return;

        string text;
        lock (stateLock)
        {
            bool fresh = HasFreshData();
            string source = fresh ? "CÁMARA" : (fallback != null ? $"RESPALDO ({fallback.GetType().Name})" : "SIN DATOS (crucero)");
            text = $"Visión UDP :{port}  ·  {source}\n" +
                   $"tracking {latestTracking}  ·  gesto {latestGesture}\n" +
                   $"fwd {latestAxes.Forward:0.00}  turn {latestAxes.Turn:+0.00;-0.00}  dive {latestAxes.Dive:0.00}  brake {latestAxes.Brake:0.00}\n" +
                   $"paquetes ok {packetsAccepted}  descartados {packetsRejected}" +
                   (string.IsNullOrEmpty(lastError) ? "" : $"\nerror: {lastError}");
        }

        GUI.Box(new Rect(10, Screen.height - 90, 420, 80), GUIContent.none);
        GUI.Label(new Rect(18, Screen.height - 86, 410, 76), text);
    }
}
