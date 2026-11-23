using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using Wildwing.Environment.Vegetation;

namespace Wildwing.Editor
{
    /// <summary>
    /// Gestor de Placeholders y Culling de Vegetación en el Editor (Scene View).
    /// Permite sustituir los miles de árboles detallados por siluetas low-poly ligeras fuera del juego,
    /// aplicar Distance Culling a la cámara del Scene View y alternar automáticamente al dar Play.
    /// </summary>
    [InitializeOnLoad]
    public class TreePlaceholderManager : EditorWindow
    {
        private const string MatDir = "Assets/Art/Vegetation/Materials";
        private const string MeshDir = "Assets/Art/Vegetation/Meshes";

        // Preferencias guardadas en EditorPrefs
        private static bool autoSwitchOnPlay
        {
            get => EditorPrefs.GetBool("WW_AutoSwitchTreesOnPlay", true);
            set => EditorPrefs.SetBool("WW_AutoSwitchTreesOnPlay", value);
        }

        private static bool sceneViewCullingEnabled
        {
            get => EditorPrefs.GetBool("WW_SceneViewCullingEnabled", true);
            set => EditorPrefs.SetBool("WW_SceneViewCullingEnabled", value);
        }

        private static float sceneViewCullDist
        {
            get => EditorPrefs.GetFloat("WW_SceneViewCullDist", 250f);
            set => EditorPrefs.SetFloat("WW_SceneViewCullDist", value);
        }

        static TreePlaceholderManager()
        {
            SceneView.duringSceneGui -= ApplySceneViewCulling;
            SceneView.duringSceneGui += ApplySceneViewCulling;

            EditorApplication.playModeStateChanged -= OnPlayModeChanged;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
        }

        #region Scene View Distance Culling
        private static void ApplySceneViewCulling(SceneView sceneView)
        {
            if (!sceneViewCullingEnabled || sceneView == null || sceneView.camera == null) return;

            float[] distances = new float[32];
            int vegLayer = LayerMask.NameToLayer("Vegetation");
            if (vegLayer != -1) distances[vegLayer] = sceneViewCullDist;

            int rockLayer = LayerMask.NameToLayer("Rocks");
            if (rockLayer != -1) distances[rockLayer] = sceneViewCullDist * 1.25f;

            sceneView.camera.layerCullDistances = distances;
        }
        #endregion

        #region Auto-Switch Play Mode
        private static void OnPlayModeChanged(PlayModeStateChange state)
        {
            if (!autoSwitchOnPlay) return;

            if (state == PlayModeStateChange.ExitingEditMode)
            {
                // Al entrar a jugar: activar árboles reales detallados
                SwitchToRealTrees(false);
            }
            else if (state == PlayModeStateChange.EnteredEditMode)
            {
                // Al volver al editor: restaurar placeholders ligeros
                SwitchToPlaceholders(false);
            }
        }
        #endregion

        #region Menu Items
        [MenuItem("Wildwing/Vegetación (Rendimiento)/Cambiar a Placeholders (Modo Editor)", false, 50)]
        public static void MenuSwitchToPlaceholders()
        {
            SwitchToPlaceholders(true);
        }

        [MenuItem("Wildwing/Vegetación (Rendimiento)/Restaurar Árboles Reales (Modo Juego)", false, 51)]
        public static void MenuSwitchToRealTrees()
        {
            SwitchToRealTrees(true);
        }

        [MenuItem("Wildwing/Vegetación (Rendimiento)/Alternar Visibilidad de Árboles en Editor #h", false, 52)]
        public static void ToggleTreesVisibility()
        {
            GameObject env = GameObject.Find("[ENVIRONMENT]");
            if (env == null) return;

            Transform trees = env.transform.Find("Trees");
            if (trees != null)
            {
                bool newState = !trees.gameObject.activeSelf;
                trees.gameObject.SetActive(newState);
                Debug.Log($"[Wildwing] Árboles en Editor: {(newState ? "VISIBLES" : "OCULTOS")}");
                return;
            }

            Transform real = env.transform.Find("Trees_Real");
            Transform proxy = env.transform.Find("Trees_Placeholders");
            if (real != null && real.gameObject.activeSelf)
            {
                real.gameObject.SetActive(false);
                Debug.Log("[Wildwing] Árboles en Editor: OCULTOS");
            }
            else if (proxy != null && proxy.gameObject.activeSelf)
            {
                proxy.gameObject.SetActive(false);
                Debug.Log("[Wildwing] Árboles en Editor: OCULTOS");
            }
            else
            {
                if (proxy != null) proxy.gameObject.SetActive(true);
                else if (real != null) real.gameObject.SetActive(true);
                Debug.Log("[Wildwing] Árboles en Editor: VISIBLES");
            }
        }

        [MenuItem("Wildwing/Vegetación (Rendimiento)/Panel de Rendimiento de Vegetación", false, 60)]
        public static void ShowWindow()
        {
            var win = GetWindow<TreePlaceholderManager>("Rendimiento Árboles");
            win.minSize = new Vector2(380, 420);
            win.Show();
        }
        #endregion

