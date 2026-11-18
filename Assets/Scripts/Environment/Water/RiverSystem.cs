using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Debug = UnityEngine.Debug;

namespace Wildwing.Environment
{
    /// <summary>
    /// Ríos generados al darle a Play: nacen al pie de las montañas y bajan por el FONDO de los valles hasta los lagos.
    ///
    /// TRAZADO (hidrología sobre una rejilla del relieve de ~4 m):
    ///  1. Lagos = zonas del terreno por debajo del nivel del agua.
    ///  2. "Priority-flood" desde los lagos: rellena las hondonadas cerradas y da a cada punto la dirección por la que
    ///     correría el agua (la de máxima pendiente). Acumulando el área que drena por cada punto salen los cauces
    ///     naturales del relieve: las líneas del fondo de los valles.
    ///  3. Para cada cauce que llega a un lago se sube por su rama principal hasta el pie de la montaña (cuenca mínima,
    ///     altitud máxima). Se descartan los que exigirían excavar mucho y se eligen los mejores separados entre sí.
    ///
    /// GEOMETRÍA:
    ///  - Trazado suavizado (gaussiano + Chaikin): curvas amplias, sin zigzag de la rejilla.
    ///  - La anchura crece con el caudal (área drenada) y en el nacimiento empieza como un hilo de agua.
    ///  - La superficie del agua siempre baja o se mantiene río abajo.
    ///  - Se modelan cauce y orillas en una COPIA del TerrainData (el asset no se toca; al salir de Play todo vuelve a estar
    ///    como antes): el río queda encajado en el fondo de un pequeño valle.
    ///  - Cinta de malla con una copia del material de agua del lago, con menos espuma (un río es poco profundo).
    ///  - La vegetación consulta DistanceToWater()/IsBlocked() para el bosque de ribera y para no crecer dentro del agua.
    /// </summary>
    [DefaultExecutionOrder(-200)]
    public class RiverSystem : MonoBehaviour
    {
        private const string ConfigResourcePath = "WildwingFX/RiverConfig";
        private const float MaskCellSize = 2f;
        private const byte FarFromWater = 255;

        public RiverConfig config;

        [Header("Estadísticas (solo lectura)")]
        [SerializeField] private int riversBuilt;
        [SerializeField] private float generationMilliseconds;

        // Serializado para sobrevivir a una recompilación durante Play (si no, se excavaría el terreno dos veces).
        [SerializeField, HideInInspector] private bool built;
        [SerializeField, HideInInspector] private TerrainData originalData;
        [SerializeField, HideInInspector] private TerrainData carvedData;
        [SerializeField, HideInInspector] private Terrain terrain;
        [SerializeField, HideInInspector] private byte[] edgeDistance; // metros hasta la orilla del agua (255 = lejos)
        [SerializeField, HideInInspector] private int maskWidth, maskHeight;
        [SerializeField, HideInInspector] private Vector3 maskOrigin;
        [SerializeField, HideInInspector] private List<Object> ownedObjects = new List<Object>();

        public static RiverSystem Instance { get; private set; }

        private class River
        {
            public readonly List<Vector3> points = new List<Vector3>(); // y = superficie del agua
            public readonly List<float> halfWidths = new List<float>();
        }

        private struct Candidate
        {
            public float score, length, catchment;
            public List<int> path; // nacimiento -> desembocadura (índices de la rejilla)
        }

        // ------------------------------------------------------------------ arranque automático

        private static bool sceneHooked;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (!sceneHooked)
            {
                SceneManager.sceneLoaded += (scene, mode) => EnsureBuilt();
                sceneHooked = true;
            }
            EnsureBuilt();
        }

        /// <summary>Crea y genera los ríos si corresponde a esta escena. Devuelve null si no hay ríos.</summary>
        public static RiverSystem EnsureBuilt()
        {
            if (Instance == null) Instance = FindAnyObjectByType<RiverSystem>();
            if (Instance != null)
            {
                Instance.Build();
                return Instance;
            }

            RiverConfig cfg = Resources.Load<RiverConfig>(ConfigResourcePath);
            if (cfg == null || !cfg.enabledAtRuntime) return null;
            string sceneName = SceneManager.GetActiveScene().name;
            if (cfg.sceneNames != null && cfg.sceneNames.Length > 0 && System.Array.IndexOf(cfg.sceneNames, sceneName) < 0) return null;
            if (Terrain.activeTerrain == null) return null;

            GameObject go = new GameObject("[RIVERS]");
            RiverSystem system = go.AddComponent<RiverSystem>();
            system.config = cfg;
            system.Build();
            return system;
        }

