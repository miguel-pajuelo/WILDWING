using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Indicador de dirección de vuelo.
/// Un cono 3D blanco y algo traslúcido flota junto al pájaro (un poco por delante y por encima) y apunta hacia
/// donde vuela de verdad (vector de velocidad). Sirve para saber hacia dónde va el pájaro aunque la cámara
/// mire a otro lado (ratón / VR).
///
/// Detalles de implementación:
///  - Funciona como un puntero, no como un látigo: el RUMBO (izq/dcha) sale de la rotación interpolada del
///    pájaro y se actualiza a la vez que él, sin retraso. Solo el ángulo de SUBIDA/BAJADA se suaviza, con un
///    filtro adaptativo One Euro: filtra mucho los tirones pequeños de los aletazos y casi nada en maniobras rápidas.
///  - La posición se calcula exacta cada frame (pájaro + dirección · distancia + altura), sin quedarse atrás.
///  - El indicador es un cono 3D pequeño y cerrado (con base), con el sombreado horneado en una rampa de gris
///    para que se vea con volumen usando un shader Unlit.
/// </summary>
[DefaultExecutionOrder(-50)] // antes que BirdCameraFollow, que usa su dirección en modo guía
public class FlightPathMarker : MonoBehaviour
{
    [Header("Objetivo")]
    [Tooltip("Controlador del pájaro. Si no se asigna, se busca automáticamente.")]
    [SerializeField] private BirdController bird;
    [Tooltip("Cámara para el tamaño constante en pantalla. Si no se asigna, se usa Camera.main.")]
    [SerializeField] private Camera viewCamera;

    [Header("Colocación")]
    [Tooltip("Distancia (m) por delante del pájaro, en la dirección de vuelo, a la que flota la flecha.")]
    [SerializeField] private float distanceAhead = 2.2f;
    [Tooltip("Altura (m) por encima del pájaro, para que no tape el modelo.")]
    [SerializeField] private float heightAbove = 0.45f;
    [Tooltip("Por debajo de esta velocidad (m/s) se usa el morro del pájaro en vez del vector de velocidad.")]
    [SerializeField] private float minSpeedForVelocity = 1.5f;

    [Header("Suavizado (filtro adaptativo One Euro)")]
    [Tooltip("Suavizado del rumbo izquierda/derecha (s). 0 = sin retraso: la flecha gira a la vez que el pájaro.")]
    [SerializeField] private float headingSmoothTime = 0f;
    [Tooltip("Frecuencia de corte mínima (Hz) del ángulo de subida/bajada cuando cambia poco. " +
             "Más bajo = más suave en vuelo estable (absorbe los tirones de los aletazos).")]
    [SerializeField] private float pitchMinCutoff = 1.5f;
    [Tooltip("Cuánto se reduce el suavizado cuando el ángulo cambia rápido. Más alto = menos retraso en maniobras bruscas.")]
    [SerializeField] private float pitchBeta = 0.04f;
    [Tooltip("Frecuencia de corte (Hz) de la estimación de velocidad de cambio del filtro.")]
    [SerializeField] private float pitchDerivativeCutoff = 1f;

    [Header("Aspecto")]
    [Tooltip("Color del cono (alfa = transparencia).")]
    [SerializeField] private Color arrowColor = new Color(1f, 1f, 1f, 0.9f);
    [Tooltip("Longitud total de la flecha (m), del final del cuerpo a la punta.")]
    [SerializeField] private float arrowLength = 0.45f;
    [Tooltip("Parte de la longitud que ocupa la punta (cono). El resto es el cuerpo cilíndrico.")]
    [Range(0.2f, 0.8f)] [SerializeField] private float headLengthRatio = 0.45f;
    [Tooltip("Radio de la base de la punta respecto a la longitud total.")]
    [Range(0.05f, 0.4f)] [SerializeField] private float headRadiusRatio = 0.2f;
    [Tooltip("Radio del cuerpo cilíndrico respecto a la longitud total.")]
    [Range(0.02f, 0.3f)] [SerializeField] private float shaftRadiusRatio = 0.08f;
    [Tooltip("Lo oscura que es la cara en sombra (0 = negra, 1 = sin sombreado).")]
    [Range(0f, 1f)] [SerializeField] private float shadowBrightness = 0.55f;
    [Tooltip("Mantener el mismo tamaño en pantalla aunque cambie el zoom o el FOV de la cámara.")]
    [SerializeField] private bool constantScreenSize = false;
    [Tooltip("Tamaño en pantalla (fracción de la altura de la pantalla) si el tamaño es constante.")]
    [Range(0.01f, 0.3f)] [SerializeField] private float screenSize = 0.08f;
    [Tooltip("Pulso suave de tamaño para que llame un poco la atención.")]
    [SerializeField] private bool enablePulsing = true;

