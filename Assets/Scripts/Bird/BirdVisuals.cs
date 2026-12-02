using UnityEngine;

/// <summary>
/// Parte visual del pájaro, separada de la física. Usa la única animación del modelo ("Fly")
/// de distintas formas según lo que haga el pájaro:
///  - Volando normal (sin pulsar nada): aleteo en bucle.
///  - Planeando (W): termina el aleteo en curso y se queda cerca de la pose de alas rectas,
///    flexionando un poco las alas y, de vez en cuando, metiendo un aleteo suelto.
///  - Aletazo (Espacio): un aleteo completo y rápido; después vuelve a lo que tocara.
///  - Picado (Shift): alas en la pose más plegada.
/// Para que no se vea rígido, además:
///  - El cuerpo sube y baja con cada aleteo (como los pájaros de verdad).
///  - Pequeñas turbulencias aleatorias (balanceo y cabeceo suaves).
///  - Se inclina al girar (el morro al subir lo levanta BirdController).
///  - Los cambios de velocidad de la animación son graduales, no de golpe.
///
/// Va en el objeto "Player" junto a BirdController. Solo toca el modelo hijo, nunca el Player.
///
/// CÓMO ENCONTRAR LAS POSES: dale a Play, pausa (⏸) y avanza frame a frame (⏭) mirando
/// "Current Anim Time". Apunta el valor cuando las alas estén rectas (Glide Pose Time)
/// y cuando estén más pegadas al cuerpo (Dive Pose Time).
/// </summary>
[RequireComponent(typeof(BirdController))]
public class BirdVisuals : MonoBehaviour
{
    [Header("Referencias (si se dejan vacías se buscan solas)")]
    [Tooltip("Animator del modelo (el de 01BirdPrefab).")]
    [SerializeField] private Animator animator;
    [Tooltip("Transform del modelo que se mueve/inclina (por defecto, el del Animator).")]
    [SerializeField] private Transform model;

    [Header("Poses (0..1 dentro del ciclo de aleteo)")]
    [Tooltip("Momento del aleteo en que las alas están rectas/extendidas. Se usa al planear (W).")]
    [Range(0f, 1f)] [SerializeField] private float glidePoseTime = 0.25f;
    [Tooltip("Momento del aleteo en que las alas están más pegadas al cuerpo. Se usa en picado (Shift).")]
    [Range(0f, 1f)] [SerializeField] private float divePoseTime = 0.75f;
    [Tooltip("Momento del aleteo en que las alas están ARRIBA del todo. Cada pulsación de Espacio empieza el aletazo desde aquí, para que se vea un golpe de ala claro.")]
    [Range(0f, 1f)] [SerializeField] private float flapStartPoseTime = 0f;
    [Tooltip("Tiempo (s) de mezcla al saltar a esa pose al pulsar Espacio. Más bajo = más inmediato.")]
    [SerializeField] private float flapStartBlend = 0.08f;

    [Header("Velocidades de la animación")]
    [Tooltip("Velocidad del aleteo volando normal (1 = velocidad original de la animación).")]
    [SerializeField] private float normalFlapSpeed = 0.8f;
    // La velocidad del aletazo (Espacio) no se ajusta aquí: sale de "Flap Duration" en BirdController.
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
    [Tooltip("Cuánto hace subir cada uno de esos aleteos comparado con un aletazo normal (0.4 = 40%). 0 = solo visual.")]
    [Range(0f, 1f)] [SerializeField] private float glideFlapLift = 0.4f;

    [Header("Movimiento del cuerpo")]
    [Tooltip("Cuánto sube y baja el cuerpo con cada aleteo (metros).")]
    [SerializeField] private float flapBobHeight = 0.08f;
    [Tooltip("Desfase del sube-baja respecto al aleteo (0..1). Ajústalo si el cuerpo baja cuando debería subir.")]
    [Range(0f, 1f)] [SerializeField] private float flapBobPhase = 0f;
    [Tooltip("Balanceo/cabeceo aleatorio por turbulencias (grados).")]
    [SerializeField] private float turbulenceAngle = 2.5f;
    [Tooltip("Velocidad de las turbulencias.")]
    [SerializeField] private float turbulenceFrequency = 0.5f;

    [Header("Inclinación")]
    [SerializeField] private float maxBankAngle = 40f;
    [SerializeField] private float bankSmoothing = 4f;

