using System;
using UnityEngine;

/// <summary>
/// Velocidad de avance. NO se fija: sale de sumar fuerzas (aceleraciones) en cada paso:
///
///   aceleración = empuje de las alas + gravedad (según la inclinación) - rozamiento del aire - freno
///
///  - Empuje: volando normal las alas dan un empuje suave constante, y cada aletazo, un empujón extra.
///    Planeando o en picado no empujan.
///  - Gravedad: apuntando hacia abajo acelera; hacia arriba, frena.
///  - Rozamiento: crece con el cuadrado de la velocidad, así que hay una velocidad máxima natural. Depende de la
///    postura: alas abiertas frenan mucho; planeando o con las alas plegadas, poco.
///  - El impulso de un aro sustituye por un momento a todo lo anterior.
/// Por eso en picado gana mucha velocidad y al pasar a planear la conserva y la va perdiendo poco a poco.
/// </summary>
[Serializable]
public sealed class BirdAirspeed
{
    /// <summary>Aceleración (m/s²) con la que un impulso lleva al pájaro a su velocidad.</summary>
    public const float BoostAcceleration = 60f;

    [Header("Límites (m/s)")]
    [Tooltip("Velocidad al empezar.")]
    [SerializeField] private float startFlightSpeed = 35f;
    [Tooltip("Por debajo de esto no baja nunca (el pájaro no se para en el aire).")]
    [SerializeField] private float minFlightSpeed = 10f;
    [Tooltip("Tope de seguridad. Normalmente el rozamiento ya impide llegar aquí.")]
    [SerializeField] private float maxFlightSpeed = 110f;
    [Tooltip("Velocidad máxima (m/s) que se puede alcanzar solo aleteando. Al acercarse, el empuje de los aletazos se apaga suavemente. Algo menor que el picado.")]
    [SerializeField] private float maxFlapSpeed = 90f;
    [Tooltip("Velocidad horizontal mínima garantizada durante el stall o vuelo lento (m/s).")]
    [SerializeField] private float stallMinHorizontalSpeed = 10f;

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
    [Tooltip("Rozamiento aerodinámico extra al frenar.")]
    [SerializeField] private float dragBraking = 0.012f;
    [Tooltip("Deceleración máxima producida por el freno aerodinámico (m/s²).")]
    [SerializeField] private float brakeDeceleration = 28f;

    [Header("Gravedad")]
    [Tooltip("Cuánto acelera la gravedad al apuntar hacia abajo (1 = gravedad real). Más alto = picados más rápidos.")]
    [SerializeField] private float downhillGravityScale = 3f;
    [Tooltip("Cuánto frena la gravedad al subir apuntando hacia arriba (1 = gravedad real).")]
    [SerializeField] private float uphillGravityScale = 1f;

    [Header("Impulso de los aros")]
    [Tooltip("Segundos en los que el impulso se apaga al terminar, en vez de cortarse de golpe.")]
    [SerializeField] private float boostFadeTime = 0.6f;

    private float momentum; // 0..1, crece con cada aletazo seguido y se pierde despacio
    private float boostSpeed;
    private float boostTimeLeft;

    public float Speed { get; private set; }
    /// <summary>Aceleración de avance en el último paso (m/s²). Positiva = ganando velocidad.</summary>
    public float Acceleration { get; private set; }
    public float MinSpeed => minFlightSpeed;
    /// <summary>0 = velocidad mínima, 1 = máxima.</summary>
    public float Normalized => Mathf.InverseLerp(minFlightSpeed, maxFlightSpeed, Speed);
    public bool IsBoosted => boostTimeLeft > 0f;

    /// <summary>Vuelve a la velocidad inicial, sin impulsos.</summary>
    public void Reset()
    {
        Speed = startFlightSpeed;
        momentum = 0f;
        boostTimeLeft = 0f;
    }

    /// <summary>Acelera hasta <paramref name="speed"/> y la mantiene durante unos segundos.</summary>
    public void Boost(float speed, float duration)
    {
        boostSpeed = Mathf.Min(speed, maxFlightSpeed);
        boostTimeLeft = duration;
    }

