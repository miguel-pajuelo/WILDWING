using UnityEngine;

namespace Wildwing.Rings
{
    public enum RingRole
    {
        Start,     // Verde: empieza la ruta
        Next,      // Naranja: el siguiente aro a cruzar
        Future,    // Gris: aros futuros en la ruta
        Finish,    // Dorado: aro meta que termina la ruta
        Completed  // Ya cruzado
    }

    /// <summary>
    /// Componente individual de cada aro de vuelo en el aire.
    /// Gestiona su rol (Verde, Naranja, Gris, Dorado), detección de paso del pájaro,
    /// materiales con emisión HDR, embudo de partículas indicador de dirección y visibilidad.
    /// </summary>
    [ExecuteInEditMode]
    [SelectionBase]
    public class FlightRing : MonoBehaviour
    {
        [Header("Rol y Estado")]
        [Tooltip("Rol actual del aro dentro de la ruta.")]
        [SerializeField] private RingRole role = RingRole.Future;

        [Header("Dimensiones del Modelo 3D")]
        [Tooltip("Radio del modelo 3D del aro en metros (ampliado a 10m).")]
        [Range(2f, 25f)]
        public float ringRadius = 10.0f;

        [Tooltip("Grosor del tubo de la malla 3D en metros.")]
        [Range(0.2f, 2.0f)]
        public float tubeRadius = 0.6f;

        [Header("Rango de Detección (Leeway / Holgura)")]
        [Tooltip("Radio de detección para cruzar el aro (fijado en 12m para dar margen de holgura/leeway al volar con el modelo de 10m).")]
        [Range(2f, 30f)]
        public float detectionRadius = 12.0f;

        [Header("Tutorial")]
        [Tooltip("Consejo que se muestra en pantalla cuando este aro pasa a ser el objetivo (qué maniobra usar para llegar a él).")]
        [TextArea(1, 3)]
        public string hint = "";

        [Header("Efectos Visuales")]
        [Tooltip("Efecto de pulso suave cuando el aro es el objetivo activo.")]
        [SerializeField] private bool enablePulse = true;
        [Tooltip("Giro suave continuo del aro o campo interior.")]
        [SerializeField] private bool rotateInnerField = true;
        [Tooltip("Activar el cono truncado de partículas indicador de dirección en la entrada.")]
        [SerializeField] private bool enableDirectionFunnel = true;

        [Header("Materiales Personalizados (Opcionales)")]
        public Material materialStartGreen;
        public Material materialNextOrange;
        public Material materialFutureGray;
        public Material materialFinishGold;
        public Material materialInnerField;

        private FlightRingCourse parentCourse;
        private MeshRenderer torusRenderer;
        private MeshFilter torusFilter;
        private Transform innerFieldTransform;
        private MeshRenderer innerRenderer;
        private BoxCollider triggerCollider;

        private ParticleSystem directionParticles;

        private MaterialPropertyBlock propBlock;
        private Vector3 prevBirdPosition;
        private bool hasPrevBirdPos = false;
        private BirdController cachedBird;
        private bool isVisible = true;

        // Colores base y de emisión HDR vibrantes (sin shaders rosas ni grises muertos)
        private static readonly Color ColorStartGreen = new Color(0.12f, 1.0f, 0.35f, 1f);
        private static readonly Color EmissionStartGreen = new Color(0.25f, 2.5f, 0.5f, 1f);

        private static readonly Color ColorNextOrange = new Color(1.0f, 0.52f, 0.05f, 1f);
        private static readonly Color EmissionNextOrange = new Color(2.8f, 1.2f, 0.12f, 1f);

        // Aros futuros: gris pálido y apagado, solo para marcar el recorrido (sin partículas ni pulso).
        // Un toque mínimo de emisión para que se distingan a lo lejos con la niebla.
        private static readonly Color ColorFutureGray = new Color(0.80f, 0.81f, 0.83f, 0.6f);
        private static readonly Color EmissionFutureGray = new Color(0.16f, 0.16f, 0.17f, 1f);

        private static readonly Color ColorFinishGold = new Color(1.0f, 0.84f, 0.15f, 1f);
        private static readonly Color EmissionFinishGold = new Color(3.0f, 2.4f, 0.4f, 1f);

