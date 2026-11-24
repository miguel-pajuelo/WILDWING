using System;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using UnityEngine;
using Debug = UnityEngine.Debug;

/// <summary>
/// Control por visión: recibe por UDP lo que calcula el programa de Python (vision/) y lo convierte en BirdInput.
/// Sigue el contrato de vision/docs/protocolo_udp.md (implementación de referencia: wildwing_vision/control/protocol.py).
///
/// Uso:
///   1. Añade este componente al pájaro.
///   2. Arrástralo al campo "Input Source" de BirdController.
///   3. (Opcional) "Fallback" = KeyboardBirdInput: se usa mientras no lleguen datos de la cámara.
///      Si se deja vacío y hay un KeyboardBirdInput en el mismo objeto, se usa ese.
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

    [Header("Depuración")]
    [Tooltip("Muestra en pantalla el estado de la conexión y los valores recibidos.")]
    [SerializeField] private bool showDebugOverlay = true;

    // ---- Estado compartido con el hilo de recepción (protegido por stateLock) ----
    private readonly object stateLock = new object();
    private BirdInput latestAxes;
    private bool latestTracking;
    private string latestGesture = "NONE";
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

    private void Awake()
    {
        if (fallback == this) fallback = null;
        if (fallback == null) fallback = GetComponent<KeyboardBirdInput>();
    }

    private void OnEnable() => StartListening();

    private void OnDisable() => StopListening();

    public override BirdInput ReadInput()
    {
        // El respaldo se lee siempre, para que no se le acumulen eventos (p. ej. un Espacio pulsado
        // mientras manda la cámara no debe dispararse más tarde).
        BirdInput fallbackInput = fallback != null ? fallback.ReadInput() : BirdInput.None;

        lock (stateLock)
        {
            if (!HasFreshData())
            {
                pendingFlaps = 0;
                return fallbackInput;
            }

            BirdInput result = latestTracking ? latestAxes : BirdInput.None;
            if (pendingFlaps > 0)
            {
                result.Flap = true; // un aletazo por lectura (BirdController guarda el que llegue mientras aletea)
                pendingFlaps--;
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
        if (!showDebugOverlay) return;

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
