using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Pantalla de espera: el juego queda en pausa (Time.timeScale = 0, el pájaro quieto) hasta que la cámara
/// detecta al jugador de forma estable. Luego se reanuda y ya no vuelve a pausar.
///
/// Salidas de emergencia: si la cámara falla (VisionProcessLauncher en Failed) se reanuda con el teclado, y con
/// Enter se puede empezar con el teclado (VisionLaunchConfig.allowKeyboardSkip).
/// La crea VisionProcessLauncher cuando VisionLaunchConfig.waitForPlayer está activo.
/// </summary>
public class VisionStartGate : MonoBehaviour
{
    /// <summary>True mientras el juego espera a que la cámara vea al jugador.</summary>
    public static bool IsWaiting { get; private set; }

    [Tooltip("Segundos seguidos detectando al jugador antes de empezar (evita arranques por un falso positivo).")]
    public float requiredDetectionTime = 0.4f;
    [Tooltip("Permitir empezar con el teclado pulsando Enter.")]
    public bool allowKeyboardSkip = true;

    private UdpBirdInputSource source;
    private float previousTimeScale = 1f;
    private float detectedFor;
    private bool waiting;
    private GUIStyle titleStyle, textStyle;

    private void Awake()
    {
        // En Awake (no en Start) para que la física no llegue a dar ni un paso antes de la pausa.
        previousTimeScale = Time.timeScale > 0f ? Time.timeScale : 1f;
        Time.timeScale = 0f;
        waiting = IsWaiting = true;
        Debug.Log("[Visión] Juego en pausa hasta que la cámara detecte al jugador.");
    }

    private void Update()
    {
        if (!waiting) return;
        if (source == null) source = FindAnyObjectByType<UdpBirdInputSource>();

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

    private void Release(string reason)
    {
        if (!waiting) return;
        waiting = IsWaiting = false;
        Time.timeScale = previousTimeScale;
        Debug.Log($"[Visión] Empieza el juego ({reason}).");
    }

    private void OnDestroy()
    {
        if (waiting)
        {
            Time.timeScale = previousTimeScale;
            waiting = IsWaiting = false;
        }
    }

    private void OnGUI()
    {
        if (!waiting || Event.current.type != EventType.Repaint) return;

        if (titleStyle == null)
        {
            titleStyle = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, wordWrap = true };
            titleStyle.normal.textColor = Color.white;
            textStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, wordWrap = true };
            textStyle.normal.textColor = new Color(1f, 1f, 1f, 0.85f);
        }

        float width = Mathf.Min(Screen.width * 0.5f, 720f);
        float height = width * 0.32f;
        titleStyle.fontSize = Mathf.RoundToInt(width * 0.055f);
        textStyle.fontSize = Mathf.Max(12, Mathf.RoundToInt(width * 0.028f));
        Rect panel = new Rect((Screen.width - width) * 0.5f, (Screen.height - height) * 0.5f, width, height);

        Color previous = GUI.color;
        GUI.color = new Color(0f, 0f, 0f, 0.7f);
        GUI.DrawTexture(panel, Texture2D.whiteTexture);
        GUI.color = previous;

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
}