        private static readonly Color ColorCompleted = new Color(0.20f, 0.35f, 0.25f, 0.3f);

        public FlightRingCourse Course => parentCourse;

        private void OnValidate()
        {
            // Garantizar que el rango de detección (leeway) nunca sea menor al modelo del aro
            if (detectionRadius < ringRadius)
            {
                detectionRadius = ringRadius;
            }

            SetupComponents();
            UpdateVisuals();
        }

        private void OnEnable()
        {
            SetupComponents();
            UpdateVisuals();
        }

        private void Start()
        {
            if (parentCourse == null)
            {
                parentCourse = GetComponentInParent<FlightRingCourse>();
            }

            cachedBird = FindAnyObjectByType<BirdController>();
            SetupComponents();
            UpdateVisuals();
        }

        public void SetCourse(FlightRingCourse course)
        {
            parentCourse = course;
        }

        public void SetRole(RingRole newRole)
        {
            // Al cambiar de rol se descarta la posición previa del pájaro: si no, una posición antigua
            // (de cuando el aro no se comprobaba) podría dar un falso cruce al activarse.
            if (newRole != role) hasPrevBirdPos = false;
            role = newRole;
            UpdateVisuals();
        }

        public void SetVisible(bool visible)
        {
            if (visible != isVisible) hasPrevBirdPos = false;
            isVisible = visible;

            if (torusRenderer != null) torusRenderer.enabled = visible;
            if (innerRenderer != null) innerRenderer.enabled = visible;
            if (triggerCollider != null) triggerCollider.enabled = visible;

            if (directionParticles != null)
            {
                if (visible && role != RingRole.Completed && role != RingRole.Future)
                {
                    if (!directionParticles.isPlaying) directionParticles.Play();
                }
                else
                {
                    directionParticles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                }
            }
        }

        public void SetupComponents()
        {
            // 1. Malla del Torus (Aro 3D exterior a 10m)
            torusFilter = GetComponent<MeshFilter>();
            if (torusFilter == null) torusFilter = gameObject.AddComponent<MeshFilter>();
            float expectedTorusExtent = ringRadius + tubeRadius;
            if (torusFilter.sharedMesh == null || Mathf.Abs(torusFilter.sharedMesh.bounds.extents.x - expectedTorusExtent) > 0.08f)
            {
                torusFilter.sharedMesh = FlightRingMeshBuilder.GetOrCreateTorusMesh(ringRadius, tubeRadius);
            }

            torusRenderer = GetComponent<MeshRenderer>();
            if (torusRenderer == null) torusRenderer = gameObject.AddComponent<MeshRenderer>();

            // 2. Campo interior translúcido
            Transform inner = transform.Find("InnerEnergyField");
            if (inner == null)
            {
                GameObject innerGo = new GameObject("InnerEnergyField");
                innerGo.transform.SetParent(transform, false);
                inner = innerGo.transform;
            }
            innerFieldTransform = inner;

            var innerFilter = inner.GetComponent<MeshFilter>();
            if (innerFilter == null) innerFilter = inner.gameObject.AddComponent<MeshFilter>();
            float expectedInnerExtent = ringRadius - tubeRadius * 0.5f;
            if (innerFilter.sharedMesh == null || Mathf.Abs(innerFilter.sharedMesh.bounds.extents.x - expectedInnerExtent) > 0.08f)
            {
                innerFilter.sharedMesh = FlightRingMeshBuilder.GetOrCreateInnerDiscMesh(expectedInnerExtent);
            }

            innerRenderer = inner.GetComponent<MeshRenderer>();
            if (innerRenderer == null) innerRenderer = inner.gameObject.AddComponent<MeshRenderer>();

            // 3. Trigger BoxCollider de detección con leeway (12m)
            triggerCollider = GetComponent<BoxCollider>();
            if (triggerCollider == null) triggerCollider = gameObject.AddComponent<BoxCollider>();
            triggerCollider.isTrigger = true;
            triggerCollider.size = new Vector3(detectionRadius * 2.0f, detectionRadius * 2.0f, 6.0f);
            triggerCollider.center = Vector3.zero;

            // 4. Indicador de dirección: cono truncado de partículas con la parte ancha en la entrada
            if (enableDirectionFunnel)
            {
                SetupDirectionFunnelParticles();
            }
        }