    private Rigidbody birdRb;
    private Transform visualContainer;
    private Material arrowMaterial;
    private Texture2D shadingTexture;
    private Mesh arrowMesh;
    private Vector3 smoothedDirection;

    // Estado del filtro
    private bool filterInitialized;
    private float filteredYaw;
    private float filteredPitch;
    private float pitchRate;

    /// <summary>Dirección de vuelo filtrada (normalizada). La usa la cámara en modo guía.</summary>
    public Vector3 FlightDirection => smoothedDirection;

    private void Awake()
    {
        if (bird == null) bird = FindAnyObjectByType<BirdController>();
        if (bird != null) birdRb = bird.GetComponent<Rigidbody>();

        CreateVisualsIfNeeded();
    }

    // ------------------------------------------------------------------ visual

    private void CreateVisualsIfNeeded()
    {
        if (transform.childCount > 0)
        {
            visualContainer = transform.GetChild(0);
            return;
        }

        GameObject container = new GameObject("DirectionArrow");
        container.transform.SetParent(transform, false);
        visualContainer = container.transform;

        // Sombreado "horneado": una rampa de gris a blanco que el cono muestrea según hacia dónde mira cada cara.
        // Da aspecto 3D con el shader Unlit (siempre incluido en builds), sin depender de la iluminación de la escena.
        shadingTexture = BuildShadingRamp(shadowBrightness, "ArrowShadingRamp");
        arrowMaterial = UrpMaterialUtil.CreateTransparentUnlit(arrowColor, shadingTexture);
        if (arrowMaterial == null) return;

        arrowMesh = BuildArrowMesh(headLengthRatio, headRadiusRatio, Mathf.Min(shaftRadiusRatio, headRadiusRatio * 0.9f));
        CreatePart("Arrow3D", arrowMesh, arrowMaterial, Vector3.one, Vector3.zero);
    }

    internal static Texture2D BuildShadingRamp(float dark, string textureName)
    {
        const int width = 64;
        Texture2D tex = new Texture2D(width, 1, TextureFormat.RGBA32, false)
        {
            name = textureName,
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear
        };
        Color32[] px = new Color32[width];
        for (int i = 0; i < width; i++)
        {
            byte g = (byte)Mathf.RoundToInt(Mathf.Lerp(dark, 1f, i / (width - 1f)) * 255f);
            px[i] = new Color32(g, g, g, 255);
        }
        tex.SetPixels32(px);
        tex.Apply(false, true);
        return tex;
    }

    private void CreatePart(string partName, Mesh mesh, Material mat, Vector3 scale, Vector3 localPos)
    {
        GameObject part = new GameObject(partName);
        part.transform.SetParent(visualContainer, false);
        part.transform.localScale = scale;
        part.transform.localPosition = localPos;
        part.AddComponent<MeshFilter>().sharedMesh = mesh;

        MeshRenderer r = part.AddComponent<MeshRenderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
        r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
    }

