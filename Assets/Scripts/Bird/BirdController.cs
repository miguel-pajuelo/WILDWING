using System;
using UnityEngine;

/// <summary>
/// Física de vuelo del pájaro. La velocidad NO se fija: sale de sumar fuerzas (aceleraciones) cada paso:
///
///   aceleración = empuje de las alas + gravedad (según la inclinación) - rozamiento del aire
///
///  - Empuje: volando normal las alas dan un empuje suave constante; cada aletazo (Espacio) da un empujón
///    extra hacia delante y hacia arriba. Planeando (W) o en picado (Shift) las alas no empujan.
///  - Gravedad: apuntando hacia abajo (planeo, picado) acelera; apuntando hacia arriba (subiendo) frena.
///  - Rozamiento del aire: crece con el cuadrado de la velocidad, así que nunca se acelera infinitamente
///    (hay una velocidad máxima natural). Depende de la postura: alas abiertas frenan mucho, planeando
///    poco y en picado (alas plegadas) menos aún.
///  Resultado: en picado gana mucha velocidad; al pasar a planear conserva buena parte y la va perdiendo
///  poco a poco (la aceleración pasa a ser negativa enseguida); al subir le cuesta, porque lucha contra la
///  gravedad; y si va demasiado lento pierde sustentación y cae.
///
/// No sabe de dónde vienen las órdenes: las lee de un BirdInputSource.
/// Va en el objeto "Player" (el padre), junto con un Rigidbody y un Collider.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class BirdController : MonoBehaviour
{
    [Header("Control")]
    [Tooltip("De dónde salen las órdenes (teclado, cámara...). Si se deja vacío, busca uno en este mismo objeto.")]
    [SerializeField] private BirdInputSource inputSource;

    [Header("Velocidad: límites (m/s)")]
    [Tooltip("Velocidad al empezar.")]
    [SerializeField] private float startFlightSpeed = 35f;
    [Tooltip("Por debajo de esto no baja nunca (el pájaro no se para en el aire).")]
    [SerializeField] private float minFlightSpeed = 10f;
    [Tooltip("Tope de seguridad. Normalmente el rozamiento ya impide llegar aquí.")]
    [SerializeField] private float maxFlightSpeed = 110f;
    [Tooltip("Velocidad máxima (m/s) que se puede alcanzar solo aleteando. Al acercarse, el empuje de los aletazos se apaga suavemente. Algo menor que el picado.")]
    [SerializeField] private float maxFlapSpeed = 90f;

    [Header("Empuje de las alas (m/s²)")]
    [Tooltip("Empuje constante volando normal (aleteo de crucero, sin pulsar nada). " +
             "Con el rozamiento normal da una velocidad de crucero ≈ sqrt(empuje / rozamiento).")]
    [SerializeField] private float idleFlapThrust = 0.625f;
    [Tooltip("Velocidad hacia delante (m/s) que suma cada aletazo, repartida durante el golpe de ala.")]
    [SerializeField] private float flapForwardImpulse = 16f;
    [Tooltip("Cuánto más empuje hacia delante (x) da cada aletazo cuando se aletea seguido. 2 = con el impulso al máximo, cada aletazo empuja 3 veces más (1 + 2).")]
    [SerializeField] private float flapMomentumBonus = 2f;
    [Tooltip("Cuánto impulso (0..1) suma cada aletazo. 0.2 = ~5 aletazos seguidos para el máximo.")]
    [Range(0f, 1f)] [SerializeField] private float flapMomentumPerFlap = 0.2f;
    [Tooltip("Lo rápido (por segundo) que se pierde el impulso acumulado cuando se deja de aletear.")]
    [SerializeField] private float flapMomentumDecay = 0.25f;

    [Header("Rozamiento del aire (fuerza = coeficiente · velocidad²)")]
    [Tooltip("Alas abiertas aleteando: frenan bastante.")]
    [SerializeField] private float dragFlapping = 0.005f;
    [Tooltip("Planeando (W): alas extendidas y quietas, poco rozamiento -> conserva la velocidad.")]
    [SerializeField] private float dragGliding = 0.0006f;
    [Tooltip("Picado (Shift): alas plegadas, forma aerodinámica.")]
    [SerializeField] private float dragDiving = 0.0013f;

    [Header("Gravedad")]
    [Tooltip("Multiplica toda la gravedad que siente el pájaro (1 = 9.81 m/s²). 0.5 = la mitad: cae y frena menos al subir.")]
    [SerializeField] private float gravityMultiplier = 0.5f;
    [Tooltip("Cuánto acelera la gravedad al apuntar hacia abajo (1 = gravedad real). Más alto = picados más rápidos.")]
    [SerializeField] private float downhillGravityScale = 3f;
    [Tooltip("Cuánto frena la gravedad al subir apuntando hacia arriba (1 = gravedad real).")]
    [SerializeField] private float uphillGravityScale = 1f;
    [Tooltip("Gravedad contra la que lucha el empuje vertical de cada aletazo (1 = gravedad real).")]
    [SerializeField] private float liftGravityScale = 1f;

    [Header("Pérdida de sustentación")]
    [Tooltip("Por debajo de esta velocidad las alas no sostienen bien y empieza a caer.")]
    [SerializeField] private float stallSpeedThreshold = 12f;
    [Tooltip("Velocidad de caída (m/s) cuando va a la velocidad mínima.")]
    [SerializeField] private float stallSinkSpeed = 10f;
    [Tooltip("Velocidad horizontal mínima garantizada durante el stall o vuelo lento (m/s).")]
    [SerializeField] private float stallMinHorizontalSpeed = 10f;

    [Header("Asistencia de Despegue desde el Suelo")]
    [Tooltip("Duración (s) de gravedad reducida tras tocar el suelo.")]
    [SerializeField] private float groundAssistDuration = 8f;
    [Tooltip("Gravedad reducida durante la asistencia de despegue (m/s²).")]
    [SerializeField] private float groundAssistGravity = 5f;

    [Header("Agua")]
    [Tooltip("Altura mínima (m) del pájaro sobre el nivel del agua (WaterBody). Por debajo se trata como superficie sólida.")]
    [SerializeField] private float waterSurfaceClearance = 0.3f;

    [Header("Picado")]
    [Tooltip("Lo rápido (1/s) que el picado anula la velocidad de subida. Independiente del paso de física.")]
    [SerializeField] private float diveClimbDamping = 25f;

    [Header("Ángulo del morro (grados, positivo = hacia abajo)")]
    [Tooltip("Inclinación al planear: un poco hacia abajo, así pierde altura poco a poco.")]
    [SerializeField] private float glidePitch = 2.5f;
    [SerializeField] private float divePitch = 45f;
    [Tooltip("Velocidad a la que el morro alcanza el ángulo objetivo (grados/s).")]
    [SerializeField] private float pitchResponse = 90f;
    [Tooltip("Ángulo de morro hacia arriba (grados) cuando sube con fuerza. Es el equivalente a Dive Pitch pero hacia arriba.")]
    [SerializeField] private float climbPitchAngle = 40f;
    [Tooltip("Velocidad de subida (m/s) a partir de la cual el morro llega al ángulo completo. Más bajo = se inclina antes.")]
    [SerializeField] private float climbRateForFullPitch = 1.5f;
    [Tooltip("Velocidad a la que el morro sube/baja al empezar o dejar de subir (grados/s).")]
    [SerializeField] private float climbPitchResponse = 160f;

    [Header("Subida empinada (aletear seguido)")]
    [Tooltip("Ángulo máximo hacia arriba (grados) aleteando sin parar. Tope para que no dé la vuelta.")]
    [Range(0f, 85f)] [SerializeField] private float maxSteepClimbAngle = 75f;
    [Tooltip("Cuánta 'intensidad de subida' (0..1) suma cada aletazo. 0.25 = hacen falta ~4 aletazos seguidos para el ángulo máximo.")]
    [Range(0f, 1f)] [SerializeField] private float steepnessPerFlap = 0.25f;
    [Tooltip("Lo rápido (por segundo) que se pierde esa intensidad cuando dejas de aletear. 4 = de subida máxima a horizontal en ~0.25 s.")]
    [SerializeField] private float steepnessDecay = 4f;
    [Tooltip("Segundos sin pulsar aletazo (y sin aletazos en cola) tras los que el pájaro empieza a estabilizarse. " +
             "Más bajo = deja de subir antes, pero para subir sin parar hay que pulsar más seguido (cada < este tiempo).")]
    [SerializeField] private float levelOffDelay = 0.5f;
    [Tooltip("Velocidad (grados/s) a la que BAJA el morro hacia horizontal al dejar de subir. Más alto = se estabiliza antes.")]
    [SerializeField] private float levelOffPitchResponse = 300f;

    [Header("Giro")]
    [Tooltip("Grados por segundo a giro máximo.")]
    [SerializeField] private float turnRate = 90f;

    [Header("Frenado / Air-Brake (S)")]
    [Tooltip("Deceleración máxima producida por el freno aerodinámico (m/s²).")]
    [SerializeField] private float brakeDeceleration = 28f;
    [Tooltip("Rozamiento aerodinámico extra al frenar.")]
    [SerializeField] private float dragBraking = 0.012f;
    [Tooltip("Ángulo de morro hacia arriba al frenar (grados, perpendicular al avance).")]
    [SerializeField] private float brakePitchAngle = 75f;
    [Tooltip("Velocidad de respuesta para entrar y salir de la postura de frenado (grados/s).")]
    [SerializeField] private float brakePitchResponse = 140f;
    [Tooltip("Sustentación vertical durante el frenado producida por el aleteo contra el aire.")]
    [SerializeField] private float brakeLift = 6.5f;

    [Header("Aletazo")]
    [Tooltip("Duración (s) de un aletazo completo. La animación se adapta a este tiempo. Más alto = aleteo más lento y pausado.")]
    [SerializeField] private float flapDuration = 1.1f;
    [Tooltip("Si pulsas a mitad de un aletazo, el actual se termina así de rápido (x veces) y luego empieza el siguiente.")]
    [SerializeField] private float flapHurryMultiplier = 2.5f;
    [Tooltip("Pulsaciones que se pueden guardar mientras se termina el aletazo actual.")]
    [SerializeField] private int maxQueuedFlaps = 2;
    [Tooltip("Multiplica la subida de los aletazos (impulso, subida máxima y ángulo).")]
    [SerializeField] private float climbMultiplier = 10f;
    [Tooltip("Velocidad vertical (m/s) que añade cada aletazo (antes de restar la gravedad), x Climb Multiplier.")]
    [SerializeField] private float flapImpulse = 2.5f;
    [Tooltip("Multiplicador de lo que sube el pájaro con cada aletazo (solo afecta a la subida, no al avance).")]
    [SerializeField] private float flapLiftMultiplier = 3f;
    [Tooltip("Parte del aletazo (0..1) durante la que empuja (el golpe de ala hacia abajo).")]
    [Range(0.1f, 1f)] [SerializeField] private float flapPushFraction = 0.6f;
    [Tooltip("Tiempo máximo (s) en el que se aplica todo el empuje de un aletazo. Más bajo = coge la velocidad de subida casi al instante.")]
    [SerializeField] private float maxFlapPushTime = 0.15f;
    [Tooltip("Velocidad máxima de subida (m/s), x Climb Multiplier.")]
    [SerializeField] private float maxClimbRate = 4.5f;
    [Tooltip("Lo rápido que deja de subir cuando termina el empuje del aletazo. Más bajo = subida más suave y prolongada.")]
    [SerializeField] private float climbBrake = 3f;

    [Header("Aletazo con la cámara (fuerza y dirección)")]
    [Tooltip("Dirección RECTA (palma a la cámara): multiplicador del avance del aletazo.")]
    [SerializeField] private float aimStraightThrust = 1.6f;
    [Tooltip("Dirección RECTA: multiplicador de la subida del aletazo.")]
    [SerializeField] private float aimStraightLift = 0.2f;
    [Tooltip("Dirección VERTICAL (mano plana): multiplicador del avance del aletazo.")]
    [SerializeField] private float aimVerticalThrust = 0.3f;
    [Tooltip("Dirección VERTICAL: multiplicador de la subida del aletazo.")]
    [SerializeField] private float aimVerticalLift = 1.6f;

    [Header("Depuración (solo lectura)")]
    [SerializeField] private float debugSpeed;
    [SerializeField] private float debugAcceleration;
    [SerializeField] private float debugClimbVelocity;

    private Rigidbody rb;
    private float yaw;
    private bool isFlapping;
    private float flapProgress;   // 0..1 dentro del aletazo actual
    private int queuedFlaps;
    private float flapPushTimeLeft;
    private float pushDuration = 1f;
    private float pushStrength = 1f;
    private float flapThrustScale = 1f;   // dirección del aletazo actual (1 = normal)
    private float flapLiftScale = 1f;
    private float nextFlapStrength = 1f;  // fuerza/dirección del último aletazo pedido (se usa al empezarlo)
    private float nextFlapThrustScale = 1f;
    private float nextFlapLiftScale = 1f;
    private bool isTouchingSomething;
    private float groundAssistTimer;
    private float climbPitch; // grados de morro hacia arriba por estar subiendo (>= 0)
    private float flapMomentum; // 0..1, crece con cada aletazo seguido y se pierde despacio
    private float climbSteepness; // 0..1, crece con cada aletazo seguido
    private float timeSinceFlapInput = float.MaxValue; // segundos desde la última pulsación de aletazo
    private float brakePitch; // grados de morro hacia arriba por frenado aerodinámico (>= 0)

    // --- Estado público (lo usan BirdVisuals, la cámara, la UI...) ---
    public float Speed { get; private set; }
    /// <summary>Tiempo restante de gravedad reducida (g=5) tras tocar el suelo (s).</summary>
    public float GroundAssistTimer => groundAssistTimer;
    /// <summary>Gravedad reducida (m/s²) que se aplica durante la asistencia de despegue.</summary>
    public float GroundAssistGravity => groundAssistGravity;
    /// <summary>¿Está posado/rozando la superficie del agua?</summary>
    public bool IsOnWater { get; private set; }
    /// <summary>Aceleración de avance en el último paso (m/s²). Positiva = ganando velocidad.</summary>
    public float Acceleration { get; private set; }
    /// <summary>Ángulo de la trayectoria por planeo/picado (positivo = hacia abajo).</summary>
    public float Pitch { get; private set; }
    /// <summary>Ángulo real del cuerpo: Pitch menos lo que levanta el morro al subir o al frenar (limitado para no invertirse hacia atrás).</summary>
    public float BodyPitch => Mathf.Clamp(Pitch - climbPitch - brakePitch, -82f, 85f);
    /// <summary>Grados de morro hacia arriba aplicados por la maniobra de freno.</summary>
    public float BrakePitch => brakePitch;
    /// <summary>¿Está el pájaro ejecutando la maniobra de freno aerodinámico?</summary>
    public bool IsBraking => CurrentInput.Brake > 0.1f;
    /// <summary>0..1: cuánto se ha "empinado" la subida por aletear seguido.</summary>
    public float ClimbSteepness => climbSteepness;
    /// <summary>Velocidad vertical extra por los aletazos (m/s, positiva = subiendo).</summary>
    public float ClimbVelocity { get; private set; }
    public BirdInput CurrentInput { get; private set; }
    public float NormalizedSpeed => Mathf.InverseLerp(minFlightSpeed, maxFlightSpeed, Speed);
    /// <summary>Duración de un aletazo (s). BirdVisuals la usa para ajustar la animación.</summary>
    public float FlapDuration => flapDuration;
    /// <summary>¿Hay un aletazo del jugador en curso?</summary>
    public bool IsFlapping => isFlapping;
    /// <summary>Progreso (0..1) del aletazo actual.</summary>
    public float FlapProgress => flapProgress;
    /// <summary>Multiplicador de velocidad del aletazo actual: rápido si hay otro esperando en cola.</summary>
    public float FlapRateMultiplier => (queuedFlaps > 0) ? flapHurryMultiplier : 1f;

    /// <summary>Se lanza cada vez que el pájaro da un aletazo (para animación, sonido...).</summary>
    /// <param>chained: true si empieza justo al acabar el anterior (las alas ya están arriba).</param>
    public event Action<bool> Flapped;

    /// <summary>Permite cambiar la fuente de control en tiempo de ejecución (p. ej. teclado -> cámara).</summary>
    public void SetInputSource(BirdInputSource source) => inputSource = source;

    /// <summary>
    /// Coloca el pájaro en una posición y rumbo dados, volando recto a la velocidad inicial
    /// (sin morro arriba/abajo, sin subida pendiente). Se puede llamar antes o después de Awake.
    /// </summary>
    public void TeleportTo(Vector3 position, float yawDegrees)
    {
        if (rb == null) rb = GetComponent<Rigidbody>();

        yaw = yawDegrees;
        Pitch = 0f;
        climbPitch = 0f;
        climbSteepness = 0f;
        flapMomentum = 0f;
        brakePitch = 0f;
        ClimbVelocity = 0f;
        Speed = startFlightSpeed;

        Quaternion rotation = Quaternion.Euler(0f, yawDegrees, 0f);
        transform.SetPositionAndRotation(position, rotation);
        if (rb != null)
        {
            rb.position = position;
            rb.rotation = rotation;
            rb.linearVelocity = rotation * Vector3.forward * Speed;
        }
    }

    /// <summary>
    /// Empuje de un aleteo (hacia arriba y hacia delante).
    /// strength: 1 = aletazo normal, 0.4 = un 40% (p. ej. los aleteos sueltos al planear).
    /// cycleDuration: lo que dura ese aleteo; empuja durante la parte flapPushFraction.
    /// </summary>
    public void AddLift(float strength, float cycleDuration)
    {
        if (CurrentInput.Dive >= 0.5f) return; // en picado no se aletea
        pushStrength = Mathf.Max(0f, strength);
        pushDuration = Mathf.Clamp(cycleDuration * flapPushFraction, 0.02f, Mathf.Max(0.02f, maxFlapPushTime));
        flapPushTimeLeft = pushDuration;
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
        Debug.Log($"BirdController activo en '{name}' usando {inputSource.GetType().Name}.", this);

        yaw = transform.eulerAngles.y;
        Pitch = 0f;
        Speed = startFlightSpeed;
    }

    private void FixedUpdate()
    {
        float dt = Time.fixedDeltaTime;
        float g = Physics.gravity.magnitude;
        BirdInput input = inputSource != null ? inputSource.ReadInput() : BirdInput.None;
        input.Forward = Mathf.Clamp01(input.Forward);
        input.Brake = Mathf.Clamp01(input.Brake);
        input.Dive = Mathf.Clamp01(input.Dive);
        input.Turn = Mathf.Clamp(input.Turn, -1f, 1f);

        // Frenar anula el picado (no se puede plegar alas y frenar a la vez)
        if (input.Brake > 0.3f) input.Dive = 0f;
        CurrentInput = input;

        // Superficie del agua: el agua no tiene collider sólido, así que se trata aquí como si fuera suelo.
        UpdateWaterSurface();

        // Gestión de colisión y asistencia de gravedad (5 m/s² durante 8s tras tocar el suelo)
        if (isTouchingSomething)
        {
            groundAssistTimer = groundAssistDuration;
            Speed = Mathf.Max(stallMinHorizontalSpeed, Mathf.Min(Speed, Mathf.Max(stallMinHorizontalSpeed, Vector3.Dot(rb.linearVelocity, transform.forward))));
            // Enderezar el morro si está apuntando hacia abajo contra el suelo
            if (Pitch > 0f) Pitch = Mathf.MoveTowards(Pitch, 0f, 180f * dt);
        }
        else if (groundAssistTimer > 0f)
        {
            groundAssistTimer -= dt;
        }

        // Gravedad efectiva reducida (g=5) para facilitar la subida y despegue
        float effectiveGravity = ((groundAssistTimer > 0f) ? groundAssistGravity : g) * gravityMultiplier;

        // 1) Ángulo del morro: recto (aleteando) -> algo abajo (planeo) -> muy abajo (picado).
        float targetPitch = Mathf.Lerp(0f, glidePitch, input.Forward);
        targetPitch = Mathf.Lerp(targetPitch, divePitch, input.Dive);
        Pitch = Mathf.MoveTowards(Pitch, targetPitch, pitchResponse * dt);

        // 1b) Frenado / Air-brake: inclinación perpendicular a la dirección del flujo de aire (flare).
        float targetBrakePitch = brakePitchAngle * input.Brake;
        brakePitch = Mathf.MoveTowards(brakePitch, targetBrakePitch, brakePitchResponse * dt);

        // 2) Giro.
        yaw += input.Turn * turnRate * dt;

        // 3) Aletazo: UNO por pulsación (no en picado: con las alas plegadas no se aletea).
        //    Si pulsas a mitad de uno, el actual se termina más rápido y después empieza el siguiente.
        UpdateFlapState(input, dt);

        // 4) Fuerzas de avance y sustentación (todo en m/s²).
        flapMomentum = Mathf.MoveTowards(flapMomentum, 0f, flapMomentumDecay * dt);
        if (input.Dive >= 0.5f || input.Brake > 0.3f) flapMomentum = 0f;
        float momentumMult = 1f + flapMomentumBonus * flapMomentum;
        float flapForwardThrust = 0f;
        float liftAcceleration = 0f;

        // Sincronización aerodinámica: el golpe de ala (downstroke) genera la fuerza física
        // exactamente cuando las alas baten hacia abajo (entre 0.08 y 0.50 del ciclo).
        // Empieza a empujar en cuanto se pulsa (antes había ~0.09 s muertos al principio de cada aletazo).
        const float downstrokeStart = 0.0f;
        const float downstrokeEnd = 0.45f;

        if (isFlapping && flapProgress >= downstrokeStart && flapProgress <= downstrokeEnd)
        {
            float strokePhase = (flapProgress - downstrokeStart) / (downstrokeEnd - downstrokeStart);
            // Curva senoidal de potencia que alcanza su punto álgido en el centro de la batida
            float strokePower = Mathf.Sin(strokePhase * Mathf.PI);

            flapForwardThrust = flapForwardImpulse * momentumMult * pushStrength * flapThrustScale * strokePower * 1.6f;
            liftAcceleration = flapImpulse * flapLiftMultiplier * climbMultiplier * pushStrength * flapLiftScale * strokePower * 1.6f;
        }
        else if (flapPushTimeLeft > 0f)
        {
            float pushFraction = Mathf.Min(dt, flapPushTimeLeft) / dt; // para aleteos asistidos externos
            flapPushTimeLeft -= dt;
            flapForwardThrust = flapForwardImpulse * momentumMult * pushStrength / pushDuration * pushFraction;
            liftAcceleration = flapImpulse * flapLiftMultiplier * climbMultiplier * pushStrength / pushDuration * pushFraction;
        }

        // Alas abiertas aleteando dan empuje de crucero; planeando, en picado o frenando no.
        float flappingPosture = (1f - input.Forward) * (1f - input.Dive) * (1f - input.Brake);
        // Límite de velocidad aleteando: cerca de maxFlapSpeed el empuje de los aletazos se apaga suavemente.
        float flapSpeedFade = 1f - Mathf.InverseLerp(maxFlapSpeed * 0.8f, maxFlapSpeed, Speed);
        flapForwardThrust *= flapSpeedFade;
        float thrust = idleFlapThrust * flappingPosture + flapForwardThrust;

        // Gravedad según hacia dónde apunta el cuerpo: abajo acelera, arriba frena (con gravedad asistida tras suelo).
        // Se usa el ángulo de la TRAYECTORIA, no el del cuerpo: el morro que sube con cada aletazo es solo postura
        // y antes restaba velocidad en cada aletazo (por eso costaba subir).
        float pathPitch = Mathf.Clamp(Pitch - climbPitch * climbSteepness - brakePitch, -82f, 85f);
        float sinPitch = Mathf.Sin(pathPitch * Mathf.Deg2Rad);
        float gravity = effectiveGravity * sinPitch * (sinPitch > 0f ? downhillGravityScale : uphillGravityScale);

        // Rozamiento del aire según la postura: aleteando -> planeando -> picado + freno aerodinámico.
        float dragCoefficient = Mathf.Lerp(dragFlapping, dragGliding, input.Forward);
        dragCoefficient = Mathf.Lerp(dragCoefficient, dragDiving, input.Dive);
        dragCoefficient += dragBraking * input.Brake;
        float drag = dragCoefficient * Speed * Speed;

        float brakeDecel = brakeDeceleration * input.Brake;
        Acceleration = thrust + gravity - drag - brakeDecel;
        Speed = Mathf.Clamp(Speed + Acceleration * dt, minFlightSpeed, maxFlightSpeed);

        // 5) Subida: el empuje vertical del aletazo lucha contra la gravedad efectiva. Sin empuje, deja de subir enseguida.
        if (liftAcceleration > 0f)
        {
            float netLift = liftAcceleration - effectiveGravity * liftGravityScale;
            ClimbVelocity = Mathf.Clamp(ClimbVelocity + netLift * dt, 0f, maxClimbRate * climbMultiplier);
        }
        else if (input.Brake > 0.1f)
        {
            // El aleteo activo con alas extendidas frena la caída y sostiene al pájaro en el aire
            float targetBrakeLift = (brakeLift - effectiveGravity * 0.4f) * input.Brake;
            ClimbVelocity = Mathf.MoveTowards(ClimbVelocity, Mathf.Max(0f, targetBrakeLift), 8f * dt);
        }
        else
        {
            ClimbVelocity *= Mathf.Exp(-climbBrake * dt);
        }
        // Decaimiento exponencial con dt: el mismo resultado sea cual sea el Fixed Timestep.
        if (input.Dive > 0f) ClimbVelocity *= Mathf.Exp(-diveClimbDamping * input.Dive * dt);

        // 6) Inclinación del morro hacia arriba.
        // Se sincroniza con el aleteo para que el cuerpo apunte hacia arriba CON el aletazo,
        // evitando el desfase donde el pájaro sube primero y se inclina después.
        // Estabilizarse cuando el jugador lleva levelOffDelay segundos sin pulsar y no quedan aletazos en cola,
        // sin esperar a que termine la animación completa del aletazo.
        bool levelingOff = queuedFlaps == 0 && timeSinceFlapInput >= levelOffDelay;
        if (levelingOff)
            climbSteepness = Mathf.MoveTowards(climbSteepness, 0f, steepnessDecay * dt);
        if (input.Dive >= 0.5f) climbSteepness = 0f;

        float climbAmount = Mathf.Clamp01(ClimbVelocity / Mathf.Max(0.01f, climbRateForFullPitch * climbMultiplier));
        float normalClimbAngle = climbPitchAngle * climbAmount;
        float steepClimbAngle = maxSteepClimbAngle * climbSteepness;

        // Anticipación dinámica del golpe de ala: durante la batida el morro se eleva inmediatamente
        float activeFlapPitch = 0f;
        if (isFlapping)
        {
            float flapPitchPhase = Mathf.Sin(Mathf.Clamp01(flapProgress / 0.55f) * Mathf.PI);
            activeFlapPitch = climbPitchAngle * (0.75f + 0.25f * climbSteepness) * flapPitchPhase;
        }

        // Si se frena (S), limitar la subida para que la suma total (freno + subida) no sobrepase 80° (evita que la cámara se invierta)
        float maxAllowedClimb = Mathf.Max(0f, 80f - brakePitch);
        float baseClimbTarget = Mathf.Min(Mathf.Max(Mathf.Max(normalClimbAngle, steepClimbAngle), activeFlapPitch), maxSteepClimbAngle);
        float targetClimbPitch = Mathf.Min(baseClimbTarget, maxAllowedClimb);
        // Sube el morro a climbPitchResponse y lo baja (vuelta a horizontal) a levelOffPitchResponse.
        float climbPitchRate = targetClimbPitch < climbPitch ? levelOffPitchResponse : climbPitchResponse;
        climbPitch = Mathf.MoveTowards(climbPitch, targetClimbPitch, climbPitchRate * dt);

        // 7) Pérdida de sustentación: si va lento, cae (en el suelo no hay caída, y al aletear se amortigua)
        float stall = Mathf.InverseLerp(stallSpeedThreshold, minFlightSpeed, Speed);
        float sink = isTouchingSomething ? 0f : stall * stallSinkSpeed * (liftAcceleration > 0f ? 0.2f : 1f) * (1f - input.Brake * 0.85f);

        // Despegue desde el suelo: si el jugador aletea o hay impulso de subida en contacto con el suelo, elevarlo con fuerza
        if (isTouchingSomething && (isFlapping || liftAcceleration > 0f))
        {
            ClimbVelocity = Mathf.Max(ClimbVelocity, 9.5f);
            climbPitch = Mathf.Max(climbPitch, 32f);
            rb.position += Vector3.up * (3.5f * dt);
        }

        // 8) Aplicar al Rigidbody: el cuerpo apunta con BodyPitch; la trayectoria = avance + subida - caída.
        // Con la subida empinada, la velocidad de avance también apunta hacia arriba (sube de verdad, no solo mira).
        Quaternion pathRotation = Quaternion.Euler(Pitch - climbPitch * climbSteepness, yaw, 0f);
        rb.MoveRotation(Quaternion.Euler(BodyPitch, yaw, 0f));

        Vector3 forwardDir = pathRotation * Vector3.forward;
        Vector3 forwardHoriz = new Vector3(forwardDir.x, 0f, forwardDir.z);
        float horizMag = forwardHoriz.magnitude;
        float effectiveForwardSpeed = Speed;

        // Movimiento horizontal durante el Stall garantizado a un mínimo de 10 m/s
        if (horizMag > 0.05f && effectiveForwardSpeed * horizMag < stallMinHorizontalSpeed)
        {
            effectiveForwardSpeed = stallMinHorizontalSpeed / horizMag;
        }

        rb.linearVelocity = forwardDir * effectiveForwardSpeed + Vector3.up * (ClimbVelocity - sink);

        debugSpeed = Speed;
        debugAcceleration = Acceleration;
        debugClimbVelocity = ClimbVelocity;
        isTouchingSomething = false;
    }

    private void UpdateWaterSurface()
    {
        IsOnWater = false;
        Wildwing.Environment.WaterBody water = Wildwing.Environment.WaterBody.Instance;
        if (water == null) return;

        float minY = water.waterLevel + waterSurfaceClearance;
        Vector3 pos = rb.position;
        if (pos.y > minY) return;

        // Mantenerlo sobre la superficie y anular la caída; cuenta como "tocar algo" (despegue, enderezar morro...).
        pos.y = minY;
        rb.position = pos;
        if (rb.linearVelocity.y < 0f) rb.linearVelocity = new Vector3(rb.linearVelocity.x, 0f, rb.linearVelocity.z);
        IsOnWater = true;
        isTouchingSomething = true;
    }

    private void UpdateFlapState(BirdInput input, float dt)
    {
        if (input.Dive >= 0.5f)
        {
            queuedFlaps = 0;
            isFlapping = false;
            return;
        }

        timeSinceFlapInput = input.Flap ? 0f : timeSinceFlapInput + dt;

        if (input.Flap)
        {
            // Fuerza (0..1] y dirección del aletazo: teclado = 1 y normal; cámara = arco de los brazos y postura de las manos.
            nextFlapStrength = input.FlapStrength > 0f ? Mathf.Clamp01(input.FlapStrength) : 1f;
            AimScales(input, out nextFlapThrustScale, out nextFlapLiftScale);

            // Impulso inmediato de despegue si estamos tocando el terreno
            if (isTouchingSomething)
            {
                ClimbVelocity = Mathf.Max(ClimbVelocity, 8.5f);
                climbPitch = Mathf.Max(climbPitch, 28f);
                rb.position += Vector3.up * 0.15f;
            }

            if (!isFlapping) StartFlap(chained: false);
            else queuedFlaps = Mathf.Min(queuedFlaps + 1, Mathf.Max(1, maxQueuedFlaps));
        }

        if (!isFlapping) return;

        flapProgress += dt / Mathf.Max(0.05f, flapDuration) * FlapRateMultiplier;
        if (flapProgress >= 1f)
        {
            isFlapping = false;
            if (queuedFlaps > 0)
            {
                queuedFlaps--;
                StartFlap(chained: true);
            }
        }
    }

    private void StartFlap(bool chained)
    {
        isFlapping = true;
        flapProgress = 0f;
        pushStrength = nextFlapStrength;
        flapThrustScale = nextFlapThrustScale;
        flapLiftScale = nextFlapLiftScale;
        // Un aletazo más débil o más recto empina menos la subida; uno más fuerte o más vertical, más.
        climbSteepness = Mathf.Clamp01(climbSteepness + steepnessPerFlap * nextFlapStrength * nextFlapLiftScale);
        flapMomentum = Mathf.Clamp01(flapMomentum + flapMomentumPerFlap * nextFlapStrength * Mathf.Min(1f, nextFlapThrustScale));
        Flapped?.Invoke(chained);
    }

    /// <summary>
    /// Reparto avance/subida según la dirección del aletazo: 0 recto, 0.5 diagonal (= aletazo normal, 1 y 1), 1 vertical.
    /// Sin dirección (teclado) es el aletazo normal.
    /// </summary>
    private void AimScales(BirdInput input, out float thrustScale, out float liftScale)
    {
        if (!input.HasFlapAim)
        {
            thrustScale = 1f;
            liftScale = 1f;
            return;
        }
        float aim = Mathf.Clamp01(input.FlapAim);
        if (aim < 0.5f)
        {
            float k = aim / 0.5f;
            thrustScale = Mathf.Lerp(aimStraightThrust, 1f, k);
            liftScale = Mathf.Lerp(aimStraightLift, 1f, k);
        }
        else
        {
            float k = (aim - 0.5f) / 0.5f;
            thrustScale = Mathf.Lerp(1f, aimVerticalThrust, k);
            liftScale = Mathf.Lerp(1f, aimVerticalLift, k);
        }
    }

    private void OnCollisionEnter(Collision collision) => isTouchingSomething = true;
    private void OnCollisionStay(Collision collision) => isTouchingSomething = true;
}
