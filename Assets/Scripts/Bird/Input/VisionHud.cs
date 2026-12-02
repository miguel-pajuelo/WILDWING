using System;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using UnityEngine;
using Debug = UnityEngine.Debug;

/// <summary>
/// HUD del control por visión, dentro del juego:
///   - arriba a la derecha, un recuadro pequeño con la cámara del jugador y su esqueleto (lo envía run_control.py);
///   - debajo, un recuadro grande con la acción que se está haciendo (ALETEO, GIRO DERECHA, PLANEO...).
///
/// La imagen llega por UDP al puerto 5006 (canal de vídeo de vision/docs/protocolo_udp.md):
/// datagrama = "WWV" + versión (1 byte) + nº de secuencia (uint32 big-endian) + JPEG.
/// La acción se lee de UdpBirdInputSource. UdpBirdInputSource añade este componente solo si no está.
/// </summary>
public class VisionHud : MonoBehaviour
{
    private const int HeaderSize = 8;

    [Header("Vídeo")]
    [Tooltip("Puerto UDP de la vista previa de la cámara (run_control.py --video-port).")]
    [SerializeField] private int videoPort = 5006;
    [SerializeField] private bool localhostOnly = true;
    [Tooltip("Segundos sin datos para considerar que algo se ha desconectado.")]
    [SerializeField] private float staleAfter = 0.6f;

    [Header("Aspecto")]
    [Tooltip("Anchura del recuadro respecto a la pantalla.")]
    [Range(0.12f, 0.45f)] [SerializeField] private float widthFraction = 0.3f;
    [SerializeField] private float minWidth = 320f;
    [SerializeField] private float maxWidth = 640f;
    [Tooltip("Margen (px) con el borde de la pantalla.")]
    [SerializeField] private float margin = 16f;
    [Tooltip("Mostrar el recuadro aunque run_control.py no esté enviando nada.")]
    [SerializeField] private bool showWhenDisconnected = true;

    private UdpBirdInputSource source;

    // Recepción de vídeo (hilo aparte)
    private readonly object videoLock = new object();
    private byte[] pendingJpeg;
    private long lastVideoSeq = -1;
    private long lastVideoTicks = -1;
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private UdpClient udp;
    private Thread receiveThread;
    private volatile bool running;

    private Texture2D videoTexture;
    private float videoAspect = 16f / 9f;

    private GUIStyle titleStyle, subtitleStyle, placeholderStyle;
    private int stylesForSize = -1;

    private void Awake()
    {
        source = GetComponent<UdpBirdInputSource>();
        if (source == null) source = FindAnyObjectByType<UdpBirdInputSource>();
        videoTexture = new Texture2D(2, 2, TextureFormat.RGB24, false) { wrapMode = TextureWrapMode.Clamp };
    }

    private void OnEnable() => StartListening();

    private void OnDisable() => StopListening();

    private void OnDestroy()
    {
        if (videoTexture != null) Destroy(videoTexture);
    }

    private void Update()
    {
        byte[] jpeg;
        lock (videoLock)
        {
            jpeg = pendingJpeg;
            pendingJpeg = null;
        }
        if (jpeg != null && videoTexture.LoadImage(jpeg, false) && videoTexture.height > 0)
            videoAspect = videoTexture.width / (float)videoTexture.height;
    }

    // ------------------------------------------------------------------ Red

    private void StartListening()
    {
        if (running) return;
        try
        {
            udp = new UdpClient(new IPEndPoint(localhostOnly ? IPAddress.Loopback : IPAddress.Any, videoPort));
        }
        catch (SocketException e)
        {
            Debug.LogError($"VisionHud: no se puede escuchar el vídeo en el puerto {videoPort} ({e.Message}).", this);
            return;
        }
        running = true;
        receiveThread = new Thread(ReceiveLoop) { IsBackground = true, Name = "VisionHud video" };
        receiveThread.Start();
    }

