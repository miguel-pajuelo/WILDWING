using System;
using UnityEngine;

/// <summary>
/// Física de vuelo del pájaro (estilo arcade):
///  - Sin pulsar nada: vuela aleteando, recto y a velocidad lenta (flySpeed), sin perder altura.
///  - W (planear): alas quietas, va más rápido (glideSpeed) y baja muy suavemente.
///  - Aletazo (Espacio): cada uno da un impulso hacia arriba que se va apagando.
///  - Shift (picado): el morro baja mucho y la gravedad le acelera; al salir conserva la inercia.
///  - A / D: gira.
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

    [Header("Velocidad (m/s)")]
    [Tooltip("Velocidad volando normal, aleteando, sin pulsar nada.")]
    [SerializeField] private float flySpeed = 7f;
    [Tooltip("Velocidad planeando (W).")]
    [SerializeField] private float glideSpeed = 14f;
    [SerializeField] private float minSpeed = 2f;
    [SerializeField] private float maxSpeed = 25f;
    [Tooltip("Multiplica la gravedad que acelera al pájaro cuando apunta hacia abajo (picado). 1 = gravedad real.")]
    [Range(0f, 1f)] [SerializeField] private float gravityMultiplier = 0.4f;
    [Tooltip("Lo rápido (m/s²) que la velocidad vuelve a su objetivo (acelerar al planear, frenar tras un picado).")]
    [SerializeField] private float speedChangeRate = 3f;

    [Header("Ángulo del morro (grados, positivo = hacia abajo)")]
    [Tooltip("Inclinación al planear: un poco hacia abajo, así pierde altura poco a poco.")]
    [SerializeField] private float glidePitch = 2.5f;
    [SerializeField] private float divePitch = 45f;
    [Tooltip("Velocidad a la que el morro alcanza el ángulo objetivo (grados/s).")]
    [SerializeField] private float pitchResponse = 90f;

    [Header("Giro")]
    [Tooltip("Grados por segundo a giro máximo.")]
    [SerializeField] private float turnRate = 90f;

    [Header("Aletazo")]
    [Tooltip("Duración (s) de un aletazo completo. La animación se adapta a este tiempo. " +
             "Manteniendo Espacio se encadena uno tras otro. Más alto = aleteo más lento y pausado.")]
    [SerializeField] private float flapDuration = 1.1f;
    [Tooltip("Velocidad vertical (m/s) que añade cada aletazo en total.")]
    [SerializeField] private float flapImpulse = 2.5f;
    [Tooltip("Parte del aletazo (0..1) durante la que empuja hacia arriba (el golpe de ala hacia abajo).")]
    [Range(0.1f, 1f)] [SerializeField] private float flapPushFraction = 0.6f;
    [Tooltip("Velocidad extra hacia delante que da cada aletazo.")]
    [SerializeField] private float flapSpeedBoost = 0.5f;
    [Tooltip("Velocidad máxima de subida (m/s).")]
    [SerializeField] private float maxClimbRate = 4.5f;
    [Tooltip("Lo rápido que se apaga el impulso hacia arriba al dejar de aletear (más alto = deja de subir antes).")]
    [SerializeField] private float climbDamping = 0.8f;

    private Rigidbody rb;
    private float yaw;
    private float lastFlapTime = -999f;
    private float flapPushTimeLeft;
    private float pushDuration = 1f;
    private float pushStrength = 1f;
    private bool isTouchingSomething;

    // --- Estado público (lo usan BirdVisuals, la cámara, la UI...) ---
    public float Speed { get; private set; }
    public float Pitch { get; private set; }
    /// <summary>Velocidad vertical extra por los aletazos (m/s, positiva = subiendo).</summary>
    public float ClimbVelocity { get; private set; }
    public BirdInput CurrentInput { get; private set; }
    public float NormalizedSpeed => Mathf.InverseLerp(minSpeed, maxSpeed, Speed);
    /// <summary>Duración de un aletazo (s). BirdVisuals la usa para ajustar la animación.</summary>
    public float FlapDuration => flapDuration;

    /// <summary>Se lanza cada vez que el pájaro da un aletazo (para animación, sonido...).</summary>
    public event Action Flapped;

    /// <summary>Permite cambiar la fuente de control en tiempo de ejecución (p. ej. teclado -> cámara).</summary>
    public void SetInputSource(BirdInputSource source) => inputSource = source;

    /// <summary>
    /// Empuje hacia arriba de un aleteo.
    /// strength: 1 = aletazo normal, 0.4 = un 40% (p. ej. los aleteos sueltos al planear).
    /// cycleDuration: lo que dura ese aleteo; empuja durante la parte flapPushFraction.
    /// </summary>
    public void AddLift(float strength, float cycleDuration)
    {
        if (CurrentInput.Dive >= 0.5f) return; // en picado no se aletea
        pushStrength = Mathf.Max(0f, strength);
        pushDuration = Mathf.Max(0.05f, cycleDuration * flapPushFraction);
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
        Speed = flySpeed;
    }

    private void FixedUpdate()
    {
        float dt = Time.fixedDeltaTime;
        BirdInput input = inputSource != null ? inputSource.ReadInput() : BirdInput.None;
        input.Forward = Mathf.Clamp01(input.Forward);
        input.Dive = Mathf.Clamp01(input.Dive);
        input.Turn = Mathf.Clamp(input.Turn, -1f, 1f);
        CurrentInput = input;

        // Si nos hemos chocado, la velocidad real es menor que la que creíamos llevar.
        if (isTouchingSomething)
            Speed = Mathf.Min(Speed, Mathf.Max(0f, Vector3.Dot(rb.linearVelocity, transform.forward)));

        // 1) Ángulo del morro: recto (aleteando) -> algo abajo (planeo) -> muy abajo (picado).
        float targetPitch = Mathf.Lerp(0f, glidePitch, input.Forward);
        targetPitch = Mathf.Lerp(targetPitch, divePitch, input.Dive);
        Pitch = Mathf.MoveTowards(Pitch, targetPitch, pitchResponse * dt);

        // 2) Giro.
        yaw += input.Turn * turnRate * dt;

        // 3) Aletazo: impulso hacia arriba (no en picado: con las alas plegadas no se aletea).
        //    Un aletazo nuevo solo empieza cuando ha terminado el anterior (mantener = encadenar).
        if (input.Flap && input.Dive < 0.5f && Time.time - lastFlapTime >= flapDuration)
        {
            lastFlapTime = Time.time;
            AddLift(1f, flapDuration);
            Flapped?.Invoke();
        }

        // El empuje se reparte durante el golpe de ala hacia abajo, no de golpe.
        if (flapPushTimeLeft > 0f)
        {
            float push = Mathf.Min(dt, flapPushTimeLeft) / pushDuration;
            flapPushTimeLeft -= dt;
            ClimbVelocity = Mathf.Min(Mathf.Max(ClimbVelocity, 0f) + flapImpulse * pushStrength * push, maxClimbRate);
            Speed += flapSpeedBoost * pushStrength * push;
        }
        else
        {
            ClimbVelocity *= Mathf.Exp(-climbDamping * dt); // el impulso se va apagando
        }
        if (input.Dive > 0f) ClimbVelocity *= 1f - input.Dive;

        // 4) Velocidad: la gravedad acelera al apuntar hacia abajo; luego tiende a su velocidad objetivo.
        Speed += Physics.gravity.magnitude * gravityMultiplier * Mathf.Sin(Pitch * Mathf.Deg2Rad) * dt;
        float targetSpeed = Mathf.Lerp(flySpeed, glideSpeed, input.Forward);
        Speed = Mathf.MoveTowards(Speed, targetSpeed, speedChangeRate * dt);
        Speed = Mathf.Clamp(Speed, minSpeed, maxSpeed);

        // 5) Aplicar al Rigidbody.
        Quaternion rotation = Quaternion.Euler(Pitch, yaw, 0f);
        rb.MoveRotation(rotation);
        rb.linearVelocity = rotation * Vector3.forward * Speed + Vector3.up * ClimbVelocity;

        isTouchingSomething = false;
    }

    private void OnCollisionStay(Collision collision) => isTouchingSomething = true;
}
