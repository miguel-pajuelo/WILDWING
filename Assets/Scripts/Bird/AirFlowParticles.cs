using UnityEngine;

/// <summary>
/// Estelas de viento finas y sutiles para sensación de velocidad.
/// Se intensifican suavemente y ganan grosor orgánico a alta velocidad, sin estorbar la visión.
/// Se ejecuta DESPUÉS de BirdCameraFollow (orden 100) para colocarse donde la cámara ya está este frame.
/// </summary>
[DefaultExecutionOrder(100)]
public class AirFlowParticles : MonoBehaviour
{
    [Header("Objetivo")]
    [Tooltip("Controlador del pájaro para consultar la velocidad.")]
    [SerializeField] private BirdController bird;

    [Header("Grosor de las líneas de aire")]
    [Tooltip("Grosor sutil a velocidad de crucero (metros).")]
    [SerializeField] private float minThickness = 0.012f;
    [Tooltip("Grosor máximo en picado rápido (metros).")]
    [SerializeField] private float maxThickness = 0.045f;

    [Header("Estiramiento")]
    [SerializeField] private float minLengthScale = 1.4f;
    [SerializeField] private float maxLengthScale = 2.8f;

    [Header("Emisión (pocas líneas elegantes)")]
    [SerializeField] private float minEmission = 4f;
    [SerializeField] private float maxEmission = 22f;

    [Header("Color")]
    [SerializeField] private Color windColor = new Color(0.85f, 0.96f, 1f, 0.22f);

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
        streakTex = CreateSoftStreakTexture();

        // Material de partículas transparente de URP (keyword + blend correctos; incluido en builds).
        // El color por partícula (startColor) lo multiplica el shader de partículas, así que el material va en blanco.
        particleMat = UrpMaterialUtil.CreateTransparentParticle(Color.white, streakTex);
        if (particleMat != null)
        {
            particleMat.renderQueue = 3100;
            psRenderer.sharedMaterial = particleMat;
        }

        psMain = ps.main;
        psMain.loop = true;
        psMain.playOnAwake = true;
        psMain.simulationSpace = ParticleSystemSimulationSpace.Local;
        psMain.startLifetime = 0.25f;
        psMain.startSpeed = 35f;
        psMain.startSize = minThickness;
        psMain.startColor = windColor;
        psMain.maxParticles = 60;

        psEmission = ps.emission;
        psEmission.rateOverTime = minEmission;

        // Caja de emisión reducida alrededor del campo de visión
        psShape = ps.shape;
        psShape.shapeType = ParticleSystemShapeType.Box;
        psShape.scale = new Vector3(6f, 4f, 8f);
        psShape.position = new Vector3(0f, 0f, 5f);
        psShape.rotation = new Vector3(0f, 180f, 0f);

        psRenderer.renderMode = ParticleSystemRenderMode.Stretch;
        psRenderer.velocityScale = 0.025f;
        psRenderer.lengthScale = minLengthScale;

        ps.Play();
    }

    private Texture2D CreateSoftStreakTexture()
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
            float ny = Mathf.Abs((y - (height * 0.5f)) / (height * 0.5f));
            float alphaY = Mathf.Pow(Mathf.Clamp01(1f - ny), 2.5f);

            for (int x = 0; x < width; x++)
            {
                float nx = Mathf.Abs((x - (width * 0.5f)) / (width * 0.5f));
                float alphaX = Mathf.Pow(Mathf.Clamp01(1f - nx), 1.8f);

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

        // Si Unity recompila scripts durante Play, restaura la referencia 'ps' pero NO los módulos (son structs no
        // serializables) y Awake no se vuelve a llamar. Pedir los módulos cada frame (es gratis) evita la excepción.
        if (!RecoverParticleSystem()) return;

        float speedRatio = bird.NormalizedSpeed; // 0..1
        float currentSpeed = bird.Speed;

        // Grosor fino y sutil
        float currentThickness = Mathf.Lerp(minThickness, maxThickness, speedRatio);
        psMain.startSize = currentThickness;

        // Estiramiento longitudinal moderado
        psRenderer.lengthScale = Mathf.Lerp(minLengthScale, maxLengthScale, speedRatio);

        // Velocidad de paso
        psMain.startSpeed = Mathf.Max(20f, currentSpeed * 1.3f);

        // Número de líneas (pocas y limpias)
        psEmission.rateOverTime = Mathf.Lerp(minEmission, maxEmission, speedRatio);

        // Alpha sutil y translúcido
        Color currentColor = windColor;
        currentColor.a = Mathf.Lerp(0.08f, 0.35f, speedRatio);
        psMain.startColor = currentColor;

        Transform camTransform = Camera.main != null ? Camera.main.transform : bird.transform;
        transform.position = camTransform.position;
        transform.rotation = camTransform.rotation;
    }

    private bool RecoverParticleSystem()
    {
        if (ps == null) ps = GetComponent<ParticleSystem>();
        if (ps == null) return false;
        if (psRenderer == null) psRenderer = GetComponent<ParticleSystemRenderer>();
        psMain = ps.main;
        psEmission = ps.emission;
        psShape = ps.shape;
        return psRenderer != null;
    }

    private void OnDestroy()
    {
        if (particleMat != null) Destroy(particleMat);
        if (streakTex != null) Destroy(streakTex);
    }
}
