using System.IO;
using UnityEditor;
using UnityEngine;

namespace Wildwing.Editor
{
    /// <summary>
    /// Configura automáticamente el modelo 3D del nido (RobinsNest.fbx) en Unity:
    /// 1. Configura texturas (Normal Maps con TextureImporterType.NormalMap, Albedo, Roughness).
    /// 2. Genera materiales URP Lit de alta calidad (M_RobinsNest y M_RobinsEggShell).
    /// 3. Crea el prefab persistente con colisionador para posarse.
    /// 4. Instancia el nido en una posición escénica en la montaña cerca del jugador.
    /// </summary>
    public static class WildwingNestSetup
    {
        private const string FbxPath = "Assets/robin-nest-free-download/source/RobinsNest.fbx";
        private const string TexturesDir = "Assets/robin-nest-free-download/textures";
        private const string MaterialsDir = "Assets/robin-nest-free-download/Materials";
        private const string PrefabPath = "Assets/Prefabs/RobinsNest.prefab";

        [InitializeOnLoadMethod]
        private static void AutoSetupOnInit()
        {
            // Solo auto-ejecutar si el prefab no existe todavía
            if (!File.Exists(PrefabPath))
            {
                SetupAndInstantiateNest(false);
            }
        }

        [MenuItem("Wildwing/Nido/Configurar e Instanciar Nido en Escena", false, 50)]
        public static void MenuSetupAndInstantiate()
        {
            SetupAndInstantiateNest(true);
        }

        public static void SetupAndInstantiateNest(bool interactive)
        {
            if (!File.Exists(FbxPath))
            {
                Debug.LogError($"[Wildwing] No se encontró el modelo en {FbxPath}");
                return;
            }

            // 1. Configurar mapas de normales
            FixNormalTexture($"{TexturesDir}/normal.png");
            FixNormalTexture($"{TexturesDir}/RobinsEggShell_Normal.png");
            FixLinearTexture($"{TexturesDir}/roughness.png");

            AssetDatabase.Refresh();

            // 2. Crear o actualizar materiales URP Lit
            if (!Directory.Exists(MaterialsDir)) Directory.CreateDirectory(MaterialsDir);
            if (!Directory.Exists("Assets/Prefabs")) Directory.CreateDirectory("Assets/Prefabs");

            Material matNest = CreateOrUpdateNestMaterial();
            Material matEggs = CreateOrUpdateEggsMaterial();

            // 3. Crear el Prefab
            GameObject prefab = BuildNestPrefab(matNest, matEggs);

            // 4. Instanciar en la escena si no existe ya
            GameObject instance = PlaceNestInScene(prefab);

            AssetDatabase.SaveAssets();

            Debug.Log($"[Wildwing] Nido configurado e inicializado con éxito. Prefab en: {PrefabPath}");

            if (interactive)
            {
                if (instance != null) Selection.activeGameObject = instance;
                EditorUtility.DisplayDialog("Nido Inicializado",
                    "¡El nido ha sido configurado e instanciado en Unity con éxito!\n\n" +
                    "• Texturas configuradas (Normal Maps y mapas de rugosidad en URP Lit).\n" +
                    "• Materiales creados en Assets/robin-nest-free-download/Materials/\n" +
                    "• Prefab guardado en Assets/Prefabs/RobinsNest.prefab con MeshCollider.\n" +
                    "• Instancia colocada en la cornisa de montaña junto al punto de inicio del pájaro.", "¡Excelente!");
            }
        }

        private static void FixNormalTexture(string path)
        {
            TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer != null && importer.textureType != TextureImporterType.NormalMap)
            {
                importer.textureType = TextureImporterType.NormalMap;
                importer.SaveAndReimport();
            }
        }

