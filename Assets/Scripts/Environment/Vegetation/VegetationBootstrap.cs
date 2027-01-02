using UnityEngine;
using UnityEngine.SceneManagement;

namespace Wildwing.Environment.Vegetation
{
    /// <summary>
    /// Crea el VegetationSystem al cargar una escena, si existe Resources/WildwingFX/VegetationConfig, la escena está en
    /// su lista y tiene terreno. Así no hace falta colocar nada a mano en la escena.
    /// </summary>
    public static class VegetationBootstrap
    {
        private const string ConfigResourcePath = "WildwingFX/VegetationConfig";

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
            if (Object.FindAnyObjectByType<VegetationSystem>() != null) return;

            GameObject go = new GameObject("[VEGETATION]");
            go.AddComponent<VegetationSystem>().config = cfg;
        }
    }
}
