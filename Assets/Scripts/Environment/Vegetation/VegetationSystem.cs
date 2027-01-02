using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Debug = UnityEngine.Debug;

namespace Wildwing.Environment.Vegetation
{
    /// <summary>
    /// Bosque + pradera + montaña generado al darle a Play y dibujado con GPU instancing (sin un GameObject por árbol).
    /// Esta clase solo coordina: cuándo se genera, cuándo se dibuja y qué estadísticas se enseñan en el inspector.
    ///  - Models: qué plantas hay (mallas, materiales, distancias), leídas de los prefabs por PlantModelBuilder.
    ///  - Impostors: las imágenes 2D de los árboles lejanos.
    ///  - Planting: dónde crece cada planta (VegetationPlanter).
    ///  - Rendering: qué plantas se ven y con qué detalle (PlantCuller) y cómo se dibujan (PlantRenderer).
    ///
    /// La crea VegetationBootstrap al cargar la escena.
    /// Teclas: F2 = mostrar/ocultar vegetación (para comparar FPS), F4 = regenerar (tras cambiar la configuración).
    /// </summary>
    [DefaultExecutionOrder(100)] // después de BirdCameraFollow: el culling usa la cámara ya colocada en este fotograma
    public class VegetationSystem : MonoBehaviour
    {
        public VegetationConfig config;
        [Tooltip("Dibujar la vegetación (F2 lo alterna).")]
        public bool visible = true;

        [Header("Estadísticas (solo lectura)")]
        [SerializeField] private int treeCount;
        [SerializeField] private int shrubCount;
        [SerializeField] private int grassCount;
        [SerializeField] private float generationMilliseconds;
        [SerializeField] private int drawnNearLastFrame;
        [SerializeField] private int drawnFarLastFrame;
        [SerializeField] private int trianglesLastFrame;

        private readonly RuntimeAssets assets = new RuntimeAssets();
        private Terrain terrain;
        private List<PlantModel> models;
        private PlantedVegetation planted;
        private PlantCuller culler;
        private PlantRenderer plantRenderer;

        // ------------------------------------------------------------------ ciclo de vida

        private void Start()
        {
            terrain = Terrain.activeTerrain;
            if (config == null || terrain == null || terrain.terrainData == null)
            {
                enabled = false;
                return;
            }

            if (!BuildModels())
            {
                Debug.LogWarning("[Wildwing] VegetationSystem: no hay prototipos válidos en la configuración.", this);
                enabled = false;
                return;
            }

            Generate();
            LogImpostorSource();
        }

        private void Update()
        {
            // Tras recompilar scripts durante Play se pierden los datos no serializados: volver a generarlos.
            if (planted == null)
            {
                terrain = Terrain.activeTerrain;
                if (config == null || terrain == null || !BuildModels()) return;
                Generate();
            }

            Keyboard kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.f2Key.wasPressedThisFrame) visible = !visible;
                if (kb.f4Key.wasPressedThisFrame) Generate();
            }
        }

        private void LateUpdate()
        {
            if (visible) Render();
        }

        private void OnDestroy() => assets.DestroyAll();

        // ------------------------------------------------------------------ generación

        /// <summary>Lee los prefabs de la configuración. Devuelve false si no hay ninguno válido.</summary>
        private bool BuildModels()
        {
            models = new PlantModelBuilder(config, assets).BuildAll();
            culler = new PlantCuller(models);
            plantRenderer = new PlantRenderer(models);
            return models.Count > 0;
        }

        /// <summary>Genera (o regenera) todas las instancias según la configuración actual.</summary>
        public void Generate()
        {
            Stopwatch sw = Stopwatch.StartNew();

            // Primero los ríos: excavan el cauce en el terreno y marcan dónde no debe crecer nada.
            RiverSystem rivers = RiverSystem.EnsureBuilt();
            planted = new VegetationPlanter(config, models, terrain, rivers).Plant();

            sw.Stop();
            treeCount = planted.TreeCount;
            shrubCount = planted.ShrubCount;
            grassCount = planted.GrassCount;
            generationMilliseconds = (float)sw.Elapsed.TotalMilliseconds;
            Debug.Log($"[Wildwing] Vegetación generada en {generationMilliseconds:F0} ms: {treeCount} árboles, " +
                      $"{shrubCount} arbustos, {grassCount} matas de hierba. F2 = mostrar/ocultar, F4 = regenerar.", this);
        }

        private void LogImpostorSource()
        {
            int captured = 0, painted = 0;
            foreach (PlantModel model in models)
            {
                if (model.Impostor == null) continue;
                if (model.Impostor.IsPhoto) captured++; else painted++;
            }
            Debug.Log($"[Wildwing] Impostores de árboles lejanos: {captured} fotografiados del modelo real, {painted} pintados (respaldo).", this);
        }

        // ------------------------------------------------------------------ dibujo

        private void Render()
        {
            Camera cam = Camera.main;
            if (cam == null || planted == null) return;

            float shadowDistance = CurrentShadowDistance();
            culler.Collect(planted.Cells, cam, shadowDistance);
            PlantDrawStats stats = plantRenderer.Draw(culler.Visible, cam.transform, planted.Bounds, shadowDistance, gameObject.layer);

            drawnNearLastFrame = stats.Near;
            drawnFarLastFrame = stats.Far;
            trianglesLastFrame = stats.Triangles;
        }

        private static float CurrentShadowDistance()
        {
            var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            return urp != null ? urp.shadowDistance : QualitySettings.shadowDistance;
        }
    }
}
