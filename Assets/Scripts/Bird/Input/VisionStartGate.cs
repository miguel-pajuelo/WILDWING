using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Pantalla de inicio. El juego queda en pausa (Time.timeScale = 0, el pájaro quieto) en dos fases:
///
///   1. SEGURIDAD (si VisionLaunchConfig.skipSecurity está desactivado): panel a pantalla completa con la cámara
///      y el teclado virtual con un puntero de color (visión clásica, run_control.py). No hay forma de saltarla: ni Enter, ni si la
///      cámara falla. Solo se pasa cuando Python manda sec = GRANTED. Si la clave es incorrecta, Python la borra y
///      se vuelve al estado inicial (0 dígitos). Si durante la partida Python vuelve a pedir la clave (tecla L),
///      el juego se pausa otra vez.
///   2. ESPERA AL JUGADOR (si VisionLaunchConfig.waitForPlayer): hasta que la cámara ve al jugador de forma
///      estable. Aquí sí se puede empezar con el teclado (Enter) o seguir si la cámara falla.
///
/// La crea VisionProcessLauncher.
/// </summary>
public class VisionStartGate : MonoBehaviour
{
    /// <summary>True mientras el juego está en pausa esperando (seguridad o jugador).</summary>
    public static bool IsWaiting { get; private set; }

    /// <summary>True mientras se muestra el panel de seguridad (VisionHud oculta su recuadro).</summary>
    public static bool IsSecurityScreenVisible { get; private set; }

    [Tooltip("Exigir la clave gestual antes de jugar (no se puede saltar).")]
    public bool requireSecurity = true;
    [Tooltip("Tras la clave, esperar a que la cámara vea al jugador.")]
    public bool waitForPlayer = true;
    [Tooltip("Segundos seguidos detectando al jugador antes de empezar (evita arranques por un falso positivo).")]
    public float requiredDetectionTime = 0.4f;
    [Tooltip("Permitir empezar con el teclado pulsando Enter (solo en la fase de espera al jugador).")]
    public bool allowKeyboardSkip = true;

    private static readonly Color Amber = new Color(0.95f, 0.75f, 0.2f);
    private static readonly Color Red = new Color(0.95f, 0.3f, 0.3f);
    private static readonly Color Green = new Color(0.3f, 0.85f, 0.4f);
    private static readonly Color Blue = new Color(0.35f, 0.6f, 0.95f);

    private UdpBirdInputSource source;
    private VisionHud hud;
    private float previousTimeScale = 1f;
    private float detectedFor;
    private bool waiting;
    private bool securityPassed;
    private string lastSecurityState = "";
    private int failedAttempts;
    private GUIStyle titleStyle, textStyle, statusStyle;
    private int stylesForWidth = -1;

    private void Awake()
    {
        // En Awake (no en Start) para que la física no llegue a dar ni un paso antes de la pausa.
        Pause();
    }

    private void Start()
    {
        Debug.Log(requireSecurity
            ? "[Seguridad] Juego bloqueado hasta introducir la clave gestual."
            : "[Visión] Juego en pausa hasta que la cámara detecte al jugador.");
    }

    /// <summary>Aplica VisionLaunchConfig (Awake ya ha corrido dentro de AddComponent).</summary>
    public void Configure(bool security, bool waitPlayer, float detectionTime, bool keyboardSkip)
    {
        requireSecurity = security;
        waitForPlayer = waitPlayer;
        requiredDetectionTime = detectionTime;
        allowKeyboardSkip = keyboardSkip;
        if (waiting)
        {
            securityPassed = !requireSecurity;
            IsSecurityScreenVisible = requireSecurity;
        }
    }

    private void Pause()
    {
        previousTimeScale = Time.timeScale > 0f ? Time.timeScale : 1f;
        Time.timeScale = 0f;
        waiting = IsWaiting = true;
        securityPassed = !requireSecurity;
        detectedFor = 0f;
        IsSecurityScreenVisible = requireSecurity;
    }