    [Header("Frenado / Air-Brake")]
    [Tooltip("Velocidad de aleteo mientras frena con las alas extendidas (1 = velocidad original).")]
    [SerializeField] private float brakeFlapSpeed = 1.35f;
    [Tooltip("Vibración de las alas y cuerpo por la resistencia del aire durante el frenado.")]
    [SerializeField] private float brakeFlutterIntensity = 2.5f;

    [Header("Alas plegadas en picado (Shift)")]
    [Tooltip("Hueso raíz del ala izquierda. Si se deja vacío se busca 'Wing.Left' dentro del modelo.")]
    [SerializeField] private Transform leftWingRoot;
    [Tooltip("Hueso raíz del ala derecha. Si se deja vacío se busca 'Wing.Right' dentro del modelo.")]
    [SerializeField] private Transform rightWingRoot;
    [Tooltip("Cuánto se pliegan las alas en picado (0 = nada, 1 = pegadas del todo al cuerpo).")]
    [Range(0f, 1f)] [SerializeField] private float diveFoldAmount = 1f;
    [Tooltip("Ángulo de las alas plegadas hacia fuera respecto a la cola (grados). 0 = totalmente pegadas.")]
    [Range(0f, 45f)] [SerializeField] private float foldedOutwardAngle = 8f;
    [Tooltip("Ángulo de las alas plegadas hacia arriba (+) o abajo (-) respecto al cuerpo (grados).")]
    [Range(-45f, 45f)] [SerializeField] private float foldedVerticalAngle = 5f;
    [Tooltip("Lo rápido que se pliegan/despliegan las alas (más alto = más rápido).")]
    [SerializeField] private float foldSmoothing = 5f;

    [Header("Depuración (solo lectura)")]
    [Tooltip("Momento actual del ciclo de aleteo (0..1). Úsalo para encontrar las poses.")]
    [SerializeField] private float currentAnimTime;

    private BirdController controller;
    private Quaternion modelBaseRotation;
    private Vector3 modelBasePosition;
    private float currentBank;
    private float bobWeight;
    private float foldWeight;
    private float noiseSeed;

    private float clipLength = 1f;
    private float strokeTimeLeft;
    private float strokeSpeed;
    private float glideFlapTimer;
    private int burstCyclesLeft;      // aleteos de la racha de planeo que aún tienen que empujar
    private float burstCycleTimer;
    private float burstCycleDuration;
    private int flyStateHash;
    private float heldPose = -1f;   // < 0 = no está sujeto a ninguna pose
    private float flexTime;
    private float flexWeight;
    private bool settling;          // llevando las alas hacia una pose
    private float manualCyclesPerSecond;
    private float currentAnimSpeedBeforeManual;

    private void Awake()
    {
        controller = GetComponent<BirdController>();
        if (animator == null) animator = GetComponentInChildren<Animator>();
        if (model == null && animator != null) model = animator.transform;
        if (model != null)
        {
            // El modelo visual (01BirdPrefab) debe estar centrado en el Player (0, 0, 0).
            // Si en el editor de Unity se movió o desalineó accidentalmente, lo corregimos a cero de forma automática.
            if (model.localPosition.sqrMagnitude > 0.5f)
            {
                Debug.LogWarning($"[BirdVisuals] Corrigiendo posición desalineada del modelo visual ({model.localPosition}) a Vector3.zero.", this);
                model.localPosition = Vector3.zero;
            }

            modelBaseRotation = model.localRotation; // respeta la rotación que le diste al modelo
            modelBasePosition = model.localPosition;
        }

        if (animator != null && animator.runtimeAnimatorController != null
            && animator.runtimeAnimatorController.animationClips.Length > 0)
            clipLength = animator.runtimeAnimatorController.animationClips[0].length;

        noiseSeed = Random.value * 100f;

        if (model != null)
        {
            if (leftWingRoot == null) leftWingRoot = FindDeep(model, "Wing.Left");
            if (rightWingRoot == null) rightWingRoot = FindDeep(model, "Wing.Right");
            if (leftWingRoot == null || rightWingRoot == null)
                Debug.LogWarning("BirdVisuals: no encuentro los huesos de las alas; asígnalos a mano para plegarlas en picado.", this);
        }
    }

