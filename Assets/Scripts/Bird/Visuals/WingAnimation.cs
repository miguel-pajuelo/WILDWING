using System;
using UnityEngine;
using Random = UnityEngine.Random;

/// <summary>
/// Mueve las alas con la única animación del modelo ("Fly"), usada de distintas formas según lo que haga el pájaro:
///  - Volando normal (sin pulsar nada): aleteo en bucle.
///  - Planeando (W): termina el aleteo en curso y se queda cerca de la pose de alas rectas, flexionando un poco
///    las alas y, de vez en cuando, metiendo una racha de aleteos.
///  - Aletazo (Espacio): un aleteo completo y rápido, a la vez que el del controlador; después vuelve a lo que tocara.
///  - Picado (Shift): alas en la pose más plegada.
///  - Frenando (S): aleteo rápido contra el aire.
/// Los cambios de velocidad de la animación son graduales, no de golpe.
///
/// CÓMO ENCONTRAR LAS POSES: dale a Play, pausa (⏸) y avanza frame a frame (⏭) mirando "Current Anim Time". Apunta el
/// valor cuando las alas estén rectas (Glide Pose Time) y cuando estén más pegadas al cuerpo (Dive Pose Time).
/// </summary>
[Serializable]
public sealed class WingAnimation
{
    private const float NoPose = -1f;

    [Header("Poses (0..1 dentro del ciclo de aleteo)")]
    [Tooltip("Momento del aleteo en que las alas están rectas/extendidas. Se usa al planear (W).")]
    [Range(0f, 1f)] [SerializeField] private float glidePoseTime = 0.25f;
    [Tooltip("Momento del aleteo en que las alas están más pegadas al cuerpo. Se usa en picado (Shift).")]
    [Range(0f, 1f)] [SerializeField] private float divePoseTime = 0.75f;
    [Tooltip("Momento del aleteo en que las alas están ARRIBA del todo. Cada pulsación de Espacio empieza el aletazo desde aquí, para que se vea un golpe de ala claro.")]
    [Range(0f, 1f)] [SerializeField] private float flapStartPoseTime = 0f;
    [Tooltip("Tiempo (s) de mezcla al saltar a esa pose al pulsar Espacio. Más bajo = más inmediato.")]
    [SerializeField] private float flapStartBlend = 0.08f;
    [Tooltip("Momento actual del ciclo de aleteo (solo lectura). Úsalo para encontrar las poses.")]
    [SerializeField] private float currentAnimTime;

    // La velocidad del aletazo (Espacio) no se ajusta aquí: sale de "Flap Duration" en BirdController.
    [Header("Velocidades (1 = la original de la animación)")]
    [Tooltip("Velocidad del aleteo volando normal.")]
    [SerializeField] private float normalFlapSpeed = 0.8f;
    [Tooltip("Velocidad de aleteo mientras frena con las alas extendidas.")]
    [SerializeField] private float brakeFlapSpeed = 1.35f;
    [Tooltip("Velocidad máxima a la que termina el aleteo en curso antes de quedarse en una pose.")]
    [SerializeField] private float settleSpeed = 1f;
    [Tooltip("Lo fuerte que frenan las alas al acercarse a la pose. Más bajo = frenada más larga y suave.")]
    [SerializeField] private float settleBraking = 2.5f;
    [Tooltip("Lo rápido que cambia la velocidad de la animación (más alto = cambios más bruscos).")]
    [SerializeField] private float animSpeedSmoothing = 8f;

    [Header("Planeo con vida (W)")]
    [Tooltip("Cuánto se mueven las alas alrededor de la pose de planeo (0..1 del ciclo). 0 = totalmente rígido.")]
    [Range(0f, 0.15f)] [SerializeField] private float glideFlexAmount = 0.04f;
    [Tooltip("Velocidad de esa flexión (ciclos por segundo).")]
    [SerializeField] private float glideFlexFrequency = 0.6f;
    [Tooltip("Segundos que tarda la flexión en llegar a su amplitud completa tras quedarse en la pose.")]
    [SerializeField] private float flexFadeInTime = 1.2f;
    [Tooltip("Cada cuántos segundos se tira el dado para meter una racha de aleteos al planear.")]
    [SerializeField] private float glideFlapCheckInterval = 1f;
    [Tooltip("Probabilidad (0..1) de que en cada tirada meta una racha de aleteos.")]
    [Range(0f, 1f)] [SerializeField] private float glideFlapChance = 0.5f;
    [Tooltip("Probabilidad relativa de que la racha sea de 1, 2 o 3 aleteos (no hace falta que sumen 1).")]
    [SerializeField] private float[] glideFlapCountWeights = { 0.40f, 0.35f, 0.25f };
    [Tooltip("Velocidad de los aleteos al planear (1 = velocidad original). Más bajo = más pausado.")]
    [SerializeField] private float glideFlapSpeed = 0.75f;