        private void Awake()
        {
            if (Instance == null) Instance = this;
        }

        private void OnEnable()
        {
            if (Instance == null) Instance = this;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;

            // Devolver al terreno sus datos originales y liberar la copia modelada.
            if (terrain != null && originalData != null && terrain.terrainData == carvedData)
            {
                terrain.terrainData = originalData;
                TerrainCollider tc = terrain.GetComponent<TerrainCollider>();
                if (tc != null) tc.terrainData = originalData;
            }
            if (carvedData != null) Destroy(carvedData);
            foreach (Object o in ownedObjects)
                if (o != null) Destroy(o);
            ownedObjects.Clear();
        }

        // ------------------------------------------------------------------ consultas para la vegetación

        /// <summary>Metros desde ese punto (mundo) hasta la orilla del río más cercano; 0 dentro del agua; infinito si está lejos.</summary>
        public float DistanceToWater(float worldX, float worldZ)
        {
            if (edgeDistance == null) return float.PositiveInfinity;
            int x = Mathf.FloorToInt((worldX - maskOrigin.x) / MaskCellSize);
            int z = Mathf.FloorToInt((worldZ - maskOrigin.z) / MaskCellSize);
            if (x < 0 || z < 0 || x >= maskWidth || z >= maskHeight) return float.PositiveInfinity;
            byte d = edgeDistance[z * maskWidth + x];
            return d == FarFromWater ? float.PositiveInfinity : d;
        }

        /// <summary>true si en ese punto hay agua o está tan cerca de ella que no debe crecer nada.</summary>
        public bool IsBlocked(float worldX, float worldZ) =>
            DistanceToWater(worldX, worldZ) < (config != null ? config.vegetationClearance : 2.5f);

        // ------------------------------------------------------------------ generación

        public void Build()
        {
            if (built) return;
            if (config == null) config = Resources.Load<RiverConfig>(ConfigResourcePath);
            if (config == null) config = ScriptableObject.CreateInstance<RiverConfig>();
            terrain = Terrain.activeTerrain;
            if (terrain == null || terrain.terrainData == null) return;
            built = true;

            Stopwatch sw = Stopwatch.StartNew();
            TerrainData td = terrain.terrainData;
            Vector3 origin = terrain.GetPosition();
            Vector3 size = td.size;

            WaterBody waterBody = WaterBody.Instance != null ? WaterBody.Instance : FindAnyObjectByType<WaterBody>();
            float water = waterBody != null ? waterBody.waterLevel : config.fallbackWaterLevel;

            List<River> rivers = FindRivers(td, origin, size, water);
            if (rivers.Count == 0)
            {
                Debug.LogWarning("[Wildwing] RiverSystem: no se ha encontrado ningún valle adecuado para un río.", this);
                return;
            }

            maskOrigin = origin;
            maskWidth = Mathf.CeilToInt(size.x / MaskCellSize);
            maskHeight = Mathf.CeilToInt(size.z / MaskCellSize);
            edgeDistance = new byte[maskWidth * maskHeight];
            for (int i = 0; i < edgeDistance.Length; i++) edgeDistance[i] = FarFromWater;

            if (config.carveTerrain)
            {
                // Copia en memoria: el asset del terreno no se modifica y al salir de Play vuelve a estar intacto.
                originalData = td;
                carvedData = Instantiate(td);
                carvedData.name = td.name + " (ríos)";
                terrain.terrainData = carvedData;
                TerrainCollider tc = terrain.GetComponent<TerrainCollider>();
                if (tc != null) tc.terrainData = carvedData;
            }

            Material material = CreateRiverMaterial(waterBody);
            int layer = waterBody != null ? waterBody.gameObject.layer : gameObject.layer;

            for (int i = 0; i < rivers.Count; i++)
            {
                ShapeTerrainAndMask(rivers[i], origin, size, water, config.carveTerrain ? carvedData : null);
                BuildRiverObject(rivers[i], i, material, layer);
            }
            if (config.carveTerrain) carvedData.SyncHeightmap(); // aplica los cambios y recalcula los LOD una sola vez

            riversBuilt = rivers.Count;
            sw.Stop();
            generationMilliseconds = (float)sw.Elapsed.TotalMilliseconds;
            Debug.Log($"[Wildwing] {rivers.Count} ríos generados en {generationMilliseconds:F0} ms " +
                      $"(longitudes: {string.Join(", ", rivers.ConvertAll(r => PathLength(r.points).ToString("F0") + " m"))}).", this);
        }

