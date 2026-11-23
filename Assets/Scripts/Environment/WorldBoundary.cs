using UnityEngine;

namespace Wildwing.Environment
{
    /// <summary>
    /// Borde perimetral del mundo con geometría de Superelipse / Squircle ("círculo picado en las esquinas").
    /// - Se extiende de forma natural hacia las cuatro esquinas montañosas del mapa de 2000x2000m.
    /// - Genera un banco continuo y difuminado de nubes en el horizonte para que nunca se vea el vacío exterior.
    /// - Aplica suave viento en contra y viraje aerodinámico al acercarse al límite SIN cegar la pantalla con blancos.
    /// </summary>
    [ExecuteInEditMode]
    [AddComponentMenu("Wildwing/Environment/World Boundary")]
    public class WorldBoundary : MonoBehaviour
    {
        [Header("Geometría del Borde (Superelipse / Squircle)")]
        [Tooltip("Centro del mapa en coordenadas de mundo.")]
        public Vector3 center = new Vector3(1000f, 0f, 1000f);

        [Tooltip("Semieje X del límite en metros.")]
        [Range(400f, 1500f)]
        public float extentX = 980f;

        [Tooltip("Semieje Z del límite en metros.")]
        [Range(400f, 1500f)]
        public float extentZ = 980f;

        [Tooltip("Exponente de la superelipse. 2 = Círculo puro, 4 = Círculo picado en las esquinas (Squircle), 6 = Cuadrado redondeado.")]
        [Range(2.0f, 6.0f)]
        public float cornerExponent = 4.0f;

        [Tooltip("Ancho de la zona de viento en contra antes del borde (metros).")]
        [Range(20f, 150f)]
        public float headwindZoneWidth = 65f;

        [Tooltip("Centrar automáticamente en el Terreno activo si existe.")]
        public bool autoCenterOnTerrain = true;

        [Header("Muro Perimetral de Nubes (Horizonte Difuminado)")]
        [Tooltip("Generar muro visual continuo de nubes en el horizonte para ocultar el exterior del mapa.")]
        public bool generateCloudWall = true;

        [Tooltip("Color base de las nubes del horizonte.")]
        public Color cloudWallColor = new Color(0.88f, 0.93f, 0.98f, 0.85f);

        [Tooltip("Altura superior del banco de nubes perimetral.")]
        public float cloudTopHeight = 850f;

        [Tooltip("Altura inferior del banco de nubes perimetral.")]
        public float cloudBottomHeight = -50f;

        [Header("Fuerza Aerodinámica de Retorno")]
        [Tooltip("Intensidad del viento en contra que guía al pájaro suavemente de vuelta.")]
        [Range(1f, 15f)]
        public float returnForce = 5.5f;

        private BirdController playerBird;
        private Rigidbody birdRb;

        private float currentHeadwindFactor = 0f;
        private bool originalFogEnabled;
        private FogMode originalFogMode;
        private Color originalFogColor;
        private float originalFogStart;
        private float originalFogEnd;

        public float CurrentHeadwindFactor => currentHeadwindFactor;

        public float DistanceToBorder
        {
            get
            {
                Vector3 p = (playerBird != null) ? playerBird.transform.position : transform.position;
                float angle = Mathf.Atan2(p.z - center.z, p.x - center.x);
                float rBound = GetBoundaryRadiusAtAngle(angle);
                float rCurrent = Vector2.Distance(new Vector2(p.x, p.z), new Vector2(center.x, center.z));
                return rBound - rCurrent;
            }
        }

