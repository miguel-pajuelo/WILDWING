using UnityEngine;

/// <summary>
/// HUD de telemetría y depuración en pantalla.
/// Muestra las velocidades (global, horizontal, vertical) y el FOV en tiempo real.
/// Se puede activar/desactivar en cualquier momento pulsando F1 o H.
/// </summary>
public class FlightDebugHUD : MonoBehaviour
{
    [Header("Referencias (se buscan solas si están vacías)")]
    [SerializeField] private BirdController bird;
    [SerializeField] private Camera flightCamera;

    [Header("Configuración")]
    [Tooltip("Mostrar HUD en pantalla.")]
    [SerializeField] private bool showHUD = true;
    [Tooltip("Tecla para alternar visibilidad.")]
    [SerializeField] private KeyCode toggleKey = KeyCode.F1;

    private Rigidbody birdRb;
    private GUIStyle headerStyle;
    private GUIStyle labelStyle;
    private GUIStyle valueStyle;
    private Texture2D boxBackgroundTex;

    private void Awake()
    {
        if (bird == null) bird = FindAnyObjectByType<BirdController>();
        if (bird != null) birdRb = bird.GetComponent<Rigidbody>();
        if (flightCamera == null) flightCamera = Camera.main;
    }

    private void Update()
    {
        if (Input.GetKeyDown(toggleKey) || Input.GetKeyDown(KeyCode.H))
        {
            showHUD = !showHUD;
        }
    }

    private void InitStylesIfNeeded()
    {
        if (boxBackgroundTex == null)
        {
            boxBackgroundTex = new Texture2D(1, 1);
            boxBackgroundTex.SetPixel(0, 0, new Color(0.05f, 0.08f, 0.12f, 0.82f));
            boxBackgroundTex.Apply();
        }

        if (headerStyle == null)
        {
            headerStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 13,
                fontStyle = FontStyle.Bold,
                normal = { textColor = new Color(0.3f, 0.9f, 1f) }
            };
        }

        if (labelStyle == null)
        {
            labelStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 12,
                fontStyle = FontStyle.Normal,
                normal = { textColor = new Color(0.85f, 0.9f, 0.95f) }
            };
        }

        if (valueStyle == null)
        {
            valueStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 12,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleRight,
                normal = { textColor = Color.white }
            };
        }
    }

    private void OnGUI()
    {
        if (!showHUD || bird == null) return;

        InitStylesIfNeeded();

        if (flightCamera == null) flightCamera = Camera.main;
        if (birdRb == null) birdRb = bird.GetComponent<Rigidbody>();

        Vector3 vel = birdRb != null ? birdRb.linearVelocity : Vector3.zero;
        float globalSpeed = vel.magnitude;
        float horizontalSpeed = new Vector2(vel.x, vel.z).magnitude;
        float verticalSpeed = vel.y;
        float fov = flightCamera != null ? flightCamera.fieldOfView : 60f;

        // Estado del pájaro
        string flightState = "Crucero";
        Color stateColor = Color.white;
        if (bird.IsBraking)
        {
            flightState = "FRENADO AERODINÁMICO (S)";
            stateColor = new Color(1f, 0.35f, 0.35f);
        }
        else if (bird.CurrentInput.Dive > 0.3f)
        {
            flightState = "PICADO (Shift)";
            stateColor = new Color(1f, 0.8f, 0.2f);
        }
        else if (bird.CurrentInput.Forward > 0.3f)
        {
            flightState = "PLANEO (W)";
            stateColor = new Color(0.4f, 0.9f, 1f);
        }
        else if (bird.IsFlapping)
        {
            flightState = "ALETEO ACTIVO (Espacio)";
            stateColor = new Color(0.4f, 1f, 0.5f);
        }

        // Dibujar panel
        Rect panelRect = new Rect(20, 20, 310, 185);
        GUI.DrawTexture(panelRect, boxBackgroundTex);

        GUILayout.BeginArea(panelRect);
        GUILayout.Space(8);

        GUILayout.BeginHorizontal();
        GUILayout.Space(12);
        GUILayout.Label("TELEMETRÍA DE VUELO [F1]", headerStyle);
        GUILayout.EndHorizontal();

        GUILayout.Space(6);

        DrawMetricRow("Velocidad Global:", $"{globalSpeed:F1} m/s ({globalSpeed * 3.6f:F0} km/h)", new Color(0.3f, 0.95f, 1f));
        DrawMetricRow("Velocidad Horizontal:", $"{horizontalSpeed:F1} m/s", new Color(1f, 0.95f, 0.3f));

        string vertArrow = verticalSpeed >= 0.05f ? "▲" : (verticalSpeed <= -0.05f ? "▼" : "•");
        Color vertColor = verticalSpeed >= 0.05f ? new Color(0.4f, 1f, 0.5f) : (verticalSpeed <= -0.05f ? new Color(1f, 0.45f, 0.35f) : Color.gray);
        DrawMetricRow("Velocidad Vertical:", $"{vertArrow} {verticalSpeed:F1} m/s", vertColor);

        DrawMetricRow("Campo de Visión (FOV):", $"{fov:F1}°", new Color(1f, 0.7f, 0.2f));

        GUILayout.Space(4);
        DrawMetricRow("Modo Actual:", flightState, stateColor);

        GUILayout.EndArea();
    }

    private void DrawMetricRow(string label, string value, Color valueColor)
    {
        GUILayout.BeginHorizontal();
        GUILayout.Space(12);
        GUILayout.Label(label, labelStyle, GUILayout.Width(150));
        valueStyle.normal.textColor = valueColor;
        GUILayout.Label(value, valueStyle, GUILayout.Width(130));
        GUILayout.Space(12);
        GUILayout.EndHorizontal();
        GUILayout.Space(1);
    }

    private void OnDestroy()
    {
        if (boxBackgroundTex != null) Destroy(boxBackgroundTex);
    }
}