        // ------------------------------------------------------------------ 1. trazado (hidrología)

        private List<River> FindRivers(TerrainData td, Vector3 origin, Vector3 size, float water)
        {
            var result = new List<River>();
            int g = Mathf.Clamp(config.gridResolution, 64, 1024);
            float cellX = size.x / g, cellZ = size.z / g, cell = (cellX + cellZ) * 0.5f, cellArea = cellX * cellZ;
            int n = g * g;
            float maxHeight = origin.y + td.bounds.max.y;

            float[] h = new float[n];
            for (int z = 0; z < g; z++)
                for (int x = 0; x < g; x++)
                    h[z * g + x] = origin.y + td.GetInterpolatedHeight((x + 0.5f) / g, (z + 0.5f) / g);

            bool[] lake = new bool[n];
            bool anyLake = false;
            for (int i = 0; i < n; i++) { lake[i] = h[i] < water; anyLake |= lake[i]; }
            if (!anyLake) return result;
            int[] lakeId = LabelComponents(lake, g, out List<int> lakeSizes);

            // --- Priority-flood desde los lagos: rellena hondonadas y ordena las celdas de abajo arriba
            float[] filled = (float[])h.Clone();
            int[] floodParent = new int[n];
            bool[] done = (bool[])lake.Clone();
            int[] order = new int[n];
            int orderCount = 0;
            var heap = new MinHeap(n);
            for (int i = 0; i < n; i++)
            {
                floodParent[i] = -1;
                if (lake[i]) heap.Push(h[i], i);
            }
            while (heap.Count > 0)
            {
                heap.Pop(out float e, out int cur);
                order[orderCount++] = cur;
                int cz = cur / g, cx = cur % g;
                for (int dz = -1; dz <= 1; dz++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int nx = cx + dx, nz = cz + dz;
                        if ((dx == 0 && dz == 0) || nx < 0 || nz < 0 || nx >= g || nz >= g) continue;
                        int j = nz * g + nx;
                        if (done[j]) continue;
                        done[j] = true;
                        filled[j] = Mathf.Max(h[j], e);
                        floodParent[j] = cur;
                        heap.Push(filled[j], j);
                    }
            }

            // --- Dirección del agua: máxima pendiente sobre el relieve rellenado (en zonas llanas, hacia la salida)
            int[] recv = new int[n];
            for (int i = 0; i < n; i++)
            {
                recv[i] = -1;
                if (lake[i] || floodParent[i] < 0) continue;
                int cz = i / g, cx = i % g;
                float best = 0f;
                int bi = -1;
                for (int dz = -1; dz <= 1; dz++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int nx = cx + dx, nz = cz + dz;
                        if ((dx == 0 && dz == 0) || nx < 0 || nz < 0 || nx >= g || nz >= g) continue;
                        int j = nz * g + nx;
                        float drop = (filled[i] - filled[j]) / ((dx != 0 && dz != 0) ? cell * 1.41421f : cell);
                        if (drop > best) { best = drop; bi = j; }
                    }
                recv[i] = bi >= 0 ? bi : floodParent[i];
            }

            // --- Área drenada (el orden del flood es topológico: cada celda va después de la que la recibe)
            float[] acc = new float[n];
            for (int i = 0; i < n; i++) acc[i] = lake[i] ? 0f : cellArea;
            for (int k = orderCount - 1; k >= 0; k--)
            {
                int i = order[k];
                if (!lake[i] && recv[i] >= 0) acc[recv[i]] += acc[i];
            }

            // --- Afluentes de cada celda (lista compacta)
            int[] upStart = new int[n + 1];
            for (int i = 0; i < n; i++) if (!lake[i] && recv[i] >= 0) upStart[recv[i] + 1]++;
            for (int i = 0; i < n; i++) upStart[i + 1] += upStart[i];
            int[] upList = new int[upStart[n]];
            int[] cursor = (int[])upStart.Clone();
            for (int i = 0; i < n; i++) if (!lake[i] && recv[i] >= 0) upList[cursor[recv[i]]++] = i;

            // --- Candidatos: cada cauce que desemboca en un lago, remontado por su rama principal
            float waterRange = Mathf.Max(1f, maxHeight - water);
            int backCells = Mathf.Max(1, Mathf.RoundToInt(40f / cell));
            int maxCells = Mathf.Max(2, Mathf.CeilToInt(config.riverLength.y / cell));
            var candidates = new List<Candidate>();
            var path = new List<int>();
            for (int i = 0; i < n; i++)
            {
                int r = recv[i];
                if (r < 0 || lake[i] || !lake[r] || lakeSizes[lakeId[r]] * cellArea < config.minLakeArea) continue;
                if (acc[i] < config.minCatchment) continue;

                path.Clear();
                path.Add(i);
                int cur = i;
                while (path.Count < maxCells)
                {
                    int up = -1;
                    float upAcc = -1f;
                    for (int k = upStart[cur]; k < upStart[cur + 1]; k++)
                        if (acc[upList[k]] > upAcc) { upAcc = acc[upList[k]]; up = upList[k]; }
                    if (up < 0 || upAcc < config.minCatchment) break;

                    float rel = (h[up] - water) / waterRange;
                    int backIdx = Mathf.Max(0, path.Count - backCells);
                    float channelSlope = Mathf.Atan((h[up] - h[path[backIdx]]) / ((path.Count - backIdx) * cell)) * Mathf.Rad2Deg;
                    if (path.Count * cell > 150f && (channelSlope > config.maxChannelSlope || rel > config.maxSourceAltitude)) break;
                    if (filled[up] - h[up] > config.maxCarveDepth) break;
                    path.Add(up);
                    cur = up;
                }

                float length = path.Count * cell;
                if (length < config.riverLength.x) continue;
                float drop = Mathf.Max(0f, h[path[path.Count - 1]] - h[path[0]]);
                float meanSlope = Mathf.Atan(drop / length) * Mathf.Rad2Deg;
                float maxFill = 0f;
                foreach (int p in path) maxFill = Mathf.Max(maxFill, filled[p] - h[p]);

                var copy = new List<int>(path);
                copy.Reverse();
                candidates.Add(new Candidate
                {
                    // largo, de poca pendiente, con caudal y sin tener que excavar
                    score = length - 15f * meanSlope + 400f * Mathf.Sqrt(acc[i] / 1e6f) - 10f * maxFill,
                    length = length,
                    catchment = acc[i],
                    path = copy
                });
            }
            candidates.Sort((a, b) => b.score.CompareTo(a.score));

            // --- Los mejores, separados entre sí
            var chosen = new List<Candidate>();
            float sepCells2 = (config.minSeparation / cell) * (config.minSeparation / cell);
            foreach (Candidate c in candidates)
            {
                if (chosen.Count >= config.riverCount) break;
                bool tooClose = false;
                foreach (Candidate o in chosen)
                {
                    for (int a = 0; a < c.path.Count && !tooClose; a += 3)
                    {
                        int az = c.path[a] / g, ax = c.path[a] % g;
                        foreach (int b in o.path)
                        {
                            int bz = b / g, bx = b % g;
                            if ((az - bz) * (az - bz) + (ax - bx) * (ax - bx) < sepCells2) { tooClose = true; break; }
                        }
                    }
                    if (tooClose) break;
                }
                if (!tooClose) chosen.Add(c);
            }

            foreach (Candidate c in chosen)
            {
                var pts = new List<Vector2>(c.path.Count + 1);
                var accs = new List<float>(c.path.Count + 1);
                foreach (int p in c.path)
                {
                    pts.Add(new Vector2(origin.x + (p % g + 0.5f) * cellX, origin.z + (p / g + 0.5f) * cellZ));
                    accs.Add(acc[p]);
                }
                // Un poco más hacia dentro del lago para que el río se funda con él
                Vector2 dir = (pts[pts.Count - 1] - pts[pts.Count - 2]).normalized;
                pts.Add(pts[pts.Count - 1] + dir * Mathf.Max(6f, cell * 2f));
                accs.Add(accs[accs.Count - 1]);
                result.Add(BuildProfile(pts, accs, td, origin, size, water));
            }
            return result;
        }