        private void SetupDirectionFunnelParticles()
        {
            Transform funnel = transform.Find("DirectionalFunnel");
            if (funnel == null)
            {
                GameObject funnelGo = new GameObject("DirectionalFunnel");
                funnelGo.transform.SetParent(transform, false);
                funnel = funnelGo.transform;
            }

            // Situar el emisor en la entrada (por delante del aro, a Z negativa) mirando hacia +Z hacia el centro del aro
            funnel.localPosition = new Vector3(0f, 0f, -8.0f);
            funnel.localRotation = Quaternion.identity;

            directionParticles = funnel.GetComponent<ParticleSystem>();
            if (directionParticles == null)
            {
                directionParticles = funnel.gameObject.AddComponent<ParticleSystem>();
            }

            var main = directionParticles.main;
            main.loop = true;
            main.playOnAwake = true;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.startLifetime = 1.0f;
            main.startSpeed = 8.0f; // Viaja 8m a lo largo de +Z hasta el plano del aro en Z=0
            main.startSize = 0.45f;
            main.maxParticles = 180;

            var emission = directionParticles.emission;
            emission.rateOverTime = 70f;

            // Forma de cono con la boca ancha en la entrada y convergiendo hacia el aro
            var shape = directionParticles.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = -9.0f; // Ángulo negativo: converge hacia adentro conforme avanza
            shape.radius = ringRadius * 1.25f; // Boca ancha en la entrada (~12.5m)
            shape.radiusThickness = 0.18f; // Corona/anillo exterior del cono
            shape.length = 8.0f;

            // Suavizado de color y opacidad a lo largo de la vida
            var colOverLife = directionParticles.colorOverLifetime;
            colOverLife.enabled = true;
            Gradient grad = new Gradient();
            grad.SetKeys(
                new GradientColorKey[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new GradientAlphaKey[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.85f, 0.35f), new GradientAlphaKey(0f, 1f) }
            );
            colOverLife.color = grad;

            // Velocidad con sutil giro hacia adentro
            var velOverLife = directionParticles.velocityOverLifetime;
            velOverLife.enabled = true;
            velOverLife.space = ParticleSystemSimulationSpace.Local;
            velOverLife.radial = -0.8f;
            velOverLife.orbitalZ = 0.6f;

            var pRenderer = directionParticles.GetComponent<ParticleSystemRenderer>();
            if (pRenderer != null)
            {
                pRenderer.renderMode = ParticleSystemRenderMode.Billboard;
                if (pRenderer.sharedMaterial == null)
                {
                    pRenderer.sharedMaterial = UrpMaterialUtil.CreateTransparentParticle(Color.white);
                }
            }
        }

