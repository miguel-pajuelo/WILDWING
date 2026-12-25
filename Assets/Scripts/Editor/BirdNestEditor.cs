using UnityEditor;
using UnityEngine;
using Wildwing.Environment;

namespace Wildwing.Editor
{
    /// <summary>Botones para ver cómo queda el nido con más o menos huevos.</summary>
    [CustomEditor(typeof(BirdNest))]
    public class BirdNestEditor : UnityEditor.Editor
    {
        private BirdNest nest;

        private void OnEnable()
        {
            nest = (BirdNest)target;
            if (nest != null) nest.InitializeNest();
        }

        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();

            EditorGUILayout.Space(12);
            EditorGUILayout.HelpBox($"Huevos en el nido: {nest.EggCount} de {nest.MaxEggs}. Al empezar la partida los reparte HeistGame.",
                                    MessageType.None);

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Quitar un huevo")) Change(nest.EggCount - 1);
            if (GUILayout.Button("Añadir un huevo")) Change(nest.EggCount + 1);
            EditorGUILayout.EndHorizontal();

            if (GUILayout.Button("Enfocar nido en la escena") && SceneView.lastActiveSceneView != null)
            {
                Selection.activeGameObject = nest.gameObject;
                SceneView.lastActiveSceneView.FrameSelected();
            }
        }

        private void Change(int count)
        {
            Undo.RecordObject(nest, "Cambiar huevos del nido");
            nest.SetEggs(count);
            EditorUtility.SetDirty(nest);
        }
    }
}