    private Animator animator;
    private BirdController bird;
    private float clipLength = 1f;
    private int flyState;

    private float lastSpeed;          // de la animación, la última vez que la llevaba Unity
    private float burstTimeLeft;      // de la racha de aleteos del planeo
    private float burstTimer;

    // Para quedarse en una pose movemos nosotros el tiempo de la animación (animator.speed = 0).
    private float heldPose = NoPose;
    private bool settling;            // llevando las alas hacia una pose
    private float settlingRate;       // ciclos por segundo
    private float flexTime;
    private float flexWeight;

    /// <summary>Momento del ciclo de aleteo (0..1).</summary>
    public float CycleTime => currentAnimTime;
    /// <summary>¿Se están moviendo de verdad las alas?</summary>
    public bool IsFlapping => heldPose < 0f && animator.speed > 0.3f;

    public void Initialize(Animator birdAnimator, BirdController controller)
    {
        animator = birdAnimator;
        bird = controller;
        AnimationClip[] clips = animator.runtimeAnimatorController != null ? animator.runtimeAnimatorController.animationClips : Array.Empty<AnimationClip>();
        if (clips.Length > 0) clipLength = clips[0].length;
    }

    /// <summary>Empieza un aletazo del jugador. Dura lo mismo que el del controlador, así encaja con el empuje y se encadena sin saltos.</summary>
    public void BeginFlap(bool chained)
    {
        burstTimeLeft = 0f;   // sustituye a la racha de planeo
        ReleasePose();

        // Primer aletazo: saltar suavemente a las alas arriba para que se vea un golpe de ala claro.
        // Encadenado: el anterior ya ha terminado con las alas arriba, así que sigue sin cortes.
        if (chained || flyState == 0) return;
        animator.speed = FlapSpeed;
        animator.CrossFadeInFixedTime(flyState, flapStartBlend, 0, flapStartPoseTime * clipLength);
    }

    public void Tick(in BirdInput input, float deltaTime)
    {
        AnimatorStateInfo state = animator.GetCurrentAnimatorStateInfo(0);
        flyState = state.fullPathHash;
        currentAnimTime = Mathf.Repeat(state.normalizedTime, 1f);

        bool braking = input.Brake > 0.2f;
        bool diving = input.Dive > 0.5f;
        bool gliding = input.Forward > 0.5f && !diving && !braking;
        TryGlideBurst(gliding, deltaTime);

        if (bird.IsFlapping) FollowFlap();
        else if (burstTimeLeft > 0f)
        {
            burstTimeLeft -= deltaTime;
            Play(glideFlapSpeed, deltaTime);
        }
        else if (braking) Play(brakeFlapSpeed, deltaTime);
        else if (diving) HoldPose(divePoseTime, 0f, deltaTime);
        else if (gliding) HoldPose(glidePoseTime, glideFlexAmount, deltaTime);
        else Play(normalFlapSpeed, deltaTime);
    }

    // ------------------------------------------------------------------ aleteo

    /// <summary>Velocidad de animación para que un ciclo dure lo mismo que el aletazo del controlador.</summary>
    private float FlapSpeed => clipLength / Mathf.Max(0.05f, bird.FlapDuration) * bird.FlapRateMultiplier;

    /// <summary>Lleva las alas exactamente por donde va el aletazo del controlador.</summary>
    private void FollowFlap()
    {
        float speed = FlapSpeed;
        if (!animator.IsInTransition(0))
        {
            float expected = Mathf.Repeat(flapStartPoseTime + bird.FlapProgress, 1f);
            float error = Mathf.Repeat(expected - currentAnimTime + 0.5f, 1f) - 0.5f;
            speed += error * clipLength * 2f;
        }
        animator.speed = lastSpeed = Mathf.Max(0f, speed);
    }

