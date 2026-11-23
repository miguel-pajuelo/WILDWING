using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Wildwing.Rings;

namespace Wildwing.Editor
{
    [CustomEditor(typeof(FlightRingCourse))]
    public class FlightRingCourseEditor : UnityEditor.Editor
    {
        private FlightRingCourse course;
        private float heightAboveGround = 25.0f;
        private bool alignRotationsAuto = true;

        private void OnEnable()
        {
            course = (FlightRingCourse)target;
            if (course != null)
            {
                course.RebuildCourseFromChildren();
            }
        }

        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();

            EditorGUILayout.Space(12);
            EditorGUILayout.LabelField("Herramientas de Trazado de Ruta (Spline)", EditorStyles.boldLabel);

            heightAboveGround = EditorGUILayout.Slider("Altura en el Aire (m)", heightAboveGround, 5f, 150f);
            alignRotationsAuto = EditorGUILayout.Toggle("Auto-Alinear Rotación", alignRotationsAuto);

            EditorGUILayout.HelpBox(
                "CÓMO COLOCAR AROS EN EL MAPA:\n" +
                "• En la ventana Scene, mantén presionado SHIFT y haz CLIC sobre el terreno para colocar un nuevo aro en el aire.\n" +
                "• Los aros se configurarán automáticamente: Verde (Inicio) -> Naranja (Siguiente) -> Gris (Futuros) -> Dorado (Meta).\n" +
                "• Puedes arrastrar los aros libremente con los manejadores 3D.", MessageType.Info);

