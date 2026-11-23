using System.IO;
using UnityEditor;
using UnityEngine;
using Wildwing.Rings;

namespace Wildwing.Editor
{
    /// <summary>
    /// Generador automático de los prefabs y materiales de los aros de vuelo:
    /// - Aro Verde (Inicio de ruta)
    /// - Aro Naranja (Siguiente aro objetivo)
    /// - Aro Gris (Aros futuros)
    /// - Aro Dorado (Aro meta que termina la ruta)
    /// - Circuito Padre de Aros con lógica automática
    /// </summary>
    public static class FlightRingPrefabGenerator
    {
        private const string MatDir = "Assets/Art/Rings/Materials";
        private const string MeshDir = "Assets/Art/Rings/Meshes";
        private const string PrefabDir = "Assets/Prefabs/FlightRings";

        [InitializeOnLoadMethod]
        private static void AutoEnsurePrefabs()
        {
            if (!File.Exists($"{PrefabDir}/Ring_Start_Green.prefab") ||
                !File.Exists($"{PrefabDir}/Ring_Next_Orange.prefab") ||
                !File.Exists($"{PrefabDir}/Ring_Future_Gray.prefab") ||
                !File.Exists($"{PrefabDir}/Ring_Finish_Gold.prefab"))
            {
                GenerateAllRingPrefabsInternal(false);
            }
        }

        [MenuItem("Wildwing/Aros de Vuelo/Crear o Actualizar Prefabs y Materiales", false, 100)]
        public static void GenerateAllRingPrefabs()
        {
            GenerateAllRingPrefabsInternal(true);
        }

        public static void GenerateAllRingPrefabsInternal(bool showDialog)
        {
            EnsureDirectories();

            // 1. Crear y guardar mallas persistentes (Modelo a 10m de radio, tubo 0.6m)
            Mesh torusMesh = CreateOrLoadMesh($"{MeshDir}/FlightRing_Torus.asset", () => FlightRingMeshBuilder.BuildTorusMesh(10.0f, 0.6f), true);
            Mesh innerMesh = CreateOrLoadMesh($"{MeshDir}/FlightRing_InnerDisc.asset", () => FlightRingMeshBuilder.BuildInnerDiscMesh(9.5f), true);

            // 2. Crear y guardar materiales URP Lit con emisión intensa (sin tonos apagados ni rosados)
            Material matGreen = CreateOrUpdateMaterial($"{MatDir}/M_Ring_Green.mat", 
                new Color(0.12f, 1.0f, 0.35f, 1f), new Color(0.25f, 2.5f, 0.5f, 1f));

            Material matOrange = CreateOrUpdateMaterial($"{MatDir}/M_Ring_Orange.mat", 
                new Color(1.0f, 0.52f, 0.05f, 1f), new Color(2.8f, 1.2f, 0.12f, 1f));

            Material matGray = CreateOrUpdateMaterial($"{MatDir}/M_Ring_Gray.mat", 
                new Color(0.70f, 0.88f, 1.0f, 0.85f), new Color(0.40f, 0.75f, 1.3f, 1f));

            Material matGold = CreateOrUpdateMaterial($"{MatDir}/M_Ring_Gold.mat", 
                new Color(1.0f, 0.84f, 0.15f, 1f), new Color(3.0f, 2.4f, 0.4f, 1f));

            Material matInner = CreateOrUpdateTransparentMaterial($"{MatDir}/M_Ring_InnerField.mat", 
                new Color(1f, 1f, 1f, 0.20f));

            // 3. Crear los 4 prefabs solicitados
            CreateRingPrefab($"{PrefabDir}/Ring_Start_Green.prefab", RingRole.Start, torusMesh, innerMesh, matGreen, matInner);
            CreateRingPrefab($"{PrefabDir}/Ring_Next_Orange.prefab", RingRole.Next, torusMesh, innerMesh, matOrange, matInner);
            CreateRingPrefab($"{PrefabDir}/Ring_Future_Gray.prefab", RingRole.Future, torusMesh, innerMesh, matGray, matInner);
            CreateRingPrefab($"{PrefabDir}/Ring_Finish_Gold.prefab", RingRole.Finish, torusMesh, innerMesh, matGold, matInner);

            // 4. Crear el prefab del padre del circuito
            CreateCoursePrefab($"{PrefabDir}/FlightRingCourse.prefab");

            // 5. Actualizar todos los aros existentes en la escena abierta a escala 1.5x y materiales correctos
            UpdateAllSceneRings(torusMesh, innerMesh, matGreen, matOrange, matGray, matGold, matInner);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log("[Wildwing] Prefabs y materiales de aros creados con éxito en Assets/Prefabs/FlightRings/.");
            if (showDialog)
            {
                EditorUtility.DisplayDialog("Aros de Vuelo", 
                    "¡Prefabs y materiales generados con éxito!\n\n" +
                    "• Ring_Start_Green.prefab (Aro Verde - Inicio)\n" +
                    "• Ring_Next_Orange.prefab (Aro Naranja - Siguiente)\n" +
                    "• Ring_Future_Gray.prefab (Aro Gris - Futuros)\n" +
                    "• Ring_Finish_Gold.prefab (Aro Dorado - Meta)\n" +
                    "• FlightRingCourse.prefab (Padre de Ruta con tiempo)\n\n" +
                    "Ubicación: Assets/Prefabs/FlightRings/", "Entendido");
            }
        }