        public void UpdateVisuals()
        {
            if (torusRenderer == null) SetupComponents();
            if (propBlock == null) propBlock = new MaterialPropertyBlock();

            Color baseCol;
            Color emitCol;
            Material targetMat = null;

            switch (role)
            {
                case RingRole.Start:
                    baseCol = ColorStartGreen;
                    emitCol = EmissionStartGreen;
                    targetMat = materialStartGreen;
                    break;
                case RingRole.Next:
                    baseCol = ColorNextOrange;
                    emitCol = EmissionNextOrange;
                    targetMat = materialNextOrange;
                    break;
                case RingRole.Future:
                    baseCol = ColorFutureGray;
                    emitCol = EmissionFutureGray;
                    targetMat = materialFutureGray;
                    break;
                case RingRole.Finish:
                    baseCol = ColorFinishGold;
                    emitCol = EmissionFinishGold;
                    targetMat = materialFinishGold;
                    break;
                case RingRole.Completed:
                default:
                    baseCol = ColorCompleted;
                    emitCol = Color.black;
                    break;
            }

            // Aplicar material garantizado (nunca magenta ni gris opaco por shader ausente)
            if (targetMat == null)
            {
                targetMat = ResolveRoleMaterial(role, baseCol, emitCol);
            }

            if (targetMat != null)
            {
                torusRenderer.sharedMaterial = targetMat;
            }

            torusRenderer.GetPropertyBlock(propBlock);
            propBlock.SetColor("_BaseColor", baseCol);
            propBlock.SetColor("_Color", baseCol);
            propBlock.SetColor("_EmissionColor", emitCol);
            torusRenderer.SetPropertyBlock(propBlock);

            // Ajustar campo interior translúcido
            if (innerRenderer != null)
            {
                Color innerCol = baseCol;
                innerCol.a = (role == RingRole.Next || role == RingRole.Start || role == RingRole.Finish) ? 0.22f : 0.04f;
                if (role == RingRole.Completed) innerCol.a = 0f;

                Material innerMat = materialInnerField;
                if (innerMat == null)
                {
                    innerMat = UrpMaterialUtil.CreateTransparentUnlit(innerCol);
                }
                if (innerMat != null)
                {
                    innerRenderer.sharedMaterial = innerMat;
                }

                var innerBlock = new MaterialPropertyBlock();
                innerRenderer.GetPropertyBlock(innerBlock);
                innerBlock.SetColor("_BaseColor", innerCol);
                innerBlock.SetColor("_Color", innerCol);
                innerRenderer.SetPropertyBlock(innerBlock);
            }

            // Ajustar partículas del embudo indicador de dirección
            if (directionParticles != null)
            {
                var main = directionParticles.main;
                main.startColor = baseCol;

                // Embudo de partículas solo en el aro objetivo (verde / naranja / dorado), no en los grises
                if (role == RingRole.Completed || role == RingRole.Future || !isVisible)
                {
                    directionParticles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                }
                else
                {
                    if (!directionParticles.isPlaying && isVisible)
                    {
                        directionParticles.Play();
                    }
                }
            }
        }

        // Respaldo si un aro no tiene materiales asignados: uno por rol, compartido (antes se creaba uno nuevo en cada cambio de rol).
        private static readonly System.Collections.Generic.Dictionary<string, Material> fallbackMaterials =
            new System.Collections.Generic.Dictionary<string, Material>();

        private Material ResolveRoleMaterial(RingRole r, Color baseColor, Color emissionColor)
        {
            string matName = r switch
            {
                RingRole.Start => "M_Ring_Green",
                RingRole.Next => "M_Ring_Orange",
                RingRole.Future => "M_Ring_Gray",
                RingRole.Finish => "M_Ring_Gold",
                _ => "M_Ring_Gray"
            };

#if UNITY_EDITOR
            Material diskMat = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>($"Assets/Art/Rings/Materials/{matName}.mat");
            if (diskMat != null) return diskMat;
#endif

            if (fallbackMaterials.TryGetValue(matName, out Material cached) && cached != null) return cached;

            Shader s = Shader.Find("Universal Render Pipeline/Lit");
            if (s == null) s = Shader.Find("Standard");
            if (s == null) s = Shader.Find("Universal Render Pipeline/Unlit");
            if (s == null) s = Shader.Find("Sprites/Default");

            Material m = new Material(s) { name = matName + "_Runtime" };
            m.SetColor("_BaseColor", baseColor);
            m.SetColor("_Color", baseColor);
            m.SetColor("_EmissionColor", emissionColor);
            m.EnableKeyword("_EMISSION");
            m.SetFloat("_Metallic", 0.6f);
            m.SetFloat("_Smoothness", 0.85f);
            fallbackMaterials[matName] = m;
            return m;
        }

        private void Update()
        {
            if (Application.isPlaying)
            {
                if (!isVisible) return;

                // Animación de pulso cuando es activo
                if (enablePulse && (role == RingRole.Next || role == RingRole.Start || role == RingRole.Finish))
                {
                    float pulse = 1.0f + Mathf.Sin(Time.time * 4.5f) * 0.035f;
                    transform.localScale = Vector3.one * pulse;
                }
                else
                {
                    transform.localScale = Vector3.one;
                }

                // Rotación suave del disco de energía
                if (rotateInnerField && innerFieldTransform != null)
                {
                    innerFieldTransform.Rotate(Vector3.forward, 35f * Time.deltaTime, Space.Self);
                }

                // Detección continua de cruce de plano (física de alta velocidad)
                CheckPlaneCrossing();
            }
        }