    private void OnEnable() { if (controller != null) controller.Flapped += OnFlapped; }
    private void OnDisable() { if (controller != null) controller.Flapped -= OnFlapped; }

    // Un aletazo dura exactamente FlapDuration, así encaja con el empuje y se encadena sin saltos.
    private void OnFlapped(bool chained)
    {
        burstCyclesLeft = 0;   // un aletazo del jugador sustituye a la racha de planeo
        strokeTimeLeft = 0f;
        LeaveManualControl();

        // Primer aletazo: saltar suavemente a las alas arriba para que se vea un golpe de ala claro.
        // Encadenado: el anterior ya ha terminado con las alas arriba, así que sigue sin cortes.
        if (!chained && animator != null && flyStateHash != 0)
        {
            animator.speed = PlayerFlapAnimSpeed();
            animator.CrossFadeInFixedTime(flyStateHash, flapStartBlend, 0, flapStartPoseTime * clipLength);
        }
    }

    /// <summary>Velocidad de animación para que un ciclo dure lo mismo que el aletazo del controlador.</summary>
    private float PlayerFlapAnimSpeed() =>
        clipLength / Mathf.Max(0.05f, controller.FlapDuration) * controller.FlapRateMultiplier;

    /// <summary>Racha de aleteos al planear: animación + un empujón pequeño por cada aleteo.</summary>
    private void StartGlideBurst(int cycles)
    {
        StartStroke(glideFlapSpeed, cycles);
        burstCyclesLeft = cycles;
        burstCycleDuration = clipLength / glideFlapSpeed;
        burstCycleTimer = 0f; // el primer aleteo empuja ya
    }

    private void UpdateGlideBurstLift(float dt)
    {
        if (burstCyclesLeft <= 0) return;
        burstCycleTimer -= dt;
        if (burstCycleTimer > 0f) return;

        // Aleteos sueltos al planear: solo decorativos, ya no empujan ni hacen subir al pájaro.
        burstCyclesLeft--;
        burstCycleTimer = burstCycleDuration;
    }

    /// <summary>Hace 'cycles' ciclos completos de aleteo seguidos a la velocidad indicada.</summary>
    private void StartStroke(float speed, int cycles)
    {
        strokeSpeed = speed;
        strokeTimeLeft = cycles * clipLength / speed;
        heldPose = -1f;
    }

    /// <summary>Elige 1, 2 o 3 (o más) según los pesos de glideFlapCountWeights.</summary>
    private int PickGlideFlapCount()
    {
        if (glideFlapCountWeights == null || glideFlapCountWeights.Length == 0) return 1;

        float total = 0f;
        foreach (float w in glideFlapCountWeights) total += Mathf.Max(0f, w);
        if (total <= 0f) return 1;

        float r = Random.value * total;
        for (int i = 0; i < glideFlapCountWeights.Length; i++)
        {
            r -= Mathf.Max(0f, glideFlapCountWeights[i]);
            if (r <= 0f) return i + 1;
        }
        return glideFlapCountWeights.Length;
    }

    private void Update()
    {
        BirdInput input = controller.CurrentInput;
        float dt = Time.deltaTime;

        UpdateWingAnimation(input, dt);
        UpdateGlideBurstLift(dt);

        // Alabeo al girar: izquierda (Turn < 0) -> ala izquierda abajo.
        currentBank = Mathf.Lerp(currentBank, -input.Turn * maxBankAngle, 1f - Mathf.Exp(-bankSmoothing * dt));
        // (El morro hacia arriba al subir ya lo hace BirdController girando todo el cuerpo.)

        // Plegado de alas en picado (entra y sale suavemente, se anula al frenar).
        float targetFold = (input.Dive > 0.5f && input.Brake <= 0.2f) ? diveFoldAmount : 0f;
        foldWeight = Mathf.Lerp(foldWeight, targetFold, 1f - Mathf.Exp(-foldSmoothing * dt));

        // El cuerpo sube y baja solo cuando las alas se están moviendo de verdad.
        bool wingsMoving = heldPose < 0f && animator != null && animator.speed > 0.3f;
        bobWeight = Mathf.MoveTowards(bobWeight, wingsMoving ? 1f : 0f, 3f * dt);
    }

