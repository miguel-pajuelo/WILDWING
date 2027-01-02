using UnityEngine;

/// <summary>
/// Parte visual del pájaro, separada de la física. Las alas las mueven WingAnimation (aleteo y poses) y WingFold (alas
/// plegadas en picado); aquí se coloca el cuerpo para que no se vea rígido:
///  - Sube y baja con cada aleteo (como los pájaros de verdad).
///  - Pequeñas turbulencias aleatorias (balanceo y cabeceo suaves) y vibración al frenar.
///  - Se inclina al girar. (El morro al subir lo levanta BirdController girando todo el pájaro.)
///
/// Va en el objeto "Player" junto a BirdController. Solo toca el modelo hijo, nunca el Player.
/// </summary>
[RequireComponent(typeof(BirdController))]
public class BirdVisuals : MonoBehaviour
{
    [Header("Referencias (si se dejan vacías se buscan solas)")]
    [Tooltip("Animator del modelo (el de 01BirdPrefab).")]
    [SerializeField] private Animator animator;
    [Tooltip("Transform del modelo que se mueve/inclina (por defecto, el del Animator).")]
    [SerializeField] private Transform model;

    [Header("Alas")]
    [SerializeField] private WingAnimation wings = new WingAnimation();
    [Tooltip("Alas plegadas en picado (Shift).")]
    [SerializeField] private WingFold fold = new WingFold();

    [Header("Movimiento del cuerpo")]
    [Tooltip("Cuánto sube y baja el cuerpo con cada aleteo (metros).")]
    [SerializeField] private float flapBobHeight = 0.08f;
    [Tooltip("Desfase del sube-baja respecto al aleteo (0..1). Ajústalo si el cuerpo baja cuando debería subir.")]
    [Range(0f, 1f)] [SerializeField] private float flapBobPhase = 0f;
    [Tooltip("Balanceo/cabeceo aleatorio por turbulencias (grados).")]
    [SerializeField] private float turbulenceAngle = 2.5f;
    [Tooltip("Velocidad de las turbulencias.")]
    [SerializeField] private float turbulenceFrequency = 0.5f;
    [Tooltip("Vibración del cuerpo por la resistencia del aire durante el frenado.")]
    [SerializeField] private float brakeFlutterIntensity = 2.5f;

    [Header("Inclinación")]
    [SerializeField] private float maxBankAngle = 40f;
    [SerializeField] private float bankSmoothing = 4f;

    private BirdController controller;
    private Quaternion modelBaseRotation;
    private Vector3 modelBasePosition;
    private float bank;
    private float bobWeight;
    private float noiseSeed;

    private void Awake()
    {
        controller = GetComponent<BirdController>();
        if (animator == null) animator = GetComponentInChildren<Animator>();
        if (model == null) model = animator.transform;

        // El modelo debe estar centrado en el Player. Si se movió sin querer en el editor, se corrige.
        if (model.localPosition.sqrMagnitude > 0.5f)
        {
            Debug.LogWarning($"[BirdVisuals] Corrigiendo posición desalineada del modelo visual ({model.localPosition}) a Vector3.zero.", this);
            model.localPosition = Vector3.zero;
        }
        modelBaseRotation = model.localRotation; // respeta la rotación que le diste al modelo
        modelBasePosition = model.localPosition;

        wings.Initialize(animator, controller);
        fold.FindBones(model);
        noiseSeed = Random.value * 100f;
    }

    private void OnEnable() => controller.Flapped += wings.BeginFlap;
    private void OnDisable() => controller.Flapped -= wings.BeginFlap;

    private void Update()
    {
        BirdInput input = controller.CurrentInput;
        float deltaTime = Time.deltaTime;

        wings.Tick(input, deltaTime);
        fold.Tick(input.Dive > 0.5f && input.Brake <= 0.2f, deltaTime);

        // Alabeo al girar: izquierda (Turn < 0) -> ala izquierda abajo.
        bank = Mathf.Lerp(bank, -input.Turn * maxBankAngle, 1f - Mathf.Exp(-bankSmoothing * deltaTime));
        bobWeight = Mathf.MoveTowards(bobWeight, wings.IsFlapping ? 1f : 0f, 3f * deltaTime);
    }

    // En LateUpdate para aplicarlo después de la animación.
    private void LateUpdate()
    {
        float time = Time.time * turbulenceFrequency;
        float roll = bank + Noise(0f, time) * turbulenceAngle;
        float pitch = Noise(37f, time) * turbulenceAngle * 0.5f
                    + Noise(93f, Time.time * 25f) * brakeFlutterIntensity * controller.CurrentInput.Brake;
        float bob = Mathf.Sin((wings.CycleTime + flapBobPhase) * 2f * Mathf.PI) * flapBobHeight * bobWeight;

        model.localPosition = modelBasePosition + Vector3.up * bob;
        model.localRotation = Quaternion.Euler(pitch, 0f, roll) * modelBaseRotation;
        fold.Apply(transform);
    }

    /// <summary>Ruido suave (Perlin) entre -1 y 1.</summary>
    private float Noise(float channel, float time) => (Mathf.PerlinNoise(noiseSeed + channel, time) - 0.5f) * 2f;
}
