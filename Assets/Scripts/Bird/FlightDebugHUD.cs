using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// HUD minimalista de telemetría en pantalla.
/// Muestra un par de líneas de texto compactas en la esquina superior izquierda sin cajas gigantes.
/// Se puede alternar con F1 o H.
///
/// Incluye un contador de FPS (requisito del proyecto: el vídeo debe mostrar la tasa de refresco).
/// El contador sigue visible aunque se oculte el resto del HUD (opción "Always Show FPS").
/// Los textos se recalculan solo unas pocas veces por segundo para no generar basura en cada OnGUI.
/// </summary>
public class FlightDebugHUD : MonoBehaviour
{
    [Header("Referencias (se buscan solas)")]
    [SerializeField] private BirdController bird;
    [SerializeField] private Camera flightCamera;

    [Header("Configuración")]
    [SerializeField] private bool showHUD = true;
    [Tooltip("Mostrar los FPS aunque el HUD de telemetría esté oculto (necesario para grabar la demo).")]
    [SerializeField] private bool alwaysShowFps = true;
    [Tooltip("Cada cuántos segundos se actualizan los textos y la media de FPS.")]
    [SerializeField] private float refreshInterval = 0.25f;

    private Rigidbody birdRb;
    private PlayerControls controls;
    private GUIStyle shadowStyle;
    private GUIStyle textStyle;

    // Medición de FPS (media sobre el intervalo de refresco, con tiempo no escalado)
    private int framesInInterval;
    private float timeInInterval;
    private float fps;
    private float worstFrameMs;
    private float worstFrameMsInInterval;

    // Textos cacheados
    private string fpsLine = "FPS: --";
    private string line1 = string.Empty;
    private string line2 = string.Empty;

    private void Awake()
    {
        if (bird == null) bird = FindAnyObjectByType<BirdController>();
        if (bird != null)
        {
            birdRb = bird.GetComponent<Rigidbody>();
            controls = bird.GetComponent<PlayerControls>();
        }
        if (flightCamera == null) flightCamera = Camera.main;
    }

    private void Update()
    {
        Keyboard kb = Keyboard.current;
        if (kb != null && (kb.f1Key.wasPressedThisFrame || kb.hKey.wasPressedThisFrame))
            showHUD = !showHUD;

        float dt = Time.unscaledDeltaTime;
        framesInInterval++;
        timeInInterval += dt;
        worstFrameMsInInterval = Mathf.Max(worstFrameMsInInterval, dt * 1000f);

        if (timeInInterval >= Mathf.Max(0.05f, refreshInterval))
        {
            fps = framesInInterval / timeInInterval;
            worstFrameMs = worstFrameMsInInterval;
            framesInInterval = 0;
            timeInInterval = 0f;
            worstFrameMsInInterval = 0f;
            RebuildTexts();
        }
    }

    private void RebuildTexts()
    {
        fpsLine = $"FPS: {fps:F0}  ({1000f / Mathf.Max(1f, fps):F1} ms, peor {worstFrameMs:F1} ms)";

        if (bird == null) { line1 = line2 = string.Empty; return; }
        if (flightCamera == null) flightCamera = Camera.main;
        if (birdRb == null) birdRb = bird.GetComponent<Rigidbody>();

        Vector3 vel = birdRb != null ? birdRb.linearVelocity : Vector3.zero;
        float globalSpeed = vel.magnitude;
        float horizontalSpeed = new Vector2(vel.x, vel.z).magnitude;
        float verticalSpeed = vel.y;
        float fov = flightCamera != null ? flightCamera.fieldOfView : 60f;

        string vertSign = verticalSpeed >= 0.05f ? "+" : "";
        string flightState = bird.IsBraking ? "Freno"
            : bird.CurrentInput.Dive > 0.3f ? "Picado"
            : bird.CurrentInput.Forward > 0.3f ? "Planeo"
            : bird.IsFlapping ? "Aleteo"
            : "Crucero";
        string assistStr = bird.GroundAssistTimer > 0f
            ? $" | G-Assist: {bird.GroundAssistTimer:F1}s (g={bird.GroundAssistGravity:0.#})"
            : "";

        bool isFirstPerson = BirdCameraFollow.Instance != null && BirdCameraFollow.Instance.IsFirstPersonMode;
        string cameraStr = isFirstPerson ? " | Cabina" : "";
        if (controls != null) cameraStr += $"  [{KeyNames.Of(controls.Bindings.KeyFor(PlayerAction.SwitchCamera))}: Cabina]";

        line1 = $"SPD: {globalSpeed:F1} m/s ({globalSpeed * 3.6f:F0} km/h)  |  HORIZ: {horizontalSpeed:F1} m/s  |  VERT: {vertSign}{verticalSpeed:F1} m/s";
        line2 = $"FOV: {fov:F1}°  |  MODO: {flightState}{assistStr}{cameraStr}";
    }

    private void InitStyles()
    {
        if (textStyle != null) return;

        textStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 12,
            fontStyle = FontStyle.Bold,
            normal = { textColor = new Color(0.9f, 0.96f, 1f, 0.95f) }
        };
        shadowStyle = new GUIStyle(textStyle)
        {
            normal = { textColor = new Color(0f, 0f, 0f, 0.8f) }
        };
    }

    private void OnGUI()
    {
        if (Event.current.type != EventType.Repaint) return; // solo dibujar, sin pasadas de layout
        if (!showHUD && !alwaysShowFps) return;
        if (bird != null && bird.Pilot != null) return; // en la presentación no se ve
        if (Time.timeScale == 0f) return; // ni con el juego parado: ahí está el menú o el final de la partida

        InitStyles();

        const float x = 16f;
        float y = 14f;
        DrawShadowedText(x, y, fpsLine);
        y += 18f;

        if (!showHUD || bird == null) return;

        DrawShadowedText(x, y, line1);
        DrawShadowedText(x, y + 18f, line2);
    }

    private void DrawShadowedText(float x, float y, string text)
    {
        // Sombra sutil para legibilidad sobre cualquier fondo
        GUI.Label(new Rect(x + 1, y + 1, 650, 22), text, shadowStyle);
        GUI.Label(new Rect(x, y, 650, 22), text, textStyle);
    }
}