    private void UpdateWingAnimation(BirdInput input, float dt)
    {
        if (animator == null) return;

        AnimatorStateInfo state = animator.GetCurrentAnimatorStateInfo(0);
        flyStateHash = state.fullPathHash;
        float t = Mathf.Repeat(state.normalizedTime, 1f);
        currentAnimTime = t;

        bool braking = input.Brake > 0.2f;
        bool gliding = input.Forward > 0.5f && input.Dive <= 0.5f && !braking;

        // Aleteos sueltos al planear: cada glideFlapCheckInterval segundos se tira un random.
        if (gliding && strokeTimeLeft <= 0f && heldPose >= 0f)
        {
            glideFlapTimer += dt;
            if (glideFlapTimer >= glideFlapCheckInterval)
            {
                glideFlapTimer = 0f;
                if (Random.value < glideFlapChance) StartGlideBurst(PickGlideFlapCount());
            }
        }
        else if (!gliding)
        {
            glideFlapTimer = 0f;
        }

        if (controller.IsFlapping)
        {
            // Aletazo del jugador: la animación va al ritmo del controlador (se acelera si hay otro esperando).
            float speed = PlayerFlapAnimSpeed();
            if (!animator.IsInTransition(0))
            {
                // Pequeña corrección para que las alas vayan exactamente por donde va el aletazo.
                float expected = Mathf.Repeat(flapStartPoseTime + controller.FlapProgress, 1f);
                float phaseError = Mathf.Repeat(expected - t + 0.5f, 1f) - 0.5f;
                speed += phaseError * clipLength * 2f;
            }
            animator.speed = Mathf.Max(0f, speed);
            currentAnimSpeedBeforeManual = animator.speed;
        }
        else if (strokeTimeLeft > 0f)
        {
            strokeTimeLeft -= dt;
            LeaveManualControl();
            SetAnimSpeed(strokeSpeed, dt);
        }
        else if (braking)
        {
            // Maniobra Air-brake: alas extendidas y aleteo activo contra el aire
            heldPose = -1f;
            LeaveManualControl();
            SetAnimSpeed(brakeFlapSpeed, dt);
        }
        else if (input.Dive > 0.5f)
        {
            HoldPose(divePoseTime, 0f, t, state.fullPathHash, dt);
        }
        else if (gliding)
        {
            HoldPose(glidePoseTime, glideFlexAmount, t, state.fullPathHash, dt);
        }
        else
        {
            heldPose = -1f;
            LeaveManualControl();
            SetAnimSpeed(normalFlapSpeed, dt);
        }
    }

    /// <summary>
    /// Lleva las alas hasta la pose frenando poco a poco (como quien va dejando de aletear)
    /// y luego se queda en ella, flexionando suavemente 'flex' alrededor para que no parezca congelado.
    /// Mientras tanto controlamos nosotros el tiempo de la animación (animator.speed = 0).
    /// </summary>
    private void HoldPose(float pose, float flex, float t, int stateHash, float dt)
    {
        animator.speed = 0f;

        // Ya está en la pose: flexión suave que entra poco a poco.
        if (Mathf.Approximately(heldPose, pose))
        {
            currentAnimSpeedBeforeManual = 0f; // si pasa a otra pose, sale desde quieto
            flexTime += dt;
            flexWeight = Mathf.MoveTowards(flexWeight, 1f, dt / Mathf.Max(0.01f, flexFadeInTime));
            float wobble = Mathf.Sin(flexTime * glideFlexFrequency * 2f * Mathf.PI) * flex * flexWeight;
            animator.Play(stateHash, 0, Mathf.Repeat(pose + wobble, 1f));
            return;
        }

        // Empezamos a llevarla hacia la pose partiendo de la velocidad que tuviera (sin saltos).
        if (!settling)
        {
            settling = true;
            heldPose = -1f;
            manualCyclesPerSecond = currentAnimSpeedBeforeManual / clipLength;
        }

        // Cuánto ciclo falta hasta la pose (siempre hacia delante, las alas no van marcha atrás).
        float remaining = Mathf.Repeat(pose - t, 1f);

        // Velocidad objetivo: normal mientras queda lejos, y frenando en proporción a lo que falta al acercarse.
        float maxRate = settleSpeed / clipLength;
        float targetRate = Mathf.Min(maxRate, remaining * settleBraking);
        manualCyclesPerSecond = Mathf.Lerp(manualCyclesPerSecond, targetRate, 1f - Mathf.Exp(-animSpeedSmoothing * dt));

        float step = Mathf.Min(manualCyclesPerSecond * dt, remaining);
        animator.Play(stateHash, 0, Mathf.Repeat(t + step, 1f));

        if (remaining - step < 0.003f)
        {
            heldPose = pose;
            settling = false;
            flexTime = 0f;
            flexWeight = 0f;
        }
    }