        /// <summary>
        /// Calcula el radio del límite perimetral en cualquier ángulo theta mediante la ecuación de Lamé (Superelipse):
        /// (|cos(theta)/a|^p + |sin(theta)/b|^p)^(-1/p)
        /// En las esquinas a 45 grados, el radio se amplía automáticamente (~1165m), ganando más de 200m de espacio jugable.
        /// </summary>
        public float GetBoundaryRadiusAtAngle(float angleRad)
        {
            float cos = Mathf.Abs(Mathf.Cos(angleRad));
            float sin = Mathf.Abs(Mathf.Sin(angleRad));

            float termX = Mathf.Pow(cos / Mathf.Max(extentX, 10f), cornerExponent);
            float termZ = Mathf.Pow(sin / Mathf.Max(extentZ, 10f), cornerExponent);

            float sum = termX + termZ;
            if (sum <= 0.000001f) return extentX;

            return Mathf.Pow(sum, -1.0f / cornerExponent);
        }

#if UNITY_EDITOR
        [UnityEditor.MenuItem("Wildwing/Crear Borde del Mundo y Niebla (Squircle)", false, 45)]
        public static void CreateWorldBoundaryInScene()
        {
            GameObject envRoot = GameObject.Find("[ENVIRONMENT]");
            if (envRoot == null) envRoot = new GameObject("[ENVIRONMENT]");

            Transform old = envRoot.transform.Find("WorldBoundary");
            if (old != null) UnityEditor.Undo.DestroyObjectImmediate(old.gameObject);

            GameObject boundaryGo = new GameObject("WorldBoundary");
            boundaryGo.transform.SetParent(envRoot.transform, false);

            var wb = boundaryGo.AddComponent<WorldBoundary>();
            if (Terrain.activeTerrain != null)
            {
                Vector3 tPos = Terrain.activeTerrain.transform.position;
                Vector3 tSize = Terrain.activeTerrain.terrainData.size;
                wb.center = new Vector3(tPos.x + tSize.x * 0.5f, 0f, tPos.z + tSize.z * 0.5f);
                wb.extentX = tSize.x * 0.49f; // 980m para terreno de 2000m
                wb.extentZ = tSize.z * 0.49f;
            }
            wb.cornerExponent = 4.0f; // Círculo picado en las esquinas
            wb.headwindZoneWidth = 65f;
            wb.RebuildCloudWall();

            UnityEditor.Selection.activeGameObject = boundaryGo;
            UnityEditor.Undo.RegisterCreatedObjectUndo(boundaryGo, "Create World Boundary Squircle");

            UnityEditor.EditorUtility.DisplayDialog("Borde del Mundo Creado",
                "¡Borde perimetral en Squircle (esquinas extendidas) generado con éxito!\n\n" +
                "• Geometría: Círculo picado en las esquinas (Superelipse exponente 4).\n" +
                "• Amplitud en esquinas: ~1165 metros (más de 200m de espacio adicional en cumbres).\n" +
                "• Nubes de horizonte continuas y difuminadas: Ocultan el corte del terreno de forma natural.\n" +
                "• Viento en contra aerodinámico: Guía al pájaro suavemente sin pantallas blancas.", "¡Excelente!");
        }
#endif

        private void OnEnable()
        {
            if (autoCenterOnTerrain && Terrain.activeTerrain != null)
            {
                Vector3 tPos = Terrain.activeTerrain.transform.position;
                Vector3 tSize = Terrain.activeTerrain.terrainData.size;
                center = new Vector3(tPos.x + tSize.x * 0.5f, 0f, tPos.z + tSize.z * 0.5f);
            }

            originalFogEnabled = RenderSettings.fog;
            originalFogMode = RenderSettings.fogMode;
            originalFogColor = RenderSettings.fogColor;
            originalFogStart = RenderSettings.fogStartDistance;
            originalFogEnd = RenderSettings.fogEndDistance;

            // Configurar niebla atmosférica permanente suave si no estaba activa
            if (!originalFogEnabled)
            {
                RenderSettings.fog = true;
                RenderSettings.fogMode = FogMode.Linear;
                RenderSettings.fogColor = new Color(0.82f, 0.88f, 0.94f, 1f);
                RenderSettings.fogStartDistance = 450f;
                RenderSettings.fogEndDistance = 1450f;
            }

            if (generateCloudWall)
            {
                RebuildCloudWall();
            }
        }

        private void Start()
        {
            FindPlayer();
        }

