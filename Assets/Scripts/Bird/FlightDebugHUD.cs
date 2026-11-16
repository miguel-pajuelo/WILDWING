using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// HUD minimalista de telemetría en pantalla.
/// Muestra un par de líneas de texto compactas en la esquina superior izquierda sin cajas gigantes.
/// Se puede alternar con F1 o H.
/// </summary>
public class FlightDebugHUD : MonoBehaviour
{
    [Header("Referencias (se buscan solas)")]
    [SerializeField] private BirdController bird;
    [SerializeField] private Camera flightCamera;

    [Header("Configuración")]
    [SerializeField] private bool showHUD = true;

    private Rigidbody birdRb;
    private GUIStyle shadowStyle;
    private GUIStyle textStyle;

    private void Awake()
    {
        if (bird == null) bird = FindAnyObjectByType<BirdController>();
        if (bird != null) birdRb = bird.GetComponent<Rigidbody>();
        if (flightCamera == null) flightCamera = Camera.main;
    }

    private void Update()
    {
        Keyboard kb = Keyboard.current;
        if (kb != null)
        {
            if (kb.f1Key.wasPressedThisFrame || kb.hKey.wasPressedThisFrame)
            {
                showHUD = !showHUD;
            }
        }
    }

    private void InitStyles()
    {
        if (textStyle == null)
        {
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
    }

    private void OnGUI()
    {
        if (!showHUD || bird == null) return;

        InitStyles();

        if (flightCamera == null) flightCamera = Camera.main;
        if (birdRb == null) birdRb = bird.GetComponent<Rigidbody>();

        Vector3 vel = birdRb != null ? birdRb.linearVelocity : Vector3.zero;
        float globalSpeed = vel.magnitude;
        float horizontalSpeed = new Vector2(vel.x, vel.z).magnitude;
        float verticalSpeed = vel.y;
        float fov = flightCamera != null ? flightCamera.fieldOfView : 60f;

        string vertSign = verticalSpeed >= 0.05f ? "+" : "";
        string flightState = bird.IsBraking ? "Freno" : (bird.CurrentInput.Dive > 0.3f ? "Picado" : (bird.CurrentInput.Forward > 0.3f ? "Planeo" : (bird.IsFlapping ? "Aleteo" : "Crucero")));
        string assistStr = bird.GroundAssistTimer > 0f ? $" | G-Assist: {bird.GroundAssistTimer:F1}s (g=5)" : "";

        // Solo 2 líneas compactas en la esquina, limpias y legibles
        string line1 = $"SPD: {globalSpeed:F1} m/s ({globalSpeed * 3.6f:F0} km/h)  |  HORIZ: {horizontalSpeed:F1} m/s  |  VERT: {vertSign}{verticalSpeed:F1} m/s";
        string line2 = $"FOV: {fov:F1}°  |  MODO: {flightState}{assistStr}  [F1]";

        DrawShadowedText(16, 14, line1);
        DrawShadowedText(16, 32, line2);
    }

    private void DrawShadowedText(float x, float y, string text)
    {
        // Sombra sutil para legibilidad sobre cualquier fondo
        GUI.Label(new Rect(x + 1, y + 1, 650, 22), text, shadowStyle);
        GUI.Label(new Rect(x, y, 650, 22), text, textStyle);
    }
}
