using UnityEditor;
using UnityEngine;
using Wildwing.Environment;
using Wildwing.Rings;

namespace Wildwing.Editor
{
    /// <summary>
    /// Ejecutor maestro de actualización para Wildwing:
    /// - Actualiza los aros a escala 1.5x (7.5m), embudo de partículas y materiales URP Lit vibrantes (sin magenta ni gris muerto).
    /// - Configura e instancia el nido 3D en Unity en la montaña junto al jugador.
    /// - Actualiza el límite del mundo a Squircle ("círculo picado en las esquinas", +200m en esquinas)
    ///   con nubes de horizonte difuminadas y sin cegar la pantalla.
    /// </summary>
    public static class WildwingUpdateRunner
    {
        [InitializeOnLoadMethod]
        private static void AutoRunOnCompilation()
        {
            EditorApplication.delayCall += () =>
            {
                if (!SessionState.GetBool("WildwingUpdated_V4", false))
                {
                    SessionState.SetBool("WildwingUpdated_V4", true);
                    RunAllUpdatesInternal(false);
                }
            };
        }

        [MenuItem("Wildwing/Actualizar Todo (Aros 1.5x + Nido + Límite Squircle)", false, 1)]
        public static void RunAllUpdates()
        {
            RunAllUpdatesInternal(true);
        }

        public static void RunAllUpdatesInternal(bool showDialog)
        {
            Debug.Log("[Wildwing] Iniciando actualización integral...");

            // 1. Aros de Vuelo 1.5x
            FlightRingPrefabGenerator.GenerateAllRingPrefabsInternal(false);

            // 2. Nido 3D
            WildwingNestSetup.SetupAndInstantiateNest(false);

            // 3. Límite del mundo Squircle
            UpdateWorldBoundaryInScene();

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log("[Wildwing] ¡Actualización integral completada con éxito!");

            if (showDialog)
            {
                EditorUtility.DisplayDialog("Actualización Wildwing",
                    "¡Todo actualizado con éxito!\n\n" +
                    "1. Aros de Vuelo (1.5x más grandes):\n" +
                    "   • Radio 7.5m (15m de diámetro).\n" +
                    "   • Materiales URP Lit vibrantes con emisión HDR (Verde, Naranja, Holográfico brillante, Oro).\n" +
                    "   • Corregido el problema de shader magenta o gris opaco.\n\n" +
                    "2. Nido de Pájaro 3D:\n" +
                    "   • FBX y texturas (Normal maps, Albedo, Roughness) configurados en URP Lit.\n" +
                    "   • Prefab con MeshCollider guardado e instanciado en la cornisa de montaña.\n\n" +
                    "3. Límite del Mundo (Squircle):\n" +
                    "   • Geometría ampliada a las cuatro esquinas (+200m de espacio en montañas).\n" +
                    "   • Muro continuo de nubes en el horizonte para ocultar el corte exterior del terreno.\n" +
                    "   • Eliminada la pantalla en blanco: aviso sutil y viento en contra suave.", "¡Entendido!");
            }
        }

        private static void UpdateWorldBoundaryInScene()
        {
            var boundary = Object.FindAnyObjectByType<WorldBoundary>();
            if (boundary == null)
            {
                WorldBoundary.CreateWorldBoundaryInScene();
                boundary = Object.FindAnyObjectByType<WorldBoundary>();
            }

            if (boundary != null)
            {
                Undo.RecordObject(boundary, "Update World Boundary");
                if (Terrain.activeTerrain != null)
                {
                    Vector3 tPos = Terrain.activeTerrain.transform.position;
                    Vector3 tSize = Terrain.activeTerrain.terrainData.size;
                    boundary.center = new Vector3(tPos.x + tSize.x * 0.5f, 0f, tPos.z + tSize.z * 0.5f);
                    boundary.extentX = tSize.x * 0.49f; // 980m
                    boundary.extentZ = tSize.z * 0.49f;
                }
                boundary.cornerExponent = 4.0f; // Squircle / círculo picado en las esquinas
                boundary.headwindZoneWidth = 65f;
                boundary.returnForce = 5.5f;
                boundary.RebuildCloudWall();
                EditorUtility.SetDirty(boundary);
            }
        }
    }
}
