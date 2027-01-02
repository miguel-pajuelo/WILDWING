using System;
using UnityEngine;

/// <summary>
/// Hacia dónde apunta el pájaro: rumbo e inclinación del morro. Separa la postura del cuerpo de la trayectoria: el morro
/// que se levanta con cada aletazo o al frenar es solo postura, y solo aletear seguido inclina de verdad el vuelo hacia arriba.
/// Ángulos en grados; positivo = hacia abajo.
/// </summary>
[Serializable]
public sealed class BirdPosture
{
    [Header("Giro")]
    [Tooltip("Grados por segundo a giro máximo.")]
    [SerializeField] private float turnRate = 90f;

    [Header("Planeo y picado")]
    [Tooltip("Inclinación al planear: un poco hacia abajo, así pierde altura poco a poco.")]
    [SerializeField] private float glidePitch = 2.5f;
    [SerializeField] private float divePitch = 45f;
    [Tooltip("Velocidad a la que el morro alcanza el ángulo objetivo (grados/s).")]
    [SerializeField] private float pitchResponse = 90f;

    [Header("Subida")]
    [Tooltip("Ángulo de morro hacia arriba (grados) cuando sube con fuerza. Es el equivalente a Dive Pitch pero hacia arriba.")]
    [SerializeField] private float climbPitchAngle = 40f;
    [Tooltip("Velocidad a la que el morro sube al empezar a subir (grados/s).")]
    [SerializeField] private float climbPitchResponse = 160f;
    [Tooltip("Velocidad (grados/s) a la que BAJA el morro hacia horizontal al dejar de subir. Más alto = se estabiliza antes.")]
    [SerializeField] private float levelOffPitchResponse = 300f;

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

    [Header("Frenado / Air-Brake (S)")]
    [Tooltip("Ángulo de morro hacia arriba al frenar (grados, perpendicular al avance).")]
    [SerializeField] private float brakePitchAngle = 75f;
    [Tooltip("Velocidad de respuesta para entrar y salir de la postura de frenado (grados/s).")]
    [SerializeField] private float brakePitchResponse = 140f;

    private float yaw;
    private float climbPitch;  // lo que levanta el morro por estar subiendo (>= 0)
    private float steepness;   // 0..1, crece con cada aletazo seguido

    /// <summary>Inclinación de la trayectoria por planeo o picado.</summary>
    public float Pitch { get; private set; }
    /// <summary>Lo que levanta el morro por frenar (>= 0).</summary>
    public float BrakePitch { get; private set; }
    /// <summary>Inclinación real del cuerpo, limitada para no invertirse hacia atrás.</summary>
    public float BodyPitch => Mathf.Clamp(Pitch - climbPitch - BrakePitch, -82f, 85f);
    /// <summary>Inclinación con la que la gravedad acelera o frena al pájaro: no cuenta el morro que sube con cada aletazo.</summary>
    public float PathPitch => Mathf.Clamp(Pitch - climbPitch * steepness - BrakePitch, -82f, 85f);

    public Quaternion BodyRotation => Quaternion.Euler(BodyPitch, yaw, 0f);
    /// <summary>Hacia dónde avanza. Con la subida empinada también apunta hacia arriba: sube de verdad, no solo mira.</summary>
    public Vector3 PathDirection => Quaternion.Euler(Pitch - climbPitch * steepness, yaw, 0f) * Vector3.forward;

    /// <summary>Nivelado y mirando a ese rumbo.</summary>
    public void Reset(float yawDegrees)
    {
        yaw = yawDegrees;
        Pitch = 0f;
        climbPitch = 0f;
        steepness = 0f;
        BrakePitch = 0f;
    }

    /// <summary>Endereza el morro si apunta hacia abajo contra el suelo.</summary>
    public void LiftFromGround(float deltaTime)
    {
        if (Pitch > 0f) Pitch = Mathf.MoveTowards(Pitch, 0f, 180f * deltaTime);
    }

    /// <summary>Levanta el morro al menos esos grados.</summary>
    public void EnsureClimb(float degrees) => climbPitch = Mathf.Max(climbPitch, degrees);

    public void OnFlap() => steepness = Mathf.Clamp01(steepness + steepnessPerFlap);

    /// <summary>Giro, planeo, picado y freno: lo que manda el jugador.</summary>
    public void Steer(in BirdInput input, float deltaTime)
    {
        // Recto (aleteando) -> algo abajo (planeo) -> muy abajo (picado).
        float target = Mathf.Lerp(Mathf.Lerp(0f, glidePitch, input.Forward), divePitch, input.Dive);
        Pitch = Mathf.MoveTowards(Pitch, target, pitchResponse * deltaTime);
        BrakePitch = Mathf.MoveTowards(BrakePitch, brakePitchAngle * input.Brake, brakePitchResponse * deltaTime);
        yaw += input.Turn * turnRate * deltaTime;
    }

    /// <summary>Levanta el morro con los aletazos y la subida.</summary>
    /// <param name="climbing">Cuánto está subiendo (0..1).</param>
    public void RaiseNose(in BirdInput input, WingBeat wings, float climbing, float deltaTime)
    {
        // Se estabiliza poco después de dejar de pulsar, sin esperar a que termine la animación del aletazo.
        if (wings.HasStoppedFor(levelOffDelay)) steepness = Mathf.MoveTowards(steepness, 0f, steepnessDecay * deltaTime);
        if (input.Dive >= 0.5f) steepness = 0f;

        float target = Mathf.Max(Mathf.Max(climbPitchAngle * climbing, maxSteepClimbAngle * steepness), FlapPitch(wings));
        target = Mathf.Min(target, maxSteepClimbAngle);
        // La suma de freno y subida no pasa de 80°: más allá, la cámara se daría la vuelta.
        target = Mathf.Min(target, Mathf.Max(0f, 80f - BrakePitch));
        climbPitch = Mathf.MoveTowards(climbPitch, target, (target < climbPitch ? levelOffPitchResponse : climbPitchResponse) * deltaTime);
    }

    /// <summary>El morro se levanta CON el golpe de ala: si no, el pájaro subiría primero y se inclinaría después.</summary>
    private float FlapPitch(WingBeat wings)
    {
        if (!wings.IsActive) return 0f;
        float phase = Mathf.Sin(Mathf.Clamp01(wings.Progress / 0.55f) * Mathf.PI);
        return climbPitchAngle * (0.75f + 0.25f * steepness) * phase;
    }
}