        /// <summary>Suaviza el trazado, lo remuestrea y calcula anchura y cota del agua en cada punto.</summary>
        private River BuildProfile(List<Vector2> raw, List<float> rawAcc, TerrainData td, Vector3 origin, Vector3 size, float water)
        {
            float rawSpacing = Mathf.Max(0.1f, PathLength(raw) / Mathf.Max(1, raw.Count - 1));
            List<Vector2> pts = GaussianSmooth(raw, config.smoothingRadius / rawSpacing);
            pts = Chaikin(Chaikin(pts));
            pts = Resample(pts, Mathf.Max(1f, config.sampleSpacing));

            var river = new River();
            float total = 0f;
            var along = new float[pts.Count];
            for (int i = 1; i < pts.Count; i++) { total += Vector2.Distance(pts[i - 1], pts[i]); along[i] = total; }

            float surface = float.MaxValue;
            for (int i = 0; i < pts.Count; i++)
            {
                float t = total > 0f ? along[i] / total : 0f;

                // Anchura según el caudal (área drenada) y estrechamiento en el nacimiento
                float rawIndex = t * (rawAcc.Count - 1);
                int ri = Mathf.Min(rawAcc.Count - 2, Mathf.FloorToInt(rawIndex));
                float flow = Mathf.Lerp(rawAcc[ri], rawAcc[ri + 1], rawIndex - ri);
                float width = Mathf.Lerp(config.sourceWidth, config.mouthWidth,
                                         Mathf.Sqrt(Mathf.Clamp01(flow / Mathf.Max(1f, config.fullWidthCatchment))));
                float taper = Mathf.Clamp01(along[i] / Mathf.Max(0.01f, config.sourceTaperLength));
                width *= Mathf.Lerp(0.12f, 1f, taper * taper * (3f - 2f * taper));
                float half = width * 0.5f;

                Vector2 fwd = pts[Mathf.Min(i + 1, pts.Count - 1)] - pts[Mathf.Max(i - 1, 0)];
                fwd = fwd.sqrMagnitude > 1e-6f ? fwd.normalized : Vector2.up;
                Vector2 right = new Vector2(fwd.y, -fwd.x);

                float ground = Mathf.Min(GroundHeight(td, origin, size, pts[i]),
                               Mathf.Min(GroundHeight(td, origin, size, pts[i] + right * (half * 1.2f + 0.5f)),
                                         GroundHeight(td, origin, size, pts[i] - right * (half * 1.2f + 0.5f))));
                surface = Mathf.Min(surface, ground - config.surfaceBelowGround); // río abajo el agua nunca sube
                surface = Mathf.Max(surface, water - 0.03f);                      // ...ni baja del nivel del lago

                river.points.Add(new Vector3(pts[i].x, surface, pts[i].y));
                river.halfWidths.Add(half);
            }
            return river;
        }