        [MenuItem("Wildwing/Aros de Vuelo/Crear Nueva Ruta de Aros en Escena", false, 101)]
        [MenuItem("Wildwing/Crear Nueva Ruta de Aros (Spline)", false, 35)]
        public static void CreateNewCourseInScene()
        {
            AutoEnsurePrefabs();

            // Limpiar posibles objetos huérfanos previos en el origen
            GameObject orphan = GameObject.Find("Ring_Start_Green");
            if (orphan != null && orphan.transform.parent == null)
            {
                Undo.DestroyObjectImmediate(orphan);
            }

            GameObject oldCourse = GameObject.Find("[COURSE] Ruta_De_Vuelo");
            if (oldCourse != null)
            {
                Undo.DestroyObjectImmediate(oldCourse);
            }

            // 1. Encontrar el punto de partida (preferir la posición del pájaro/jugador)
            BirdController bird = Object.FindAnyObjectByType<BirdController>();
            Vector3 startPos;
            Vector3 flightFwd;

            if (bird != null)
            {
                startPos = bird.transform.position;
                flightFwd = bird.transform.forward;
                flightFwd.y = 0;
                flightFwd.Normalize();
            }
            else if (SceneView.lastActiveSceneView != null && SceneView.lastActiveSceneView.camera != null)
            {
                startPos = SceneView.lastActiveSceneView.camera.transform.position;
                flightFwd = SceneView.lastActiveSceneView.camera.transform.forward;
                flightFwd.y = 0;
                flightFwd.Normalize();
            }
            else
            {
                startPos = new Vector3(1000f, 340f, 700f);
                flightFwd = Vector3.forward;
            }

            if (flightFwd.sqrMagnitude < 0.01f) flightFwd = Vector3.forward;
            Vector3 flightRight = Vector3.Cross(Vector3.up, flightFwd).normalized;

            // 2. Crear objeto padre
            GameObject courseGo = new GameObject("[COURSE] Ruta_De_Vuelo");
            courseGo.transform.position = startPos;
            var course = courseGo.AddComponent<FlightRingCourse>();
            course.courseName = "Ruta 1";
            course.totalTime = 60.0f;

            // 3. Crear automáticamente 4 aros de ejemplo enlazados delante del pájaro
            Vector3[] ringOffsets = new Vector3[]
            {
                flightFwd * 40.0f + Vector3.up * 4.0f,
                flightFwd * 95.0f + Vector3.up * 8.0f,
                flightFwd * 155.0f + flightRight * 18.0f + Vector3.up * 10.0f,
                flightFwd * 220.0f + flightRight * 38.0f + Vector3.up * 6.0f
            };

            for (int i = 0; i < ringOffsets.Length; i++)
            {
                Vector3 ringWorldPos = startPos + ringOffsets[i];
                GameObject ringGo = new GameObject($"Ring_{i + 1}");
                ringGo.transform.position = ringWorldPos;
                ringGo.transform.SetParent(courseGo.transform, true);

                var ring = ringGo.AddComponent<FlightRing>();
                ring.SetupComponents();
            }

            course.RebuildCourseFromChildren();

            // Alinear rotaciones de los aros encarados hacia el siguiente
            for (int i = 0; i < course.rings.Count; i++)
            {
                Vector3 dir = (i < course.rings.Count - 1) ? 
                              (course.rings[i + 1].transform.position - course.rings[i].transform.position).normalized :
                              (course.rings[i].transform.position - course.rings[i - 1].transform.position).normalized;
                course.rings[i].transform.rotation = Quaternion.LookRotation(dir, Vector3.up);
            }

            Selection.activeGameObject = courseGo;
            Undo.RegisterCreatedObjectUndo(courseGo, "Create Flight Ring Course");

            // Enfocar la cámara de SceneView en la ruta creada
            if (SceneView.lastActiveSceneView != null)
            {
                SceneView.lastActiveSceneView.FrameSelected();
            }

            EditorUtility.DisplayDialog("Ruta de Aros Creada",
                "¡Ruta generada con éxito delante de tu posición de vuelo!\n\n" +
                "• Se han colocado 4 aros iniciales formando el circuito en el aire.\n" +
                "• Cada aro incluye su embudo de partículas indicador de dirección en la entrada.\n" +
                "• Antes de empezar la ruta, solo se verá el aro verde de salida.\n" +
                "• Puedes añadir más aros directamente desde el botón '➕ Añadir Aro' en el visor Scene o en el Inspector.", "¡Perfecto!");
        }

