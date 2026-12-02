using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using Debug = UnityEngine.Debug;

namespace Wildwing.Environment.Vegetation
{
    /// <summary>
    /// Bosque + pradera + montaña generado al darle a Play y dibujado con GPU instancing (sin un GameObject por árbol).
    ///
    /// BIOMAS (por punto de una rejilla con jitter sobre el terreno):
    ///  - Agua / orilla: nada (por cota bajo el nivel del agua o color azulado del cauce en la máscara).
    ///  - Montaña: color rocoso en la máscara, altitud por encima de la línea de árboles o pendiente fuerte
    ///    -> pinos dispersos y arbustos; cumbres y paredes muy empinadas peladas.
    ///  - Pradera: manchas definidas por ruido Perlin en zonas llanas y no muy altas -> hierba, arbustos y algún árbol suelto.
    ///  - Bosque: el resto del terreno verde -> denso; frondosas abajo y pinos según sube la altitud.
    ///
    /// RENDIMIENTO:
    ///  - Graphics.RenderMeshInstanced: cientos de árboles por draw call.
    ///  - Culling por celdas contra el frustum de la cámara.
    ///  - LOD por distancia: malla real cerca; siluetas low-poly (cono / esfera) coloreadas con el color medio de la hoja
    ///    a media y larga distancia; hierba y arbustos solo cerca.
    ///  - Sombras solo en árboles cercanos (y URP las limita además a su Shadow Distance).
    ///
    /// Se crea solo (RuntimeInitializeOnLoadMethod) si existe Resources/WildwingFX/VegetationConfig y la escena tiene terreno.
    /// Teclas: F3 = mostrar/ocultar vegetación (para comparar FPS), F4 = regenerar (tras cambiar la configuración).
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public class VegetationSystem : MonoBehaviour
    {
        private const string ConfigResourcePath = "WildwingFX/VegetationConfig";
        private const int MaxInstancesPerDraw = 1023;

        public VegetationConfig config;
        [Tooltip("Dibujar la vegetación (F3 lo alterna).")]
        public bool visible = true;

        [Header("Estadísticas (solo lectura)")]
        [SerializeField] private int treeCount;
        [SerializeField] private int shrubCount;
        [SerializeField] private int grassCount;
        [SerializeField] private float generationMilliseconds;
        [SerializeField] private int drawnNearLastFrame;
        [SerializeField] private int drawnFarLastFrame;

        // ------------------------------------------------------------------ tipos internos

        private class Part
        {
            public Mesh mesh;
            public Material[] materials; // uno por submalla
            public Matrix4x4 local;      // relativo a la raíz del prefab
            public bool isIdentity;
        }

        private class Proto
        {
            public VegetationKind kind;
            public float weight;
            public readonly List<Part> parts = new List<Part>();
            public Bounds localBounds;
            public Mesh farTopMesh, farSideMesh;   // null = sin impostor lejano (hierba, arbustos)
            public Material farTopMat, farSideMat;
            public bool impostorCaptured;          // true = foto del modelo real; false = imagen pintada de respaldo
            public float nearDistance, maxDistance;
            public bool castShadows;

            public Matrix4x4[] nearBuffer = new Matrix4x4[256];       // cerca, SIN sombra
            public int nearCount;
            public Matrix4x4[] nearShadowBuffer = new Matrix4x4[256]; // cerca y dentro de la Shadow Distance: CON sombra
            public int nearShadowCount;
            public Matrix4x4[] farBuffer = new Matrix4x4[256];
            public int farCount;
            public Matrix4x4[] sideBuffer = new Matrix4x4[256];
        }

        private class Cell
        {
            public Bounds bounds;
            public bool hasBounds;
            public List<Matrix4x4>[] instances;
        }

        // ------------------------------------------------------------------ estado

        private readonly List<Proto> protos = new List<Proto>();
        private readonly Dictionary<Material, Material> instancedMaterials = new Dictionary<Material, Material>();
        private readonly List<Object> ownedObjects = new List<Object>();
        private readonly Plane[] frustumPlanes = new Plane[6];
        private Matrix4x4[] partScratch = new Matrix4x4[256];

        private Cell[,] cells;
        private int cellsX, cellsZ;
        private Terrain terrain;
        private Vector3 terrainOrigin;
        private Bounds worldBounds;
        private System.Random rng;

        // ------------------------------------------------------------------ arranque automático

        private static bool sceneHooked;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (!sceneHooked)
            {
                SceneManager.sceneLoaded += (scene, mode) => TryCreate();
                sceneHooked = true;
            }
            TryCreate();
        }

        private static void TryCreate()
        {
            VegetationConfig cfg = Resources.Load<VegetationConfig>(ConfigResourcePath);
            if (cfg == null || !cfg.enabledAtRuntime) return;

            string sceneName = SceneManager.GetActiveScene().name;
            if (cfg.sceneNames != null && cfg.sceneNames.Length > 0 && System.Array.IndexOf(cfg.sceneNames, sceneName) < 0) return;
            if (Terrain.activeTerrain == null) return;
            if (FindAnyObjectByType<VegetationSystem>() != null) return;

            GameObject go = new GameObject("[VEGETATION]");
            VegetationSystem system = go.AddComponent<VegetationSystem>();
            system.config = cfg;
        }

        // ------------------------------------------------------------------ ciclo de vida

        private void Start()
        {
            terrain = Terrain.activeTerrain;
            if (config == null || terrain == null || terrain.terrainData == null)
            {
                enabled = false;
                return;
            }

            BuildPrototypes();
            if (protos.Count == 0)
            {
                Debug.LogWarning("[Wildwing] VegetationSystem: no hay prototipos válidos en la configuración.", this);
                enabled = false;
                return;
            }

            Generate();
            HideLegacyVegetation();
            LogImpostorSource();
        }