        #region Core Switch Logic
        public static void SwitchToPlaceholders(bool showDialog)
        {
            GameObject env = GameObject.Find("[ENVIRONMENT]");
            if (env == null)
            {
                if (showDialog) EditorUtility.DisplayDialog("WILDWING", "No se encontró el objeto [ENVIRONMENT] en la escena.", "OK");
                return;
            }

            Transform treesRoot = env.transform.Find("Trees");
            Transform realRoot = env.transform.Find("Trees_Real");
            Transform placeholderRoot = env.transform.Find("Trees_Placeholders");

            // Si aún no se ha separado en Real vs Placeholders
            if (realRoot == null && treesRoot != null)
            {
                treesRoot.name = "Trees_Real";
                realRoot = treesRoot;
            }

            if (realRoot == null && placeholderRoot == null)
            {
                if (showDialog) EditorUtility.DisplayDialog("WILDWING", "No se encontraron árboles para convertir.", "OK");
                return;
            }

            // Si los placeholders no existen aún, generarlos desde los árboles reales
            if (placeholderRoot == null && realRoot != null)
            {
                placeholderRoot = GeneratePlaceholdersFromReal(env.transform, realRoot);
            }

            // Activar placeholders y desactivar reales
            if (placeholderRoot != null) placeholderRoot.gameObject.SetActive(true);
            if (realRoot != null) realRoot.gameObject.SetActive(false);

            Debug.Log("[Wildwing] Modo PLACEHOLDERS activado en Scene View (alto rendimiento).");
            if (showDialog)
            {
                EditorUtility.DisplayDialog("WILDWING",
                    "¡Modo Placeholders activado!\n\n" +
                    "Los árboles detallados se han reemplazado por siluetas low-poly ligeras en el Scene View.\n" +
                    "Al pulsar Play se restaurarán automáticamente los árboles reales.", "¡Genial!");
            }
        }

        public static void SwitchToRealTrees(bool showDialog)
        {
            GameObject env = GameObject.Find("[ENVIRONMENT]");
            if (env == null) return;

            Transform realRoot = env.transform.Find("Trees_Real");
            Transform placeholderRoot = env.transform.Find("Trees_Placeholders");

            if (realRoot != null) realRoot.gameObject.SetActive(true);
            if (placeholderRoot != null) placeholderRoot.gameObject.SetActive(false);

            Debug.Log("[Wildwing] Modo ÁRBOLES REALES activado (detalle completo).");
            if (showDialog)
            {
                EditorUtility.DisplayDialog("WILDWING",
                    "¡Árboles reales restaurados!\n\n" +
                    "Los árboles detallados de ZNS3D están ahora activos.", "OK");
            }
        }

        private static Transform GeneratePlaceholdersFromReal(Transform envRoot, Transform realRoot)
        {
            EnsureAssets();

            Mesh meshDeciduous = AssetDatabase.LoadAssetAtPath<Mesh>($"{MeshDir}/TreePlaceholder_Deciduous.asset");
            Mesh meshPine = AssetDatabase.LoadAssetAtPath<Mesh>($"{MeshDir}/TreePlaceholder_Pine.asset");
            Material matPlaceholder = AssetDatabase.LoadAssetAtPath<Material>($"{MatDir}/M_Tree_Placeholder.mat");

            if (meshDeciduous == null) meshDeciduous = TreePlaceholderMeshBuilder.BuildLowPolyTree(false);
            if (meshPine == null) meshPine = TreePlaceholderMeshBuilder.BuildLowPolyTree(true);

            GameObject placeholderRootGo = new GameObject("Trees_Placeholders");
            placeholderRootGo.transform.SetParent(envRoot, false);
            Undo.RegisterCreatedObjectUndo(placeholderRootGo, "Generate Tree Placeholders");

            int vegLayer = LayerMask.NameToLayer("Vegetation");

            // Recorrer los chunks
            int count = 0;
            for (int c = 0; c < realRoot.childCount; c++)
            {
                Transform chunk = realRoot.GetChild(c);
                GameObject chunkProxyGo = new GameObject(chunk.name);
                chunkProxyGo.transform.SetParent(placeholderRootGo.transform, false);
                chunkProxyGo.isStatic = true;

                for (int t = 0; t < chunk.childCount; t++)
                {
                    Transform realTree = chunk.GetChild(t);
                    bool isPine = realTree.name.ToLower().Contains("pine");

                    GameObject proxyTree = new GameObject(realTree.name);
                    proxyTree.transform.SetParent(chunkProxyGo.transform, false);
                    proxyTree.transform.position = realTree.position;
                    proxyTree.transform.rotation = realTree.rotation;
                    proxyTree.transform.localScale = realTree.localScale;
                    proxyTree.isStatic = true;

                    var mf = proxyTree.AddComponent<MeshFilter>();
                    mf.sharedMesh = isPine ? meshPine : meshDeciduous;

                    var mr = proxyTree.AddComponent<MeshRenderer>();
                    mr.sharedMaterial = matPlaceholder;
                    mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    mr.receiveShadows = false;

                    if (vegLayer != -1) proxyTree.layer = vegLayer;
                    count++;
                }
            }

            Debug.Log($"[Wildwing] {count} placeholders low-poly creados.");
            return placeholderRootGo.transform;
        }

