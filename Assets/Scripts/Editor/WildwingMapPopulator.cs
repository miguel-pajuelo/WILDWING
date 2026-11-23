using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Wildwing.CameraControl;
using Wildwing.Environment;

namespace Wildwing.Editor
{
    public class WildwingMapPopulator : EditorWindow
    {
        public enum TreePlacementMode
        {
            GameObjectsInHierarchy_Recommended,
            TerrainNativeTreeInstances
        }

        private Terrain targetTerrain;
        private WaterBody currentWater;

        // Settings - Water
        private float waterLevel = 125.0f;
        private Material waterMaterial;

        // Settings - River/Water Bed Avoidance (Suelo azul)
        private bool avoidWaterBed = true;
        private float riverClearanceMargin = 8.0f;
        private float waterBlueThreshold = 0.012f;

        // Settings - Distance Culling (Rendimiento)
        private bool enableDistanceCulling = true;
        private float treeCullDistance = CameraDistanceCuller.DefaultTreeCullDistance; // Distancia máxima en metros para dibujar árboles
        private float rockCullDistance = CameraDistanceCuller.DefaultRockCullDistance; // Distancia máxima para rocas

        // Settings - Trees
        private TreePlacementMode treeMode = TreePlacementMode.GameObjectsInHierarchy_Recommended;
        public int treeNumberMult = 3;
        public int treeSizeMult = 3;
        private int totalTreeCount = 1800;
        private float treeMinAltitude = 128.0f;
        private float treeMaxAltitude = 420.0f;
        private float treeMaxSlope = 28.0f;
        private float treeScaleMin = 0.85f;
        private float treeScaleMax = 1.35f;

        // Settings - Rocks
        private int totalRockCount = 550;
        private float rockMinAltitude = 122.0f;
        private float rockMaxAltitude = 480.0f;
        private float rockMinSlope = 15.0f;
        private float rockMaxSlope = 65.0f;
        private float rockScaleMin = 0.8f;
        private float rockScaleMax = 2.8f;

        // Prefabs references
        private GameObject prefabOak;
        private GameObject prefabPine;
        private GameObject prefabPlane;
        private GameObject prefabShrub;
        private GameObject prefabRock1;
        private GameObject prefabRock2;
        private GameObject prefabRock3;

        private Vector2 scrollPos;

        [MenuItem("Wildwing/Poblar Mapa y Entorno", false, 10)]
        public static void ShowWindow()
        {
            var window = GetWindow<WildwingMapPopulator>("Wildwing Map Populator");
            window.minSize = new Vector2(460, 780);
            window.Show();
        }

        [MenuItem("Wildwing/Generar Todo el Entorno (1-Click)", false, 20)]
        public static void GenerateAllDefault()
        {
            AssetDatabase.Refresh();
            var populator = CreateInstance<WildwingMapPopulator>();
            populator.FindReferences();
            if (populator.targetTerrain == null)
            {
                EditorUtility.DisplayDialog("WILDWING", "No se encontró ningún Terreno activo en la escena.", "OK");
                DestroyImmediate(populator);
                return;
            }

            // 1. Limpiar prototipos rotos previos del Terreno
            populator.ClearOldTerrainPrototypes();

            // 2. Corregir materiales ZNS3D a URP
            FixVegetationMaterialsToURP();

            // 3. Crear superficie de agua y lagos a cota 125m
            populator.waterLevel = 125.0f;
            populator.treeMinAltitude = 127.0f;
            populator.SetupWaterSystem();

            // 4. Configurar Culling de Cámara para recuperar FPS
            populator.SetupCameraCulling();

            // 5. Poblar árboles (con chunks espaciales y evitando suelo azul de ríos)
            populator.treeMode = TreePlacementMode.GameObjectsInHierarchy_Recommended;
            populator.avoidWaterBed = true;
            populator.riverClearanceMargin = 8.0f;
            populator.PopulateTrees();

            // 6. Poblar rocas
            populator.PopulateRocks();

            DestroyImmediate(populator);

            EditorUtility.DisplayDialog("WILDWING", 
                "¡Entorno generado y optimizado con éxito!\n\n" +
                "• Materiales convertidos a URP Lit.\n" +
                "• Superficie de agua a cota Y=125m.\n" +
                "• Árboles agrupados en Chunks con Static Batching.\n" +
                "• Zonas con suelo azul de ríos respetadas (ríos limpios).\n" +
                "• Entity Distance Culling activado en cámara (árboles a 380m para 60 FPS estables).\n" +
                "• Rocas pobladas en laderas y cumbres.", "¡Excelente!");
        }

        [MenuItem("Wildwing/Crear Trazador de Río en Montaña", false, 30)]
        public static void CreateRiverRibbonMenu()
        {
            CreateRiverRibbonObject();
        }

        [MenuItem("Wildwing/Crear Borde del Mundo y Niebla (25m)", false, 36)]
        public static void CreateWorldBoundaryMenu()
        {
            Wildwing.Environment.WorldBoundary.CreateWorldBoundaryInScene();
        }

