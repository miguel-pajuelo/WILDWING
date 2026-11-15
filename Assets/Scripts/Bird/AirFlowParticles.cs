using UnityEngine;

/// <summary>
/// Partículas de flujo de aire y estelas de viento de alta velocidad.
/// Genera líneas de condensación visibles que se hacen notablemente más gruesas ("gordas")
/// y densas a medida que el pájaro acelera o pica.
/// </summary>
public class AirFlowParticles : MonoBehaviour
{
    [Header("Objetivo")]
    [Tooltip("Controlador del pájaro para consultar la velocidad. Si se deja vacío se busca automáticamente.")]
    [SerializeField] private BirdController bird;

    [Header("Grosor de las líneas de aire (más gordas a mayor velocidad)")]
    [Tooltip("Grosor de las partículas a velocidad lenta (metros).")]
    [SerializeField] private float minThickness = 0.08f;
    [Tooltip("Grosor de las partículas a velocidad máxima/picado (metros, estelas gruesas).")]
    [SerializeField] private float maxThickness = 0.42f;

    [Header("Longitud y estela")]
    [Tooltip("Factor de estiramiento a baja velocidad.")]
    [SerializeField] private float minLengthScale = 2.5f;
    [Tooltip("Factor de estiramiento a alta velocidad.")]
    [SerializeField] private float maxLengthScale = 7.0f;

    [Header("Emisión")]
    [Tooltip("Partículas por segundo a velocidad mínima.")]
    [SerializeField] private float minEmission = 25f;
    [Tooltip("Partículas por segundo a velocidad máxima.")]
    [SerializeField] private float maxEmission = 200f;

    [Header("Color")]
    [SerializeField] private Color windColor = new Color(0.85f, 0.96f, 1f, 0.75f);

    private ParticleSystem ps;
    private ParticleSystemRenderer psRenderer;
    private ParticleSystem.MainModule psMain;
    private ParticleSystem.EmissionModule psEmission;
    private ParticleSystem.ShapeModule psShape;
    private Material particleMat;
    private Texture2D streakTex;

    private void Awake()
    {
        if (bird == null) bird = FindAnyObjectByType<BirdController>();

        ps = GetComponent<ParticleSystem>();
        if (ps == null) ps = gameObject.AddComponent<ParticleSystem>();
        psRenderer = GetComponent<ParticleSystemRenderer>();

        SetupParticleSystem();
    }

    private void SetupParticleSystem()
    {
        // Generar textura procedural suave para las estelas de viento
        streakTex = CreateStreakTexture();

        // Material URP transparente / aditivo para que siempre se vea en pantalla
        Shader shader = Shader.Find("Universal Render Pipeline/Unlit")
                     ?? Shader.Find("Sprites/Default")
                     ?? Shader.Find("Unlit/Transparent");
        particleMat = new Material(shader)
        {
            mainTexture = streakTex,
            color = windColor
        };

        if (particleMat.HasProperty("_BaseMap")) particleMat.SetTexture("_BaseMap", streakTex);
        if (particleMat.HasProperty("_Surface")) particleMat.SetFloat("_Surface", 1); // Transparent
        if (particleMat.HasProperty("_Blend")) particleMat.SetFloat("_Blend", 1);     // Additive
        particleMat.SetInt("_ZWrite", 0);
        particleMat.renderQueue = 3100;
        psRenderer.sharedMaterial = particleMat;

        // Configuración del sistema de partículas
        psMain = ps.main;
        psMain.loop = true;
        psMain.playOnAwake = true;
        psMain.simulationSpace = ParticleSystemSimulationSpace.Local;
        psMain.startLifetime = 0.35f;
        psMain.startSpeed = 40f;
        psMain.startSize = minThickness;
        psMain.startColor = windColor;
        psMain.maxParticles = 600;

        psEmission = ps.emission;
        psEmission.rateOverTime = minEmission;

        // Caja de emisión situada delante de la vista, orientada hacia atrás (hacia la cámara)
        psShape = ps.shape;
        psShape.shapeType = ParticleSystemShapeType.Box;
        psShape.scale = new Vector3(9f, 6f, 12f);
        psShape.position = new Vector3(0f, 0f, 7f);
        psShape.rotation = new Vector3(0f, 180f, 0f); // Dispara las partículas hacia atrás

        // Renderizado Stretched Billboard alineado con la velocidad
        psRenderer.renderMode = ParticleSystemRenderMode.Stretch;
        psRenderer.cameraScale = 0f;
        psRenderer.velocityScale = 0.14f;
        psRenderer.lengthScale = minLengthScale;

        ps.Play();
    }

    private Texture2D CreateStreakTexture()
    {
        int width = 64;
        int height = 16;
        Texture2D tex = new Texture2D(width, height, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear
        };

        Color[] pixels = new Color[width * height];
        for (int y = 0; y < height; y++)
        {
            float ny = Mathf.Abs((y - (height * 0.5f)) / (height * 0.5f)); // 0 en centro, 1 en bordes
            float alphaY = Mathf.SmoothStep(1f, 0f, ny);

            for (int x = 0; x < width; x++)
            {
                float nx = Mathf.Abs((x - (width * 0.5f)) / (width * 0.5f));
                float alphaX = Mathf.SmoothStep(1f, 0f, nx * 0.8f);

                float alpha = alphaX * alphaY;
                pixels[y * width + x] = new Color(1f, 1f, 1f, alpha);
            }
        }

        tex.SetPixels(pixels);
        tex.Apply();
        return tex;
    }

    private void LateUpdate()
    {
        if (bird == null) return;

        float speedRatio = bird.NormalizedSpeed; // 0..1
        float currentSpeed = bird.Speed;

        // 1) "Hacerse más gordas cuanto más rápido vayas": ajuste dinámico del grosor
        float currentThickness = Mathf.Lerp(minThickness, maxThickness, speedRatio);
        psMain.startSize = currentThickness;

        // 2) Estiramiento longitudinal según la velocidad
        psRenderer.lengthScale = Mathf.Lerp(minLengthScale, maxLengthScale, speedRatio);

        // 3) Velocidad de desplazamiento de las partículas hacia atrás
        psMain.startSpeed = Mathf.Max(25f, currentSpeed * 1.6f);

        // 4) Cantidad de estelas de aire emitidas
        psEmission.rateOverTime = Mathf.Lerp(minEmission, maxEmission, speedRatio);

        // 5) Intensidad del color (más visible y luminoso a altas velocidades)
        Color currentColor = windColor;
        currentColor.a = Mathf.Lerp(0.35f, 0.95f, speedRatio);
        psMain.startColor = currentColor;

        // 6) Seguir el punto de vista de la cámara
        Transform camTransform = Camera.main != null ? Camera.main.transform : bird.transform;
        transform.position = camTransform.position;
        transform.rotation = camTransform.rotation;
    }

    private void OnDestroy()
    {
        if (particleMat != null) Destroy(particleMat);
        if (streakTex != null) Destroy(streakTex);
    }
}