    private void StopListening()
    {
        running = false;
        udp?.Close();
        udp = null;
        if (receiveThread != null && receiveThread.IsAlive) receiveThread.Join(200);
        receiveThread = null;
        lock (videoLock)
        {
            pendingJpeg = null;
            lastVideoSeq = -1;
            lastVideoTicks = -1;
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
                if (e.SocketErrorCode == SocketError.ConnectionReset) continue;
                break;
            }
            catch (ObjectDisposedException)
            {
                break;
            }

            if (data.Length <= HeaderSize || data[0] != (byte)'W' || data[1] != (byte)'W' || data[2] != (byte)'V' || data[3] != 1)
                continue;
            long seq = ((long)data[4] << 24) | ((long)data[5] << 16) | ((long)data[6] << 8) | data[7];
            byte[] jpeg = new byte[data.Length - HeaderSize];
            Buffer.BlockCopy(data, HeaderSize, jpeg, 0, jpeg.Length);

            lock (videoLock)
            {
                // Se descartan fotogramas viejos, salvo que el emisor se haya reiniciado (seq vuelve a empezar).
                bool newer = lastVideoSeq < 0 || seq > lastVideoSeq || lastVideoSeq - seq > 100;
                if (!newer) continue;
                lastVideoSeq = seq;
                pendingJpeg = jpeg;
                lastVideoTicks = clock.ElapsedTicks;
            }
        }
    }

    /// <summary>Última imagen de la cámara recibida (la usa también el panel de seguridad de VisionStartGate).</summary>
    public Texture VideoTexture => videoTexture;
    public float VideoAspect => videoAspect;
    public bool HasFreshVideo => VideoFresh();

    private bool VideoFresh()
    {
        lock (videoLock)
        {
            if (lastVideoTicks < 0) return false;
            return (clock.ElapsedTicks - lastVideoTicks) / (double)Stopwatch.Frequency <= staleAfter;
        }
    }

    // ------------------------------------------------------------------ Dibujo

    private struct ActionInfo
    {
        public string title;
        public string subtitle;
        public Color color;
    }

    private ActionInfo CurrentAction(bool videoFresh, bool controlFresh)
    {
        if (source != null && source.IsKeyboardOnlyMode)
            return new ActionInfo { title = "SOLO TECLADO", subtitle = "Pulsa 'K' para alternar a gestos", color = new Color(0.25f, 0.55f, 0.9f) };

        if (controlFresh)
        {
            UdpBirdInputSource.SecurityInfo security = source.Security;
            if (security.IsPresent && !security.IsGranted)
                return new ActionInfo { title = "BLOQUEADO", subtitle = "Introduce la clave con el teclado virtual", color = new Color(0.9f, 0.7f, 0.15f) };

            if (!source.IsTracking)
                return new ActionInfo { title = "TECLADO ACTIVO", subtitle = "Ponte frente a la cámara para gestos o vuela con teclado", color = new Color(0.85f, 0.55f, 0.25f) };

            BirdInput axes = source.LatestAxes;
            switch (source.CurrentGesture)
            {
                case "FLAP":
                {
                    float aim = source.FlapAim;
                    string direction = aim < 0f ? "" : aim < 0.34f ? " RECTO" : aim < 0.67f ? " DIAGONAL" : " VERTICAL";
                    int power = Mathf.RoundToInt(source.LastFlapPower * 100f);
                    return new ActionInfo { title = $"ALETEO {power}%{direction}", subtitle = "", color = new Color(0.25f, 0.8f, 0.35f) };
                }
                case "GLIDE": return new ActionInfo { title = "PLANEO", subtitle = "Brazos en cruz y quietos", color = new Color(0.15f, 0.7f, 0.9f) };
                case "TURN":
                    return new ActionInfo
                    {
                        title = axes.Turn >= 0f ? "GIRO DERECHA" : "GIRO IZQUIERDA",
                        subtitle = $"Inclinación {Mathf.RoundToInt(Mathf.Abs(axes.Turn) * 100f)} %",
                        color = new Color(1f, 0.6f, 0.15f)
                    };
                case "DIVE": return new ActionInfo { title = "PICADO", subtitle = "Brazos pegados al cuerpo", color = new Color(0.7f, 0.45f, 1f) };
                case "BRAKE": return new ActionInfo { title = "FRENO", subtitle = "Manos arriba, delante del cuerpo", color = new Color(0.9f, 0.25f, 0.25f) };
                default: return new ActionInfo { title = "CRUCERO", subtitle = "Vuelo normal", color = new Color(0.55f, 0.6f, 0.65f) };
            }
        }

        if (videoFresh)
            return new ActionInfo { title = "BLOQUEADO", subtitle = "Introduce la clave con el teclado virtual", color = new Color(0.9f, 0.7f, 0.15f) };

        VisionProcessLauncher launcher = VisionProcessLauncher.Instance;
        if (launcher != null)
        {
            switch (launcher.State)
            {
                case VisionProcessLauncher.LaunchState.Starting:
                case VisionProcessLauncher.LaunchState.Running:
                    return new ActionInfo { title = "INICIANDO CÁMARA", subtitle = "Cargando el detector de pose... (teclado activo)", color = new Color(0.3f, 0.55f, 0.9f) };
                case VisionProcessLauncher.LaunchState.Failed:
                    string error = launcher.LastError ?? "";
                    if (error.Length > 90) error = error.Substring(0, 87) + "...";
                    return new ActionInfo { title = "ERROR CÁMARA", subtitle = error + " (ver Console)", color = new Color(0.85f, 0.25f, 0.25f) };
            }
        }

        return new ActionInfo { title = "TECLADO", subtitle = "La cámara no está enviando (run_control.py)", color = new Color(0.4f, 0.4f, 0.45f) };
    }

    private void EnsureStyles(float width)
    {
        int size = Mathf.RoundToInt(width);
        if (size == stylesForSize && titleStyle != null) return;
        stylesForSize = size;

        titleStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = Mathf.Max(9, Mathf.RoundToInt(width * 0.085f)),
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleCenter,
            clipping = TextClipping.Clip
        };
        titleStyle.normal.textColor = Color.white;

        subtitleStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = Mathf.Max(8, Mathf.RoundToInt(width * 0.045f)),
            alignment = TextAnchor.MiddleCenter,
            wordWrap = true
        };
        subtitleStyle.normal.textColor = new Color(1f, 1f, 1f, 0.85f);

        placeholderStyle = new GUIStyle(subtitleStyle) { fontStyle = FontStyle.Italic };
    }

    private static void FillRect(Rect rect, Color color)
    {
        Color previous = GUI.color;
        GUI.color = color;
        GUI.DrawTexture(rect, Texture2D.whiteTexture);
        GUI.color = previous;
    }

    private static void Outline(Rect rect, Color color, float thickness)
    {
        FillRect(new Rect(rect.x, rect.y, rect.width, thickness), color);
        FillRect(new Rect(rect.x, rect.yMax - thickness, rect.width, thickness), color);
        FillRect(new Rect(rect.x, rect.y, thickness, rect.height), color);
        FillRect(new Rect(rect.xMax - thickness, rect.y, thickness, rect.height), color);
    }

    private void DrawVisionPanel(float x, float y, float width, ActionInfo action, bool videoFresh, bool controlFresh)
    {
        EnsureStyles(width);

        // Recuadro de la cámara (solo si hay o ha habido vídeo)
        if (videoFresh || controlFresh)
        {
            Rect videoRect = new Rect(x, y, width, width / videoAspect);
            FillRect(videoRect, new Color(0f, 0f, 0f, 0.75f));
            if (videoFresh) GUI.DrawTexture(videoRect, videoTexture, ScaleMode.ScaleToFit, false);
            else GUI.Label(videoRect, "Sin vídeo", placeholderStyle);
            Outline(videoRect, action.color, 2.5f);
            y = videoRect.yMax + 4f;
        }

        // Franja con la acción (solo el nombre)
        Rect actionRect = new Rect(x, y, width, width * 0.16f);
        FillRect(actionRect, new Color(action.color.r * 0.35f, action.color.g * 0.35f, action.color.b * 0.35f, 0.85f));
        Outline(actionRect, action.color, 2.5f);

        // Ajustar tamaño del texto si excede el ancho disponible
        int baseSize = titleStyle.fontSize;
        float textWidth = titleStyle.CalcSize(new GUIContent(action.title)).x;
        float available = actionRect.width * 0.94f;
        if (textWidth > available && available > 5f)
            titleStyle.fontSize = Mathf.Max(9, Mathf.FloorToInt(baseSize * available / textWidth));
        GUI.Label(actionRect, action.title, titleStyle);
        titleStyle.fontSize = baseSize;
    }

    private void OnGUI()
    {
        if (Event.current.type != EventType.Repaint || source == null) return;
        if (VisionStartGate.IsSecurityScreenVisible) return;   // el panel de seguridad ya muestra la cámara en grande

        bool videoFresh = VideoFresh();
        bool controlFresh = source.IsReceiving;
        if (!videoFresh && !controlFresh && !showWhenDisconnected) return;

        ActionInfo action = CurrentAction(videoFresh, controlFresh);

        bool isVR = BirdCameraFollow.Instance != null && BirdCameraFollow.Instance.IsSideBySideVR;

        if (isVR)
        {
            // Modo VR: el recuadro es compacto y se posiciona de forma estrictamente IDÉNTICA en ambos ojos.
            // Para evitar rivalidad retiniana y fatiga visual:
            // Ojo izquierdo: dentro de su viewport [0, halfW], colocado en la esquina superior izquierda (vrMargin).
            // Ojo derecho: dentro de su viewport [halfW, Screen.width], colocado en la esquina superior izquierda (halfW + vrMargin).
            float halfW = Screen.width * 0.5f;
            float vrWidth = Mathf.Clamp(halfW * 0.18f, 100f, 150f);
            float vrMargin = 16f;

            // Ojo izquierdo
            float leftX = vrMargin;
            DrawVisionPanel(leftX, vrMargin, vrWidth, action, videoFresh, controlFresh);

            // Ojo derecho
            float rightX = halfW + vrMargin;
            DrawVisionPanel(rightX, vrMargin, vrWidth, action, videoFresh, controlFresh);
        }
        else
        {
            // Modo normal PC (pantalla completa)
            float width = Mathf.Clamp(Screen.width * widthFraction, minWidth, maxWidth);
            float x = Screen.width - width - margin;
            DrawVisionPanel(x, margin, width, action, videoFresh, controlFresh);
        }
    }
}