        private void CheckPlaneCrossing()
        {
            if (!isVisible || role == RingRole.Completed || role == RingRole.Future) return;
            if (cachedBird == null) cachedBird = FindAnyObjectByType<BirdController>();
            if (cachedBird == null) return;

            Vector3 currentBirdPos = cachedBird.transform.position;

            if (!hasPrevBirdPos)
            {
                prevBirdPosition = currentBirdPos;
                hasPrevBirdPos = true;
                return;
            }

            Vector3 p1 = transform.InverseTransformPoint(prevBirdPosition);
            Vector3 p2 = transform.InverseTransformPoint(currentBirdPos);

            // Si el pájaro cruzó de z < 0 a z > 0 (desde la entrada hacia la salida)
            if ((p1.z < 0f && p2.z >= 0f) || (p1.z > 0f && p2.z <= 0f))
            {
                float t = Mathf.Abs(p1.z) / (Mathf.Abs(p1.z) + Mathf.Abs(p2.z) + 1e-5f);
                Vector3 crossLocal = Vector3.Lerp(p1, p2, t);
                float distanceFromCenter = Mathf.Sqrt(crossLocal.x * crossLocal.x + crossLocal.y * crossLocal.y);

                // Margen de holgura / leeway: se usa detectionRadius (12m) para registrar el cruce
                if (distanceFromCenter <= detectionRadius)
                {
                    TriggerCross();
                }
            }

            prevBirdPosition = currentBirdPos;
        }

        private void OnTriggerEnter(Collider other)
        {
            if (!isVisible || role == RingRole.Completed || role == RingRole.Future) return;

            BirdController bird = other.GetComponentInParent<BirdController>();
            if (bird != null || other.CompareTag("Player"))
            {
                TriggerCross();
            }
        }

        public void TriggerCross()
        {
            if (parentCourse == null) parentCourse = GetComponentInParent<FlightRingCourse>();
            if (parentCourse != null)
            {
                parentCourse.OnRingCrossed(this);
            }
        }

        private void OnDrawGizmos()
        {
            Color gizColor = role switch
            {
                RingRole.Start => Color.green,
                RingRole.Next => new Color(1f, 0.5f, 0f),
                RingRole.Future => new Color(0.4f, 0.8f, 1f),
                RingRole.Finish => Color.yellow,
                _ => new Color(0.3f, 0.3f, 0.3f, 0.5f)
            };

            Gizmos.matrix = transform.localToWorldMatrix;

            // Modelo visual del aro (10m)
            Gizmos.color = gizColor;
            Gizmos.DrawWireSphere(Vector3.zero, ringRadius);

            // Rango de detección con holgura / leeway (12m)
            Gizmos.color = new Color(0.2f, 0.85f, 1f, 0.45f);
            Gizmos.DrawWireSphere(Vector3.zero, detectionRadius);

            // Embudo wireframe en Scene View indicando la entrada
            Gizmos.color = new Color(gizColor.r, gizColor.g, gizColor.b, 0.45f);
            Gizmos.DrawWireSphere(new Vector3(0, 0, -8.0f), ringRadius * 1.25f);
            Gizmos.DrawLine(new Vector3(ringRadius * 1.25f, 0, -8.0f), new Vector3(ringRadius, 0, 0));
            Gizmos.DrawLine(new Vector3(-ringRadius * 1.25f, 0, -8.0f), new Vector3(-ringRadius, 0, 0));
            Gizmos.DrawLine(new Vector3(0, ringRadius * 1.25f, -8.0f), new Vector3(0, ringRadius, 0));
            Gizmos.DrawLine(new Vector3(0, -ringRadius * 1.25f, -8.0f), new Vector3(0, -ringRadius, 0));

            // Flecha indicando el sentido frontal de cruce (+Z)
            Gizmos.color = gizColor;
            Gizmos.DrawLine(new Vector3(0, 0, -8.0f), Vector3.forward * (ringRadius * 0.75f));
            Gizmos.DrawLine(Vector3.forward * (ringRadius * 0.75f), Vector3.forward * (ringRadius * 0.6f) + Vector3.right * 1.2f);
            Gizmos.DrawLine(Vector3.forward * (ringRadius * 0.75f), Vector3.forward * (ringRadius * 0.6f) - Vector3.right * 1.2f);
        }
    }
}