    private void Update()
    {
        if (source == null) source = FindAnyObjectByType<UdpBirdInputSource>();
        if (hud == null) hud = FindAnyObjectByType<VisionHud>();
        UdpBirdInputSource.SecurityInfo security = source != null ? source.Security : default;
        TrackSecurityState(security);

        if (!waiting)
        {
            // Python ha vuelto al sistema de seguridad durante la partida (tecla L): se bloquea otra vez.
            if (requireSecurity && security.IsPresent && !security.IsGranted)
            {
                Pause();
                Debug.Log("[Seguridad] Bloqueado: introduce la clave para volver a volar.");
            }
            return;
        }

        if (!securityPassed)
        {
            ForwardSecurityKeys();
            // Única salida de la fase de seguridad: clave correcta.
            if (!security.IsGranted) return;
            securityPassed = true;
            IsSecurityScreenVisible = false;
            Debug.Log("[Seguridad] Clave correcta: acceso concedido.");
            if (!waitForPlayer)
            {
                Release("clave correcta");
                return;
            }
        }

        if (!waitForPlayer)
        {
            Release("sin espera al jugador");
            return;
        }

        bool detected = source != null && source.IsReceiving && source.IsTracking;
        detectedFor = detected ? detectedFor + Time.unscaledDeltaTime : 0f;
        if (detectedFor >= requiredDetectionTime)
        {
            Release("jugador detectado por la cámara");
            return;
        }

        VisionProcessLauncher launcher = VisionProcessLauncher.Instance;
        if (launcher == null || launcher.State == VisionProcessLauncher.LaunchState.Failed
                             || launcher.State == VisionProcessLauncher.LaunchState.Stopped)
        {
            Release("la cámara no está disponible, se juega con el teclado");
            return;
        }

        Keyboard kb = Keyboard.current;
        if (allowKeyboardSkip && kb != null && (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame))
        {
            if (source != null)
            {
                source.SetKeyboardOnlyMode(true);
            }
            Release("Enter: se juega con el teclado (pulsa 'K' para alternar a gestos)");
        }
    }

    private void TrackSecurityState(UdpBirdInputSource.SecurityInfo security)
    {
        string state = security.State ?? "";
        if (state == lastSecurityState) return;
        if (state == "DENIED")
        {
            failedAttempts++;
            Debug.Log($"[Seguridad] Clave incorrecta (intento {failedAttempts}): se vuelve al estado inicial.");
        }
        if (!string.IsNullOrEmpty(state)) lastSecurityState = state;
    }

    private void Release(string reason)
    {
        if (!waiting) return;
        waiting = IsWaiting = false;
        IsSecurityScreenVisible = false;
        Time.timeScale = previousTimeScale;
        Debug.Log($"[Visión] Empieza el juego ({reason}).");
    }

    private void OnDestroy()
    {
        if (waiting) Time.timeScale = previousTimeScale;
        waiting = IsWaiting = false;
        IsSecurityScreenVisible = false;
    }

    // ------------------------------------------------------------------ Dibujo

    /// <summary>
    /// Python no tiene ventana propia cuando lo lanza Unity: las teclas del panel se le reenvían.
    /// R = borrar la clave, B = volver a calibrar el color del puntero.
    /// </summary>
    private static void ForwardSecurityKeys()
    {
        Keyboard kb = Keyboard.current;
        VisionProcessLauncher launcher = VisionProcessLauncher.Instance;
        if (kb == null || launcher == null) return;
        if (kb.rKey.wasPressedThisFrame && launcher.SendCommand("R"))
            Debug.Log("[Seguridad] Clave borrada (tecla R).");
        if (kb.bKey.wasPressedThisFrame && launcher.SendCommand("B"))
            Debug.Log("[Seguridad] Recalibrando el color (tecla B).");
    }

    private void OnGUI()
    {
        GUI.depth = -100;   // por encima de los demás HUD (aros, depuración...)
        if (!waiting || Event.current.type != EventType.Repaint) return;

        if (!securityPassed)
        {
            bool isVR = BirdCameraFollow.Instance != null && BirdCameraFollow.Instance.IsSideBySideVR;
            if (isVR)
            {
                float half = Screen.width * 0.5f;
                DrawSecurityScreen(new Rect(0f, 0f, half, Screen.height));
                DrawSecurityScreen(new Rect(half, 0f, half, Screen.height));
            }
            else
            {
                DrawSecurityScreen(new Rect(0f, 0f, Screen.width, Screen.height));
            }
            return;
        }

        DrawPlayerWaitPanel();
    }