        private static void EnsureDirectories()
        {
            if (!Directory.Exists(MatDir)) Directory.CreateDirectory(MatDir);
            if (!Directory.Exists(MeshDir)) Directory.CreateDirectory(MeshDir);
            if (!Directory.Exists(PrefabDir)) Directory.CreateDirectory(PrefabDir);
        }

        private static Mesh CreateOrLoadMesh(string path, System.Func<Mesh> meshGenerator, bool forceRecreate = false)
        {
            Mesh mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (mesh == null || forceRecreate)
            {
                Mesh newMesh = meshGenerator();
                if (mesh == null)
                {
                    AssetDatabase.CreateAsset(newMesh, path);
                    mesh = newMesh;
                }
                else
                {
                    mesh.Clear();
                    EditorUtility.CopySerialized(newMesh, mesh);
                    EditorUtility.SetDirty(mesh);
                }
            }
            return mesh;
        }

        private static Material CreateOrUpdateMaterial(string path, Color baseColor, Color emissionColor)
        {
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Lit");
                if (shader == null) shader = Shader.Find("Standard");
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }

            mat.SetColor("_BaseColor", baseColor);
            mat.SetColor("_Color", baseColor);
            mat.SetColor("_EmissionColor", emissionColor);
            mat.EnableKeyword("_EMISSION");
            mat.SetFloat("_Metallic", 0.75f);
            mat.SetFloat("_Smoothness", 0.85f);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material CreateOrUpdateTransparentMaterial(string path, Color color)
        {
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
                if (shader == null) shader = Shader.Find("Sprites/Default");
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }

