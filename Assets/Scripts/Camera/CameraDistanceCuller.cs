using UnityEngine;

namespace Wildwing.CameraControl
{
    /// <summary>
    /// Deja de dibujar árboles y rocas lejanos usando distancias de culling por capa (Camera.layerCullDistances).
    ///
    /// Para que funcione, los objetos tienen que estar en las capas "Vegetation" y "Rocks".
    /// Si la escena se generó antes de existir esas capas (están en Default), este componente las asigna
    /// al arrancar a todo lo que cuelga de los objetos raíz indicados (por defecto "Trees" y "Rocks").
    /// También se puede hacer en el editor con el menú contextual "Assign Layers In Scene" para guardarlo en la escena.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    [AddComponentMenu("Wildwing/Camera/Camera Distance Culler")]
    public class CameraDistanceCuller : MonoBehaviour
    {
        public const float DefaultTreeCullDistance = 380f;
        public const float DefaultRockCullDistance = 450f;
        public const string VegetationLayerName = "Vegetation";
        public const string RocksLayerName = "Rocks";

        [Header("Distancias Máximas de Renderizado (Culling en Metros)")]
        [Tooltip("Distancia máxima para renderizar árboles y vegetación.")]
        [Range(100f, 1000f)]
        public float treeCullDistance = DefaultTreeCullDistance;

        [Tooltip("Distancia máxima para renderizar rocas.")]
        [Range(100f, 1000f)]
        public float rockCullDistance = DefaultRockCullDistance;

        [Tooltip("Culling esférico (distancia real a la cámara) en lugar de por plano: evita que aparezcan/desaparezcan objetos al girar la cámara.")]
        public bool sphericalCulling = true;

        [Header("Asignación automática de capas")]
        [Tooltip("Al arrancar, pone en la capa correspondiente todo lo que cuelga de los objetos raíz de abajo.")]
        public bool assignLayersOnStart = true;
        [Tooltip("Nombres de los objetos raíz que contienen la vegetación.")]
        public string[] vegetationRoots = { "Trees" };
        [Tooltip("Nombres de los objetos raíz que contienen las rocas.")]
        public string[] rockRoots = { "Rocks" };

        private Camera targetCamera;

        private void Awake()
        {
            targetCamera = GetComponent<Camera>();
            if (assignLayersOnStart) AssignLayers();
            ApplyCullDistances();
        }

        public void ApplyCullDistances()
        {
            if (targetCamera == null) targetCamera = GetComponent<Camera>();
            if (targetCamera == null) return;

            float[] distances = new float[32];

            int vegLayer = LayerMask.NameToLayer(VegetationLayerName);
            if (vegLayer != -1) distances[vegLayer] = treeCullDistance;

            int rockLayer = LayerMask.NameToLayer(RocksLayerName);
            if (rockLayer != -1) distances[rockLayer] = rockCullDistance;

            targetCamera.layerCullDistances = distances;
            targetCamera.layerCullSpherical = sphericalCulling;
        }

        /// <summary>Asigna las capas Vegetation/Rocks a los hijos de los objetos raíz configurados. Devuelve cuántos objetos cambió.</summary>
        public int AssignLayers()
        {
            int changed = 0;
            changed += AssignLayer(vegetationRoots, LayerMask.NameToLayer(VegetationLayerName));
            changed += AssignLayer(rockRoots, LayerMask.NameToLayer(RocksLayerName));
            return changed;
        }

        private static int AssignLayer(string[] rootNames, int layer)
        {
            if (layer == -1 || rootNames == null) return 0;
            int changed = 0;
            foreach (string rootName in rootNames)
            {
                if (string.IsNullOrEmpty(rootName)) continue;
                GameObject root = GameObject.Find(rootName);
                if (root == null) continue;
                foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                {
                    if (t == root.transform || t.gameObject.layer == layer) continue;
                    t.gameObject.layer = layer;
                    changed++;
                }
            }
            return changed;
        }

#if UNITY_EDITOR
        [ContextMenu("Assign Layers In Scene")]
        private void AssignLayersInSceneEditor()
        {
            foreach (string[] roots in new[] { vegetationRoots, rockRoots })
            {
                if (roots == null) continue;
                foreach (string rootName in roots)
                {
                    GameObject root = string.IsNullOrEmpty(rootName) ? null : GameObject.Find(rootName);
                    if (root == null) continue;
                    UnityEditor.Undo.RegisterFullObjectHierarchyUndo(root, "Assign Culling Layers");
                }
            }
            int changed = AssignLayers();
            if (changed > 0) UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(gameObject.scene);
            Debug.Log($"[Wildwing] Capas de culling asignadas a {changed} objetos.", this);
        }
#endif

        private void OnValidate()
        {
            if (targetCamera == null) targetCamera = GetComponent<Camera>();
            ApplyCullDistances();
        }
    }
}