        private void Update()
        {
            // Tras recompilar scripts durante Play se pierden los datos no serializados: volver a generarlos.
            if (cells == null || protos.Count == 0)
            {
                terrain = Terrain.activeTerrain;
                if (config == null || terrain == null) return;
                BuildPrototypes();
                if (protos.Count == 0) return;
                Generate();
            }

            Keyboard kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.f3Key.wasPressedThisFrame) visible = !visible;
                if (kb.f4Key.wasPressedThisFrame) Generate();
            }

            if (visible) Render();
        }

        private void OnDestroy()
        {
            foreach (Object o in ownedObjects)
                if (o != null) Destroy(o);
            ownedObjects.Clear();
            instancedMaterials.Clear();
        }

        private void LogImpostorSource()
        {
            int captured = 0, painted = 0;
            foreach (Proto p in protos)
            {
                if (p.farTopMesh == null) continue;
                if (p.impostorCaptured) captured++; else painted++;
            }
            Debug.Log($"[Wildwing] Impostores de árboles lejanos: {captured} fotografiados del modelo real, {painted} pintados (respaldo).", this);
        }

        private void HideLegacyVegetation()
        {
            if (config.legacyRootsToHide == null) return;
            foreach (string rootName in config.legacyRootsToHide)
            {
                if (string.IsNullOrEmpty(rootName)) continue;
                GameObject legacy = GameObject.Find(rootName);
                if (legacy != null) legacy.SetActive(false);
            }
        }

        // ------------------------------------------------------------------ prototipos

        private void BuildPrototypes()
        {
            protos.Clear();
            foreach (VegetationPrototype src in config.prototypes)
            {
                if (src == null || src.prefab == null || src.weight <= 0f) continue;

                Proto p = new Proto { kind = src.kind, weight = src.weight };
                Matrix4x4 rootInverse = src.prefab.transform.worldToLocalMatrix;
                bool hasBounds = false;

                foreach (MeshRenderer r in src.prefab.GetComponentsInChildren<MeshRenderer>(true))
                {
                    MeshFilter mf = r.GetComponent<MeshFilter>();
                    if (mf == null || mf.sharedMesh == null) continue;

                    Part part = new Part
                    {
                        mesh = mf.sharedMesh,
                        local = rootInverse * r.transform.localToWorldMatrix
                    };
                    part.isIdentity = IsIdentity(part.local);

                    Material[] srcMats = r.sharedMaterials;
                    part.materials = new Material[part.mesh.subMeshCount];
                    for (int i = 0; i < part.materials.Length; i++)
                    {
                        Material m = srcMats.Length > 0 ? srcMats[Mathf.Min(i, srcMats.Length - 1)] : null;
                        part.materials[i] = GetInstancedMaterial(m);
                    }
                    p.parts.Add(part);

                    Bounds b = TransformBounds(part.mesh.bounds, part.local);
                    if (hasBounds) p.localBounds.Encapsulate(b);
                    else { p.localBounds = b; hasBounds = true; }
                }

                if (p.parts.Count == 0) continue;

                switch (p.kind)
                {
                    case VegetationKind.Broadleaf:
                    case VegetationKind.Conifer:
                        p.nearDistance = config.treeNearDistance;
                        p.maxDistance = Mathf.Max(config.treeNearDistance, config.treeFarDistance);
                        p.castShadows = config.treeShadows;
                        BuildFarRepresentation(p, protos.Count);
                        break;
                    case VegetationKind.Shrub:
                        p.nearDistance = p.maxDistance = config.shrubDistance;
                        break;
                    default:
                        p.nearDistance = p.maxDistance = config.grassDistance;
                        break;
                }

                protos.Add(p);
            }
        }

        private Material GetInstancedMaterial(Material source)
        {
            if (source == null) return null;
            if (instancedMaterials.TryGetValue(source, out Material cached)) return cached;

            // Copia en tiempo de ejecución: no se modifica el material original del proyecto.
            Material copy = new Material(source) { name = source.name + " (Instanced)", enableInstancing = true };
            instancedMaterials[source] = copy;
            ownedObjects.Add(copy);
            return copy;
        }

        // ------------------------------------------------------------------ LOD lejano (impostores 2D)

        /// <summary>
        /// Árbol lejano = dos imágenes 2D con recorte alfa (4 triángulos):
        ///  - Copa vista desde arriba, tumbada a la altura de la copa (lo que más se ve volando).
        ///  - Silueta lateral vertical que se orienta hacia la cámara cada frame (billboard).
        ///
        /// Las imágenes son FOTOS del propio modelo 3D (mismas texturas de hoja y corteza) tomadas al arrancar con una
        /// cámara ortográfica, para que al acercarse el cambio a la malla real sea casi imperceptible.
        /// Si la captura falla en algún equipo, se usan imágenes pintadas por CPU (CanopyImpostorPainter) como respaldo.
        /// </summary>
        private void BuildFarRepresentation(Proto p, int protoIndex)
        {
            Material foliage = null, trunk = null;
            foreach (Part part in p.parts)
                foreach (Material m in part.materials)
                {
                    if (m == null) continue;
                    if (IsAlphaClipped(m)) { if (foliage == null) foliage = m; }
                    else if (trunk == null) trunk = m;
                }
            if (foliage == null && trunk == null) return;

            Color leaf = AverageColor(foliage != null ? foliage : trunk);
            Color bark = AverageColor(trunk != null ? trunk : foliage);
            int size = Mathf.ClosestPowerOfTwo(Mathf.Clamp(config.impostorResolution, 32, 512));

            byte[] topPixels = CaptureImpostor(p, true, size, leaf);
            byte[] sidePixels = topPixels != null ? CaptureImpostor(p, false, size, leaf) : null;
            p.impostorCaptured = topPixels != null && sidePixels != null;

            if (!p.impostorCaptured)
            {
                var shape = p.kind == VegetationKind.Conifer ? CanopyImpostorPainter.Shape.Conifer : CanopyImpostorPainter.Shape.Broadleaf;
                int seed = config.seed * 31 + protoIndex * 7919;
                topPixels = CanopyImpostorPainter.PaintTop(shape, size, leaf.r, leaf.g, leaf.b, seed);
                sidePixels = CanopyImpostorPainter.PaintSide(shape, size, leaf.r, leaf.g, leaf.b, bark.r, bark.g, bark.b, seed);
            }

            Texture2D top = CreateImpostorTexture(topPixels, size, "ImpostorTop");
            Texture2D side = CreateImpostorTexture(sidePixels, size, "ImpostorSide");

            Material template = trunk != null ? trunk : foliage;
            p.farTopMat = MakeImpostorMaterial(template, top);
            p.farSideMat = MakeImpostorMaterial(template, side);

            Bounds b = p.localBounds;
            float radius = Mathf.Max(b.extents.x, b.extents.z);
            float crownHeight = b.min.y + b.size.y * (p.kind == VegetationKind.Conifer ? 0.55f : 0.78f);
            p.farTopMesh = BuildTopQuad(new Vector3(b.center.x, crownHeight, b.center.z), radius);
            p.farSideMesh = BuildSideQuad(new Vector3(b.center.x, 0f, b.center.z), radius, b.min.y, b.max.y);
            ownedObjects.Add(p.farTopMesh);
            ownedObjects.Add(p.farSideMesh);
        }

        private static bool IsAlphaClipped(Material m) =>
            (m.HasProperty("_AlphaClip") && m.GetFloat("_AlphaClip") > 0.5f) || m.IsKeywordEnabled("_ALPHATEST_ON");

        // ---------------- captura del modelo real

        private const string CaptureTemplatePath = "WildwingFX/WW_CutoutUnlit";
        private static int captureOrientation; // 0 = sin calibrar, 1 = normal, -1 = invertida en vertical, 2 = no funciona
        private Material captureTemplate;
        private readonly Dictionary<Material, Material> captureMaterials = new Dictionary<Material, Material>();

        /// <summary>
        /// Fotografía el prototipo con una cámara ortográfica (desde arriba o de lado) usando sus propias texturas,
        /// sin iluminación (solo albedo: la luz la pone luego la escena sobre el impostor). Devuelve null si falla.
        /// </summary>
        private byte[] CaptureImpostor(Proto p, bool top, int size, Color bleedColor)
        {
            if (!CalibrateCapture()) return null;

            Bounds b = p.localBounds;
            Vector3 c = b.center;
            float radius = Mathf.Max(b.extents.x, b.extents.z);

            Matrix4x4 view, proj;
            if (top)
            {
                // Desde arriba: derecha de la imagen = +X, arriba de la imagen = +Z (igual que las UV del quad de copa).
                Vector3 pos = c + Vector3.up * (b.extents.y + 5f);
                view = Matrix4x4.TRS(pos, Quaternion.LookRotation(Vector3.down, Vector3.forward), new Vector3(1f, 1f, -1f)).inverse;
                proj = Matrix4x4.Ortho(-radius, radius, -radius, radius, 0.1f, b.size.y + 10f);
            }
            else
            {
                // De lado (mirando hacia +Z): derecha = +X, arriba = +Y (igual que las UV del quad de silueta).
                Vector3 pos = new Vector3(c.x, c.y, c.z - (radius + 5f));
                view = Matrix4x4.TRS(pos, Quaternion.identity, new Vector3(1f, 1f, -1f)).inverse;
                proj = Matrix4x4.Ortho(-radius, radius, -b.extents.y, b.extents.y, 0.1f, radius * 2f + 10f);
            }

            // Supermuestreo x2 para bordes más limpios.
            int rtSize = size * 2;
            byte[] hi = RenderCapture(rtSize, view, proj, cb =>
            {
                foreach (Part part in p.parts)
                    for (int sub = 0; sub < part.mesh.subMeshCount; sub++)
                    {
                        Material mat = GetCaptureMaterial(part.materials[sub]);
                        if (mat != null) cb.DrawMesh(part.mesh, part.local, mat, sub, 0);
                    }
            });
            if (hi == null) return null;
            if (captureOrientation == -1) FlipVertical(hi, rtSize);

            byte[] img = Downsample2x(hi, rtSize);
            if (CoverageOf(img) < 0.005f) return null; // no ha salido nada: usar respaldo

            ApplyFakeOcclusion(img, size, top);
            BleedTransparentColor(img, bleedColor);
            return img;
        }

        /// <summary>Renderiza con un CommandBuffer a una RenderTexture y devuelve los píxeles RGBA (fila 0 = abajo).</summary>
        private static byte[] RenderCapture(int size, Matrix4x4 view, Matrix4x4 proj, System.Action<CommandBuffer> draw)
        {
            RenderTexture rt = RenderTexture.GetTemporary(size, size, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            RenderTexture previous = RenderTexture.active;
            CommandBuffer cb = new CommandBuffer { name = "Wildwing Impostor Capture" };
            try
            {
                cb.SetRenderTarget(rt);
                cb.ClearRenderTarget(true, true, new Color(0f, 0f, 0f, 0f));
                cb.SetViewProjectionMatrices(view, proj);
                draw(cb);
                Graphics.ExecuteCommandBuffer(cb);

                RenderTexture.active = rt;
                Texture2D read = new Texture2D(size, size, TextureFormat.RGBA32, false);
                read.ReadPixels(new Rect(0, 0, size, size), 0, 0);
                read.Apply(false);
                byte[] data = read.GetRawTextureData();
                Destroy(read);
                return data;
            }
            catch (System.Exception e)
            {
                Debug.LogWarning($"[Wildwing] Captura de impostor fallida, se usan imágenes pintadas: {e.Message}");
                return null;
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(rt);
                cb.Release();
            }
        }

        /// <summary>
        /// Comprueba una vez si la captura funciona en esta GPU y si sale invertida en vertical (depende de la API
        /// gráfica): dibuja un rectángulo blanco solo en la mitad superior y mira dónde aparece.
        /// </summary>
        private bool CalibrateCapture()
        {
            if (captureOrientation != 0) return captureOrientation != 2;

            Material white = GetCaptureMaterial(null);
            if (white == null) { captureOrientation = 2; return false; }

            Mesh upperHalf = new Mesh();
            upperHalf.SetVertices(new[] { new Vector3(-1f, 0.05f, 0f), new Vector3(1f, 0.05f, 0f), new Vector3(1f, 1f, 0f), new Vector3(-1f, 1f, 0f) });
            upperHalf.SetTriangles(new[] { 0, 2, 1, 0, 3, 2 }, 0);
            upperHalf.RecalculateBounds();

            const int size = 32;
            Matrix4x4 view = Matrix4x4.TRS(new Vector3(0f, 0f, -5f), Quaternion.identity, new Vector3(1f, 1f, -1f)).inverse;
            Matrix4x4 proj = Matrix4x4.Ortho(-1f, 1f, -1f, 1f, 0.1f, 10f);
            byte[] px = RenderCapture(size, view, proj, cb => cb.DrawMesh(upperHalf, Matrix4x4.identity, white, 0, 0));
            Destroy(upperHalf);

            if (px == null) { captureOrientation = 2; return false; }

            int topCount = 0, bottomCount = 0;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                    if (px[(y * size + x) * 4 + 3] > 127) { if (y >= size / 2) topCount++; else bottomCount++; }

            if (topCount > bottomCount * 3 && topCount > 50) captureOrientation = 1;
            else if (bottomCount > topCount * 3 && bottomCount > 50) captureOrientation = -1;
            else captureOrientation = 2;

            if (captureOrientation == 2)
                Debug.LogWarning("[Wildwing] La captura de impostores no funciona en esta GPU: se usan imágenes pintadas.");
            return captureOrientation != 2;
        }

        /// <summary>Material Unlit opaco con recorte alfa que reproduce la textura y el tinte del material original.</summary>
        private Material GetCaptureMaterial(Material source)
        {
            if (source != null && captureMaterials.TryGetValue(source, out Material cached)) return cached;

            if (captureTemplate == null) captureTemplate = Resources.Load<Material>(CaptureTemplatePath);
            if (captureTemplate == null) return null;

            Material m = new Material(captureTemplate) { name = "ImpostorCapture" };
            if (m.HasProperty("_Cull")) m.SetFloat("_Cull", 0f); // las hojas son planos de doble cara

            if (source != null)
            {
                Texture tex = source.HasProperty("_BaseMap") ? source.GetTexture("_BaseMap") : source.mainTexture;
                Color tint = source.HasProperty("_BaseColor") ? source.GetColor("_BaseColor") : source.color;
                UrpMaterialUtil.SetTexture(m, tex);
                UrpMaterialUtil.SetColor(m, tint);

                bool clip = IsAlphaClipped(source);
                if (m.HasProperty("_AlphaClip")) m.SetFloat("_AlphaClip", clip ? 1f : 0f);
                if (m.HasProperty("_Cutoff")) m.SetFloat("_Cutoff", source.HasProperty("_Cutoff") ? source.GetFloat("_Cutoff") : 0.5f);
                if (clip) m.EnableKeyword("_ALPHATEST_ON"); else m.DisableKeyword("_ALPHATEST_ON");
                captureMaterials[source] = m;
            }
            else
            {
                UrpMaterialUtil.SetTexture(m, Texture2D.whiteTexture);
                UrpMaterialUtil.SetColor(m, Color.white);
                m.DisableKeyword("_ALPHATEST_ON");
                if (m.HasProperty("_AlphaClip")) m.SetFloat("_AlphaClip", 0f);
            }

            ownedObjects.Add(m);
            return m;
        }

        private static void FlipVertical(byte[] px, int size)
        {
            int row = size * 4;
            byte[] tmp = new byte[row];
            for (int y = 0; y < size / 2; y++)
            {
                int a = y * row, b = (size - 1 - y) * row;
                System.Buffer.BlockCopy(px, a, tmp, 0, row);
                System.Buffer.BlockCopy(px, b, px, a, row);
                System.Buffer.BlockCopy(tmp, 0, px, b, row);
            }
        }

        /// <summary>Reduce a la mitad promediando 2x2 (color ponderado por alfa).</summary>
        private static byte[] Downsample2x(byte[] src, int srcSize)
        {
            int size = srcSize / 2;
            byte[] dst = new byte[size * size * 4];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float r = 0, g = 0, b = 0, a = 0;
                    for (int dy = 0; dy < 2; dy++)
                        for (int dx = 0; dx < 2; dx++)
                        {
                            int i = ((y * 2 + dy) * srcSize + (x * 2 + dx)) * 4;
                            float w = src[i + 3] / 255f;
                            r += src[i] * w; g += src[i + 1] * w; b += src[i + 2] * w; a += w;
                        }
                    int o = (y * size + x) * 4;
                    if (a > 0f) { dst[o] = (byte)(r / a); dst[o + 1] = (byte)(g / a); dst[o + 2] = (byte)(b / a); }
                    dst[o + 3] = (byte)Mathf.RoundToInt(a / 4f * 255f);
                }
            return dst;
        }

        private static float CoverageOf(byte[] px)
        {
            int n = px.Length / 4, count = 0;
            for (int i = 0; i < n; i++) if (px[i * 4 + 3] > 127) count++;
            return n > 0 ? count / (float)n : 0f;
        }

        /// <summary>
        /// La foto es solo albedo (sin luz). Se añade una oclusión suave para dar volumen: de lado, la parte baja de la copa
        /// más oscura; desde arriba, el borde de la copa más oscuro que el centro.
        /// </summary>
        private static void ApplyFakeOcclusion(byte[] px, int size, bool top)
        {
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    int i = (y * size + x) * 4;
                    if (px[i + 3] == 0) continue;
                    float u = (x + 0.5f) / size - 0.5f, v = (y + 0.5f) / size;
                    float shade = top
                        ? Mathf.Lerp(1.0f, 0.78f, Mathf.Clamp01(Mathf.Sqrt(u * u + (v - 0.5f) * (v - 0.5f)) * 2f))
                        : Mathf.Lerp(0.72f, 1.0f, Mathf.Pow(v, 0.7f));
                    px[i] = (byte)(px[i] * shade);
                    px[i + 1] = (byte)(px[i + 1] * shade);
                    px[i + 2] = (byte)(px[i + 2] * shade);
                }
        }

        /// <summary>Los píxeles transparentes toman el color medio de la hoja: así el filtrado no mete bordes negros.</summary>
        private static void BleedTransparentColor(byte[] px, Color color)
        {
            byte r = (byte)(Mathf.Clamp01(color.r) * 255f), g = (byte)(Mathf.Clamp01(color.g) * 255f), b = (byte)(Mathf.Clamp01(color.b) * 255f);
            for (int i = 0; i < px.Length; i += 4)
                if (px[i + 3] == 0) { px[i] = r; px[i + 1] = g; px[i + 2] = b; }
        }

        // ---------------- material y textura del impostor

        /// <summary>Material URP Lit con recorte alfa y doble cara, a partir de un material del propio pack.</summary>
        private Material MakeImpostorMaterial(Material template, Texture2D texture)
        {
            Material m = new Material(template) { name = template.name + " Impostor", enableInstancing = true };
            foreach (string tex in new[] { "_BumpMap", "_MetallicGlossMap", "_SpecGlossMap", "_OcclusionMap", "_EmissionMap" })
                if (m.HasProperty(tex)) m.SetTexture(tex, null);
            m.DisableKeyword("_NORMALMAP");
            m.DisableKeyword("_METALLICSPECGLOSSMAP");
            m.DisableKeyword("_OCCLUSIONMAP");
            m.DisableKeyword("_EMISSION");

            Color tint = Color.white * config.farColorMultiplier;
            tint.a = 1f;
            if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", texture);
            if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", texture);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", tint);
            if (m.HasProperty("_Color")) m.SetColor("_Color", tint);

            if (m.HasProperty("_Surface")) m.SetFloat("_Surface", 0f);
            if (m.HasProperty("_AlphaClip")) m.SetFloat("_AlphaClip", 1f);
            if (m.HasProperty("_Cutoff")) m.SetFloat("_Cutoff", 0.5f);
            m.EnableKeyword("_ALPHATEST_ON");
            if (m.HasProperty("_Cull")) m.SetFloat("_Cull", 0f); // doble cara
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0f);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0f);
            m.SetOverrideTag("RenderType", "TransparentCutout");
            m.renderQueue = (int)RenderQueue.AlphaTest;

            ownedObjects.Add(m);
            return m;
        }

        /// <summary>Crea la textura del impostor con mipmaps que conservan la cobertura alfa (para que no "adelgace" a lo lejos).</summary>
        private Texture2D CreateImpostorTexture(byte[] rgba, int size, string textureName)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, true, false)
            {
                name = textureName,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Trilinear,
                anisoLevel = 2
            };
            tex.SetPixelData(rgba, 0);
            tex.Apply(true, false);
            PreserveAlphaCoverage(tex, 128);
            tex.Apply(false, true); // subir los mips corregidos y liberar la copia en CPU
            ownedObjects.Add(tex);
            return tex;
        }

        /// <summary>
        /// Con recorte alfa, los mips promedian el alfa y el árbol se va "comiendo" con la distancia. Se reescala el
        /// alfa de cada mip para que el porcentaje de píxeles visibles sea el mismo que en la imagen original.
        /// </summary>
        private static void PreserveAlphaCoverage(Texture2D tex, byte cutoff)
        {
            float target = AlphaCoverage(tex.GetPixels32(0), 1f, cutoff);
            for (int mip = 1; mip < tex.mipmapCount; mip++)
            {
                Color32[] px = tex.GetPixels32(mip);
                float lo = 0.5f, hi = 8f;
                for (int it = 0; it < 12; it++)
                {
                    float mid = (lo + hi) * 0.5f;
                    if (AlphaCoverage(px, mid, cutoff) < target) lo = mid; else hi = mid;
                }
                for (int i = 0; i < px.Length; i++)
                    px[i].a = (byte)Mathf.Min(255, Mathf.RoundToInt(px[i].a * hi));
                tex.SetPixels32(px, mip);
            }
        }

        private static float AlphaCoverage(Color32[] px, float scale, byte cutoff)
        {
            int count = 0;
            for (int i = 0; i < px.Length; i++)
                if (px[i].a * scale > cutoff) count++;
            return px.Length > 0 ? count / (float)px.Length : 0f;
        }

        /// <summary>Color medio (ponderado por alfa) de la textura base de un material, multiplicado por su tinte.</summary>
        private static Color AverageColor(Material m)
        {
            if (m == null) return new Color(0.25f, 0.35f, 0.2f);
            Color tint = m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : m.color;
            Texture tex = m.HasProperty("_BaseMap") ? m.GetTexture("_BaseMap") : m.mainTexture;
            if (tex == null) return tint;

            const int size = 32;
            RenderTexture rt = RenderTexture.GetTemporary(size, size, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            RenderTexture previous = RenderTexture.active;
            Graphics.Blit(tex, rt);
            RenderTexture.active = rt;
            Texture2D read = new Texture2D(size, size, TextureFormat.RGBA32, false);
            read.ReadPixels(new Rect(0, 0, size, size), 0, 0);
            read.Apply(false);
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(rt);

            Color32[] px = read.GetPixels32();
            Destroy(read);

            double r = 0, g = 0, b = 0, w = 0;
            foreach (Color32 c in px)
            {
                double a = c.a / 255.0;
                r += c.r * a; g += c.g * a; b += c.b * a; w += a;
            }
            if (w < 1e-3) return tint;
            Color avg = new Color((float)(r / w / 255.0), (float)(g / w / 255.0), (float)(b / w / 255.0), 1f);
            return avg * tint;
        }

        // ---------------- mallas del impostor

        /// <summary>Quad horizontal (copa vista desde arriba) en espacio local del prototipo.</summary>
        private static Mesh BuildTopQuad(Vector3 center, float radius)
        {
            Mesh mesh = new Mesh { name = "ImpostorTopQuad" };
            mesh.SetVertices(new[]
            {
                center + new Vector3(-radius, 0f, -radius), center + new Vector3(radius, 0f, -radius),
                center + new Vector3(radius, 0f, radius),   center + new Vector3(-radius, 0f, radius)
            });
            mesh.SetUVs(0, new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f) });
            mesh.SetNormals(new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up });
            mesh.SetTriangles(new[] { 0, 2, 1, 0, 3, 2 }, 0);
            mesh.RecalculateBounds();
            mesh.UploadMeshData(true);
            return mesh;
        }

        /// <summary>Quad vertical (silueta lateral) apoyado en la base; se orienta a la cámara cada frame.</summary>
        private static Mesh BuildSideQuad(Vector3 offset, float radius, float yMin, float yMax)
        {
            // Normal algo inclinada hacia arriba: la silueta recibe luz del sol como una copa, no como una pared.
            Vector3 n = new Vector3(0f, 0.5f, -0.87f).normalized;
            Mesh mesh = new Mesh { name = "ImpostorSideQuad" };
            mesh.SetVertices(new[]
            {
                new Vector3(-radius, yMin, 0f), new Vector3(radius, yMin, 0f),
                new Vector3(radius, yMax, 0f),  new Vector3(-radius, yMax, 0f)
            });
            mesh.SetUVs(0, new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f) });
            mesh.SetNormals(new[] { n, n, n, n });
            mesh.SetTriangles(new[] { 0, 2, 1, 0, 3, 2 }, 0);
            mesh.RecalculateBounds();
            mesh.UploadMeshData(true);
            return mesh;
        }

        // ------------------------------------------------------------------ generación de biomas

        /// <summary>Genera (o regenera) todas las instancias según la configuración actual.</summary>
        public void Generate()
        {
            Stopwatch sw = Stopwatch.StartNew();
            rng = new System.Random(config.seed);
            treeCount = shrubCount = grassCount = 0;

            // Primero los ríos: excavan el cauce en el terreno y marcan dónde no debe crecer nada.
            RiverSystem rivers = RiverSystem.EnsureBuilt();

            TerrainData td = terrain.terrainData;
            terrainOrigin = terrain.GetPosition();
            Vector3 size = td.size;
            worldBounds = new Bounds(terrainOrigin + size * 0.5f, size + new Vector3(0f, 120f, 0f));

            float cellSize = Mathf.Max(20f, config.cellSize);
            cellsX = Mathf.CeilToInt(size.x / cellSize);
            cellsZ = Mathf.CeilToInt(size.z / cellSize);
            cells = new Cell[cellsX, cellsZ];

            float water = WaterBody.Instance != null ? WaterBody.Instance.waterLevel : config.fallbackWaterLevel;
            float maxHeight = terrainOrigin.y + td.bounds.max.y;

            int maskRes;
            Color32[] mask = ReadMask(out maskRes);

            float ox = R() * 1000f, oz = R() * 1000f;
            float spacing = Mathf.Max(1f, config.sampleSpacing);
            int cols = Mathf.FloorToInt(size.x / spacing), rows = Mathf.FloorToInt(size.z / spacing);
            float edge = Mathf.Max(0.001f, config.forestEdgeWidth);

            for (int i = 0; i < cols; i++)
            {
                for (int j = 0; j < rows; j++)
                {
                    float lx = (i + R()) * spacing, lz = (j + R()) * spacing;
                    float nx = lx / size.x, nz = lz / size.z;
                    float h = terrainOrigin.y + td.GetInterpolatedHeight(nx, nz);
                    if (h < water + config.shoreMargin) continue;

                    // Ríos: nada dentro del agua; bosque de ribera denso junto a la orilla (1 = pegado al agua, 0 = lejos)
                    float riparian = 0f;
                    if (rivers != null)
                    {
                        float wxr = terrainOrigin.x + lx, wzr = terrainOrigin.z + lz;
                        if (rivers.IsBlocked(wxr, wzr)) continue;
                        float riverDistance = rivers.DistanceToWater(wxr, wzr);
                        if (riverDistance < config.riparianWidth) riparian = 1f - riverDistance / Mathf.Max(1f, config.riparianWidth);

                        // Árbol extra cerca del agua (la rejilla sola se queda corta para una ribera frondosa)
                        if (riparian > 0.25f && R() < config.riparianTreeDensity * riparian * 0.6f)
                        {
                            float ex = Mathf.Clamp(lx + (R() - 0.5f) * spacing, 0f, size.x);
                            float ez = Mathf.Clamp(lz + (R() - 0.5f) * spacing, 0f, size.z);
                            float eh = terrainOrigin.y + td.GetInterpolatedHeight(ex / size.x, ez / size.z);
                            float exw = terrainOrigin.x + ex, ezw = terrainOrigin.z + ez;
                            if (eh >= water + config.shoreMargin && !rivers.IsBlocked(exw, ezw))
                                Place(R() < 0.3f ? VegetationKind.Conifer : VegetationKind.Broadleaf, exw, ezw, eh);
                        }
                    }

                    float rock = 0f;
                    if (mask != null)
                    {
                        Color32 c = SampleMask(mask, maskRes, nx, nz);
                        float r = c.r / 255f, g = c.g / 255f, b = c.b / 255f;
                        if (b - r > config.waterColorThreshold) continue; // cauce de río pintado
                        rock = Mathf.InverseLerp(config.rockColorStart, config.rockColorFull, r - g);
                    }

                    float slope = td.GetSteepness(nx, nz);
                    float alt = Mathf.InverseLerp(water, maxHeight, h);
                    if (alt > config.bareLine || slope > config.bareSlope) continue;

                    float wx = terrainOrigin.x + lx, wz = terrainOrigin.z + lz;

                    // ---- Montaña
                    bool mountain = alt > config.treeLine || slope > config.mountainSlope || rock > 0.5f;
                    if (mountain)
                    {
                        float m = 1f - 0.6f * rock;
                        // Las riberas de los valles encajados son empinadas: también ahí bosque junto al río
                        float mountainTrees = Mathf.Max(config.mountainTreeDensity * m, config.riparianTreeDensity * riparian * 0.8f);
                        float mountainShrubs = Mathf.Max(config.mountainShrubDensity, config.riparianShrubDensity * riparian);
                        if (R() < mountainTrees)
                            Place(riparian > 0.3f && R() < 0.5f ? VegetationKind.Broadleaf : VegetationKind.Conifer, wx, wz, h);
                        else if (R() < mountainShrubs) Place(VegetationKind.Shrub, wx, wz, h);
                        continue;
                    }

                    // ---- Pradera (0..1, con borde difuso) frente a bosque
                    float noise = Mathf.PerlinNoise(wx / config.meadowNoiseScale + ox, wz / config.meadowNoiseScale + oz) * 0.75f
                                + Mathf.PerlinNoise(wx / (config.meadowNoiseScale * 0.35f) + ox * 1.7f,
                                                    wz / (config.meadowNoiseScale * 0.35f) + oz * 1.3f) * 0.25f;
                    float meadow = (slope < config.meadowMaxSlope && alt < config.meadowMaxAltitude)
                        ? Mathf.InverseLerp(config.meadowThreshold - edge, config.meadowThreshold + edge, noise)
                        : 0f;

                    float treeDensity = config.forestTreeDensity * (1f - meadow) * (1f - 0.7f * rock)
                                      + config.meadowTreeDensity * meadow;
                    float shrubDensity = config.forestShrubDensity * (1f - meadow) + config.meadowShrubDensity * meadow;
                    treeDensity = Mathf.Lerp(treeDensity, Mathf.Max(treeDensity, config.riparianTreeDensity), riparian);
                    shrubDensity = Mathf.Lerp(shrubDensity, Mathf.Max(shrubDensity, config.riparianShrubDensity), riparian);

                    if (R() < treeDensity)
                    {
                        float coniferChance = Mathf.InverseLerp(config.coniferStart, config.coniferFull, alt);
                        coniferChance *= Mathf.Lerp(1f, 0.3f, meadow); // en pradera, sobre todo árboles sueltos de hoja ancha
                        coniferChance *= 1f - 0.5f * riparian;         // ribera: más frondosas
                        Place(R() < coniferChance ? VegetationKind.Conifer : VegetationKind.Broadleaf, wx, wz, h);
                    }
                    else if (R() < shrubDensity)
                    {
                        Place(VegetationKind.Shrub, wx, wz, h);
                    }

                    // ---- Hierba en la pradera
                    if (meadow > 0.35f)
                    {
                        for (int k = 0; k < config.meadowGrassPerSample; k++)
                        {
                            if (R() >= config.meadowGrassDensity * meadow) continue;
                            float gx = Mathf.Clamp(lx + (R() - 0.5f) * spacing, 0f, size.x);
                            float gz = Mathf.Clamp(lz + (R() - 0.5f) * spacing, 0f, size.z);
                            float gh = terrainOrigin.y + td.GetInterpolatedHeight(gx / size.x, gz / size.z);
                            if (gh < water + config.shoreMargin) continue;
                            if (rivers != null && rivers.IsBlocked(terrainOrigin.x + gx, terrainOrigin.z + gz)) continue; // nada en el agua
                            Place(VegetationKind.Grass, terrainOrigin.x + gx, terrainOrigin.z + gz, gh);
                        }
                    }
                }
            }

            sw.Stop();
            generationMilliseconds = (float)sw.Elapsed.TotalMilliseconds;
            Debug.Log($"[Wildwing] Vegetación generada en {generationMilliseconds:F0} ms: {treeCount} árboles, " +
                      $"{shrubCount} arbustos, {grassCount} matas de hierba. F3 = mostrar/ocultar, F4 = regenerar.", this);
        }

        private float R() => (float)rng.NextDouble();

        private void Place(VegetationKind kind, float wx, float wz, float groundY)
        {
            int index = PickPrototype(kind);
            if (index < 0) return;
            Proto p = protos[index];

            Vector2 heightRange = kind switch
            {
                VegetationKind.Broadleaf => config.broadleafHeight,
                VegetationKind.Conifer => config.coniferHeight,
                VegetationKind.Shrub => config.shrubHeight,
                _ => config.grassHeight
            };
            float targetHeight = Mathf.Lerp(heightRange.x, heightRange.y, R());
            float scale = targetHeight / Mathf.Max(0.01f, p.localBounds.size.y);
            float sink = kind == VegetationKind.Grass || kind == VegetationKind.Shrub ? config.sinkIntoGround * 0.3f : config.sinkIntoGround;

            Vector3 pos = new Vector3(wx, groundY - sink, wz);
            Matrix4x4 m = Matrix4x4.TRS(pos, Quaternion.Euler(0f, R() * 360f, 0f), Vector3.one * scale);

            int cx = Mathf.Clamp(Mathf.FloorToInt((wx - terrainOrigin.x) / Mathf.Max(20f, config.cellSize)), 0, cellsX - 1);
            int cz = Mathf.Clamp(Mathf.FloorToInt((wz - terrainOrigin.z) / Mathf.Max(20f, config.cellSize)), 0, cellsZ - 1);
            Cell cell = cells[cx, cz];
            if (cell == null)
            {
                cell = new Cell { instances = new List<Matrix4x4>[protos.Count] };
                cells[cx, cz] = cell;
            }
            if (cell.instances[index] == null) cell.instances[index] = new List<Matrix4x4>();
            cell.instances[index].Add(m);

            Bounds b = TransformBounds(p.localBounds, m);
            if (cell.hasBounds) cell.bounds.Encapsulate(b);
            else { cell.bounds = b; cell.hasBounds = true; }

            switch (kind)
            {
                case VegetationKind.Broadleaf:
                case VegetationKind.Conifer: treeCount++; break;
                case VegetationKind.Shrub: shrubCount++; break;
                default: grassCount++; break;
            }
        }

        private int PickPrototype(VegetationKind kind)
        {
            float total = 0f;
            for (int i = 0; i < protos.Count; i++)
                if (protos[i].kind == kind) total += protos[i].weight;
            if (total <= 0f) return -1;

            float r = R() * total;
            int last = -1;
            for (int i = 0; i < protos.Count; i++)
            {
                if (protos[i].kind != kind) continue;
                last = i;
                r -= protos[i].weight;
                if (r <= 0f) return i;
            }
            return last;
        }

        /// <summary>Lee la máscara de biomas a baja resolución vía GPU (no requiere que la textura sea legible).</summary>
        private Color32[] ReadMask(out int res)
        {
            res = Mathf.Clamp(config.maskResolution, 64, 2048);
            if (config.biomeMask == null) return null;

            RenderTexture rt = RenderTexture.GetTemporary(res, res, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            RenderTexture previous = RenderTexture.active;
            Graphics.Blit(config.biomeMask, rt);
            RenderTexture.active = rt;
            Texture2D read = new Texture2D(res, res, TextureFormat.RGBA32, false);
            read.ReadPixels(new Rect(0, 0, res, res), 0, 0);
            read.Apply(false);
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(rt);

            Color32[] pixels = read.GetPixels32();
            Destroy(read);
            return pixels;
        }

        private static Color32 SampleMask(Color32[] mask, int res, float u, float v)
        {
            int x = Mathf.Clamp((int)(u * res), 0, res - 1);
            int y = Mathf.Clamp((int)(v * res), 0, res - 1);
            return mask[y * res + x];
        }

        // ------------------------------------------------------------------ render

        private void Render()
        {
            Camera cam = Camera.main;
            if (cam == null || cells == null) return;

            Vector3 camPos = cam.transform.position;
            GeometryUtility.CalculateFrustumPlanes(cam, frustumPlanes);

            foreach (Proto p in protos) { p.nearCount = 0; p.nearShadowCount = 0; p.farCount = 0; }

            // Solo proyectan sombra los arboles dentro de la Shadow Distance de URP. Antes proyectaban todos los
            // cercanos (hasta 150 m) y, como el lote usaba los limites de todo el mundo, se pintaban en TODAS las
            // cascadas de sombra: era lo que hundia los FPS al volar entre arboles.
            float shadowDist = CurrentShadowDistance();
            float shadow2 = shadowDist * shadowDist;

            for (int x = 0; x < cellsX; x++)
            {
                for (int z = 0; z < cellsZ; z++)
                {
                    Cell cell = cells[x, z];
                    if (cell == null || !cell.hasBounds) continue;
                    if (!GeometryUtility.TestPlanesAABB(frustumPlanes, cell.bounds)) continue;

                    float dMin = Mathf.Sqrt(cell.bounds.SqrDistance(camPos));
                    float dMax = Vector3.Distance(camPos, cell.bounds.center) + cell.bounds.extents.magnitude;

                    for (int k = 0; k < protos.Count; k++)
                    {
                        List<Matrix4x4> list = cell.instances[k];
                        if (list == null || list.Count == 0) continue;
                        Proto p = protos[k];
                        if (dMin > p.maxDistance) continue;

                        if (dMin > p.nearDistance)
                        {
                            if (p.farTopMesh != null) AppendAll(list, ref p.farBuffer, ref p.farCount);
                        }
                        else if (dMax <= p.nearDistance && (!p.castShadows || dMin > shadowDist))
                        {
                            AppendAll(list, ref p.nearBuffer, ref p.nearCount);
                        }
                        else if (p.castShadows && dMax <= Mathf.Min(shadowDist, p.nearDistance))
                        {
                            AppendAll(list, ref p.nearShadowBuffer, ref p.nearShadowCount);
                        }
                        else
                        {
                            float near2 = p.nearDistance * p.nearDistance, max2 = p.maxDistance * p.maxDistance;
                            for (int i = 0; i < list.Count; i++)
                            {
                                Matrix4x4 m = list[i];
                                float dx = m.m03 - camPos.x, dy = m.m13 - camPos.y, dz = m.m23 - camPos.z;
                                float d2 = dx * dx + dy * dy + dz * dz;
                                if (d2 <= near2)
                                {
                                    if (p.castShadows && d2 <= shadow2) Append(m, ref p.nearShadowBuffer, ref p.nearShadowCount);
                                    else Append(m, ref p.nearBuffer, ref p.nearCount);
                                }
                                else if (p.farTopMesh != null && d2 <= max2) Append(m, ref p.farBuffer, ref p.farCount);
                            }
                        }
                    }
                }
            }

            // Todas las siluetas laterales miran en la dirección horizontal de la cámara (billboard cilíndrico).
            Vector3 flatForward = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up);
            if (flatForward.sqrMagnitude < 1e-4f) flatForward = Vector3.ProjectOnPlane(cam.transform.up, Vector3.up);
            Quaternion billboard = Quaternion.LookRotation(flatForward.normalized, Vector3.up);

            // Limites ajustados para el lote con sombra: asi URP solo lo mete en las cascadas que lo tocan.
            Bounds shadowBounds = new Bounds(camPos, Vector3.one * (2f * shadowDist + 80f));

            int near = 0, far = 0;
            foreach (Proto p in protos)
            {
                near += p.nearCount + p.nearShadowCount;
                far += p.farCount;
                DrawNear(p, p.nearBuffer, p.nearCount, ShadowCastingMode.Off, worldBounds);
                DrawNear(p, p.nearShadowBuffer, p.nearShadowCount, ShadowCastingMode.On, shadowBounds);
                DrawFar(p, billboard);
            }
            drawnNearLastFrame = near;
            drawnFarLastFrame = far;
        }

        private static float CurrentShadowDistance()
        {
            var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            return urp != null ? urp.shadowDistance : QualitySettings.shadowDistance;
        }

        private void DrawNear(Proto p, Matrix4x4[] buffer, int count, ShadowCastingMode shadows, Bounds bounds)
        {
            if (count == 0) return;

            foreach (Part part in p.parts)
            {
                Matrix4x4[] data = buffer;
                if (!part.isIdentity)
                {
                    EnsureCapacity(ref partScratch, count);
                    for (int i = 0; i < count; i++) partScratch[i] = buffer[i] * part.local;
                    data = partScratch;
                }

                for (int sub = 0; sub < part.mesh.subMeshCount; sub++)
                {
                    Material mat = part.materials[sub];
                    if (mat == null) continue;
                    RenderParams rp = new RenderParams(mat)
                    {
                        worldBounds = bounds,
                        shadowCastingMode = shadows,
                        receiveShadows = true,
                        layer = gameObject.layer
                    };
                    DrawChunks(rp, part.mesh, sub, data, count);
                }
            }
        }

        private void DrawFar(Proto p, Quaternion billboard)
        {
            if (p.farCount == 0 || p.farTopMesh == null) return;

            // Copa vista desde arriba: usa la matriz de la instancia tal cual (con su giro aleatorio).
            RenderParams top = new RenderParams(p.farTopMat)
            {
                worldBounds = worldBounds, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = true, layer = gameObject.layer
            };
            DrawChunks(top, p.farTopMesh, 0, p.farBuffer, p.farCount);

            // Silueta lateral: misma posición y escala, pero orientada hacia la cámara.
            EnsureCapacity(ref p.sideBuffer, p.farCount);
            Vector3 right = billboard * Vector3.right, forward = billboard * Vector3.forward;
            for (int i = 0; i < p.farCount; i++)
            {
                Matrix4x4 m = p.farBuffer[i];
                float s = Mathf.Sqrt(m.m00 * m.m00 + m.m10 * m.m10 + m.m20 * m.m20);
                Matrix4x4 o = Matrix4x4.identity;
                o.m00 = right.x * s;   o.m10 = right.y * s;   o.m20 = right.z * s;
                o.m01 = 0f;            o.m11 = s;             o.m21 = 0f;
                o.m02 = forward.x * s; o.m12 = forward.y * s; o.m22 = forward.z * s;
                o.m03 = m.m03;         o.m13 = m.m13;         o.m23 = m.m23;
                p.sideBuffer[i] = o;
            }
            RenderParams side = new RenderParams(p.farSideMat)
            {
                worldBounds = worldBounds, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = true, layer = gameObject.layer
            };
            DrawChunks(side, p.farSideMesh, 0, p.sideBuffer, p.farCount);
        }

        private static void DrawChunks(RenderParams rp, Mesh mesh, int submesh, Matrix4x4[] data, int count)
        {
            for (int start = 0; start < count; start += MaxInstancesPerDraw)
                Graphics.RenderMeshInstanced(rp, mesh, submesh, data, Mathf.Min(MaxInstancesPerDraw, count - start), start);
        }

        // ------------------------------------------------------------------ utilidades

        private static void AppendAll(List<Matrix4x4> list, ref Matrix4x4[] buffer, ref int count)
        {
            EnsureCapacity(ref buffer, count + list.Count);
            list.CopyTo(0, buffer, count, list.Count);
            count += list.Count;
        }

        private static void Append(Matrix4x4 m, ref Matrix4x4[] buffer, ref int count)
        {
            EnsureCapacity(ref buffer, count + 1);
            buffer[count++] = m;
        }

        private static void EnsureCapacity(ref Matrix4x4[] buffer, int needed)
        {
            if (buffer.Length >= needed) return;
            int size = buffer.Length;
            while (size < needed) size *= 2;
            System.Array.Resize(ref buffer, size);
        }

        private static bool IsIdentity(Matrix4x4 m)
        {
            Matrix4x4 id = Matrix4x4.identity;
            for (int i = 0; i < 16; i++)
                if (Mathf.Abs(m[i] - id[i]) > 1e-5f) return false;
            return true;
        }

        private static Bounds TransformBounds(Bounds b, Matrix4x4 m)
        {
            Vector3 c = m.MultiplyPoint3x4(b.center);
            Vector3 e = b.extents;
            Vector3 ax = m.MultiplyVector(new Vector3(e.x, 0f, 0f));
            Vector3 ay = m.MultiplyVector(new Vector3(0f, e.y, 0f));
            Vector3 az = m.MultiplyVector(new Vector3(0f, 0f, e.z));
            Vector3 ext = new Vector3(
                Mathf.Abs(ax.x) + Mathf.Abs(ay.x) + Mathf.Abs(az.x),
                Mathf.Abs(ax.y) + Mathf.Abs(ay.y) + Mathf.Abs(az.y),
                Mathf.Abs(ax.z) + Mathf.Abs(ay.z) + Mathf.Abs(az.z));
            return new Bounds(c, ext * 2f);
        }
    }
}