        private static float GroundHeight(TerrainData td, Vector3 origin, Vector3 size, Vector2 world)
        {
            float nx = Mathf.Clamp01((world.x - origin.x) / size.x), nz = Mathf.Clamp01((world.y - origin.z) / size.z);
            return origin.y + td.GetInterpolatedHeight(nx, nz);
        }

        // ------------------------------------------------------------------ 2. cauce, orillas y cercanía al agua

        private void ShapeTerrainAndMask(River river, Vector3 origin, Vector3 size, float water, TerrainData carve)
        {
            TerrainData td = carve != null ? carve : terrain.terrainData;
            int res = td.heightmapResolution;
            float stepX = size.x / (res - 1), stepZ = size.z / (res - 1);
            float reach = Mathf.Max(config.bankWidth, config.influenceRadius) + 1f;
            float maxHalf = 0f;
            foreach (float hw in river.halfWidths) maxHalf = Mathf.Max(maxHalf, hw);

            // Rectángulo del mapa de alturas que toca este río
            float minX = float.MaxValue, minZ = float.MaxValue, maxX = float.MinValue, maxZ = float.MinValue;
            foreach (Vector3 p in river.points)
            {
                minX = Mathf.Min(minX, p.x); maxX = Mathf.Max(maxX, p.x);
                minZ = Mathf.Min(minZ, p.z); maxZ = Mathf.Max(maxZ, p.z);
            }
            float pad = maxHalf + reach + 2f;
            int x0 = Mathf.Clamp(Mathf.FloorToInt((minX - pad - origin.x) / stepX), 0, res - 1);
            int x1 = Mathf.Clamp(Mathf.CeilToInt((maxX + pad - origin.x) / stepX), 0, res - 1);
            int z0 = Mathf.Clamp(Mathf.FloorToInt((minZ - pad - origin.z) / stepZ), 0, res - 1);
            int z1 = Mathf.Clamp(Mathf.CeilToInt((maxZ + pad - origin.z) / stepZ), 0, res - 1);
            int w = x1 - x0 + 1, hgt = z1 - z0 + 1;

            // Distancia de cada muestra al eje del río (rasterizando segmento a segmento)
            var bestD = new float[w * hgt];
            var bestS = new float[w * hgt];
            var bestHalf = new float[w * hgt];
            for (int i = 0; i < bestD.Length; i++) bestD[i] = float.MaxValue;

            for (int s = 0; s + 1 < river.points.Count; s++)
            {
                Vector3 a = river.points[s], b = river.points[s + 1];
                float ha = river.halfWidths[s], hb = river.halfWidths[s + 1];
                float r = Mathf.Max(ha, hb) + reach;
                int sx0 = Mathf.Max(x0, Mathf.FloorToInt((Mathf.Min(a.x, b.x) - r - origin.x) / stepX));
                int sx1 = Mathf.Min(x1, Mathf.CeilToInt((Mathf.Max(a.x, b.x) + r - origin.x) / stepX));
                int sz0 = Mathf.Max(z0, Mathf.FloorToInt((Mathf.Min(a.z, b.z) - r - origin.z) / stepZ));
                int sz1 = Mathf.Min(z1, Mathf.CeilToInt((Mathf.Max(a.z, b.z) + r - origin.z) / stepZ));
                Vector2 a2 = new Vector2(a.x, a.z), ab = new Vector2(b.x - a.x, b.z - a.z);
                float abLen2 = Mathf.Max(1e-6f, ab.sqrMagnitude);

                for (int z = sz0; z <= sz1; z++)
                {
                    for (int x = sx0; x <= sx1; x++)
                    {
                        Vector2 p = new Vector2(origin.x + x * stepX, origin.z + z * stepZ);
                        float t = Mathf.Clamp01(Vector2.Dot(p - a2, ab) / abLen2);
                        float d = Vector2.Distance(p, a2 + ab * t);
                        int k = (z - z0) * w + (x - x0);
                        if (d < bestD[k])
                        {
                            bestD[k] = d;
                            bestS[k] = Mathf.Lerp(a.y, b.y, t);
                            bestHalf[k] = Mathf.Lerp(ha, hb, t);
                        }
                    }
                }
            }

            float[,] heights = carve != null ? td.GetHeights(x0, z0, w, hgt) : null;
            for (int z = 0; z < hgt; z++)
            {
                for (int x = 0; x < w; x++)
                {
                    int k = z * w + x;
                    float d = bestD[k];
                    if (d == float.MaxValue) continue;
                    float half = bestHalf[k];
                    float edge = Mathf.Max(0f, d - half);

                    // Cercanía al agua (para la vegetación)
                    if (edge < config.influenceRadius)
                    {
                        float wx = origin.x + (x0 + x) * stepX, wz = origin.z + (z0 + z) * stepZ;
                        int mx = Mathf.FloorToInt((wx - maskOrigin.x) / MaskCellSize);
                        int mz = Mathf.FloorToInt((wz - maskOrigin.z) / MaskCellSize);
                        if (mx >= 0 && mz >= 0 && mx < maskWidth && mz < maskHeight)
                        {
                            int mi = mz * maskWidth + mx;
                            byte e = (byte)Mathf.Min(254, Mathf.FloorToInt(edge));
                            if (e < edgeDistance[mi]) edgeDistance[mi] = e;
                        }
                    }

                    if (heights == null || d >= half + config.bankWidth) continue;

                    float surface = bestS[k];
                    float original = origin.y + heights[z, x] * size.y;
                    float target;
                    if (d <= half)
                    {
                        // Cauce: fondo redondeado bajo el agua
                        float q = d / Mathf.Max(0.01f, half);
                        target = surface - 0.15f - config.bedDepth * (1f - q * q);
                    }
                    else
                    {
                        // Orilla: sube desde el agua y se funde con el terreno. Rebaja lo que sobra y rellena lo que falta,
                        // así el río queda encajado entre dos laderas en vez de colgado de una como una carretera.
                        float q = (d - half) / Mathf.Max(0.01f, config.bankWidth);
                        q = q * q * (3f - 2f * q);
                        float bank = surface - 0.15f + (d - half) * config.bankSlope;
                        target = Mathf.Lerp(bank, original, q);
                    }
                    if (original < water - 0.05f) target = Mathf.Min(target, original); // no levantar el fondo del lago
                    heights[z, x] = Mathf.Clamp01((target - origin.y) / size.y);
                }
            }
            if (heights != null) td.SetHeightsDelayLOD(x0, z0, heights);
        }

