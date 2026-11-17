using UnityEditor;
using UnityEngine;
using Wildwing.Environment;

namespace Wildwing.Editor
{
    [CustomEditor(typeof(RiverMeshCurve))]
    public class RiverMeshCurveEditor : UnityEditor.Editor
    {
        private RiverMeshCurve river;

        private void OnEnable()
        {
            river = (RiverMeshCurve)target;
            if (river.riverMaterial == null)
            {
                river.riverMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/Scripts/Environment/Water/M_StylizedWater.mat");
            }
        }

        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();

            EditorGUILayout.Space(10);
            EditorGUILayout.HelpBox(
                "Trazado del río en montaña:\n" +
                "• Mantén presionado SHIFT y haz CLIC en el Scene View sobre el terreno para colocar un nuevo punto de río.\n" +
                "• Puedes arrastrar los puntos con los manejadores 3D directamente en el visor.", MessageType.Info);

            EditorGUILayout.Space(5);

            if (GUILayout.Button("Regenerar Malla del Río", GUILayout.Height(30)))
            {
                river.GenerateMesh();
                EditorUtility.SetDirty(river);
            }

            if (GUILayout.Button("Limpiar Todos los Puntos", GUILayout.Height(24)))
            {
                if (EditorUtility.DisplayDialog("Limpiar Río", "¿Seguro que quieres borrar todos los puntos del río?", "Sí", "No"))
                {
                    Undo.RecordObject(river, "Clear River Points");
                    river.waypoints.Clear();
                    river.GenerateMesh();
                    EditorUtility.SetDirty(river);
                }
            }
        }

        private void OnSceneGUI()
        {
            if (river == null || river.waypoints == null) return;

            Event e = Event.current;

            // Shift + Clic para colocar un nuevo punto en el terreno
            if (e.type == EventType.MouseDown && e.button == 0 && e.shift)
            {
                Ray ray = HandleUtility.GUIPointToWorldRay(e.mousePosition);
                if (Physics.Raycast(ray, out RaycastHit hit))
                {
                    Undo.RecordObject(river, "Add River Waypoint");
                    river.waypoints.Add(hit.point);
                    river.GenerateMesh();
                    EditorUtility.SetDirty(river);
                    e.Use();
                }
            }

            // Manejadores de posición para cada punto existente
            for (int i = 0; i < river.waypoints.Count; i++)
            {
                Vector3 pt = river.waypoints[i];
                EditorGUI.BeginChangeCheck();
                Vector3 newPt = Handles.PositionHandle(pt, Quaternion.identity);
                Handles.Label(pt + Vector3.up * 2f, $"Río #{i + 1}");

                if (EditorGUI.EndChangeCheck())
                {
                    Undo.RecordObject(river, "Move River Waypoint");
                    river.waypoints[i] = newPt;
                    river.GenerateMesh();
                    EditorUtility.SetDirty(river);
                }
            }
        }
    }
}