        private static void FixLinearTexture(string path)
        {
            TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer != null && importer.sRGBTexture)
            {
                importer.sRGBTexture = false;
                importer.SaveAndReimport();
            }
        }

        private static Material CreateOrUpdateNestMaterial()
        {
            string matPath = $"{MaterialsDir}/M_RobinsNest.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (mat == null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Lit");
                if (shader == null) shader = Shader.Find("Standard");
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, matPath);
            }

            Texture2D albedo = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexturesDir}/albedo.png");
            Texture2D normal = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexturesDir}/normal.png");

            if (albedo != null) mat.SetTexture("_BaseMap", albedo);
            if (normal != null)
            {
                mat.SetTexture("_BumpMap", normal);
                mat.EnableKeyword("_NORMALMAP");
                mat.SetFloat("_BumpScale", 1.2f);
            }

            mat.SetFloat("_Smoothness", 0.18f); // Ramas secas poco brillantes
            mat.SetFloat("_Metallic", 0.0f);
            mat.SetColor("_BaseColor", Color.white);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material CreateOrUpdateEggsMaterial()
        {
            string matPath = $"{MaterialsDir}/M_RobinsEggShell.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (mat == null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Lit");
                if (shader == null) shader = Shader.Find("Standard");
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, matPath);
            }

            Texture2D albedo = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexturesDir}/RobinsEggShell_Albedo.png");
            Texture2D normal = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexturesDir}/RobinsEggShell_Normal.png");

            if (albedo != null) mat.SetTexture("_BaseMap", albedo);
            if (normal != null)
            {
                mat.SetTexture("_BumpMap", normal);
                mat.EnableKeyword("_NORMALMAP");
                mat.SetFloat("_BumpScale", 1.0f);
            }

            mat.SetFloat("_Smoothness", 0.65f); // Brillo satinado de cáscara de huevo
            mat.SetFloat("_Metallic", 0.0f);
            mat.SetColor("_BaseColor", Color.white);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static GameObject BuildNestPrefab(Material matNest, Material matEggs)
        {
            GameObject fbxAsset = AssetDatabase.LoadAssetAtPath<GameObject>(FbxPath);
            if (fbxAsset == null)
            {
                Debug.LogError($"[Wildwing] No se pudo cargar el FBX desde {FbxPath}");
                return null;
            }

            GameObject instance = Object.Instantiate(fbxAsset);
            instance.name = "RobinsNest";

            // Medir dimensiones del modelo original
            Bounds combinedBounds = new Bounds(instance.transform.position, Vector3.zero);
            var renderers = instance.GetComponentsInChildren<Renderer>();
            foreach (var r in renderers)
            {
                combinedBounds.Encapsulate(r.bounds);
            }

            // Si el modelo es muy pequeño (p.ej. escala humana o robin 20cm), escalarlo para un pájaro grande / águila
            // Queremos que el nido tenga unos 2.2 metros de ancho para que el pájaro se pose cómodamente
            float currentWidth = Mathf.Max(combinedBounds.size.x, combinedBounds.size.z);
            if (currentWidth > 0.001f && currentWidth < 1.0f)
            {
                float targetScale = 2.2f / currentWidth;
                instance.transform.localScale = Vector3.one * targetScale;
            }

            // Aplicar materiales a los MeshRenderers
            foreach (var r in renderers)
            {
                string rName = r.gameObject.name.ToLower();
                Material[] currentMats = r.sharedMaterials;
                for (int m = 0; m < currentMats.Length; m++)
                {
                    string matName = (currentMats[m] != null) ? currentMats[m].name.ToLower() : "";
                    if (rName.Contains("egg") || rName.Contains("shell") || matName.Contains("egg") || matName.Contains("shell"))
                    {
                        currentMats[m] = matEggs;
                    }
                    else
                    {
                        currentMats[m] = matNest;
                    }
                }
                r.sharedMaterials = currentMats;

                // Añadir MeshCollider para que el pájaro pueda posarse con física sólida
                var mf = r.GetComponent<MeshFilter>();
                if (mf != null && mf.sharedMesh != null)
                {
                    var col = r.gameObject.GetComponent<MeshCollider>();
                    if (col == null) col = r.gameObject.AddComponent<MeshCollider>();
                    col.convex = true;
                }
            }

            // Añadir y configurar el componente BirdNest para la progresión de los 4 huevos
            var nestComp = instance.GetComponent<Wildwing.Environment.BirdNest>();
            if (nestComp == null) nestComp = instance.AddComponent<Wildwing.Environment.BirdNest>();
            nestComp.InitializeNest();

            // Guardar como Prefab
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(instance, PrefabPath);
            Object.DestroyImmediate(instance);

            return prefab;
        }

        private static GameObject PlaceNestInScene(GameObject prefab)
        {
            if (prefab == null) return null;

            // Buscar si ya existe en la escena
            GameObject existing = GameObject.Find("RobinsNest");
            if (existing != null)
            {
                var bn = existing.GetComponent<Wildwing.Environment.BirdNest>();
                if (bn == null) bn = existing.AddComponent<Wildwing.Environment.BirdNest>();
                bn.InitializeNest();
                EditorUtility.SetDirty(existing);
                return existing;
            }

            GameObject instance = PrefabUtility.InstantiatePrefab(prefab) as GameObject;
            if (instance == null) return null;

            instance.name = "RobinsNest";

            var nestComp = instance.GetComponent<Wildwing.Environment.BirdNest>();
            if (nestComp == null) nestComp = instance.AddComponent<Wildwing.Environment.BirdNest>();
            nestComp.InitializeNest();

            // Agrupar bajo [ENVIRONMENT]
            GameObject envRoot = GameObject.Find("[ENVIRONMENT]");
            if (envRoot != null)
            {
                instance.transform.SetParent(envRoot.transform, true);
            }

            // Buscar posición escénica en la montaña cerca del jugador
            Vector3 nestPos = new Vector3(995f, 320f, 685f); // Cornisa inicial

            // Comprobar posición del jugador
            var bird = Object.FindAnyObjectByType<BirdController>();
            if (bird != null)
            {
                Vector3 birdPos = bird.transform.position;
                Vector3 rayStart = new Vector3(birdPos.x - 12f, birdPos.y + 10f, birdPos.z - 18f);

                if (Physics.Raycast(rayStart, Vector3.down, out RaycastHit hit, 200f))
                {
                    nestPos = hit.point;
                }
                else if (Terrain.activeTerrain != null)
                {
                    float y = Terrain.activeTerrain.SampleHeight(rayStart);
                    nestPos = new Vector3(rayStart.x, y + Terrain.activeTerrain.transform.position.y, rayStart.z);
                }
            }

            instance.transform.position = nestPos;
            instance.transform.rotation = Quaternion.Euler(0f, 45f, 0f);

            Undo.RegisterCreatedObjectUndo(instance, "Place Robins Nest");
            EditorUtility.SetDirty(instance);
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(instance.scene);
            return instance;
        }
    }
}
