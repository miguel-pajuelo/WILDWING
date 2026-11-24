using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Wildwing.Rings;

namespace Wildwing.Editor
{
    /// <summary>
    /// Genera el "Circuito Tutorial" de la isla: una vuelta completa (~5,4 km, 21 aros) que enseña,
    /// por fases, a volar recto, aletear para subir, planear, caer en picado y girar.
    ///
    /// Trazado (sentido horario visto desde arriba, empezando junto al nido):
    ///   0-1   Salida y vuelo recto hacia el NO.
    ///   2     Subida aleteando sobre la cuenca oeste (355 -> 425 m).
    ///   3     Picado girando a la derecha hacia el lago del NO (-> 345 m).
    ///   4-5   Subida fuerte aleteando para pasar por encima de la cordillera norte (-> 495 m).
    ///   6     Gran picado por la ladera este (-> 390 m).
    ///   7-9   Giro largo a la derecha por la costa este, subiendo (-> 430 m).
    ///   10-11 Planeo y picado hacia el valle del sur (-> 320 m).
    ///   12-15 Vuelo RASANTE (30-50 m sobre el suelo) por el suroeste y el valle llano del oeste:
    ///         al ir pegados al suelo, desde la salida quedan bajo el horizonte y no confunden.
    ///   16-20 Giro a la derecha hacia el macizo central y subida aleteando a tope (29-36°)
    ///         hasta la cumbre norte (573 m), donde está la meta (615 m).
    ///
    /// Restricciones con las que se ha validado contra el heightmap real (2000 x 700 x 2000 m):
    ///   • ~300 m entre aros (150-180 m en la subida final, que se vuela más despacio).
    ///   • Al cruzar un aro, el siguiente queda dentro del campo de visión: giro ≤ ~38°;
    ///     pendientes entre -20° y +16°, salvo la subida final a la cumbre (hasta 36°).
    ///   • Línea recta entre aros con ≥ 22 m de holgura sobre el terreno (el siguiente aro no queda tapado).
    ///   • Todo el recorrido dentro del límite del mundo, fuera de la zona de viento en contra.
    /// </summary>
    public static class TutorialCircuitBuilder
    {
        private const string ScenePath = "Assets/Scenes/Wildwing.unity";
        private const string InnerFieldMaterialPath = "Assets/Art/Rings/Materials/M_Ring_InnerField.mat";
        private const float MinClearanceAboveTerrain = 25f;
        private const string TutorialCourseName = "Circuito Tutorial";
        private const string LegacyCourseName = "Ruta 1"; // ruta de prueba original de 4 aros

        /// <summary>Súbelo cada vez que cambie el Layout: el Editor regenera solo las rutas tutoriales antiguas.</summary>
        public const int LayoutVersion = 3;

        private const string HintRecto = "Vuela recto sin pulsar nada: el pájaro aletea solo a velocidad de crucero.";
        private const string HintAletea = "Está más alto: ALETEA (Espacio) varias veces seguidas para subir.";
        private const string HintAleteaFuerte = "¡Cordillera delante! Aletea seguido (Espacio) para ganar mucha altura.";
        private const string HintPlanea = "PLANEA (W): alas quietas, bajas muy poco y ganas velocidad.";
        private const string HintPicado = "Está más bajo: CAE EN PICADO (Shift) y suelta antes del aro para enderezar.";
        private const string HintPicadoGrande = "¡Gran picado! Mantén Shift para bajar la ladera y suelta al acercarte.";
        private const string HintCima = "Cima de la cordillera: aletea un poco más y pasa por encima.";
        private const string HintGiraDer = "GIRA A LA DERECHA (D) sin perder altura.";
        private const string HintGiraDerPicado = "Gira a la derecha (D) mientras bajas en picado (Shift).";
        private const string HintGiraDerSube = "Gira a la derecha (D) y aletea (Espacio) para subir un poco.";
        private const string HintRasanteBaja = "Vuelo RASANTE: baja (Shift un momento) y vuela pegado al suelo.";
        private const string HintRasante = "Mantente pegado al suelo: planea (W) sin subir y gira a la derecha (D).";
        private const string HintRasanteLago = "¡Rasante por el valle! Baja un poco más, sin tocar el suelo.";
        private const string HintGiraMontana = "GIRA A LA DERECHA (D) hacia la montaña y empieza a aletear.";
        private const string HintAleteaTope = "¡Sube la montaña! ALETEA A TOPE: pulsa Espacio sin parar.";
        private const string HintAleteaTopeSigue = "¡No pares de aletear (Espacio) hasta la cumbre!";
        private const string HintCumbre = "¡La cumbre! Último aro: crúzalo para completar el circuito.";

        private struct Waypoint
        {
            public string name;
            public Vector3 position; // coordenadas de mundo (x, altitud absoluta, z)
            public string hint;

            public Waypoint(string name, float x, float y, float z, string hint)
            {
                this.name = name;
                position = new Vector3(x, y, z);
                this.hint = hint;
            }
        }