    private void Play(float speed, float deltaTime)
    {
        ReleasePose();
        animator.speed = lastSpeed = Mathf.Lerp(animator.speed, speed, 1f - Mathf.Exp(-animSpeedSmoothing * deltaTime));
    }

    /// <summary>Al planear, cada cierto tiempo puede dar unos aleteos sueltos. Es solo decorativo: no empujan.</summary>
    private void TryGlideBurst(bool gliding, float deltaTime)
    {
        if (!gliding) burstTimer = 0f;
        if (!gliding || burstTimeLeft > 0f || heldPose < 0f) return;

        burstTimer += deltaTime;
        if (burstTimer < glideFlapCheckInterval) return;
        burstTimer = 0f;
        if (Random.value >= glideFlapChance) return;
        burstTimeLeft = PickBurstLength() * clipLength / glideFlapSpeed;
        heldPose = NoPose;
    }

    /// <summary>Elige 1, 2 o 3 aleteos (o más) según los pesos de glideFlapCountWeights.</summary>
    private int PickBurstLength()
    {
        float total = 0f;
        foreach (float weight in glideFlapCountWeights) total += Mathf.Max(0f, weight);
        if (total <= 0f) return 1;

        float roll = Random.value * total;
        for (int i = 0; i < glideFlapCountWeights.Length; i++)
        {
            roll -= Mathf.Max(0f, glideFlapCountWeights[i]);
            if (roll <= 0f) return i + 1;
        }
        return glideFlapCountWeights.Length;
    }

    // ------------------------------------------------------------------ poses

    /// <summary>
    /// Lleva las alas hasta la pose frenando poco a poco (como quien va dejando de aletear) y luego se queda en ella,
    /// flexionando suavemente alrededor para que no parezca congelado.
    /// </summary>
    private void HoldPose(float pose, float flex, float deltaTime)
    {
        animator.speed = 0f;
        if (Mathf.Approximately(heldPose, pose)) Flex(pose, flex, deltaTime);
        else SettleInto(pose, deltaTime);
    }

    private void Flex(float pose, float amount, float deltaTime)
    {
        lastSpeed = 0f; // si pasa a otra pose, sale desde quieto
        flexTime += deltaTime;
        flexWeight = Mathf.MoveTowards(flexWeight, 1f, deltaTime / Mathf.Max(0.01f, flexFadeInTime)); // entra poco a poco
        float offset = Mathf.Sin(flexTime * glideFlexFrequency * 2f * Mathf.PI) * amount * flexWeight;
        animator.Play(flyState, 0, Mathf.Repeat(pose + offset, 1f));
    }

    private void SettleInto(float pose, float deltaTime)
    {
        if (!settling)
        {
            settling = true;
            heldPose = NoPose;
            settlingRate = lastSpeed / clipLength; // parte de la velocidad que tuviera, sin saltos
        }

        // Cuánto ciclo falta hasta la pose (siempre hacia delante, las alas no van marcha atrás).
        float remaining = Mathf.Repeat(pose - currentAnimTime, 1f);

        // Velocidad normal mientras queda lejos, y frenando en proporción a lo que falta al acercarse.
        float targetRate = Mathf.Min(settleSpeed / clipLength, remaining * settleBraking);
        settlingRate = Mathf.Lerp(settlingRate, targetRate, 1f - Mathf.Exp(-animSpeedSmoothing * deltaTime));

        float step = Mathf.Min(settlingRate * deltaTime, remaining);
        animator.Play(flyState, 0, Mathf.Repeat(currentAnimTime + step, 1f));
        if (remaining - step >= 0.003f) return;

        heldPose = pose;
        settling = false;
        flexTime = 0f;
        flexWeight = 0f;
    }

    /// <summary>Al volver a aletear tras una pose, arranca desde la velocidad a la que iba (sin tirón).</summary>
    private void ReleasePose()
    {
        if (settling) animator.speed = settlingRate * clipLength;
        settling = false;
        heldPose = NoPose;
    }
}