            EditorGUILayout.Space(8);

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("🎯 Auto-Alinear Rotaciones", GUILayout.Height(28)))
            {
                AutoAlignRingRotations();
            }
            if (GUILayout.Button("🔄 Invertir Dirección", GUILayout.Height(28)))
            {
                ReverseCourse();
            }
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.Space(4);

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("➕ Añadir Aro al Final (+50m)", GUILayout.Height(28)))
            {
                AddRingAtEnd();
            }
            if (GUILayout.Button("🎯 Reubicar Delante del Pájaro", GUILayout.Height(28)))
            {
                RelocateCourseInFrontOfBird();
            }
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.Space(4);

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("🧹 Limpiar Todos los Aros", GUILayout.Height(24)))
            {
                if (EditorUtility.DisplayDialog("Limpiar Aros", "¿Seguro que quieres borrar todos los aros de esta ruta?", "Sí", "No"))
                {
                    ClearAllRings();
                }
            }
            if (GUILayout.Button("⚡ Sincronizar Lógica", GUILayout.Height(24)))
            {
                course.RebuildCourseFromChildren();
                EditorUtility.SetDirty(course);
            }
            EditorGUILayout.EndHorizontal();
        }

        private void RelocateCourseInFrontOfBird()
        {
            BirdController bird = Object.FindAnyObjectByType<BirdController>();
            if (bird == null)
            {
                EditorUtility.DisplayDialog("Aviso", "No se encontró ningún BirdController / Player en la escena.", "OK");
                return;
            }

            Vector3 startPos = bird.transform.position;
            Vector3 fwd = bird.transform.forward;
            fwd.y = 0;
            fwd.Normalize();
            if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward;
            Vector3 right = Vector3.Cross(Vector3.up, fwd).normalized;

            Undo.RecordObject(course.transform, "Relocate Course");
            course.transform.position = startPos;

            ClearAllRings();

            Vector3[] ringOffsets = new Vector3[]
            {
                fwd * 40.0f + Vector3.up * 4.0f,
                fwd * 95.0f + Vector3.up * 8.0f,
                fwd * 155.0f + right * 18.0f + Vector3.up * 10.0f,
                fwd * 220.0f + right * 38.0f + Vector3.up * 6.0f
            };

            for (int i = 0; i < ringOffsets.Length; i++)
            {
                CreateRingAtPosition(startPos + ringOffsets[i]);
            }

            AutoAlignRingRotations();
            if (SceneView.lastActiveSceneView != null)
            {
                SceneView.lastActiveSceneView.FrameSelected();
            }
        }

        private void OnSceneGUI()
        {
            if (course == null) return;

            Event e = Event.current;

            // Ventana flotante de herramientas directas en Scene View
            Handles.BeginGUI();
            GUILayout.BeginArea(new Rect(12, 12, 220, 135), "Ruta de Aros (Wildwing)", GUI.skin.window);
            if (GUILayout.Button("➕ Añadir Aro (+45m)", GUILayout.Height(26)))
            {
                AddRingAtEnd();
            }
            if (GUILayout.Button("🎯 Reubicar en Pájaro", GUILayout.Height(24)))
            {
                RelocateCourseInFrontOfBird();
            }
            if (GUILayout.Button("🎯 Auto-Alinear Rotaciones", GUILayout.Height(24)))
            {
                AutoAlignRingRotations();
            }
            GUILayout.Label("• Shift + Clic en visor: poner aro", EditorStyles.miniLabel);
            GUILayout.EndArea();
            Handles.EndGUI();

            // Bloquear deselección accidental de Unity en Scene View cuando se mantiene presionado SHIFT
            int controlID = GUIUtility.GetControlID(FocusType.Passive);
            if (e.shift)
            {
                HandleUtility.AddDefaultControl(controlID);
            }

            // Shift + Clic para colocar un nuevo aro sobre el terreno o en el aire
            if (e.type == EventType.MouseDown && e.button == 0 && e.shift)
            {
                Ray ray = HandleUtility.GUIPointToWorldRay(e.mousePosition);
                Vector3 spawnPos = Vector3.zero;
                bool hitFound = false;

                // 1. Raycast contra física
                if (Physics.Raycast(ray, out RaycastHit hit, 10000f, ~0, QueryTriggerInteraction.Ignore))
                {
                    spawnPos = hit.point + Vector3.up * heightAboveGround;
                    hitFound = true;
                }
                // 2. Raycast contra Terreno activo
                else if (Terrain.activeTerrain != null)
                {
                    var tCol = Terrain.activeTerrain.GetComponent<Collider>();
                    if (tCol != null && tCol.Raycast(ray, out hit, 10000f))
                    {
                        spawnPos = hit.point + Vector3.up * heightAboveGround;
                        hitFound = true;
                    }
                }

                // 3. Fallback: plano horizontal en la cota actual
                if (!hitFound)
                {
                    float targetY = (course.rings.Count > 0 && course.rings[course.rings.Count - 1] != null) ?
                                    course.rings[course.rings.Count - 1].transform.position.y : 340f;
                    Plane plane = new Plane(Vector3.up, new Vector3(0, targetY, 0));
                    if (plane.Raycast(ray, out float enter))
                    {
                        spawnPos = ray.GetPoint(enter);
                        hitFound = true;
                    }
                }

                if (hitFound)
                {
                    CreateRingAtPosition(spawnPos);
                    GUIUtility.hotControl = 0;
                    e.Use();
                }
            }

            // Dibujar números y etiquetas en Scene View
            if (course.rings != null)
            {
                GUIStyle labelStyle = new GUIStyle(EditorStyles.boldLabel)
                {
                    fontSize = 13,
                    alignment = TextAnchor.MiddleCenter
                };

                for (int i = 0; i < course.rings.Count; i++)
                {
                    FlightRing ring = course.rings[i];
                    if (ring == null) continue;

                    Vector3 pos = ring.transform.position;

                    string labelText;
                    Color textColor;

                    if (i == 0)
                    {
                        labelText = $"🟢 1. INICIO (Verde)";
                        textColor = Color.green;
                    }
                    else if (i == 1 && course.rings.Count > 1)
                    {
                        labelText = $"🟠 2. SIGUIENTE (Naranja)";
                        textColor = new Color(1f, 0.6f, 0.1f);
                    }
                    else if (i == course.rings.Count - 1)
                    {
                        labelText = $"🟡 {i + 1}. META (Dorado)";
                        textColor = Color.yellow;
                    }
                    else
                    {
                        labelText = $"⚪ {i + 1} (Gris)";
                        textColor = Color.white;
                    }

                    labelStyle.normal.textColor = textColor;
                    Handles.Label(pos + Vector3.up * (ring.ringRadius + 1.8f), labelText, labelStyle);

                    // Manejador de posición 3D
                    EditorGUI.BeginChangeCheck();
                    Vector3 newPos = Handles.PositionHandle(pos, ring.transform.rotation);
                    if (EditorGUI.EndChangeCheck())
                    {
                        Undo.RecordObject(ring.transform, "Move Flight Ring");
                        ring.transform.position = newPos;
                        EditorUtility.SetDirty(ring);
                    }
                }
            }
        }

        private void CreateRingAtPosition(Vector3 position)
        {
            GameObject ringGo = new GameObject($"Ring_{course.rings.Count + 1}");
            ringGo.transform.position = position;
            ringGo.transform.SetParent(course.transform, true);

            var ring = ringGo.AddComponent<FlightRing>();
            ring.SetupComponents();

            Undo.RegisterCreatedObjectUndo(ringGo, "Place Flight Ring");

            course.RebuildCourseFromChildren();

            if (alignRotationsAuto)
            {
                AutoAlignRingRotations();
            }

            Selection.activeGameObject = ringGo;
            EditorUtility.SetDirty(course);
        }

        private void AddRingAtEnd()
        {
            Vector3 pos;
            Vector3 fwd = Vector3.forward;

            if (course.rings.Count > 0 && course.rings[course.rings.Count - 1] != null)
            {
                Transform last = course.rings[course.rings.Count - 1].transform;
                fwd = last.forward;
                if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward;
                pos = last.position + fwd * 45.0f;
            }
            else
            {
                BirdController bird = Object.FindAnyObjectByType<BirdController>();
                if (bird != null)
                {
                    fwd = bird.transform.forward;
                    fwd.y = 0;
                    fwd.Normalize();
                    if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward;
                    pos = bird.transform.position + fwd * 35.0f + Vector3.up * 4.0f;
                    course.transform.position = bird.transform.position;
                }
                else
                {
                    pos = course.transform.position + Vector3.forward * 45.0f + Vector3.up * heightAboveGround;
                }
            }
            CreateRingAtPosition(pos);
        }

        private void AutoAlignRingRotations()
        {
            if (course.rings == null || course.rings.Count < 2) return;

            Undo.RecordObjects(course.GetComponentsInChildren<Transform>(), "Align Ring Rotations");

            for (int i = 0; i < course.rings.Count; i++)
            {
                FlightRing ring = course.rings[i];
                if (ring == null) continue;

                Vector3 forwardDir;
                if (i < course.rings.Count - 1 && course.rings[i + 1] != null)
                {
                    forwardDir = (course.rings[i + 1].transform.position - ring.transform.position).normalized;
                }
                else if (i > 0 && course.rings[i - 1] != null)
                {
                    forwardDir = (ring.transform.position - course.rings[i - 1].transform.position).normalized;
                }
                else
                {
                    forwardDir = ring.transform.forward;
                }

                if (forwardDir.sqrMagnitude > 0.001f)
                {
                    ring.transform.rotation = Quaternion.LookRotation(forwardDir, Vector3.up);
                }
                EditorUtility.SetDirty(ring);
            }
        }

        private void ReverseCourse()
        {
            if (course.rings == null || course.rings.Count < 2) return;

            Undo.RecordObject(course, "Reverse Course Rings");
            for (int i = 0; i < course.rings.Count; i++)
            {
                course.rings[i].transform.SetSiblingIndex(course.rings.Count - 1 - i);
            }
            course.RebuildCourseFromChildren();
            AutoAlignRingRotations();
            EditorUtility.SetDirty(course);
        }

        private void ClearAllRings()
        {
            Undo.RecordObject(course, "Clear All Rings");
            for (int i = course.transform.childCount - 1; i >= 0; i--)
            {
                Transform child = course.transform.GetChild(i);
                Undo.DestroyObjectImmediate(child.gameObject);
            }
            course.RebuildCourseFromChildren();
            EditorUtility.SetDirty(course);
        }
    }
}