        private static void EnsureAssets()
        {
            if (!Directory.Exists(MatDir)) Directory.CreateDirectory(MatDir);
            if (!Directory.Exists(MeshDir)) Directory.CreateDirectory(MeshDir);

            // Mallas
            string deciduousPath = $"{MeshDir}/TreePlaceholder_Deciduous.asset";
            if (!File.Exists(deciduousPath))
            {
                Mesh m = TreePlaceholderMeshBuilder.BuildLowPolyTree(false);
                AssetDatabase.CreateAsset(m, deciduousPath);
            }

            string pinePath = $"{MeshDir}/TreePlaceholder_Pine.asset";
            if (!File.Exists(pinePath))
            {
                Mesh m = TreePlaceholderMeshBuilder.BuildLowPolyTree(true);
                AssetDatabase.CreateAsset(m, pinePath);
            }

            // Material
            string matPath = $"{MatDir}/M_Tree_Placeholder.mat";
            if (!File.Exists(matPath))
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Lit");
                if (shader == null) shader = Shader.Find("Standard");
                Material mat = new Material(shader);
                mat.SetColor("_BaseColor", new Color(0.22f, 0.65f, 0.26f, 1f));
                mat.SetFloat("_Smoothness", 0.1f);
                mat.SetFloat("_Metallic", 0.0f);
                AssetDatabase.CreateAsset(mat, matPath);
            }

            AssetDatabase.SaveAssets();
        }
        #endregion

        #region GUI Window
        private void OnGUI()
        {
            EditorGUILayout.Space(10);
            EditorGUILayout.LabelField("Control de Rendimiento de Árboles (Scene View)", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(
                "En el Scene View de Unity no hay culling por defecto, lo que hace que miles de árboles detallados " +
                "ralenticen el visor. Con esta herramienta puedes:\n" +
                "1. Activar Distance Culling en el Scene View (oculta árboles a > 250m).\n" +
                "2. Cambiar árboles por placeholders low-poly ultraligeros mientras editas.\n" +
                "3. Auto-cambiar automáticamente a árboles reales al darle a Play.", MessageType.Info);

            EditorGUILayout.Space(10);

            // Estado actual
            GameObject env = GameObject.Find("[ENVIRONMENT]");
            bool hasReal = env != null && env.transform.Find("Trees_Real") != null;
            bool hasProxy = env != null && env.transform.Find("Trees_Placeholders") != null;
            bool realActive = hasReal && env.transform.Find("Trees_Real").gameObject.activeSelf;
            bool proxyActive = hasProxy && env.transform.Find("Trees_Placeholders").gameObject.activeSelf;

            string status = realActive ? "🟢 Árboles Reales (Detallados)" :
                            proxyActive ? "🟠 Placeholders Ligeros (Modo Rápido)" : "⚪ Ninguno o carpeta unificada";
            EditorGUILayout.LabelField("Modo actual en escena:", status, EditorStyles.boldLabel);

            EditorGUILayout.Space(10);

            // Botones de cambio
            GUI.backgroundColor = new Color(0.4f, 0.85f, 0.5f);
            if (GUILayout.Button("🌲 Cambiar a Placeholders (Máximo Rendimiento)", GUILayout.Height(34)))
            {
                SwitchToPlaceholders(true);
            }

            GUI.backgroundColor = new Color(0.3f, 0.7f, 1f);
            if (GUILayout.Button("🌿 Restaurar Árboles Reales (Máxima Calidad)", GUILayout.Height(30)))
            {
                SwitchToRealTrees(true);
            }

            GUI.backgroundColor = new Color(1f, 0.8f, 0.3f);
            if (GUILayout.Button("👁️ Alternar Visibilidad (Ocultar / Mostrar Árboles)", GUILayout.Height(26)))
            {
                ToggleTreesVisibility();
            }
            GUI.backgroundColor = Color.white;

            EditorGUILayout.Space(15);
            EditorGUILayout.LabelField("Opciones Automáticas", EditorStyles.boldLabel);

            autoSwitchOnPlay = EditorGUILayout.ToggleLeft("Auto-cambiar a Reales al dar PLAY y Placeholders al volver al Editor", autoSwitchOnPlay);

            EditorGUILayout.Space(5);
            sceneViewCullingEnabled = EditorGUILayout.ToggleLeft("Activar Distance Culling en Scene View", sceneViewCullingEnabled);

            if (sceneViewCullingEnabled)
            {
                EditorGUI.indentLevel++;
                sceneViewCullDist = EditorGUILayout.Slider("Distancia Culling SceneView (m)", sceneViewCullDist, 100f, 600f);
                EditorGUI.indentLevel--;
            }
        }
        #endregion
    }
}