            UrpMaterialUtil.MakeTransparent(mat);
            UrpMaterialUtil.SetColor(mat, color);
            mat.SetFloat("_Cull", 0f); // Two-sided
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static void CreateRingPrefab(string path, RingRole role, Mesh torusMesh, Mesh innerMesh, Material ringMat, Material innerMat)
        {
            string name = Path.GetFileNameWithoutExtension(path);
            GameObject root = new GameObject(name);

            var ring = root.AddComponent<FlightRing>();
            ring.ringRadius = 10.0f;
            ring.tubeRadius = 0.6f;
            ring.detectionRadius = 12.0f;

            // Torus
            var filter = root.AddComponent<MeshFilter>();
            filter.sharedMesh = torusMesh;

            var renderer = root.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = ringMat;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            // Collider trigger (rango 12m con holgura / leeway)
            var col = root.AddComponent<BoxCollider>();
            col.isTrigger = true;
            col.size = new Vector3(24.0f, 24.0f, 6.0f);

            // Inner field
            GameObject inner = new GameObject("InnerEnergyField");
            inner.transform.SetParent(root.transform, false);

            var innerFilter = inner.AddComponent<MeshFilter>();
            innerFilter.sharedMesh = innerMesh;

            var innerRenderer = inner.AddComponent<MeshRenderer>();
            innerRenderer.sharedMaterial = innerMat;
            innerRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            ring.materialStartGreen = AssetDatabase.LoadAssetAtPath<Material>($"{MatDir}/M_Ring_Green.mat");
            ring.materialNextOrange = AssetDatabase.LoadAssetAtPath<Material>($"{MatDir}/M_Ring_Orange.mat");
            ring.materialFutureGray = AssetDatabase.LoadAssetAtPath<Material>($"{MatDir}/M_Ring_Gray.mat");
            ring.materialFinishGold = AssetDatabase.LoadAssetAtPath<Material>($"{MatDir}/M_Ring_Gold.mat");
            ring.materialInnerField = innerMat;

            ring.SetupComponents();
            ring.SetRole(role);

            PrefabUtility.SaveAsPrefabAsset(root, path);
            Object.DestroyImmediate(root);
        }

        private static void CreateCoursePrefab(string path)
        {
            GameObject courseRoot = new GameObject("FlightRingCourse");
            var course = courseRoot.AddComponent<FlightRingCourse>();
            course.courseName = "Ruta de Vuelo";
            course.totalTime = 60.0f;

            PrefabUtility.SaveAsPrefabAsset(courseRoot, path);
            Object.DestroyImmediate(courseRoot);
        }

        public static void UpdateAllSceneRings(Mesh torusMesh, Mesh innerMesh, Material matGreen, Material matOrange, Material matGray, Material matGold, Material matInner)
        {
            var sceneRings = Object.FindObjectsByType<FlightRing>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            foreach (var r in sceneRings)
            {
                Undo.RecordObject(r, "Update Ring Scale & Materials");
                r.ringRadius = 10.0f;
                r.tubeRadius = 0.6f;
                r.detectionRadius = 12.0f;

                r.materialStartGreen = matGreen;
                r.materialNextOrange = matOrange;
                r.materialFutureGray = matGray;
                r.materialFinishGold = matGold;
                r.materialInnerField = matInner;

                var mf = r.GetComponent<MeshFilter>();
                if (mf != null) mf.sharedMesh = torusMesh;

                var col = r.GetComponent<BoxCollider>();
                if (col != null) col.size = new Vector3(24.0f, 24.0f, 6.0f);

                Transform inner = r.transform.Find("InnerEnergyField");
                if (inner != null)
                {
                    var innerMf = inner.GetComponent<MeshFilter>();
                    if (innerMf != null) innerMf.sharedMesh = innerMesh;
                }

                r.SetupComponents();
                r.UpdateVisuals();
                EditorUtility.SetDirty(r);
            }

            var courses = Object.FindObjectsByType<FlightRingCourse>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            foreach (var c in courses)
            {
                c.RebuildCourseFromChildren();
                EditorUtility.SetDirty(c);
            }

            Debug.Log($"[Wildwing] {sceneRings.Length} aros en escena actualizados a modelo de 10m y rango de detección con leeway de 12m.");
        }
    }
}