    /// <summary>Cada aletazo seguido empuja más que el anterior.</summary>
    public void OnFlap() => momentum = Mathf.Clamp01(momentum + flapMomentumPerFlap);

    /// <summary>Ha chocado: pierde la velocidad que ya no lleva de verdad.</summary>
    public void LimitTo(float actualSpeed) =>
        Speed = Mathf.Max(stallMinHorizontalSpeed, Mathf.Min(Speed, Mathf.Max(stallMinHorizontalSpeed, actualSpeed)));

    /// <param name="flapPower">Fuerza del golpe de ala (0..1).</param>
    /// <param name="pathPitch">Inclinación de la trayectoria en grados (positiva = hacia abajo).</param>
    /// <param name="cargoDrag">Rozamiento extra por llevar carga (0.2 = +20 %). También resta fuerza a los aletazos.</param>
    public void Tick(in BirdInput input, float flapPower, float pathPitch, float gravity, float cargoDrag, float deltaTime)
    {
        momentum = Mathf.MoveTowards(momentum, 0f, flapMomentumDecay * deltaTime);
        if (input.Dive >= 0.5f || input.Brake > 0.3f) momentum = 0f;

        Acceleration = Thrust(input, flapPower, cargoDrag) + Downhill(pathPitch, gravity) - Drag(input, cargoDrag) - brakeDeceleration * input.Brake;
        if (IsBoosted) ApplyBoost(input.Brake > 0.3f, deltaTime);
        Speed = Mathf.Clamp(Speed + Acceleration * deltaTime, minFlightSpeed, maxFlightSpeed);
    }

    /// <summary>Velocidad en esa dirección. Cuando va lento, garantiza un mínimo en horizontal.</summary>
    public Vector3 Along(Vector3 direction)
    {
        float speed = Speed;
        float horizontal = new Vector3(direction.x, 0f, direction.z).magnitude;
        if (horizontal > 0.05f && speed * horizontal < stallMinHorizontalSpeed) speed = stallMinHorizontalSpeed / horizontal;
        return direction * speed;
    }

    private float Thrust(in BirdInput input, float flapPower, float cargoDrag)
    {
        // Alas abiertas aleteando dan empuje de crucero; planeando, en picado o frenando no.
        float cruise = (1f - input.Forward) * (1f - input.Dive) * (1f - input.Brake);

        // Cerca de maxFlapSpeed el empuje de los aletazos se apaga suavemente.
        float fade = 1f - Mathf.InverseLerp(maxFlapSpeed * 0.8f, maxFlapSpeed, Speed);
        float flap = flapForwardImpulse * (1f + flapMomentumBonus * momentum) * flapPower * 1.6f;
        flap *= fade * (1f - 0.5f * Mathf.Clamp01(cargoDrag));
        return idleFlapThrust * cruise + flap;
    }

    private float Downhill(float pathPitch, float gravity)
    {
        float slope = Mathf.Sin(pathPitch * Mathf.Deg2Rad);
        return gravity * slope * (slope > 0f ? downhillGravityScale : uphillGravityScale);
    }

    private float Drag(in BirdInput input, float cargoDrag)
    {
        float coefficient = Mathf.Lerp(dragFlapping, dragGliding, input.Forward);
        coefficient = Mathf.Lerp(coefficient, dragDiving, input.Dive);
        coefficient += dragBraking * input.Brake;
        return coefficient * (1f + cargoDrag) * Speed * Speed;
    }

    /// <summary>El impulso de un aro sustituye al rozamiento. Frenar lo anula.</summary>
    private void ApplyBoost(bool braking, float deltaTime)
    {
        boostTimeLeft = braking ? 0f : boostTimeLeft - deltaTime;
        float fade = Mathf.Clamp01(boostTimeLeft / Mathf.Max(0.01f, boostFadeTime));
        float gained = Mathf.MoveTowards(Speed, boostSpeed, BoostAcceleration * deltaTime) - Speed;
        Acceleration = Mathf.Max(Acceleration, Mathf.Lerp(Acceleration, gained / deltaTime, fade));
    }
}