        private static readonly Waypoint[] Layout =
        {
            new Waypoint("Ring_00_Salida",        955f, 340f,  745f, "Aro de salida: crúzalo volando recto para empezar el tutorial."),
            new Waypoint("Ring_01_Recto",         732f, 355f,  980f, HintRecto),
            new Waypoint("Ring_02_Aletea",        629f, 425f, 1262f, HintAletea),
            new Waypoint("Ring_03_PicadoGiro",    707f, 345f, 1552f, HintGiraDerPicado),
            new Waypoint("Ring_04_Aletea",        937f, 430f, 1745f, HintAleteaFuerte),
            new Waypoint("Ring_05_Cima",         1236f, 495f, 1771f, HintCima),
            new Waypoint("Ring_06_Picado",       1526f, 390f, 1693f, HintPicadoGrande),
            new Waypoint("Ring_07_GiraDer",      1752f, 360f, 1467f, HintGiraDer),
            new Waypoint("Ring_08_AleteaGiro",   1830f, 400f, 1177f, HintGiraDerSube),
            new Waypoint("Ring_09_Aletea",       1752f, 430f,  887f, HintAletea),
            new Waypoint("Ring_10_Planea",       1559f, 400f,  657f, HintPlanea),
            new Waypoint("Ring_11_Picado",       1313f, 320f,  485f, HintPicado),
            new Waypoint("Ring_12_Rasante",      1030f, 283f,  420f, HintRasanteBaja),
            new Waypoint("Ring_13_Rasante",       760f, 293f,  500f, HintRasante),
            new Waypoint("Ring_14_Rasante",       590f, 239f,  735f, HintRasante),
            new Waypoint("Ring_15_RasanteLago",   565f, 176f,  990f, HintRasanteLago),
            new Waypoint("Ring_16_GiraMontana",   641f, 220f, 1153f, HintGiraMontana),
            new Waypoint("Ring_17_AleteaTope",    788f, 320f, 1256f, HintAleteaTope),
            new Waypoint("Ring_18_AleteaTope",    967f, 450f, 1272f, HintAleteaTopeSigue),
            new Waypoint("Ring_19_AleteaTope",   1110f, 540f, 1255f, HintAleteaTopeSigue),
            new Waypoint("Ring_20_Cumbre",       1255f, 615f, 1250f, HintCumbre),
        };

        /// <summary>
        /// Al cargar el Editor (o recompilar), actualiza automáticamente las rutas de la escena abierta que sean
        /// la ruta de prueba antigua ("Ruta 1") o un circuito tutorial de una versión anterior del trazado.
        /// No guarda la escena: queda marcada como modificada y se puede deshacer con Ctrl+Z.
        /// </summary>
        [InitializeOnLoadMethod]
        private static void RegisterAutoUpgrade()
        {
            EditorApplication.delayCall += AutoUpgradeOpenScenes;
            EditorSceneManager.sceneOpened += (scene, mode) => EditorApplication.delayCall += AutoUpgradeOpenScenes;
        }

        private static void AutoUpgradeOpenScenes()
        {
            if (Application.isBatchMode || EditorApplication.isPlayingOrWillChangePlaymode) return;

            foreach (var course in Object.FindObjectsByType<FlightRingCourse>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (course == null || EditorUtility.IsPersistent(course)) continue;

                bool legacy = course.courseName == LegacyCourseName && course.tutorialLayoutVersion == 0;
                bool outdated = course.courseName == TutorialCourseName && course.tutorialLayoutVersion < LayoutVersion;
                if (!legacy && !outdated) continue;

                Build(course);
                Debug.Log($"[TutorialCircuitBuilder] '{course.name}' actualizada al circuito tutorial v{LayoutVersion} " +
                          $"({Layout.Length} aros, rasante + subida final a la cumbre). Guarda la escena (Ctrl+S) para conservarla.", course);
            }
        }

        [MenuItem("Wildwing/Rings/Generar Circuito Tutorial (Isla)")]
        private static void BuildFromMenu()
        {
            FlightRingCourse course = Object.FindAnyObjectByType<FlightRingCourse>();
            if (course == null)
            {
                GameObject go = new GameObject("[COURSE] Circuito_Tutorial");
                Undo.RegisterCreatedObjectUndo(go, "Create Tutorial Course");
                course = go.AddComponent<FlightRingCourse>();
            }

            if (!EditorUtility.DisplayDialog("Circuito Tutorial",
                    $"Se borrarán los aros de '{course.name}' y se creará el circuito tutorial de {Layout.Length} aros. ¿Continuar?",
                    "Generar", "Cancelar"))
            {
                return;
            }

            Build(course);
            Selection.activeGameObject = course.gameObject;
        }

        /// <summary>
        /// Punto de entrada para modo batch:
        /// Unity.exe -batchmode -projectPath ... -executeMethod Wildwing.Editor.TutorialCircuitBuilder.BuildFromCommandLine -quit
        /// </summary>
        public static void BuildFromCommandLine()
        {
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            FlightRingCourse course = Object.FindAnyObjectByType<FlightRingCourse>();
            if (course == null)
            {
                course = new GameObject("[COURSE] Circuito_Tutorial").AddComponent<FlightRingCourse>();
            }

            Build(course);
            EditorSceneManager.MarkSceneDirty(scene);
            bool saved = EditorSceneManager.SaveScene(scene);
            Debug.Log($"[TutorialCircuitBuilder] Circuito generado con {course.rings.Count} aros. Escena guardada: {saved}");
        }