        private void FindPlayer()
        {
            if (playerBird == null)
            {
                playerBird = FindAnyObjectByType<BirdController>();
                if (playerBird != null)
                {
                    birdRb = playerBird.GetComponent<Rigidbody>();
                }
            }
        }

        private void Update()
        {
            if (!Application.isPlaying) return;

            FindPlayer();
            if (playerBird == null) return;

            Vector3 playerPos = playerBird.transform.position;
            float angle = Mathf.Atan2(playerPos.z - center.z, playerPos.x - center.x);
            float rBound = GetBoundaryRadiusAtAngle(angle);
            float rPlayer = Vector2.Distance(new Vector2(playerPos.x, playerPos.z), new Vector2(center.x, center.z));

            float distToBorder = rBound - rPlayer;

            // En la zona de viento en contra
            if (distToBorder <= headwindZoneWidth)
            {
                // Factor progresivo de 0 a 1 conforme se acerca al borde
                currentHeadwindFactor = Mathf.Clamp01(1.0f - (distToBorder / headwindZoneWidth));

                // Espesamiento suave y natural de la niebla 3D atmosférica (NO pantalla blanca)
                RenderSettings.fog = true;
                RenderSettings.fogMode = FogMode.Linear;
                RenderSettings.fogStartDistance = Mathf.Lerp(450f, 100f, currentHeadwindFactor);
                RenderSettings.fogEndDistance = Mathf.Lerp(1450f, 320f, currentHeadwindFactor);

                // Fuerza aerodinámica de retorno y viraje hacia el interior
                if (birdRb != null)
                {
                    Vector3 toCenter = (new Vector3(center.x, playerPos.y, center.z) - playerPos);
                    toCenter.y = 0f;
                    toCenter.Normalize();

                    // Empuje suave hacia el centro que se incrementa progresivamente
                    float push = (distToBorder <= 0f) ? returnForce * 18f : returnForce * currentHeadwindFactor * 12f;
                    birdRb.AddForce(toCenter * push, ForceMode.Acceleration);

                    // Viraje natural de velocidad
                    Vector3 vel = birdRb.linearVelocity;
                    if (vel.sqrMagnitude > 1f)
                    {
                        float turnRate = Mathf.Lerp(0.8f, 2.5f, currentHeadwindFactor) * Time.deltaTime;
                        Vector3 rotatedVel = Vector3.RotateTowards(vel, toCenter * vel.magnitude, turnRate, 0f);
                        birdRb.linearVelocity = rotatedVel;
                    }
                }
            }
            else
            {
                // Dentro del mapa: restaurar niebla atmosférica normal suave
                if (currentHeadwindFactor > 0f)
                {
                    currentHeadwindFactor = Mathf.MoveTowards(currentHeadwindFactor, 0f, Time.deltaTime * 1.5f);
                    RenderSettings.fogStartDistance = Mathf.Lerp(450f, 100f, currentHeadwindFactor);
                    RenderSettings.fogEndDistance = Mathf.Lerp(1450f, 320f, currentHeadwindFactor);

                    if (currentHeadwindFactor <= 0.001f)
                    {
                        RenderSettings.fogStartDistance = originalFogStart > 0 ? originalFogStart : 450f;
                        RenderSettings.fogEndDistance = originalFogEnd > 0 ? originalFogEnd : 1450f;
                    }
                }
            }
        }

        private void OnDisable()
        {
            if (Application.isPlaying)
            {
                RenderSettings.fog = originalFogEnabled;
                RenderSettings.fogMode = originalFogMode;
                RenderSettings.fogColor = originalFogColor;
                RenderSettings.fogStartDistance = originalFogStart;
                RenderSettings.fogEndDistance = originalFogEnd;
            }
        }

        private void OnGUI()
        {
            if (!Application.isPlaying || currentHeadwindFactor <= 0.15f) return;

            // Aviso elegante tipo badge en la parte inferior SIN cegar la pantalla con blancos
            float width = 360f;
            float height = 36f;
            float x = (Screen.width - width) * 0.5f;
            float y = Screen.height - 80f;

            Color oldColor = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, Mathf.Clamp01(currentHeadwindFactor * 1.5f));