        // ------------------------------------------------------------------ 3. malla del agua

        private void BuildRiverObject(River river, int index, Material material, int layer)
        {
            const int across = 5;
            const float widthFactor = 1.15f; // los bordes se meten bajo la orilla: sin cantos visibles
            var verts = new List<Vector3>(river.points.Count * across);
            var uvs = new List<Vector2>(river.points.Count * across);
            var normals = new List<Vector3>(river.points.Count * across);
            var tris = new List<int>((river.points.Count - 1) * (across - 1) * 6);

            float along = 0f;
            Vector3 center = Vector3.zero;
            foreach (Vector3 p in river.points) center += p;
            center /= Mathf.Max(1, river.points.Count);

            for (int i = 0; i < river.points.Count; i++)
            {
                Vector3 p = river.points[i];
                if (i > 0) along += Vector2.Distance(new Vector2(p.x, p.z), new Vector2(river.points[i - 1].x, river.points[i - 1].z));
                Vector3 fwd = river.points[Mathf.Min(i + 1, river.points.Count - 1)] - river.points[Mathf.Max(i - 1, 0)];
                fwd.y = 0f;
                fwd = fwd.sqrMagnitude > 1e-6f ? fwd.normalized : Vector3.forward;
                Vector3 right = Vector3.Cross(Vector3.up, fwd);
                float half = river.halfWidths[i] * widthFactor;

                for (int j = 0; j < across; j++)
                {
                    float u = j / (float)(across - 1);
                    verts.Add(p + right * Mathf.Lerp(-half, half, u) - center);
                    uvs.Add(new Vector2(u, along * 0.05f));
                    normals.Add(Vector3.up);
                }

                if (i == 0) continue;
                int row = (i - 1) * across, next = i * across;
                for (int j = 0; j < across - 1; j++)
                {
                    tris.Add(row + j); tris.Add(next + j); tris.Add(next + j + 1);
                    tris.Add(row + j); tris.Add(next + j + 1); tris.Add(row + j + 1);
                }
            }

            var mesh = new Mesh { name = $"River_{index}" };
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetNormals(normals);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            ownedObjects.Add(mesh);

            var go = new GameObject($"River_{index}") { layer = layer };
            go.transform.SetParent(transform, false);
            go.transform.position = center;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = material;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.lightProbeUsage = LightProbeUsage.Off;
            mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }

