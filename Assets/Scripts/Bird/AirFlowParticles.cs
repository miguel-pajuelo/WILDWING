using UnityEngine;

/// <summary>
/// Partículas de flujo de aire y estelas de viento de alta velocidad.
/// Se intensifican y se hacen más gordas (gruesas) automáticamente a medida que el pájaro acelera o pica.
/// </summary>
public class AirFlowParticles : MonoBehaviour
{
    [Header("Objetivo")]
    [Tooltip("Controlador del pájaro para consultar la velocidad. Si se deja vacío se busca automáticamente.")]
    [SerializeField] private BirdController bird;

    [Header("Grosor de las líneas de aire (más gordas a mayor velocidad)")]
    [Tooltip("Grosor de las partículas a velocidad mínima/crucero lento.")]
    [SerializeField] private float minThickness = 0.025f;
    [Tooltip("Grosor de las partículas a velocidad máxima/picado (sensación de líneas de condensación gruesas).")]
    [SerializeField] private float maxThickness = 0.22f;

    [Header("Longitud y estela")]
    [Tooltip("Factor de estiramiento longitudinal a baja velocidad.")]
    [SerializeField] private float minLengthScale = 2.0f;
    [Tooltip("Factor de estiramiento longitudinal a alta velocidad.")]
    [SerializeField] private float maxLengthScale = 6.5f;

    [Header("Emisión")]
    [Tooltip("Partículas por segundo a velocidad mínima.")]
    [SerializeField] private float minEmission = 15f;
    [Tooltip("Partículas por segundo a velocidad máxima.")]
    [SerializeField] private float maxEmission = 160f;

    [Header("Aspecto")]
    [SerializeField] private Color windColor = new Color(0.9f, 0.96f, 1f, 0.45f);

    private ParticleSystem ps;
    private ParticleSystemRenderer psRenderer;
    private ParticleSystem.MainModule psMain;
    private ParticleSystem.EmissionModule psEmission;
    private ParticleSystem.ShapeModule psShape;
    private Material particleMat;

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
        psMain = ps.main;
        psMain.loop = true;
        psMain.playOnAwake = true;
        psMain.simulationSpace = ParticleSystemSimulationSpace.World; // Las estelas quedan suspendidas en el mundo al pasar
        psMain.startLifetime = 0.42f;
        psMain.startSpeed = 0f;
        psMain.startColor = windColor;
        psMain.maxParticles = 500;

        psEmission = ps.emission;
        psEmission.rateOverTime = minEmission;

        psShape = ps.shape;
        psShape.shapeType = ParticleSystemShapeType.Box;
        psShape.scale = new Vector3(8f, 5f, 10f); // Caja de volumen alrededor de la vista

        // Configuración de estiramiento (Stretched Billboard) para líneas de viento
        psRenderer.renderMode = ParticleSystemRenderMode.Stretch;
        psRenderer.velocityScale = 0.06f;
        psRenderer.lengthScale = minLengthScale;

        // Material traslúcido suave
        Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit")
                     ?? Shader.Find("Particles/Standard Unlit")
                     ?? Shader.Find("Sprites/Default");
        particleMat = new Material(shader);
        particleMat.color = windColor;
        psRenderer.sharedMaterial = particleMat;

        ps.Play();
    }

    private void LateUpdate()
    {
        if (bird == null) return;

        // Factor normalizado de velocidad (0 = velocidad mínima de crucero, 1 = picado a fondo)
        float speedRatio = bird.NormalizedSpeed;

        // 1) "Hacerse más gordas cuanto más rápido vayas": ajuste dinámico del grosor
        float currentThickness = Mathf.Lerp(minThickness, maxThickness, speedRatio);
        psMain.startSize = currentThickness;

        // 2) Estiramiento longitudinal según la velocidad
        psRenderer.lengthScale = Mathf.Lerp(minLengthScale, maxLengthScale, speedRatio);

        // 3) Cantidad de estelas de aire
        psEmission.rateOverTime = Mathf.Lerp(minEmission, maxEmission, speedRatio);

        // 4) El emisor se mantiene centrado en el punto de vista o alrededor del pájaro
        Transform followTarget = Camera.main != null ? Camera.main.transform : bird.transform;
        transform.position = followTarget.position + followTarget.forward * 4f;
        transform.rotation = followTarget.rotation;
    }

    private void OnDestroy()
    {
        if (particleMat != null) Destroy(particleMat);
    }
}