            // Fondo translúcido sutil
            Texture2D bgTex = Texture2D.whiteTexture;
            GUI.color = new Color(0.08f, 0.12f, 0.18f, currentHeadwindFactor * 0.75f);
            GUI.DrawTexture(new Rect(x - 10, y - 4, width + 20, height + 8), bgTex, ScaleMode.StretchToFill, true, 8f);

            GUI.color = new Color(1f, 0.85f, 0.35f, Mathf.Clamp01(currentHeadwindFactor * 1.4f));
            GUIStyle badgeStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 15,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter
            };
            badgeStyle.normal.textColor = new Color(1f, 0.90f, 0.40f, Mathf.Clamp01(currentHeadwindFactor * 1.4f));

            GUI.Label(new Rect(x, y, width, height), "⚠️ Límite del Mapa — Viento en contra", badgeStyle);
            GUI.color = oldColor;
        }

        /// <summary>
        /// Genera el banco continuo y difuminado de nubes en el horizonte siguiendo el contorno exacto de la Superelipse.
        /// Oculta el corte del terreno de forma natural con un degradado suave.
        /// </summary>
        public void RebuildCloudWall()
        {
            Transform wall = transform.Find("VisualCloudWall");
            GameObject wallGo;
            if (wall == null)
            {
                wallGo = new GameObject("VisualCloudWall");
                wallGo.transform.SetParent(transform, false);
            }
            else
            {
                wallGo = wall.gameObject;
            }

            wallGo.transform.position = new Vector3(center.x, 0f, center.z);

            var filter = wallGo.GetComponent<MeshFilter>();
            if (filter == null) filter = wallGo.AddComponent<MeshFilter>();

            var renderer = wallGo.GetComponent<MeshRenderer>();
            if (renderer == null) renderer = wallGo.AddComponent<MeshRenderer>();

            filter.sharedMesh = BuildSquircleCloudWallMesh(128);

            Material wallMat = null;
#if UNITY_EDITOR
            wallMat = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Environment/M_BoundaryWall.mat");
#endif
            if (wallMat == null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
                if (shader == null) shader = Shader.Find("Sprites/Default");
                wallMat = new Material(shader) { name = "M_BoundaryCloudWall_Runtime" };
                UrpMaterialUtil.MakeTransparent(wallMat);
                wallMat.SetFloat("_Cull", 0f); // Two-sided
            }

            wallMat.SetColor("_BaseColor", cloudWallColor);
            wallMat.SetColor("_Color", cloudWallColor);

            renderer.sharedMaterial = wallMat;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        private Mesh BuildSquircleCloudWallMesh(int segments)
        {
            Mesh mesh = new Mesh { name = "Squircle_CloudWallMesh" };

            // Generamos una banda ancha con 3 anillos perimetrales:
            // Anillo interior: Radio - 80m (alpha = 0, se funde con la isla)
            // Anillo medio: Radio exacto del squircle (alpha = 0.55, banco de nubes)
            // Anillo exterior: Radio + 150m (alpha = 0.95, cubre el vacío exterior por completo)
            // Con 2 niveles de altura (cloudBottomHeight y cloudTopHeight)
            int vertsPerRing = segments + 1;
            int totalVerts = vertsPerRing * 6; // 3 anillos radiales x 2 alturas

            Vector3[] vertices = new Vector3[totalVerts];
            Color[] colors = new Color[totalVerts];
            Vector2[] uvs = new Vector2[totalVerts];
            Vector3[] normals = new Vector3[totalVerts];

            float[] radialOffsets = new float[] { -80f, 0f, 150f };
            float[] alphas = new float[] { 0.0f, 0.55f, 0.98f };

            for (int r = 0; r < 3; r++)
            {
                float offset = radialOffsets[r];
                float alpha = alphas[r];

                for (int i = 0; i <= segments; i++)
                {
                    float angle = (float)i / segments * Mathf.PI * 2f;
                    float baseRadius = GetBoundaryRadiusAtAngle(angle);
                    float actualRadius = Mathf.Max(baseRadius + offset, 50f);

                    float cos = Mathf.Cos(angle);
                    float sin = Mathf.Sin(angle);

                    Vector3 inwardNormal = new Vector3(-cos, 0f, -sin);

                    int baseIdx = (r * 2) * vertsPerRing + i;
                    int topIdx = (r * 2 + 1) * vertsPerRing + i;

                    // Vértice inferior
                    vertices[baseIdx] = new Vector3(cos * actualRadius, cloudBottomHeight, sin * actualRadius);
                    colors[baseIdx] = new Color(cloudWallColor.r, cloudWallColor.g, cloudWallColor.b, alpha * 0.3f);
                    uvs[baseIdx] = new Vector2((float)i / segments * 12f, 0f);
                    normals[baseIdx] = inwardNormal;

                    // Vértice superior
                    vertices[topIdx] = new Vector3(cos * actualRadius, cloudTopHeight, sin * actualRadius);
                    colors[topIdx] = new Color(cloudWallColor.r, cloudWallColor.g, cloudWallColor.b, alpha);
                    uvs[topIdx] = new Vector2((float)i / segments * 12f, 1f);
                    normals[topIdx] = inwardNormal;
                }
            }

            // Triángulos para conectar las cintas de nubes
            // 2 franjas radiales (anillo 0->1 y anillo 1->2), cada una de 'segments' quads
            int totalQuads = 2 * segments;
            int[] triangles = new int[totalQuads * 6];
            int t = 0;

            for (int strip = 0; strip < 2; strip++)
            {
                int r0Base = (strip * 2) * vertsPerRing;
                int r0Top = (strip * 2 + 1) * vertsPerRing;
                int r1Base = ((strip + 1) * 2) * vertsPerRing;
                int r1Top = ((strip + 1) * 2 + 1) * vertsPerRing;

                for (int i = 0; i < segments; i++)
                {
                    int b0 = r0Base + i;
                    int t0 = r0Top + i;
                    int b1 = r1Base + i;
                    int t1 = r1Top + i;

                    int b0Next = r0Base + i + 1;
                    int t0Next = r0Top + i + 1;
                    int b1Next = r1Base + i + 1;
                    int t1Next = r1Top + i + 1;

                    // Conectar cara vertical exterior del anillo
                    triangles[t++] = b0; triangles[t++] = t0; triangles[t++] = b0Next;
                    triangles[t++] = b0Next; triangles[t++] = t0; triangles[t++] = t0Next;
                }
            }

            mesh.vertices = vertices;
            mesh.colors = colors;
            mesh.uv = uvs;
            mesh.normals = normals;
            mesh.triangles = triangles;
            mesh.RecalculateBounds();
            return mesh;
        }

        private void OnDrawGizmos()
        {
            // Dibujar el Squircle perimetral en Gizmos (círculo picado en las esquinas)
            Gizmos.color = new Color(0.15f, 0.95f, 0.65f, 0.85f);
            DrawWireSquircle(center, 128, 0f);

            // Dibujar la zona interior de viento en contra
            Gizmos.color = new Color(1.0f, 0.65f, 0.15f, 0.90f);
            DrawWireSquircle(center, 128, -headwindZoneWidth);
        }

        private void DrawWireSquircle(Vector3 c, int segments, float offset)
        {
            float a0 = 0f;
            float r0 = Mathf.Max(GetBoundaryRadiusAtAngle(a0) + offset, 10f);
            Vector3 prev = c + new Vector3(Mathf.Cos(a0) * r0, 50f, Mathf.Sin(a0) * r0);

            for (int i = 1; i <= segments; i++)
            {
                float a = (float)i / segments * Mathf.PI * 2f;
                float r = Mathf.Max(GetBoundaryRadiusAtAngle(a) + offset, 10f);
                Vector3 curr = c + new Vector3(Mathf.Cos(a) * r, 50f, Mathf.Sin(a) * r);
                Gizmos.DrawLine(prev, curr);
                prev = curr;
            }
        }
    }
}