        /// <summary>Borra los aros actuales del circuito y crea los del trazado tutorial.</summary>
        public static void Build(FlightRingCourse course)
        {
            if (course == null) return;

            Undo.RegisterFullObjectHierarchyUndo(course.gameObject, "Build Tutorial Circuit");

            // 1. Eliminar solo los hijos que son aros (se conservan otros hijos, p. ej. decoración)
            var oldRings = course.GetComponentsInChildren<FlightRing>(true);
            foreach (var r in oldRings)
            {
                if (r != null) Undo.DestroyObjectImmediate(r.gameObject);
            }

            // 1b. Eliminar aros sueltos de la misma escena que no pertenecen a ninguna ruta
            //     (p. ej. copias de "Ring_Start_Green" en la raíz): no funcionan y solo estorban.
            foreach (var r in Object.FindObjectsByType<FlightRing>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (r == null || r.gameObject.scene != course.gameObject.scene) continue;
                if (r.GetComponentInParent<FlightRingCourse>(true) != null) continue;
                Debug.Log($"[TutorialCircuitBuilder] Eliminado aro suelto sin ruta: '{r.name}' en {r.transform.position}");
                Undo.DestroyObjectImmediate(r.gameObject);
            }

            // 2. Configurar el circuito
            course.courseName = TutorialCourseName;
            course.tutorialLayoutVersion = LayoutVersion;
            course.totalTime = 0f;           // sin límite: funciona como cronómetro
            course.failOnTimeOut = false;
            course.showUpcomingRings = true;
            course.upcomingRingsVisible = 6; // solo los 6 aros siguientes en gris: los del final no se ven al empezar
            course.startRunwayDistance = 150f; // el pájaro empieza 150 m por detrás del aro verde
            course.showNextRingInfo = true;
            course.transform.SetPositionAndRotation(Layout[0].position, Quaternion.identity);
            course.transform.localScale = Vector3.one;

            Material innerMat = AssetDatabase.LoadAssetAtPath<Material>(InnerFieldMaterialPath);
            Terrain terrain = Terrain.activeTerrain;

            // 3. Crear los aros en orden (el orden de hermanos define la secuencia)
            var created = new List<FlightRing>(Layout.Length);
            for (int i = 0; i < Layout.Length; i++)
            {
                Waypoint wp = Layout[i];
                Vector3 pos = wp.position;

                // Red de seguridad: nunca por debajo del terreno + holgura (por si cambia el heightmap)
                if (terrain != null)
                {
                    float ground = terrain.SampleHeight(pos) + terrain.transform.position.y;
                    pos.y = Mathf.Max(pos.y, ground + MinClearanceAboveTerrain);
                }

                GameObject ringGo = new GameObject(wp.name);
                Undo.RegisterCreatedObjectUndo(ringGo, "Create Tutorial Ring");
                ringGo.transform.SetParent(course.transform, false);
                ringGo.transform.position = pos;

                FlightRing ring = ringGo.AddComponent<FlightRing>();
                ring.hint = wp.hint;
                if (innerMat != null) ring.materialInnerField = innerMat;
                ring.SetupComponents();
                created.Add(ring);
            }

            course.RebuildCourseFromChildren();
            AlignRingsToApproach(course.rings);
            course.RebuildCourseFromChildren();

            EditorUtility.SetDirty(course);
            foreach (var r in created) EditorUtility.SetDirty(r);
            if (course.gameObject.scene.IsValid()) EditorSceneManager.MarkSceneDirty(course.gameObject.scene);
        }

        /// <summary>
        /// Orienta cada aro de frente a la dirección por la que llega el pájaro (desde el aro anterior),
        /// para que al cruzar un aro el siguiente se vea de cara y no de canto.
        /// El primer aro mira hacia el segundo.
        /// </summary>
        public static void AlignRingsToApproach(IList<FlightRing> rings)
        {
            if (rings == null || rings.Count < 2) return;

            for (int i = 0; i < rings.Count; i++)
            {
                FlightRing ring = rings[i];
                if (ring == null) continue;

                Vector3 dir;
                if (i > 0 && rings[i - 1] != null)
                    dir = ring.transform.position - rings[i - 1].transform.position;
                else if (i + 1 < rings.Count && rings[i + 1] != null)
                    dir = rings[i + 1].transform.position - ring.transform.position;
                else
                    dir = ring.transform.forward;

                if (dir.sqrMagnitude > 0.001f)
                {
                    Undo.RecordObject(ring.transform, "Align Ring");
                    ring.transform.rotation = Quaternion.LookRotation(dir.normalized, Vector3.up);
                    EditorUtility.SetDirty(ring.transform);
                }
            }
        }
    }
}