    /// <summary>Al volver a aletear tras una pose, arranca desde la velocidad a la que iba (sin tirón).</summary>
    private void LeaveManualControl()
    {
        if (settling) animator.speed = manualCyclesPerSecond * clipLength;
        settling = false;
        heldPose = -1f;
    }

    private void SetAnimSpeed(float target, float dt)
    {
        animator.speed = Mathf.Lerp(animator.speed, target, 1f - Mathf.Exp(-animSpeedSmoothing * dt));
        currentAnimSpeedBeforeManual = animator.speed;
    }

    // En LateUpdate para aplicarlo después de la animación.
    private void LateUpdate()
    {
        if (model == null) return;

        // Turbulencias: ruido suave (Perlin) en balanceo y cabeceo.
        float n = Time.time * turbulenceFrequency;
        float turbRoll = (Mathf.PerlinNoise(noiseSeed, n) - 0.5f) * 2f * turbulenceAngle;
        float turbPitch = (Mathf.PerlinNoise(noiseSeed + 37f, n) - 0.5f) * 2f * turbulenceAngle * 0.5f;

        // Sube-baja del cuerpo sincronizado con el aleteo.
        float bob = Mathf.Sin((currentAnimTime + flapBobPhase) * 2f * Mathf.PI) * flapBobHeight * bobWeight;

        // Vibración aerodinámica de frenado (resistencia del aire al poner el cuerpo perpendicular)
        float brakeFlutter = (Mathf.PerlinNoise(noiseSeed + 93f, Time.time * 25f) - 0.5f) * 2f * brakeFlutterIntensity * controller.CurrentInput.Brake;

        model.localPosition = modelBasePosition + Vector3.up * bob;
        model.localRotation = Quaternion.Euler(turbPitch + brakeFlutter, 0f, currentBank + turbRoll) * modelBaseRotation;

        // Después de colocar el modelo, plegar las alas encima de la animación.
        if (foldWeight > 0.001f)
        {
            FoldWing(leftWingRoot, foldWeight);
            FoldWing(rightWingRoot, foldWeight);
        }
    }

    /// <summary>
    /// Pega el ala al cuerpo apuntándola hacia la cola. Los huesos del modelo van a lo largo de su eje Y
    /// (como en Blender), así que giramos el hueso raíz para que su Y apunte hacia atrás (y un poco hacia
    /// fuera) y estiramos los huesos hijos para que el ala quede recta junto al cuerpo.
    /// weight mezcla entre la animación (0) y el ala plegada (1).
    /// </summary>
    private void FoldWing(Transform wingRoot, float weight)
    {
        if (wingRoot == null) return;

        Transform body = transform; // el Player: su forward es hacia donde mira el pájaro
        float side = Mathf.Sign(Vector3.Dot(wingRoot.position - body.position, body.right));
        if (side == 0f) side = 1f;

        Vector3 folded = Quaternion.AngleAxis(side * -foldedOutwardAngle, body.up)
                       * Quaternion.AngleAxis(foldedVerticalAngle, body.right)
                       * -body.forward;

        Quaternion foldedRotation = Quaternion.FromToRotation(wingRoot.up, folded) * wingRoot.rotation;
        wingRoot.rotation = Quaternion.Slerp(wingRoot.rotation, foldedRotation, weight);

        // Los huesos siguientes del ala, en línea con el primero (ala recta pegada al cuerpo).
        for (Transform bone = FirstChild(wingRoot); bone != null; bone = FirstChild(bone))
            bone.localRotation = Quaternion.Slerp(bone.localRotation, Quaternion.identity, weight);
    }

    private static Transform FirstChild(Transform t) => t.childCount > 0 ? t.GetChild(0) : null;

    private static Transform FindDeep(Transform parent, string boneName)
    {
        if (parent.name == boneName) return parent;
        foreach (Transform child in parent)
        {
            Transform found = FindDeep(child, boneName);
            if (found != null) return found;
        }
        return null;
    }
}
