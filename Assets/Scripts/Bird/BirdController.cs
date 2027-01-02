using System;
using UnityEngine;

/// <summary>
/// Vuelo del pájaro. En cada paso de física lee las órdenes, hace avanzar sus partes y mueve el Rigidbody:
///  - WingBeat: los aletazos.
///  - BirdPosture: hacia dónde apunta.
///  - BirdAirspeed: velocidad de avance.
///  - BirdClimb: lo que sube o cae.
///  - BirdGravity: la gravedad que siente.
///
/// No sabe de dónde vienen las órdenes: las lee de un BirdInputSource.
/// Va en el objeto "Player" (el padre), junto con un Rigidbody y un Collider.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class BirdController : MonoBehaviour
{
    [Tooltip("De dónde salen las órdenes (teclado, mando...). Si se deja vacío, busca uno en este mismo objeto.")]
    [SerializeField] private BirdInputSource inputSource;

    [SerializeField] private WingBeat wings = new WingBeat();
    [SerializeField] private BirdPosture posture = new BirdPosture();
    [SerializeField] private BirdAirspeed airspeed = new BirdAirspeed();
    [SerializeField] private BirdClimb climb = new BirdClimb();
    [SerializeField] private BirdGravity gravity = new BirdGravity();

    private Rigidbody rb;
    private bool isTouchingSomething;

    /// <summary>Se lanza cada vez que el pájaro da un aletazo (para animación, sonido...).</summary>
    /// <param>chained: true si empieza justo al acabar el anterior (las alas ya están arriba).</param>
    public event Action<bool> Flapped;

    // --- Órdenes ---

    /// <summary>Si no es nulo, vuela el pájaro en lugar del jugador.</summary>
    public BirdInputSource Pilot { get; set; }
    public BirdInput CurrentInput { get; private set; }

    // --- Lo que cambia la partida ---

    /// <summary>Rozamiento extra por llevar carga (0 = nada, 0.2 = +20 %). También resta fuerza a los aletazos.</summary>
    public float CargoDrag { get; set; }
    /// <summary>Corriente de aire vertical (m/s) que empuja al pájaro. Positiva = hacia arriba.</summary>
    public float Updraft { get; set; }
    /// <summary>¿Está bajo el impulso de un aro?</summary>
    public bool IsBoosted => airspeed.IsBoosted;

    // --- Estado del vuelo (lo usan BirdVisuals, la cámara, la interfaz...) ---

    public float Speed => airspeed.Speed;
    /// <summary>0 = velocidad mínima, 1 = máxima.</summary>
    public float NormalizedSpeed => airspeed.Normalized;
    /// <summary>Aceleración de avance en el último paso (m/s²). Positiva = ganando velocidad.</summary>
    public float Acceleration => airspeed.Acceleration;
    /// <summary>Velocidad vertical extra por los aletazos (m/s, positiva = subiendo).</summary>
    public float ClimbVelocity => climb.Velocity;
    /// <summary>Ángulo de la trayectoria por planeo/picado (positivo = hacia abajo).</summary>
    public float Pitch => posture.Pitch;
    /// <summary>Ángulo real del cuerpo: Pitch menos lo que levanta el morro al subir o al frenar.</summary>
    public float BodyPitch => posture.BodyPitch;
    /// <summary>Grados de morro hacia arriba aplicados por la maniobra de freno.</summary>
    public float BrakePitch => posture.BrakePitch;
    /// <summary>¿Está el pájaro ejecutando la maniobra de freno aerodinámico?</summary>
    public bool IsBraking => CurrentInput.Brake > 0.1f;
    /// <summary>Tiempo restante de gravedad reducida tras tocar el suelo (s).</summary>
    public float GroundAssistTimer => gravity.AssistTimeLeft;
    /// <summary>Gravedad reducida (m/s²) que se aplica durante la asistencia de despegue.</summary>
    public float GroundAssistGravity => gravity.AssistGravity;

    // --- Aletazo en curso (BirdVisuals ajusta la animación a él) ---

    public bool IsFlapping => wings.IsActive;
    /// <summary>Progreso (0..1) del aletazo actual.</summary>
    public float FlapProgress => wings.Progress;
    /// <summary>Duración de un aletazo (s).</summary>
    public float FlapDuration => wings.Duration;
    /// <summary>Multiplicador de velocidad del aletazo actual: rápido si hay otro esperando en cola.</summary>
    public float FlapRateMultiplier => wings.Rate;

    /// <summary>Acelera al pájaro hasta <paramref name="speed"/> y la mantiene durante unos segundos.</summary>
    public void ApplyBoost(float speed, float duration) => airspeed.Boost(speed, duration);

    /// <summary>
    /// Coloca el pájaro en una posición y rumbo dados, volando recto a la velocidad inicial
    /// (sin morro arriba/abajo, sin subida pendiente). Se puede llamar antes o después de Awake.
    /// </summary>
    public void TeleportTo(Vector3 position, float yawDegrees)
    {
        if (rb == null) rb = GetComponent<Rigidbody>();

        wings.Reset();
        posture.Reset(yawDegrees);
        airspeed.Reset();
        climb.Reset();
        gravity.Reset();
        isTouchingSomething = false;
        Updraft = 0f;

        Quaternion rotation = Quaternion.Euler(0f, yawDegrees, 0f);
        transform.SetPositionAndRotation(position, rotation);
        rb.position = position;
        rb.rotation = rotation;
        rb.linearVelocity = rotation * Vector3.forward * Speed;
    }

    private void Awake()
    {
        rb = GetComponent<Rigidbody>();
        rb.useGravity = false;               // la gravedad la calculamos nosotros
        rb.freezeRotation = true;            // la rotación la controlamos nosotros
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;

        if (inputSource == null) inputSource = GetComponent<BirdInputSource>();
        if (inputSource == null)
        {
            inputSource = gameObject.AddComponent<KeyboardBirdInput>();
            Debug.LogWarning("BirdController: no había BirdInputSource, se ha añadido KeyboardBirdInput automáticamente.", this);
        }

        posture.Reset(transform.eulerAngles.y);
        airspeed.Reset();
    }

    private void OnEnable() => wings.Started += OnFlapStarted;
    private void OnDisable() => wings.Started -= OnFlapStarted;

    private void FixedUpdate()
    {
        float deltaTime = Time.fixedDeltaTime;
        BirdInput input = CurrentInput = ReadInput();

        if (isTouchingSomething)
        {
            airspeed.LimitTo(Vector3.Dot(rb.linearVelocity, transform.forward));
            posture.LiftFromGround(deltaTime);
        }
        gravity.Tick(isTouchingSomething, deltaTime);

        posture.Steer(input, deltaTime);

        bool folded = input.Dive >= 0.5f;
        if (input.Flap && !folded && isTouchingSomething) TakeOff(8.5f, 28f, 0.15f); // salto inmediato al pulsar
        wings.Tick(input.Flap, folded, deltaTime);
        float flapPower = wings.Power;

        airspeed.Tick(input, flapPower, posture.PathPitch, gravity.Current, CargoDrag, deltaTime);
        climb.Tick(input, flapPower, gravity.Current, deltaTime);
        posture.RaiseNose(input, wings, climb.Steepness, deltaTime);
        float sink = isTouchingSomething ? 0f : climb.SinkSpeed(input, flapPower, airspeed);
        if (isTouchingSomething && wings.IsActive) TakeOff(9.5f, 32f, 3.5f * deltaTime);

        rb.MoveRotation(posture.BodyRotation);
        rb.linearVelocity = airspeed.Along(posture.PathDirection) + Vector3.up * (climb.Velocity - sink + Updraft);
        isTouchingSomething = false;
    }

    private BirdInput ReadInput()
    {
        BirdInputSource source = Pilot != null ? Pilot : inputSource;
        BirdInput input = source != null ? source.ReadInput() : BirdInput.None;
        input.Forward = Mathf.Clamp01(input.Forward);
        input.Brake = Mathf.Clamp01(input.Brake);
        input.Dive = input.Brake > 0.3f ? 0f : Mathf.Clamp01(input.Dive); // no se puede plegar alas y frenar a la vez
        input.Turn = Mathf.Clamp(input.Turn, -1f, 1f);
        return input;
    }

    private void OnFlapStarted(bool chained)
    {
        posture.OnFlap();
        airspeed.OnFlap();
        Flapped?.Invoke(chained);
    }

    /// <summary>Despega del suelo: sube al menos a esa velocidad, con el morro levantado, y se separa un poco.</summary>
    private void TakeOff(float climbVelocity, float nosePitch, float lift)
    {
        climb.Ensure(climbVelocity);
        posture.EnsureClimb(nosePitch);
        rb.position += Vector3.up * lift;
    }

    private void OnCollisionEnter(Collision collision) => isTouchingSomething = true;
    private void OnCollisionStay(Collision collision) => isTouchingSomething = true;
}
