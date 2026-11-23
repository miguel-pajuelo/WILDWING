using UnityEditor;
using UnityEngine;
using Wildwing.Rings;

namespace Wildwing.Editor
{
    [CustomEditor(typeof(FlightRing))]
    [CanEditMultipleObjects]
    public class FlightRingEditor : UnityEditor.Editor
    {
        private FlightRing ring;

        private void OnEnable()
        {
            ring = (FlightRing)target;
        }

        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();

            EditorGUILayout.Space(12);
            EditorGUILayout.LabelField("Acciones Rápidas de Trazado de Aros", EditorStyles.boldLabel);

            // 1. Botón para añadir el siguiente aro
            GUI.backgroundColor = new Color(0.35f, 0.90f, 0.45f);
            if (GUILayout.Button("➕ Añadir Siguiente Aro (+45m adelante)", GUILayout.Height(34)))
            {
                AddNextRingAhead();
            }

            // 2. Botón para mover el aro delante del pájaro
            GUI.backgroundColor = new Color(0.35f, 0.70f, 1.0f);
            if (GUILayout.Button("🎯 Mover este Aro Delante del Pájaro", GUILayout.Height(28)))
            {
                MoveInFrontOfBird();
            }

            // 3. Si no tiene padre Course, ofrecer convertir en Ruta
            if (ring.Course == null)
            {
                GUI.backgroundColor = new Color(1.0f, 0.65f, 0.15f);
                if (GUILayout.Button("🏁 Convertir en Circuito Completo (4 Aros)", GUILayout.Height(30)))
                {
                    WrapIntoNewCourse();
                }
            }
            else
            {
                GUI.backgroundColor = Color.white;
                if (GUILayout.Button("🔍 Seleccionar Circuito Padre (Ruta)", GUILayout.Height(24)))
                {
                    Selection.activeGameObject = ring.Course.gameObject;
                }
            }
            GUI.backgroundColor = Color.white;
        }

        private void AddNextRingAhead()
        {
            Vector3 currentPos = ring.transform.position;
            Vector3 fwd = ring.transform.forward;
            if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward;

            Vector3 nextPos = currentPos + fwd * 45.0f;

            Transform parent = (ring.Course != null) ? ring.Course.transform : ring.transform.parent;
            if (parent == null)
            {
                // Si está suelto, crear el objeto Course contenedor
                WrapIntoNewCourse();
                parent = ring.Course.transform;
            }

            int nextNum = parent.childCount + 1;
            GameObject nextGo = new GameObject($"Ring_{nextNum}");
            nextGo.transform.SetParent(parent, false);
            nextGo.transform.position = nextPos;
            nextGo.transform.rotation = ring.transform.rotation;

            var nextRing = nextGo.AddComponent<FlightRing>();
            nextRing.SetupComponents();

            Undo.RegisterCreatedObjectUndo(nextGo, "Add Next Ring");

            if (ring.Course != null)
            {
                ring.Course.RebuildCourseFromChildren();
            }

            Selection.activeGameObject = nextGo;
        }

        private void MoveInFrontOfBird()
        {
            BirdController bird = Object.FindAnyObjectByType<BirdController>();
            if (bird == null)
            {
                EditorUtility.DisplayDialog("Aviso", "No se encontró ningún Player / BirdController en la escena.", "OK");
                return;
            }

            Vector3 birdPos = bird.transform.position;
            Vector3 birdFwd = bird.transform.forward;
            birdFwd.y = 0;
            birdFwd.Normalize();
            if (birdFwd.sqrMagnitude < 0.01f) birdFwd = Vector3.forward;

            Undo.RecordObject(ring.transform, "Move Ring To Bird");
            ring.transform.position = birdPos + birdFwd * 35.0f + Vector3.up * 4.0f;
            ring.transform.rotation = Quaternion.LookRotation(birdFwd, Vector3.up);

            if (SceneView.lastActiveSceneView != null)
            {
                SceneView.lastActiveSceneView.FrameSelected();
            }
        }

        private void WrapIntoNewCourse()
        {
            GameObject courseGo = new GameObject("[COURSE] Ruta_De_Vuelo");
            courseGo.transform.position = ring.transform.position;
            var course = courseGo.AddComponent<FlightRingCourse>();
            course.courseName = "Ruta 1";
            course.totalTime = 60.0f;

            Undo.RegisterCreatedObjectUndo(courseGo, "Create Course From Ring");
            Undo.SetTransformParent(ring.transform, courseGo.transform, "Parent Ring To Course");

            ring.transform.SetParent(courseGo.transform, true);

            // Añadir 3 aros adicionales hacia delante
            Vector3 fwd = ring.transform.forward;
            if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward;
            Vector3 right = Vector3.Cross(Vector3.up, fwd).normalized;

            Vector3[] offsets = new Vector3[]
            {
                fwd * 50.0f + Vector3.up * 4.0f,
                fwd * 110.0f + right * 15.0f + Vector3.up * 8.0f,
                fwd * 175.0f + right * 30.0f + Vector3.up * 5.0f
            };

            for (int i = 0; i < offsets.Length; i++)
            {
                GameObject nextGo = new GameObject($"Ring_{i + 2}");
                nextGo.transform.SetParent(courseGo.transform, false);
                nextGo.transform.position = ring.transform.position + offsets[i];
                var nextRing = nextGo.AddComponent<FlightRing>();
                nextRing.SetupComponents();
            }

            course.RebuildCourseFromChildren();

            // Alinear rotaciones
            for (int i = 0; i < course.rings.Count; i++)
            {
                Vector3 dir = (i < course.rings.Count - 1) ? 
                              (course.rings[i + 1].transform.position - course.rings[i].transform.position).normalized :
                              (course.rings[i].transform.position - course.rings[i - 1].transform.position).normalized;
                course.rings[i].transform.rotation = Quaternion.LookRotation(dir, Vector3.up);
            }

            Selection.activeGameObject = courseGo;
            if (SceneView.lastActiveSceneView != null)
            {
                SceneView.lastActiveSceneView.FrameSelected();
            }
        }
    }
}