    /// <summary>
    /// Flecha 3D clásica de longitud 1 a lo largo de +Z: cuerpo cilíndrico detrás (desde z = -0.5) y punta cónica
    /// delante (hasta z = +0.5), todo cerrado: tapa trasera del cilindro y anillo en la base del cono.
    /// La coordenada U de cada vértice guarda cuánta luz recibe esa cara (luz fija desde arriba y algo de lado),
    /// y se lee en la rampa de sombreado: así tiene volumen con un shader Unlit.
    /// </summary>
    private static Mesh BuildArrowMesh(float headLength, float headRadius, float shaftRadius)
    {
        const int segments = 24;
        const float tail = -0.5f, tip = 0.5f;
        float headBase = tip - headLength;
        Vector3 light = new Vector3(-0.35f, 0.85f, 0.4f).normalized; // en el espacio local de la flecha (y = arriba)
        float backShade = Shade(Vector3.back, light) * 0.85f;

        var v = new List<Vector3>();
        var uv = new List<Vector2>();
        var t = new List<int>();

        void AddTri(Vector3 a, Vector3 b, Vector3 c, float sa, float sb, float sc)
        {
            int s = v.Count;
            v.Add(a); v.Add(b); v.Add(c);
            uv.Add(new Vector2(sa, 0.5f)); uv.Add(new Vector2(sb, 0.5f)); uv.Add(new Vector2(sc, 0.5f));
            t.Add(s); t.Add(s + 1); t.Add(s + 2);
        }

        Vector3 Ring(float angle, float radius, float z) => new Vector3(Mathf.Cos(angle) * radius, Mathf.Sin(angle) * radius, z);

        float slope = headRadius / headLength; // inclinación de la normal del cono hacia la punta
        for (int i = 0; i < segments; i++)
        {
            float a0 = i * Mathf.PI * 2f / segments, a1 = (i + 1) * Mathf.PI * 2f / segments, am = (a0 + a1) * 0.5f;

            // Punta: lateral del cono (normales suaves -> sombreado continuo)
            AddTri(Ring(a0, headRadius, headBase), Ring(a1, headRadius, headBase), new Vector3(0f, 0f, tip),
                   Shade(ConeNormal(a0, slope), light), Shade(ConeNormal(a1, slope), light), Shade(ConeNormal(am, slope), light));

            // Anillo trasero de la punta (entre el borde del cono y el cuerpo), mirando hacia atrás
            AddTri(Ring(a0, shaftRadius, headBase), Ring(a1, headRadius, headBase), Ring(a0, headRadius, headBase),
                   backShade, backShade, backShade);
            AddTri(Ring(a0, shaftRadius, headBase), Ring(a1, shaftRadius, headBase), Ring(a1, headRadius, headBase),
                   backShade, backShade, backShade);

            // Cuerpo cilíndrico
            float s0 = Shade(ConeNormal(a0, 0f), light), s1 = Shade(ConeNormal(a1, 0f), light);
            AddTri(Ring(a0, shaftRadius, tail), Ring(a1, shaftRadius, tail), Ring(a1, shaftRadius, headBase), s0, s1, s1);
            AddTri(Ring(a0, shaftRadius, tail), Ring(a1, shaftRadius, headBase), Ring(a0, shaftRadius, headBase), s0, s1, s0);

            // Tapa trasera del cuerpo
            AddTri(new Vector3(0f, 0f, tail), Ring(a1, shaftRadius, tail), Ring(a0, shaftRadius, tail),
                   backShade, backShade, backShade);
        }

        Mesh mesh = new Mesh { name = "DirectionArrow3D" };
        mesh.SetVertices(v);
        mesh.SetUVs(0, uv);
        mesh.SetTriangles(t, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    private static Vector3 ConeNormal(float angle, float slope) =>
        new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), slope).normalized;

    /// <summary>0 = cara en sombra, 1 = cara de cara a la luz (con algo de luz ambiente).</summary>
    private static float Shade(Vector3 normal, Vector3 light) =>
        Mathf.Clamp01(0.15f + 0.85f * Mathf.Max(0f, Vector3.Dot(normal, light)));

    // ------------------------------------------------------------------ dirección

    private Vector3 RawDirection()
    {
        Vector3 v = birdRb != null ? birdRb.linearVelocity : Vector3.zero;
        return v.sqrMagnitude > minSpeedForVelocity * minSpeedForVelocity ? v.normalized : bird.transform.forward;
    }