    private void EnsureStyles(float width)
    {
        int size = Mathf.RoundToInt(width);
        if (titleStyle != null && size == stylesForWidth) return;
        stylesForWidth = size;

        titleStyle = new GUIStyle(GUI.skin.label)
        {
            fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, wordWrap = true,
            fontSize = Mathf.Max(14, Mathf.RoundToInt(width * 0.05f))
        };
        titleStyle.normal.textColor = Color.white;
        textStyle = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter, wordWrap = true,
            fontSize = Mathf.Max(11, Mathf.RoundToInt(width * 0.024f))
        };
        textStyle.normal.textColor = new Color(1f, 1f, 1f, 0.85f);
        statusStyle = new GUIStyle(titleStyle) { fontSize = Mathf.Max(12, Mathf.RoundToInt(width * 0.034f)) };
    }

    private void DrawSecurityScreen(Rect area)
    {
        UdpBirdInputSource.SecurityInfo security = source != null ? source.Security : default;
        VisionProcessLauncher launcher = VisionProcessLauncher.Instance;

        FillRect(area, new Color(0.02f, 0.03f, 0.05f, 0.92f));

        float width = Mathf.Min(area.width * 0.86f, 960f);
        float x = area.x + (area.width - width) * 0.5f;
        float y = area.y + area.height * 0.04f;
        EnsureStyles(width);

        GUI.Label(new Rect(x, y, width, width * 0.08f), "CONTROL DE SEGURIDAD", titleStyle);
        y += width * 0.08f;
        GUI.Label(new Rect(x, y, width, width * 0.07f),
                  "Coge un objeto de color (tapón de boli, pósit...) y ponlo en el recuadro para que la cámara aprenda su color. " +
                  "Después deja el puntero sobre cada número hasta que se llene el círculo. " +
                  "Si te equivocas, la clave se borra y vuelves a empezar.", textStyle);
        y += width * 0.08f;

        // Cámara con el teclado y el puntero dibujados por Python
        float aspect = hud != null && hud.VideoAspect > 0.1f ? hud.VideoAspect : 16f / 9f;
        float videoHeight = Mathf.Min(width / aspect, area.height * 0.5f);
        float videoWidth = videoHeight * aspect;
        Rect videoRect = new Rect(x + (width - videoWidth) * 0.5f, y, videoWidth, videoHeight);
        FillRect(videoRect, Color.black);
        Color accent = StatusColor(security);
        if (hud != null && hud.HasFreshVideo) GUI.DrawTexture(videoRect, hud.VideoTexture, ScaleMode.ScaleToFit, false);
        else GUI.Label(videoRect, CameraPlaceholder(launcher), textStyle);
        Outline(videoRect, accent, 3f);
        y = videoRect.yMax + width * 0.025f;

        // Casillas de la clave (no se muestran los dígitos, solo cuántos van)
        int length = security.Length > 0 ? security.Length : 4;
        float slot = Mathf.Min(width * 0.075f, 64f);
        float gap = slot * 0.35f;
        float slotsX = x + (width - (length * slot + (length - 1) * gap)) * 0.5f;
        for (int i = 0; i < length; i++)
        {
            Rect r = new Rect(slotsX + i * (slot + gap), y, slot, slot);
            FillRect(r, new Color(1f, 1f, 1f, 0.08f));
            if (i < security.Entered)
            {
                FillRect(new Rect(r.x + slot * 0.18f, r.y + slot * 0.18f, slot * 0.64f, slot * 0.64f), accent);
            }
            else if (i == security.Entered && security.State == "HOLDING")
            {
                float h = slot * security.Hold;
                FillRect(new Rect(r.x, r.yMax - h, r.width, h), new Color(Amber.r, Amber.g, Amber.b, 0.6f));
            }
            Outline(r, i == security.Entered && security.State != "DENIED" ? Color.white : new Color(1f, 1f, 1f, 0.35f), 2f);
        }
        y += slot + width * 0.02f;

        Color previous = statusStyle.normal.textColor;
        statusStyle.normal.textColor = accent;
        GUI.Label(new Rect(x, y, width, width * 0.06f), StatusText(security, launcher), statusStyle);
        statusStyle.normal.textColor = previous;
        y += width * 0.06f;

        string footer = "No se puede jugar sin superar el control de seguridad.";
        if (failedAttempts > 0) footer = $"Intentos fallidos: {failedAttempts}.  " + footer;
        GUI.Label(new Rect(x, y, width, width * 0.05f), footer, textStyle);
        y += width * 0.05f;

        GUI.Label(new Rect(x, y, width, width * 0.05f),
                  "[R] borrar la clave     [B] volver a calibrar el color", textStyle);
    }

    private static Color StatusColor(UdpBirdInputSource.SecurityInfo security)
    {
        switch (security.State)
        {
            case "CALIB": return Amber;
            case "HOLDING": return Amber;
            case "DENIED": return Red;
            case "GRANTED": return Green;
            case "LOCKED": return Blue;
            default: return new Color(0.5f, 0.5f, 0.55f);
        }
    }

    private static string StatusText(UdpBirdInputSource.SecurityInfo security, VisionProcessLauncher launcher)
    {
        switch (security.State)
        {
            case "LOCKED": return $"Introduce el dígito {Mathf.Min(security.Entered + 1, security.Length)} de {security.Length}";
            case "CALIB": return $"Calibrando el color del puntero... {Mathf.RoundToInt(security.Hold * 100f)} %";
            case "HOLDING": return $"Mantén el puntero quieto sobre la tecla... {Mathf.RoundToInt(security.Hold * 100f)} %";
            case "DENIED": return "CLAVE INCORRECTA · vuelves al inicio";
            case "GRANTED": return "ACCESO CONCEDIDO";
        }
        if (launcher == null || launcher.State == VisionProcessLauncher.LaunchState.Stopped)
            return "El programa de visión se ha cerrado · vuelve a darle a Play";
        if (launcher.State == VisionProcessLauncher.LaunchState.Failed)
            return "ERROR DE CÁMARA · revisa la Console y vuelve a darle a Play";
        return "Iniciando la cámara...";
    }

    private static string CameraPlaceholder(VisionProcessLauncher launcher)
    {
        if (launcher != null && launcher.State == VisionProcessLauncher.LaunchState.Failed)
        {
            string error = launcher.LastError ?? "";
            return error.Length > 140 ? error.Substring(0, 137) + "..." : error;
        }
        return "Esperando imagen de la cámara...";
    }

    private void DrawPlayerWaitPanel()
    {
        float width = Mathf.Min(Screen.width * 0.5f, 720f);
        float height = width * 0.32f;
        EnsureStyles(width);
        Rect panel = new Rect((Screen.width - width) * 0.5f, (Screen.height - height) * 0.5f, width, height);
        FillRect(panel, new Color(0f, 0f, 0f, 0.7f));

        bool starting = VisionProcessLauncher.Instance != null
                        && VisionProcessLauncher.Instance.State == VisionProcessLauncher.LaunchState.Starting
                        && (source == null || !source.IsReceiving);
        string status = starting ? "Iniciando la cámara..."
                      : detectedFor > 0f ? "¡Te veo! Quieto un momento..."
                      : "Buscando al jugador...";

        GUI.Label(new Rect(panel.x + 16, panel.y + panel.height * 0.08f, panel.width - 32, panel.height * 0.36f),
                  "COLÓCATE DELANTE DE LA CÁMARA", titleStyle);
        GUI.Label(new Rect(panel.x + 16, panel.y + panel.height * 0.44f, panel.width - 32, panel.height * 0.26f),
                  "Que se te vean los hombros y los dos brazos. " + status, textStyle);
        if (allowKeyboardSkip)
            GUI.Label(new Rect(panel.x + 16, panel.y + panel.height * 0.72f, panel.width - 32, panel.height * 0.2f),
                      "[Enter] jugar con el teclado", textStyle);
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
}
