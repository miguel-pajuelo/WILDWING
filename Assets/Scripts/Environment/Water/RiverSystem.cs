using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;
using Debug = UnityEngine.Debug;

namespace Wildwing.Environment
{
    /// <summary>
    /// Ríos generados al darle a Play: nacen al pie de las montañas y bajan por el FONDO de los valles hasta los lagos.
    /// Aquí solo están el ciclo de vida y el orden de los pasos:
    ///  1. Trazado: DrainageMap (por dónde correría el agua) y RiverTracer (qué cauces se convierten en río).
    ///  2. Forma: RiverProfiler (curvas, anchura y altura del agua).
    ///  3. Terreno: RiverBedCarver, sobre una COPIA del TerrainData. El asset no se toca: al salir de Play todo vuelve a estar como antes.
    ///  4. Agua: RiverWater (malla y material).
    /// La vegetación consulta DistanceToWater()/IsBlocked() para el bosque de ribera y para no crecer dentro del agua.
    /// </summary>
    [DefaultExecutionOrder(-200)]
    public class RiverSystem : MonoBehaviour
    {
        private const string ConfigResourcePath = "WildwingFX/RiverConfig";

        [SerializeField] private RiverConfig config;

        // Serializado para sobrevivir a una recompilación durante Play (si no, se excavaría el terreno dos veces).
        [SerializeField, HideInInspector] private bool built;
        [SerializeField, HideInInspector] private Terrain terrain;
        [SerializeField, HideInInspector] private TerrainData originalData;
        [SerializeField, HideInInspector] private TerrainData carvedData;
        [SerializeField, HideInInspector] private WaterProximityMap proximity = new WaterProximityMap();
        [SerializeField, HideInInspector] private RiverWater water = new RiverWater();

        public static RiverSystem Instance { get; private set; }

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
            if (Instance != null) return Instance;

            RiverConfig config = Resources.Load<RiverConfig>(ConfigResourcePath);
            if (config == null || !config.enabledAtRuntime || Terrain.activeTerrain == null) return null;
            bool allScenes = config.sceneNames == null || config.sceneNames.Length == 0;
            if (!allScenes && Array.IndexOf(config.sceneNames, SceneManager.GetActiveScene().name) < 0) return null;

            RiverSystem system = new GameObject("[RIVERS]").AddComponent<RiverSystem>();
            system.config = config;
            system.Build();
            return system;
        }

        private void OnEnable()
        {
            if (Instance == null) Instance = this;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (terrain != null && originalData != null && terrain.terrainData == carvedData) UseTerrainData(originalData);
            if (carvedData != null) Destroy(carvedData);
            water.Dispose();
        }

        // ------------------------------------------------------------------ consultas para la vegetación

        /// <summary>Metros desde ese punto (mundo) hasta la orilla del río más cercano; 0 dentro del agua; infinito si está lejos.</summary>
        public float DistanceToWater(float worldX, float worldZ) => proximity.DistanceAt(worldX, worldZ);

        /// <summary>true si en ese punto hay agua o está tan cerca de ella que no debe crecer nada.</summary>
        public bool IsBlocked(float worldX, float worldZ) => DistanceToWater(worldX, worldZ) < config.vegetationClearance;

        // ------------------------------------------------------------------ generación

        private void Build()
        {
            if (built) return;
            built = true;

            Stopwatch watch = Stopwatch.StartNew();
            terrain = Terrain.activeTerrain;
            List<River> rivers = TraceRivers();
            if (rivers.Count == 0)
            {
                Debug.LogWarning("[Wildwing] RiverSystem: no se ha encontrado ningún valle adecuado para un río.", this);
                return;
            }

            if (config.carveTerrain)
            {
                originalData = terrain.terrainData;
                carvedData = Instantiate(originalData);
                carvedData.name = originalData.name + " (ríos)";
                UseTerrainData(carvedData);
            }

            proximity.Initialize(terrain.GetPosition(), terrain.terrainData.size);
            water.CreateMaterial(config);
            var carver = new RiverBedCarver(terrain.terrainData, terrain.GetPosition(), config, config.fallbackWaterLevel, proximity);
            for (int i = 0; i < rivers.Count; i++)
            {
                carver.Carve(rivers[i]);
                water.CreateRiver(rivers[i], $"River_{i}", transform);
            }
            if (config.carveTerrain) carvedData.SyncHeightmap(); // aplica los cambios y recalcula los LOD una sola vez

            Debug.Log($"[Wildwing] {rivers.Count} ríos generados en {watch.Elapsed.TotalMilliseconds:F0} ms " +
                      $"(longitudes: {string.Join(", ", rivers.Select(river => $"{river.Length:F0} m"))}).", this);
        }

        private List<River> TraceRivers()
        {
            TerrainData data = terrain.terrainData;
            Vector3 origin = terrain.GetPosition();
            float waterLevel = config.fallbackWaterLevel;

            var drainage = new DrainageMap(data, origin, Mathf.Clamp(config.gridResolution, 64, 1024), waterLevel);
            var tracer = new RiverTracer(drainage, config, waterLevel, origin.y + data.bounds.max.y);
            var profiler = new RiverProfiler(data, origin, drainage, config, waterLevel);
            return tracer.Trace().ConvertAll(profiler.Build);
        }

        private void UseTerrainData(TerrainData data)
        {
            terrain.terrainData = data;
            if (terrain.TryGetComponent(out TerrainCollider terrainCollider)) terrainCollider.terrainData = data;
        }
    }
}