        /// <summary>
        /// Copia del material de agua del lago (mismo aspecto) con menos espuma de orilla: el lago la pinta hasta 3 m de
        /// profundidad y un río de 1,5 m quedaría blanco de orilla a orilla.
        /// </summary>
        private Material CreateRiverMaterial(WaterBody waterBody)
        {
            Material source = null;
            if (waterBody != null)
            {
                foreach (Renderer r in waterBody.GetComponentsInChildren<Renderer>())
                    if (r.sharedMaterial != null) { source = r.sharedMaterial; break; }
            }

            Material m;
            if (source != null) m = new Material(source);
            else
            {
                Shader shader = Shader.Find("Wildwing/URP_StylizedWater");
                m = shader != null
                    ? new Material(shader)
                    : UrpMaterialUtil.CreateTransparentUnlit(new Color(0.16f, 0.45f, 0.6f, 0.8f));
            }
            if (m == null) return null;
            m.name = "River Water";
            if (m.HasProperty("_FoamDistance")) m.SetFloat("_FoamDistance", config.foamDistance);
            if (m.HasProperty("_DepthDistance")) m.SetFloat("_DepthDistance", config.depthDistance);
            ownedObjects.Add(m);
            return m;
        }

        // ------------------------------------------------------------------ utilidades

        private static float PathLength(List<Vector3> pts)
        {
            float l = 0f;
            for (int i = 1; i < pts.Count; i++) l += Vector3.Distance(pts[i - 1], pts[i]);
            return l;
        }

        private static float PathLength(List<Vector2> pts)
        {
            float l = 0f;
            for (int i = 1; i < pts.Count; i++) l += Vector2.Distance(pts[i - 1], pts[i]);
            return l;
        }