    /// <summary>
    /// Rumbo (izq/dcha, grados) a partir de la rotación INTERPOLADA del pájaro: se actualiza cada frame
    /// a la vez que el modelo, sin los saltos de 50 Hz del vector de velocidad.
    /// (BirdController hace que la velocidad horizontal siga exactamente el rumbo del cuerpo.)
    /// </summary>
    private float RawYaw()
    {
        Vector3 fwd = bird.transform.forward;
        Vector3 flat = new Vector3(fwd.x, 0f, fwd.z);
        if (flat.sqrMagnitude < 1e-4f) flat = Vector3.ProjectOnPlane(RawDirection(), Vector3.up);
        if (flat.sqrMagnitude < 1e-4f) return filteredYaw;
        return Mathf.Atan2(flat.x, flat.z) * Mathf.Rad2Deg;
    }

    /// <summary>Ángulo real de la trayectoria (grados, positivo = subiendo) a partir de la velocidad.</summary>
    private float RawPitch()
    {
        Vector3 dir = RawDirection();
        float horiz = new Vector2(dir.x, dir.z).magnitude;
        return Mathf.Atan2(dir.y, horiz) * Mathf.Rad2Deg;
    }

    /// <summary>Factor de mezcla de un filtro paso bajo de primer orden para una frecuencia de corte dada.</summary>
    private static float LowPassAlpha(float cutoffHz, float dt)
    {
        float tau = 1f / (2f * Mathf.PI * Mathf.Max(0.001f, cutoffHz));
        return 1f / (1f + tau / dt);
    }

    /// <summary>Rumbo sin retraso (por defecto) + subida/bajada con filtro One Euro.</summary>
    private void UpdateDirection(float dt)
    {
        float yaw = RawYaw();
        float pitch = RawPitch();

        if (!filterInitialized || dt <= 0f)
        {
            filteredYaw = yaw;
            filteredPitch = pitch;
            pitchRate = 0f;
            filterInitialized = true;
        }
        else
        {
            if (headingSmoothTime <= 0f)
                filteredYaw = yaw;
            else
                filteredYaw = Mathf.LerpAngle(filteredYaw, yaw, 1f - Mathf.Exp(-dt / headingSmoothTime));

            float rawRate = (pitch - filteredPitch) / dt;
            pitchRate = Mathf.Lerp(pitchRate, rawRate, LowPassAlpha(pitchDerivativeCutoff, dt));
            float cutoff = pitchMinCutoff + pitchBeta * Mathf.Abs(pitchRate);
            filteredPitch = Mathf.Lerp(filteredPitch, pitch, LowPassAlpha(cutoff, dt));
        }

        smoothedDirection = Quaternion.Euler(-filteredPitch, filteredYaw, 0f) * Vector3.forward;
    }

    // ------------------------------------------------------------------ actualización

    private void LateUpdate()
    {
        if (bird == null) return;

        // 1) Dirección de vuelo: rumbo inmediato + subida/bajada suavizada de forma adaptativa.
        UpdateDirection(Time.deltaTime);

        // 2) Posición exacta: un poco por delante del pájaro en la dirección de vuelo y por encima de él.
        Vector3 position = bird.transform.position + smoothedDirection * distanceAhead + Vector3.up * heightAbove;
        transform.SetPositionAndRotation(position, Quaternion.LookRotation(smoothedDirection, Vector3.up));

        // 3) Escala: longitud en metros o tamaño constante en pantalla, con pulso suave opcional.
        if (visualContainer == null) return;
        visualContainer.gameObject.SetActive(bird.Pilot == null); // solo le sirve al jugador

        float length = arrowLength;
        if (constantScreenSize)
        {
            if (viewCamera == null) viewCamera = Camera.main;
            if (viewCamera != null)
            {
                float dist = Vector3.Distance(viewCamera.transform.position, transform.position);
                float worldHeightAtDist = 2f * dist * Mathf.Tan(viewCamera.fieldOfView * 0.5f * Mathf.Deg2Rad);
                length = worldHeightAtDist * screenSize;
            }
        }
        if (enablePulsing) length *= 1f + 0.05f * Mathf.Sin(Time.time * 3.5f);

        visualContainer.localScale = Vector3.one * length;
    }

    private void OnDestroy()
    {
        if (arrowMaterial != null) Destroy(arrowMaterial);
        if (shadingTexture != null) Destroy(shadingTexture);
        if (arrowMesh != null) Destroy(arrowMesh);
    }
}
