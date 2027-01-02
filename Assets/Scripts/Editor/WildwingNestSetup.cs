using System.IO;
using UnityEditor;
using UnityEngine;
using Wildwing.Environment;

namespace Wildwing.Editor
{
    /// <summary>
    /// Menú que monta el nido a partir del modelo descargado (RobinsNest.fbx): le pone sus materiales (NestMaterials), lo
    /// escala al tamaño del pájaro, le añade colisión y BirdNest, lo guarda como prefab y coloca uno en la escena.
    /// </summary>
    public static class WildwingNestSetup
    {
        private const string FbxPath = "Assets/robin-nest-free-download/source/RobinsNest.fbx";
        private const string PrefabPath = "Assets/Prefabs/RobinsNest.prefab";
        private const float NestWidth = 2.2f; // m: el modelo viene a tamaño real, unos 20 cm

        [MenuItem("Wildwing/Nido/Configurar e Instanciar Nido en Escena", false, 50)]
        public static void CreateNest()
        {
            GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(FbxPath);
            if (model == null)
            {
                Debug.LogError($"[Wildwing] No se encontró el modelo en {FbxPath}");
                return;
            }

            GameObject prefab = BuildPrefab(model);
            Selection.activeGameObject = PlaceInScene(prefab);
            AssetDatabase.SaveAssets();
            Debug.Log($"[Wildwing] Nido guardado en {PrefabPath} y colocado en la escena.");
        }

        private static GameObject BuildPrefab(GameObject model)
        {
            GameObject nest = Object.Instantiate(model);
            Renderer[] renderers = nest.GetComponentsInChildren<Renderer>();
            ScaleToBird(nest.transform, renderers);

            Material nestMaterial = NestMaterials.Nest, eggMaterial = NestMaterials.Eggs;
            foreach (Renderer part in renderers)
            {
                part.sharedMaterials = System.Array.ConvertAll(part.sharedMaterials,
                    material => IsEgg(part.name) || (material != null && IsEgg(material.name)) ? eggMaterial : nestMaterial);
                part.gameObject.AddComponent<MeshCollider>().convex = true; // para poder posarse
            }

            AddSparkles(nest.transform);
            nest.AddComponent<BirdNest>();

            Directory.CreateDirectory(Path.GetDirectoryName(PrefabPath));
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(nest, PrefabPath);
            Object.DestroyImmediate(nest);
            return prefab;
        }

        private static bool IsEgg(string name)
        {
            name = name.ToLowerInvariant();
            return name.Contains("egg") || name.Contains("shell");
        }

        private static void ScaleToBird(Transform nest, Renderer[] renderers)
        {
            var bounds = new Bounds(nest.position, Vector3.zero);
            foreach (Renderer part in renderers) bounds.Encapsulate(part.bounds);
            float width = Mathf.Max(bounds.size.x, bounds.size.z);
            if (width > 0.001f && width < 1f) nest.localScale = Vector3.one * (NestWidth / width);
        }

        /// <summary>Destellos dorados que salen al aparecer un huevo.</summary>
        private static void AddSparkles(Transform nest)
        {
            var go = new GameObject("EggSpawnParticles");
            go.transform.SetParent(nest, false);
            go.transform.localPosition = new Vector3(0f, 0.25f, 0f);
            var sparkles = go.AddComponent<ParticleSystem>();
            sparkles.GetComponent<ParticleSystemRenderer>().sharedMaterial = Resources.Load<Material>("WildwingFX/WW_ParticleUnlit");

            ParticleSystem.MainModule main = sparkles.main;
            main.loop = false;
            main.playOnAwake = false;
            main.startLifetime = 1.2f;
            main.startSpeed = 2.5f;
            main.startSize = 0.25f;
            main.startColor = new Color(1f, 0.90f, 0.35f);
            main.maxParticles = 80;

            ParticleSystem.EmissionModule emission = sparkles.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 40) });

            ParticleSystem.ShapeModule shape = sparkles.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.6f;

            var fade = new Gradient();
            fade.SetKeys(
                new[] { new GradientColorKey(new Color(1f, 0.95f, 0.4f), 0f), new GradientColorKey(new Color(0.3f, 0.9f, 1f), 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
            ParticleSystem.ColorOverLifetimeModule color = sparkles.colorOverLifetime;
            color.enabled = true;
            color.color = fade;
        }

        /// <summary>Lo deja en el suelo, al lado del pájaro.</summary>
        private static GameObject PlaceInScene(GameObject prefab)
        {
            var nest = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            GameObject environment = GameObject.Find("[ENVIRONMENT]");
            if (environment != null) nest.transform.SetParent(environment.transform, true);

            var bird = Object.FindAnyObjectByType<BirdController>();
            Vector3 above = (bird != null ? bird.transform.position : Vector3.zero) + new Vector3(-12f, 10f, -18f);
            Vector3 position = Physics.Raycast(above, Vector3.down, out RaycastHit hit, 200f) ? hit.point : above;
            nest.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, 45f, 0f));

            Undo.RegisterCreatedObjectUndo(nest, "Colocar nido");
            return nest;
        }
    }
}