        /// <summary>Media gaussiana de cada punto con sus vecinos (sigma en nº de puntos); los extremos no se mueven.</summary>
        private static List<Vector2> GaussianSmooth(List<Vector2> pts, float sigma)
        {
            if (sigma < 0.5f || pts.Count < 3) return pts;
            int radius = Mathf.CeilToInt(sigma * 2.5f);
            var weights = new float[radius + 1];
            for (int k = 0; k <= radius; k++) weights[k] = Mathf.Exp(-0.5f * (k / sigma) * (k / sigma));

            var r = new List<Vector2>(pts.Count);
            for (int i = 0; i < pts.Count; i++)
            {
                // Ventana simétrica que se estrecha cerca de los extremos (así el río sigue naciendo y desembocando donde toca)
                int kk = Mathf.Min(radius, Mathf.Min(i, pts.Count - 1 - i));
                Vector2 sum = pts[i] * weights[0];
                float wsum = weights[0];
                for (int k = 1; k <= kk; k++)
                {
                    sum += (pts[i - k] + pts[i + k]) * weights[k];
                    wsum += 2f * weights[k];
                }
                r.Add(sum / wsum);
            }
            return r;
        }

        private static List<Vector2> Chaikin(List<Vector2> pts)
        {
            if (pts.Count < 3) return pts;
            var r = new List<Vector2>(pts.Count * 2) { pts[0] };
            for (int i = 0; i + 1 < pts.Count; i++)
            {
                r.Add(Vector2.Lerp(pts[i], pts[i + 1], 0.25f));
                r.Add(Vector2.Lerp(pts[i], pts[i + 1], 0.75f));
            }
            r.Add(pts[pts.Count - 1]);
            return r;
        }

        private static List<Vector2> Resample(List<Vector2> pts, float spacing)
        {
            var r = new List<Vector2> { pts[0] };
            float carry = 0f;
            for (int i = 0; i + 1 < pts.Count; i++)
            {
                Vector2 a = pts[i], b = pts[i + 1];
                float len = Vector2.Distance(a, b), pos = spacing - carry;
                while (pos <= len)
                {
                    r.Add(Vector2.Lerp(a, b, pos / len));
                    pos += spacing;
                }
                carry = len - (pos - spacing);
            }
            if (Vector2.Distance(r[r.Count - 1], pts[pts.Count - 1]) > spacing * 0.25f) r.Add(pts[pts.Count - 1]);
            return r;
        }

        private static int[] LabelComponents(bool[] on, int g, out List<int> sizes)
        {
            var label = new int[g * g];
            for (int i = 0; i < label.Length; i++) label[i] = -1;
            sizes = new List<int>();
            var stack = new Stack<int>();
            for (int start = 0; start < on.Length; start++)
            {
                if (!on[start] || label[start] >= 0) continue;
                int id = sizes.Count, count = 0;
                label[start] = id;
                stack.Push(start);
                while (stack.Count > 0)
                {
                    int c = stack.Pop();
                    count++;
                    int cz = c / g, cx = c % g;
                    for (int dz = -1; dz <= 1; dz++)
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            int nx = cx + dx, nz = cz + dz;
                            if (nx < 0 || nz < 0 || nx >= g || nz >= g) continue;
                            int ni = nz * g + nx;
                            if (on[ni] && label[ni] < 0) { label[ni] = id; stack.Push(ni); }
                        }
                }
                sizes.Add(count);
            }
            return label;
        }

        /// <summary>Montículo binario mínimo (la versión de .NET no está disponible en Unity).</summary>
        private class MinHeap
        {
            private float[] keys;
            private int[] values;
            public int Count { get; private set; }

            public MinHeap(int capacity)
            {
                keys = new float[Mathf.Max(16, capacity)];
                values = new int[keys.Length];
            }

            public void Push(float key, int value)
            {
                if (Count == keys.Length)
                {
                    System.Array.Resize(ref keys, keys.Length * 2);
                    System.Array.Resize(ref values, values.Length * 2);
                }
                int i = Count++;
                while (i > 0)
                {
                    int parent = (i - 1) / 2;
                    if (keys[parent] <= key) break;
                    keys[i] = keys[parent]; values[i] = values[parent];
                    i = parent;
                }
                keys[i] = key; values[i] = value;
            }

            public void Pop(out float key, out int value)
            {
                key = keys[0]; value = values[0];
                float lastKey = keys[--Count];
                int lastValue = values[Count];
                int i = 0;
                while (true)
                {
                    int child = i * 2 + 1;
                    if (child >= Count) break;
                    if (child + 1 < Count && keys[child + 1] < keys[child]) child++;
                    if (keys[child] >= lastKey) break;
                    keys[i] = keys[child]; values[i] = values[child];
                    i = child;
                }
                keys[i] = lastKey; values[i] = lastValue;
            }
        }
    }
}
