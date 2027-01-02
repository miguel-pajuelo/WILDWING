using System.Collections.Generic;
using UnityEngine;

namespace Wildwing.Environment.Vegetation
{
    /// <summary>Convierte los prefabs de la configuración en modelos de planta que se pueden dibujar con GPU instancing.</summary>
    public class PlantModelBuilder
    {
        private readonly VegetationConfig config;
        private readonly RuntimeAssets assets;
        private readonly TreeImpostorFactory impostors;
        private readonly Dictionary<Material, Material> instancedMaterials = new Dictionary<Material, Material>();

        public PlantModelBuilder(VegetationConfig config, RuntimeAssets assets)
        {
            this.config = config;
            this.assets = assets;
            impostors = new TreeImpostorFactory(config, assets);
        }

        public List<PlantModel> BuildAll()
        {
            var models = new List<PlantModel>();
            foreach (VegetationPrototype source in config.prototypes)
            {
                if (source == null || source.prefab == null || source.weight <= 0f) continue;

                PlantPart[] parts = ReadParts(source.prefab);
                if (parts.Length == 0) continue;

                var model = new PlantModel(source.kind, source.weight, parts, PlantViewRange.For(source.kind, config));
                if (IsTree(source.kind)) model.Impostor = impostors.Create(model, models.Count);
                models.Add(model);
            }
            return models;
        }

        private static bool IsTree(VegetationKind kind) => kind == VegetationKind.Broadleaf || kind == VegetationKind.Conifer;

        private PlantPart[] ReadParts(GameObject prefab)
        {
            var parts = new List<PlantPart>();
            Matrix4x4 rootInverse = prefab.transform.worldToLocalMatrix;
            foreach (MeshRenderer renderer in prefab.GetComponentsInChildren<MeshRenderer>(true))
            {
                MeshFilter filter = renderer.GetComponent<MeshFilter>();
                if (filter == null || filter.sharedMesh == null) continue;

                Mesh mesh = filter.sharedMesh;
                parts.Add(new PlantPart(mesh, InstancedMaterials(renderer.sharedMaterials, mesh.subMeshCount),
                                        rootInverse * renderer.transform.localToWorldMatrix));
            }
            return parts.ToArray();
        }

        /// <summary>Un material por submalla; si faltan, se repite el último.</summary>
        private Material[] InstancedMaterials(Material[] source, int subMeshCount)
        {
            var materials = new Material[subMeshCount];
            for (int i = 0; i < materials.Length; i++)
                materials[i] = source.Length > 0 ? InstancedCopy(source[Mathf.Min(i, source.Length - 1)]) : null;
            return materials;
        }

        /// <summary>Copia en tiempo de ejecución: no se modifica el material original del proyecto.</summary>
        private Material InstancedCopy(Material source)
        {
            if (source == null) return null;
            if (instancedMaterials.TryGetValue(source, out Material cached)) return cached;

            Material copy = assets.Own(new Material(source) { name = source.name + " (Instanced)", enableInstancing = true });
            instancedMaterials[source] = copy;
            return copy;
        }
    }
}
