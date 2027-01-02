using System;
using UnityEngine;

/// <summary>
/// Velocidad vertical, aparte de la de avance: lo que sube con cada aletazo y lo que cae cuando va tan lento que las alas
/// ya no lo sostienen.
/// </summary>
[Serializable]
public sealed class BirdClimb
{
    [Header("Subida de los aletazos")]
    [Tooltip("Multiplica la subida de los aletazos (impulso, subida máxima y ángulo).")]
    [SerializeField] private float climbMultiplier = 10f;
    [Tooltip("Velocidad vertical (m/s) que añade cada aletazo (antes de restar la gravedad), x Climb Multiplier.")]
    [SerializeField] private float flapImpulse = 2.5f;
    [Tooltip("Multiplicador de lo que sube el pájaro con cada aletazo (solo afecta a la subida, no al avance).")]
    [SerializeField] private float flapLiftMultiplier = 3f;
    [Tooltip("Gravedad contra la que lucha el empuje vertical de cada aletazo (1 = gravedad real).")]
    [SerializeField] private float liftGravityScale = 1f;
    [Tooltip("Velocidad máxima de subida (m/s), x Climb Multiplier.")]
    [SerializeField] private float maxClimbRate = 4.5f;
    [Tooltip("Velocidad de subida (m/s) a partir de la cual el morro llega al ángulo completo. Más bajo = se inclina antes.")]
    [SerializeField] private float climbRateForFullPitch = 1.5f;

    [Header("Cómo deja de subir")]
    [Tooltip("Lo rápido que deja de subir cuando termina el empuje del aletazo. Más bajo = subida más suave y prolongada.")]
    [SerializeField] private float climbBrake = 3f;
    [Tooltip("Lo rápido (1/s) que el picado anula la velocidad de subida. Independiente del paso de física.")]
    [SerializeField] private float diveClimbDamping = 25f;
    [Tooltip("Sustentación vertical durante el frenado producida por el aleteo contra el aire.")]
    [SerializeField] private float brakeLift = 6.5f;

    [Header("Pérdida de sustentación")]
    [Tooltip("Por debajo de esta velocidad las alas no sostienen bien y empieza a caer.")]
    [SerializeField] private float stallSpeedThreshold = 12f;
    [Tooltip("Velocidad de caída (m/s) cuando va a la velocidad mínima.")]
    [SerializeField] private float stallSinkSpeed = 10f;

    /// <summary>Velocidad de subida por los aletazos (m/s).</summary>
    public float Velocity { get; private set; }
    /// <summary>Cuánto tiene que levantar el morro por ir subiendo (0..1).</summary>
    public float Steepness => Mathf.Clamp01(Velocity / Mathf.Max(0.01f, climbRateForFullPitch * climbMultiplier));

    public void Reset() => Velocity = 0f;

    /// <summary>Despegue: sube como mínimo a esa velocidad.</summary>
    public void Ensure(float velocity) => Velocity = Mathf.Max(Velocity, velocity);

    /// <param name="flapPower">Fuerza del golpe de ala (0..1).</param>
    public void Tick(in BirdInput input, float flapPower, float gravity, float deltaTime)
    {
        if (flapPower > 0f)
        {
            // El empuje vertical del aletazo lucha contra la gravedad.
            float lift = flapImpulse * flapLiftMultiplier * climbMultiplier * flapPower * 1.6f;
            float net = lift - gravity * liftGravityScale;
            Velocity = Mathf.Clamp(Velocity + net * deltaTime, 0f, maxClimbRate * climbMultiplier);
        }
        else if (input.Brake > 0.1f)
        {
            // El aleteo activo con alas extendidas frena la caída y sostiene al pájaro en el aire
            float target = (brakeLift - gravity * 0.4f) * input.Brake;
            Velocity = Mathf.MoveTowards(Velocity, Mathf.Max(0f, target), 8f * deltaTime);
        }
        else
        {
            Velocity *= Mathf.Exp(-climbBrake * deltaTime);
        }

        // Decaimiento exponencial con deltaTime: el mismo resultado sea cual sea el Fixed Timestep.
        if (input.Dive > 0f) Velocity *= Mathf.Exp(-diveClimbDamping * input.Dive * deltaTime);
    }

    /// <summary>Velocidad de caída (m/s) por ir demasiado lento. Aletear o frenar la amortigua.</summary>
    public float SinkSpeed(in BirdInput input, float flapPower, BirdAirspeed airspeed)
    {
        float stall = Mathf.InverseLerp(stallSpeedThreshold, airspeed.MinSpeed, airspeed.Speed);
        return stall * stallSinkSpeed * (flapPower > 0f ? 0.2f : 1f) * (1f - input.Brake * 0.85f);
    }
}
