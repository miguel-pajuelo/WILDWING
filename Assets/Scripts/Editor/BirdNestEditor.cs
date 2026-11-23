using UnityEditor;
using UnityEngine;
using Wildwing.Environment;

namespace Wildwing.Editor
{
    [CustomEditor(typeof(BirdNest))]
    public class BirdNestEditor : UnityEditor.Editor
    {
        private BirdNest nest;

        private void OnEnable()
        {
            nest = (BirdNest)target;
            if (nest != null)
            {
                nest.InitializeNest();
            }
        }

        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();

            EditorGUILayout.Space(12);
            EditorGUILayout.LabelField("Control de Progresión de Huevos", EditorStyles.boldLabel);

            int current = nest.UnlockedEggsCount;
            int max = nest.MaxEggs;

            // Barra de estado
            EditorGUILayout.HelpBox(
                $"ESTADO DEL NIDO: {current} de {max} huevos conseguidos.\n" +
                $"• Cada ruta de vuelo completada añadirá 1 huevo al nido de forma progresiva.\n" +
                $"• Puedes probar la aparición o reiniciar el progreso con los botones inferiores.",
                current == max ? MessageType.Info : MessageType.None);

            EditorGUILayout.Space(6);

            EditorGUILayout.BeginHorizontal();

            GUI.backgroundColor = new Color(0.35f, 0.90f, 0.45f);
            if (GUILayout.Button("➕ Añadir 1 Huevo (+1)", GUILayout.Height(30)))
            {
                Undo.RecordObject(nest, "Unlock Next Egg");
                nest.UnlockNextEgg();
                EditorUtility.SetDirty(nest);
            }

            GUI.backgroundColor = new Color(1.0f, 0.85f, 0.35f);
            if (GUILayout.Button("⭐ Desbloquear Todos (4/4)", GUILayout.Height(30)))
            {
                Undo.RecordObject(nest, "Unlock All Eggs");
                nest.UnlockAllEggs();
                EditorUtility.SetDirty(nest);
            }

            EditorGUILayout.EndHorizontal();

            EditorGUILayout.Space(4);

            GUI.backgroundColor = new Color(1.0f, 0.45f, 0.45f);
            if (GUILayout.Button("🧹 Reiniciar Progreso del Nido (0/4 Huevos)", GUILayout.Height(26)))
            {
                if (EditorUtility.DisplayDialog("Reiniciar Nido", "¿Deseas vaciar el nido y volver a 0 huevos?", "Sí, reiniciar", "Cancelar"))
                {
                    Undo.RecordObject(nest, "Reset Eggs");
                    nest.ResetAllEggs();
                    EditorUtility.SetDirty(nest);
                }
            }

            GUI.backgroundColor = Color.white;

            EditorGUILayout.Space(8);
            if (GUILayout.Button("🔍 Enfocar Nido en Escena", GUILayout.Height(24)))
            {
                Selection.activeGameObject = nest.gameObject;
                if (SceneView.lastActiveSceneView != null)
                {
                    SceneView.lastActiveSceneView.FrameSelected();
                }
            }
        }

        [MenuItem("Wildwing/Nido/Reiniciar Progreso de Huevos (0 de 4)", false, 51)]
        public static void ResetProgressMenu()
        {
            PlayerPrefs.DeleteKey(BirdNest.PrefsKeyEggs);
            PlayerPrefs.Save();

            var nest = Object.FindAnyObjectByType<BirdNest>();
            if (nest != null)
            {
                nest.ResetAllEggs();
                EditorUtility.SetDirty(nest);
            }

            Debug.Log("[Wildwing] Progreso de huevos en el nido reiniciado a 0/4.");
            EditorUtility.DisplayDialog("Nido Reiniciado", "El progreso del nido se ha reiniciado a 0 de 4 huevos.", "OK");
        }

        [MenuItem("Wildwing/Nido/Desbloquear Todos los Huevos (4 de 4)", false, 52)]
        public static void UnlockAllMenu()
        {
            var nest = Object.FindAnyObjectByType<BirdNest>();
            if (nest != null)
            {
                nest.UnlockAllEggs();
                EditorUtility.SetDirty(nest);
            }
            else
            {
                PlayerPrefs.SetInt(BirdNest.PrefsKeyEggs, 4);
                PlayerPrefs.Save();
            }

            Debug.Log("[Wildwing] Todos los huevos desbloqueados en el nido (4/4).");
            EditorUtility.DisplayDialog("Huevos Desbloqueados", "Se han colocado los 4 huevos en el nido.", "OK");
        }
    }
}