        private void OnEnable()
        {
            FindReferences();
        }

        public void FindReferences()
        {
            if (targetTerrain == null)
            {
                targetTerrain = Terrain.activeTerrain;
            }

            if (currentWater == null)
            {
                currentWater = Object.FindAnyObjectByType<WaterBody>();
                if (currentWater != null && currentWater.waterLevel >= 100.0f)
                {
                    waterLevel = currentWater.waterLevel;
                }
            }

            if (waterMaterial == null)
            {
                waterMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/Scripts/Environment/Water/M_StylizedWater.mat");
            }

            // Load vegetation prefabs
            prefabOak = LoadPrefab("Assets/ZNS3D/FREE_VEGETATION_PACK/PREFABS/Oak_Tree.prefab");
            prefabPine = LoadPrefab("Assets/ZNS3D/FREE_VEGETATION_PACK/PREFABS/Pine_Tree.prefab");
            prefabPlane = LoadPrefab("Assets/ZNS3D/PLANE_TREE/PREFABS/Plane_Tree.prefab");
            prefabShrub = LoadPrefab("Assets/ZNS3D/FREE_VEGETATION_PACK/PREFABS/Shrub.prefab");

            // Load rock prefabs
            prefabRock1 = LoadPrefab("Assets/ZNS3D/FREE_VEGETATION_PACK/PREFABS/Rock_1.prefab");
            prefabRock2 = LoadPrefab("Assets/ZNS3D/FREE_VEGETATION_PACK/PREFABS/Rock_2.prefab");
            prefabRock3 = LoadPrefab("Assets/ZNS3D/FREE_VEGETATION_PACK/PREFABS/Rock_3.prefab");
        }

        private GameObject LoadPrefab(string path)
        {
            return AssetDatabase.LoadAssetAtPath<GameObject>(path);
        }

        private void OnGUI()
        {
            scrollPos = EditorGUILayout.BeginScrollView(scrollPos);

            EditorGUILayout.Space(10);
            GUILayout.Label("WILDWING - POBLADOR BIOCLIMÁTICO DE MAPA", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(
                "Distribuye vegetación, rocas y masas de agua/ríos respetando pendientes, " +
                "pisos de elevación, cauces de agua azules y optimización con Distance Culling.", MessageType.Info);

            EditorGUILayout.Space(10);

            // 1. TERRAIN REFERENCE
            EditorGUILayout.LabelField("1. TERRENO ACTIVO", EditorStyles.boldLabel);
            targetTerrain = (Terrain)EditorGUILayout.ObjectField("Terreno", targetTerrain, typeof(Terrain), true);
            if (targetTerrain == null)
            {
                EditorGUILayout.HelpBox("Asigna o activa un Terreno en la escena para continuar.", MessageType.Warning);
                EditorGUILayout.EndScrollView();
                return;
            }

            EditorGUILayout.Space(10);

            // 2. RENDIMIENTO & CULLING
            EditorGUILayout.LabelField("2. OPTIMIZACIÓN Y ENTITY CULLING", EditorStyles.boldLabel);
            enableDistanceCulling = EditorGUILayout.Toggle("Activar Distance Culling", enableDistanceCulling);
            if (enableDistanceCulling)
            {
                EditorGUI.indentLevel++;
                treeCullDistance = EditorGUILayout.Slider("Distancia Máx Árboles (m)", treeCullDistance, 150f, 800f);
                rockCullDistance = EditorGUILayout.Slider("Distancia Máx Rocas (m)", rockCullDistance, 200f, 1000f);
                if (GUILayout.Button("Aplicar Culling a la Cámara Actual", GUILayout.Height(24)))
                {
                    SetupCameraCulling();
                }
                EditorGUI.indentLevel--;
            }

            EditorGUILayout.Space(10);

            // 3. RÍOS Y AGUA
            EditorGUILayout.LabelField("3. SISTEMA DE AGUA (RÍOS Y CAÑONES)", EditorStyles.boldLabel);
            waterLevel = EditorGUILayout.Slider("Cota Lago Principal (Y)", waterLevel, 50.0f, 180.0f);
            waterMaterial = (Material)EditorGUILayout.ObjectField("Material de Agua", waterMaterial, typeof(Material), false);

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Superficie de Agua (Cota Plana)", GUILayout.Height(26)))
            {
                SetupWaterSystem();
            }
            if (GUILayout.Button("+ Crear Río de Montaña (Curva)", GUILayout.Height(26)))
            {
                CreateRiverRibbonObject();
            }
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.Space(10);

            // 4. ÁRBOLES Y VEGETACIÓN
            EditorGUILayout.LabelField("4. ÁRBOLES Y VEGETACIÓN", EditorStyles.boldLabel);
            treeMode = (TreePlacementMode)EditorGUILayout.EnumPopup("Modo de Instanciación", treeMode);

            treeNumberMult = EditorGUILayout.IntSlider("Multiplicador Cantidad", treeNumberMult, 1, 10);
            treeSizeMult = EditorGUILayout.IntSlider("Multiplicador Tamaño", treeSizeMult, 1, 10);

            totalTreeCount = EditorGUILayout.IntSlider("Cantidad Base de Árboles", totalTreeCount, 100, 6000);
            
            treeMinAltitude = Mathf.Max(treeMinAltitude, waterLevel + 2.0f);
            treeMinAltitude = EditorGUILayout.FloatField("Cota Mínima (Sobre agua)", treeMinAltitude);
            treeMaxAltitude = EditorGUILayout.FloatField("Cota Máxima", treeMaxAltitude);
            treeMaxSlope = EditorGUILayout.Slider("Pendiente Máxima (Grados)", treeMaxSlope, 10f, 45f);

            // FILTRADO POR COLOR DE SUELO
            EditorGUILayout.Space(4);
            avoidWaterBed = EditorGUILayout.Toggle("Evitar Zonas de Río (Suelo Azul)", avoidWaterBed);
            if (avoidWaterBed)
            {
                EditorGUI.indentLevel++;
                riverClearanceMargin = EditorGUILayout.Slider("Margen de Ribera (m)", riverClearanceMargin, 0f, 25f);
                waterBlueThreshold = EditorGUILayout.Slider("Sensibilidad Azul", waterBlueThreshold, 0.005f, 0.05f);
                EditorGUI.indentLevel--;
            }
            EditorGUILayout.Space(4);

            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField("Variación Escala", GUILayout.Width(120));
            treeScaleMin = EditorGUILayout.FloatField(treeScaleMin, GUILayout.Width(60));
            EditorGUILayout.LabelField("a", GUILayout.Width(15));
            treeScaleMax = EditorGUILayout.FloatField(treeScaleMax, GUILayout.Width(60));
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Poblar Árboles", GUILayout.Height(30)))
            {
                SetupCameraCulling();
                PopulateTrees();
            }
            if (GUILayout.Button("Limpiar Árboles", GUILayout.Height(30)))
            {
                ClearTrees();
            }
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.Space(10);

            // 5. ROCAS Y PIEDRAS
            EditorGUILayout.LabelField("5. ROCAS Y PIEDRAS", EditorStyles.boldLabel);
            totalRockCount = EditorGUILayout.IntSlider("Cantidad de Rocas", totalRockCount, 50, 2000);
            rockMinAltitude = EditorGUILayout.FloatField("Cota Mínima", rockMinAltitude);
            rockMaxAltitude = EditorGUILayout.FloatField("Cota Máxima", rockMaxAltitude);
            rockMinSlope = EditorGUILayout.Slider("Pendiente Mínima", rockMinSlope, 0f, 40f);
            rockMaxSlope = EditorGUILayout.Slider("Pendiente Máxima", rockMaxSlope, 20f, 80f);

            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField("Variación Escala", GUILayout.Width(120));
            rockScaleMin = EditorGUILayout.FloatField(rockScaleMin, GUILayout.Width(60));
            EditorGUILayout.LabelField("a", GUILayout.Width(15));
            rockScaleMax = EditorGUILayout.FloatField(rockScaleMax, GUILayout.Width(60));
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Poblar Rocas", GUILayout.Height(30)))
            {
                SetupCameraCulling();
                PopulateRocks();
            }
            if (GUILayout.Button("Limpiar Rocas", GUILayout.Height(30)))
            {
                ClearRocks();
            }
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.Space(15);

            // 6. ACCIONES GLOBALES
            EditorGUILayout.LabelField("6. ACCIONES GLOBALES", EditorStyles.boldLabel);
            GUI.backgroundColor = new Color(0.4f, 0.85f, 0.5f);
            if (GUILayout.Button("GENERAR TODO EL ENTORNO (Agua + Árboles + Rocas)", GUILayout.Height(38)))
            {
                ClearOldTerrainPrototypes();
                FixVegetationMaterialsToURP();
                SetupWaterSystem();
                SetupCameraCulling();
                PopulateTrees();
                PopulateRocks();
            }
            GUI.backgroundColor = new Color(1f, 0.45f, 0.45f);
            if (GUILayout.Button("Limpiar Todo el Entorno Generado", GUILayout.Height(26)))
            {
                ClearAllEnvironment();
            }
            GUI.backgroundColor = new Color(0.3f, 0.7f, 1f);
            if (GUILayout.Button("🌲 Rendimiento SceneView: Panel de Placeholders y Culling", GUILayout.Height(26)))
            {
                TreePlaceholderManager.ShowWindow();
            }
            GUI.backgroundColor = Color.white;

            EditorGUILayout.Space(15);
            EditorGUILayout.EndScrollView();
        }

        #region Camera Culling Setup
        public void SetupCameraCulling()
        {
            if (!enableDistanceCulling) return;

            Camera cam = Camera.main;
            if (cam == null) cam = Object.FindAnyObjectByType<Camera>();
            if (cam == null) return;

            var culler = cam.GetComponent<CameraDistanceCuller>();
            if (culler == null)
                culler = Undo.AddComponent<CameraDistanceCuller>(cam.gameObject);
            else
                Undo.RecordObject(culler, "Configure Camera Distance Culler");

            culler.treeCullDistance = treeCullDistance;
            culler.rockCullDistance = rockCullDistance;
            culler.ApplyCullDistances();

            Debug.Log($"[Wildwing] Distance Culling activo: Árboles ocultos a >{treeCullDistance}m, Rocas a >{rockCullDistance}m. FPS optimizados.");
        }
        #endregion

        #region River Ribbon Creation
        public static void CreateRiverRibbonObject()
        {
            GameObject envRoot = GameObject.Find("[ENVIRONMENT]");
            if (envRoot == null) envRoot = new GameObject("[ENVIRONMENT]");

            Transform riversRoot = envRoot.transform.Find("Rivers");
            if (riversRoot == null)
            {
                GameObject rObj = new GameObject("Rivers");
                rObj.transform.SetParent(envRoot.transform, false);
                riversRoot = rObj.transform;
            }

            GameObject riverObj = new GameObject("River_MountainStream");
            riverObj.transform.SetParent(riversRoot.transform, false);
            var river = riverObj.AddComponent<RiverMeshCurve>();
            river.riverMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/Scripts/Environment/Water/M_StylizedWater.mat");
            river.targetTerrain = Terrain.activeTerrain;

            Selection.activeGameObject = riverObj;
            Undo.RegisterCreatedObjectUndo(riverObj, "Create Mountain River");

            Debug.Log("[Wildwing] Objeto de Río creado. En la ventana Scene, mantén presionado SHIFT y haz clic sobre el cauce azul del terreno para trazar la corriente.");
            EditorUtility.DisplayDialog("Río de Montaña Creado",
                "Se ha creado el objeto 'River_MountainStream' en [ENVIRONMENT]/Rivers.\n\n" +
                "CÓMO TRAZAR EL RÍO:\n" +
                "1. En el Scene View, mantén presionada la tecla SHIFT y haz CLIC sobre el terreno azul para ir añadiendo puntos.\n" +
                "2. La corriente de agua en 3D se irá amoldando automáticamente a la pendiente de la montaña.", "Entendido");
        }
        #endregion

        #region Ground Texture / Water Bed Masking
        private Texture2D LoadReadableGroundTexture()
        {
            string path = "Assets/Terrenos/Diffuse_Buena.png";
            if (!File.Exists(path))
            {
                if (targetTerrain != null && targetTerrain.terrainData != null && targetTerrain.terrainData.terrainLayers.Length > 0)
                {
                    TerrainLayer layer = targetTerrain.terrainData.terrainLayers[0];
                    if (layer != null && layer.diffuseTexture != null)
                    {
                        string layerTexPath = AssetDatabase.GetAssetPath(layer.diffuseTexture);
                        if (File.Exists(layerTexPath)) path = layerTexPath;
                    }
                }
            }

            if (File.Exists(path))
            {
                byte[] bytes = File.ReadAllBytes(path);
                Texture2D tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                tex.LoadImage(bytes);
                return tex;
            }
            return null;
        }

        private bool IsGroundWater(Texture2D maskTex, float nx, float nz, float marginMeters, float terrainWidth)
        {
            if (maskTex == null) return false;

            // 1. Centro del candidato
            if (IsPixelWater(maskTex, nx, nz)) return true;

            // 2. Margen perimetral (8 direcciones alrededor del punto) para despejar las orillas
            if (marginMeters > 0.1f)
            {
                float d = marginMeters / terrainWidth;
                float diag = d * 0.7071f;

                if (IsPixelWater(maskTex, nx + d, nz)) return true;
                if (IsPixelWater(maskTex, nx - d, nz)) return true;
                if (IsPixelWater(maskTex, nx, nz + d)) return true;
                if (IsPixelWater(maskTex, nx, nz - d)) return true;

                if (IsPixelWater(maskTex, nx + diag, nz + diag)) return true;
                if (IsPixelWater(maskTex, nx - diag, nz + diag)) return true;
                if (IsPixelWater(maskTex, nx + diag, nz - diag)) return true;
                if (IsPixelWater(maskTex, nx - diag, nz - diag)) return true;
            }

            return false;
        }

        private bool IsPixelWater(Texture2D tex, float u, float v)
        {
            Color c = tex.GetPixelBilinear(Mathf.Clamp01(u), Mathf.Clamp01(v));
            return (c.b - c.r) > waterBlueThreshold;
        }
        #endregion

        #region Clean Terrain Prototypes
        public void ClearOldTerrainPrototypes()
        {
            if (targetTerrain == null) targetTerrain = Terrain.activeTerrain;
            if (targetTerrain != null && targetTerrain.terrainData != null)
            {
                if (ClearTerrainTreeData(targetTerrain.terrainData, "Clear Old Tree Prototypes"))
                    Debug.Log("[Wildwing] Prototipos de árbol antiguos del Terreno limpiados.");
            }
        }

        /// <summary>
        /// Vacía árboles y prototipos del TerrainData SOLO si tiene alguno. El TerrainData es un binario grande
        /// compartido en el repo: modificarlo sin necesidad provoca conflictos de merge entre el equipo.
        /// Devuelve true si se modificó.
        /// </summary>
        private static bool ClearTerrainTreeData(TerrainData data, string undoName)
        {
            if (data == null) return false;
            if (data.treeInstanceCount == 0 && data.treePrototypes.Length == 0) return false;

            Undo.RegisterCompleteObjectUndo(data, undoName);
            data.SetTreeInstances(new TreeInstance[0], true);
            data.treePrototypes = new TreePrototype[0];
            data.RefreshPrototypes();
            EditorUtility.SetDirty(data);
            return true;
        }
        #endregion

        #region URP Material Fixer
        public static void FixVegetationMaterialsToURP()
        {
            Shader urpLitShader = Shader.Find("Universal Render Pipeline/Lit");
            if (urpLitShader == null)
            {
                EditorUtility.DisplayDialog("Error", "No se encontró el shader 'Universal Render Pipeline/Lit'.", "OK");
                return;
            }

            string[] matGuids = AssetDatabase.FindAssets("t:Material", new[] { "Assets/ZNS3D" });
            int modifiedCount = 0;

            for (int i = 0; i < matGuids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(matGuids[i]);
                Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (mat == null) continue;

                Texture mainTex = null;
                if (mat.HasProperty("_BaseMap") && mat.GetTexture("_BaseMap") != null)
                    mainTex = mat.GetTexture("_BaseMap");
                else if (mat.HasProperty("_BaseColorMap") && mat.GetTexture("_BaseColorMap") != null)
                    mainTex = mat.GetTexture("_BaseColorMap");
                else if (mat.HasProperty("_MainTex") && mat.GetTexture("_MainTex") != null)
                    mainTex = mat.GetTexture("_MainTex");

                Texture normalTex = null;
                if (mat.HasProperty("_BumpMap") && mat.GetTexture("_BumpMap") != null)
                    normalTex = mat.GetTexture("_BumpMap");
                else if (mat.HasProperty("_NormalMap") && mat.GetTexture("_NormalMap") != null)
                    normalTex = mat.GetTexture("_NormalMap");

                mat.shader = urpLitShader;

                if (mainTex != null)
                {
                    mat.SetTexture("_BaseMap", mainTex);
                }

                if (normalTex != null)
                {
                    mat.SetTexture("_BumpMap", normalTex);
                    mat.EnableKeyword("_NORMALMAP");
                }

                string nameLower = mat.name.ToLower();
                if (nameLower.Contains("leaf") || nameLower.Contains("branch") || nameLower.Contains("shrub") || nameLower.Contains("grass"))
                {
                    mat.SetFloat("_AlphaClip", 1.0f);
                    mat.SetFloat("_Cutoff", 0.45f);
                    mat.SetFloat("_Cull", 0.0f); // Two-sided for leaves
                    mat.EnableKeyword("_ALPHATEST_ON");
                    mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
                }
                else
                {
                    mat.SetFloat("_AlphaClip", 0.0f);
                    mat.SetFloat("_Cull", 2.0f);
                    mat.DisableKeyword("_ALPHATEST_ON");
                    mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Geometry;
                }

                mat.SetFloat("_Smoothness", 0.15f);
                mat.SetFloat("_Metallic", 0.0f);

                EditorUtility.SetDirty(mat);
                modifiedCount++;
            }

            AssetDatabase.SaveAssets();
            Debug.Log($"[Wildwing] {modifiedCount} materiales de ZNS3D actualizados a URP Lit correctamente.");
        }
        #endregion

        #region Water Setup
        public void SetupWaterSystem()
        {
            if (targetTerrain == null) targetTerrain = Terrain.activeTerrain;
            if (targetTerrain == null) return;

            Vector3 tPos = targetTerrain.transform.position;
            Vector3 tSize = targetTerrain.terrainData.size;

            GameObject envRoot = GetOrCreateRoot("[ENVIRONMENT]");
            Transform waterRoot = envRoot.transform.Find("Water");
            GameObject waterObj;

            if (waterRoot == null)
            {
                waterObj = new GameObject("Water");
                waterObj.transform.SetParent(envRoot.transform, false);
                Undo.RegisterCreatedObjectUndo(waterObj, "Create Water");
            }
            else
            {
                waterObj = waterRoot.gameObject;
            }

            waterObj.transform.position = new Vector3(tPos.x + tSize.x * 0.5f, waterLevel, tPos.z + tSize.z * 0.5f);

            Transform meshChild = waterObj.transform.Find("WaterSurface");
            GameObject planeObj;
            if (meshChild == null)
            {
                planeObj = GameObject.CreatePrimitive(PrimitiveType.Plane);
                planeObj.name = "WaterSurface";
                planeObj.transform.SetParent(waterObj.transform, false);
                Undo.RegisterCreatedObjectUndo(planeObj, "Create Water Plane");
            }
            else
            {
                planeObj = meshChild.gameObject;
            }

            planeObj.transform.localPosition = Vector3.zero;
            planeObj.transform.localScale = new Vector3(tSize.x / 10.0f, 1.0f, tSize.z / 10.0f);

            var meshRenderer = planeObj.GetComponent<MeshRenderer>();
            if (meshRenderer != null && waterMaterial != null)
            {
                meshRenderer.sharedMaterial = waterMaterial;
                meshRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                meshRenderer.receiveShadows = true;
            }

            var oldCol = planeObj.GetComponent<Collider>();
            if (oldCol != null) Undo.DestroyObjectImmediate(oldCol);

            var boxCol = waterObj.GetComponent<BoxCollider>();
            if (boxCol == null) boxCol = waterObj.AddComponent<BoxCollider>();
            boxCol.isTrigger = true;
            boxCol.center = new Vector3(0, -50.0f, 0);
            boxCol.size = new Vector3(tSize.x, 100.0f, tSize.z);

            var wb = waterObj.GetComponent<WaterBody>();
            if (wb == null) wb = waterObj.AddComponent<WaterBody>();
            wb.waterLevel = waterLevel;
            currentWater = wb;

            EditorSceneManager.MarkSceneDirty(targetTerrain.gameObject.scene);
            Debug.Log($"[Wildwing] Superficie de agua y lagos generada en cota Y={waterLevel} cubriendo {tSize.x}x{tSize.z}m.");
        }
        #endregion

        #region Tree Populator
        public void PopulateTrees()
        {
            int finalTreeCount = totalTreeCount * treeNumberMult;
            int attempts = finalTreeCount * 10;

            if (targetTerrain == null) targetTerrain = Terrain.activeTerrain;
            if (targetTerrain == null) return;

            TerrainData tData = targetTerrain.terrainData;
            Vector3 tPos = targetTerrain.transform.position;
            Vector3 tSize = tData.size;

            List<GameObject> treePrefabs = new List<GameObject>();
            if (prefabOak != null) treePrefabs.Add(prefabOak);
            if (prefabPlane != null) treePrefabs.Add(prefabPlane);
            if (prefabPine != null) treePrefabs.Add(prefabPine);
            if (prefabShrub != null) treePrefabs.Add(prefabShrub);

            if (treePrefabs.Count == 0)
            {
                EditorUtility.DisplayDialog("Error", "No se encontraron los prefabs de árboles en ZNS3D.", "OK");
                return;
            }

            Random.InitState(42);

            // Cargar mapa de textura para descartar ríos azules
            Texture2D groundMask = LoadReadableGroundTexture();

            // Layer de vegetación para Distance Culling
            int vegLayer = LayerMask.NameToLayer("Vegetation");

            // Always clear previous tree GameObjects
            GameObject envRoot = GetOrCreateRoot("[ENVIRONMENT]");
            Transform treeRoot = envRoot.transform.Find("Trees");
            if (treeRoot != null) Undo.DestroyObjectImmediate(treeRoot.gameObject);

            try
            {
                if (treeMode == TreePlacementMode.GameObjectsInHierarchy_Recommended)
                {
                    // Limpiar prototipos de Terrain para que no den warning
                    ClearTerrainTreeData(tData, "Clear Terrain Trees");

                    GameObject treesObj = new GameObject("Trees");
                    treesObj.transform.SetParent(envRoot.transform, false);
                    Undo.RegisterCreatedObjectUndo(treesObj, "Spawn Trees");

                    int count = 0;

                    for (int a = 0; a < attempts && count < finalTreeCount; a++)
                    {
                        float wx = Random.Range(0f, tSize.x);
                        float wz = Random.Range(0f, tSize.z);
                        float nx = wx / tSize.x;
                        float nz = wz / tSize.z;

                        float altitude = tData.GetInterpolatedHeight(nx, nz);
                        float steepness = tData.GetSteepness(nx, nz);

                        if (altitude < treeMinAltitude || altitude > treeMaxAltitude) continue;
                        if (steepness > treeMaxSlope) continue;

                        // EVITAR SUELO AZUL (AGUA / CAUCE DEL RÍO)
                        if (avoidWaterBed && IsGroundWater(groundMask, nx, nz, riverClearanceMargin, tSize.x))
                        {
                            continue;
                        }

                        GameObject selectedPrefab = (altitude > 280.0f && prefabPine != null) ? prefabPine :
                                                    (altitude < 200.0f && prefabPlane != null) ? prefabPlane : prefabOak;

                        // Agrupar en Chunks espaciales de 150m x 150m para acelerar el renderizado y jerarquía
                        int cx = Mathf.FloorToInt(wx / 150f);
                        int cz = Mathf.FloorToInt(wz / 150f);
                        Transform chunk = GetOrCreateChunk(treesObj.transform, cx, cz);

                        Vector3 pos = new Vector3(tPos.x + wx, tPos.y + altitude, tPos.z + wz);
                        Quaternion rot = Quaternion.Euler(0, Random.Range(0f, 360f), 0);
                        GameObject go = (GameObject)PrefabUtility.InstantiatePrefab(selectedPrefab, chunk);
                        go.transform.position = pos;
                        go.transform.rotation = rot;
                        float s = Random.Range(treeScaleMin, treeScaleMax) * treeSizeMult;
                        go.transform.localScale = Vector3.one * s;
                        go.isStatic = true;

                        if (vegLayer != -1)
                        {
                            SetLayerRecursively(go, vegLayer);
                        }

                        count++;
                    }

                    Debug.Log($"[Wildwing] {count} árboles generados en Chunks optimizados bajo [ENVIRONMENT]/Trees.");
                }
                else
                {
                    // Modo nativo con prototipos
                    TreePrototype[] prototypes = new TreePrototype[treePrefabs.Count];
                    for (int i = 0; i < treePrefabs.Count; i++)
                    {
                        prototypes[i] = new TreePrototype { prefab = treePrefabs[i] };
                    }
                    Undo.RegisterCompleteObjectUndo(tData, "Spawn Terrain Trees");
                    tData.treePrototypes = prototypes;
                    tData.RefreshPrototypes();

                    List<TreeInstance> treeList = new List<TreeInstance>();

                    for (int a = 0; a < attempts && treeList.Count < finalTreeCount; a++)
                    {
                        float nx = Random.value;
                        float nz = Random.value;
                        float altitude = tData.GetInterpolatedHeight(nx, nz);
                        float steepness = tData.GetSteepness(nx, nz);

                        if (altitude < treeMinAltitude || altitude > treeMaxAltitude) continue;
                        if (steepness > treeMaxSlope) continue;

                        if (avoidWaterBed && IsGroundWater(groundMask, nx, nz, riverClearanceMargin, tSize.x))
                        {
                            continue;
                        }

                        int protoIndex = (altitude > 280.0f && treePrefabs.Contains(prefabPine)) ? treePrefabs.IndexOf(prefabPine) :
                                         (altitude < 200.0f && treePrefabs.Contains(prefabPlane)) ? treePrefabs.IndexOf(prefabPlane) :
                                         Random.Range(0, treePrefabs.Count);

                        float scale = Random.Range(treeScaleMin, treeScaleMax) * treeSizeMult;

                        TreeInstance instance = new TreeInstance
                        {
                            position = new Vector3(nx, altitude / tSize.y, nz),
                            widthScale = scale,
                            heightScale = scale,
                            rotation = Random.Range(0f, Mathf.PI * 2f),
                            color = Color.white,
                            lightmapColor = Color.white,
                            prototypeIndex = protoIndex
                        };

                        treeList.Add(instance);
                    }

                    tData.SetTreeInstances(treeList.ToArray(), true);
                    Debug.Log($"[Wildwing] {treeList.Count} árboles plantados en el Terreno nativo.");
                }
            }
            finally
            {
                if (groundMask != null)
                {
                    DestroyImmediate(groundMask);
                }
            }

            EditorSceneManager.MarkSceneDirty(targetTerrain.gameObject.scene);
        }

        private void ClearTrees()
        {
            if (targetTerrain != null)
            {
                ClearTerrainTreeData(targetTerrain.terrainData, "Clear Terrain Trees");
            }

            GameObject envRoot = GameObject.Find("[ENVIRONMENT]");
            if (envRoot != null)
            {
                Transform t = envRoot.transform.Find("Trees");
                if (t != null) Undo.DestroyObjectImmediate(t.gameObject);
            }

            Debug.Log("[Wildwing] Árboles eliminados.");
            if (targetTerrain != null) EditorSceneManager.MarkSceneDirty(targetTerrain.gameObject.scene);
        }
        #endregion

        #region Rock Populator
        public void PopulateRocks()
        {
            if (targetTerrain == null) targetTerrain = Terrain.activeTerrain;
            if (targetTerrain == null) return;

            TerrainData tData = targetTerrain.terrainData;
            Vector3 tPos = targetTerrain.transform.position;
            Vector3 tSize = tData.size;

            List<GameObject> rockPrefabs = new List<GameObject>();
            if (prefabRock1 != null) rockPrefabs.Add(prefabRock1);
            if (prefabRock2 != null) rockPrefabs.Add(prefabRock2);
            if (prefabRock3 != null) rockPrefabs.Add(prefabRock3);

            if (rockPrefabs.Count == 0)
            {
                EditorUtility.DisplayDialog("Error", "No se encontraron los prefabs de rocas en ZNS3D.", "OK");
                return;
            }

            GameObject envRoot = GetOrCreateRoot("[ENVIRONMENT]");
            Transform rockRoot = envRoot.transform.Find("Rocks");
            if (rockRoot != null) Undo.DestroyObjectImmediate(rockRoot.gameObject);

            GameObject rocksObj = new GameObject("Rocks");
            rocksObj.transform.SetParent(envRoot.transform, false);
            Undo.RegisterCreatedObjectUndo(rocksObj, "Spawn Rocks");

            Texture2D groundMask = LoadReadableGroundTexture();
            int rockLayer = LayerMask.NameToLayer("Rocks");

            Random.InitState(12345);
            int count = 0;
            int attempts = totalRockCount * 6;

            try
            {
                for (int a = 0; a < attempts && count < totalRockCount; a++)
                {
                    float wx = Random.Range(0f, tSize.x);
                    float wz = Random.Range(0f, tSize.z);
                    float nx = wx / tSize.x;
                    float nz = wz / tSize.z;

                    float altitude = tData.GetInterpolatedHeight(nx, nz);
                    float steepness = tData.GetSteepness(nx, nz);

                    bool isRiverBank = (altitude >= waterLevel - 2.0f && altitude <= waterLevel + 14.0f);
                    bool isSteepSlope = (steepness >= rockMinSlope && steepness <= rockMaxSlope && altitude >= rockMinAltitude);
                    bool isMountainPeak = (altitude >= 360.0f);

                    if (!isRiverBank && !isSteepSlope && !isMountainPeak) continue;

                    // Las rocas evitan caer en medio del agua profunda/río
                    if (avoidWaterBed && IsGroundWater(groundMask, nx, nz, 1.5f, tSize.x))
                    {
                        continue;
                    }

                    GameObject selectedPrefab = rockPrefabs[Random.Range(0, rockPrefabs.Count)];
                    Vector3 worldPos = new Vector3(tPos.x + wx, tPos.y + altitude, tPos.z + wz);
                    Vector3 normal = tData.GetInterpolatedNormal(nx, nz);

                    Quaternion surfaceAlign = Quaternion.FromToRotation(Vector3.up, Vector3.Lerp(Vector3.up, normal, 0.65f));
                    Quaternion yRot = Quaternion.Euler(0, Random.Range(0f, 360f), 0);
                    Quaternion finalRot = surfaceAlign * yRot;

                    GameObject rock = (GameObject)PrefabUtility.InstantiatePrefab(selectedPrefab, rocksObj.transform);
                    rock.transform.position = worldPos;
                    rock.transform.rotation = finalRot;

                    float scale = Random.Range(rockScaleMin, rockScaleMax);
                    rock.transform.localScale = new Vector3(
                        scale * Random.Range(0.85f, 1.15f),
                        scale * Random.Range(0.85f, 1.25f),
                        scale * Random.Range(0.85f, 1.15f)
                    );

                    rock.isStatic = true;
                    if (rockLayer != -1)
                    {
                        SetLayerRecursively(rock, rockLayer);
                    }

                    count++;
                }

                EditorSceneManager.MarkSceneDirty(targetTerrain.gameObject.scene);
                Debug.Log($"[Wildwing] {count} rocas pobladas con éxito.");
            }
            finally
            {
                if (groundMask != null)
                {
                    DestroyImmediate(groundMask);
                }
            }
        }

        private void ClearRocks()
        {
            GameObject envRoot = GameObject.Find("[ENVIRONMENT]");
            if (envRoot != null)
            {
                Transform t = envRoot.transform.Find("Rocks");
                if (t != null) Undo.DestroyObjectImmediate(t.gameObject);
            }

            Debug.Log("[Wildwing] Rocas eliminadas.");
            if (targetTerrain != null) EditorSceneManager.MarkSceneDirty(targetTerrain.gameObject.scene);
        }
        #endregion

        #region Helpers
        private static void SetLayerRecursively(GameObject obj, int newLayer)
        {
            if (obj == null) return;
            obj.layer = newLayer;
            for (int i = 0; i < obj.transform.childCount; i++)
            {
                SetLayerRecursively(obj.transform.GetChild(i).gameObject, newLayer);
            }
        }

        private Transform GetOrCreateChunk(Transform parent, int cx, int cz)
        {
            string chunkName = $"Chunk_{cx}_{cz}";
            Transform chunk = parent.Find(chunkName);
            if (chunk == null)
            {
                GameObject cgo = new GameObject(chunkName);
                cgo.transform.SetParent(parent, false);
                cgo.isStatic = true;
                chunk = cgo.transform;
            }
            return chunk;
        }

        private void ClearAllEnvironment()
        {
            ClearTrees();
            ClearRocks();

            GameObject envRoot = GameObject.Find("[ENVIRONMENT]");
            if (envRoot != null)
            {
                Transform w = envRoot.transform.Find("Water");
                if (w != null) Undo.DestroyObjectImmediate(w.gameObject);
                Transform r = envRoot.transform.Find("Rivers");
                if (r != null) Undo.DestroyObjectImmediate(r.gameObject);
                Undo.DestroyObjectImmediate(envRoot);
            }

            Debug.Log("[Wildwing] Todo el entorno generado ha sido limpiado.");
            if (targetTerrain != null) EditorSceneManager.MarkSceneDirty(targetTerrain.gameObject.scene);
        }

        private GameObject GetOrCreateRoot(string name)
        {
            GameObject obj = GameObject.Find(name);
            if (obj == null)
            {
                obj = new GameObject(name);
                Undo.RegisterCreatedObjectUndo(obj, $"Create {name}");
            }
            return obj;
        }
        #endregion
    }
}
