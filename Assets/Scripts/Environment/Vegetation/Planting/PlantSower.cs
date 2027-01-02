using System.Collections.Generic;
using UnityEngine;

namespace Wildwing.Environment.Vegetation
{
    /// <summary>
    /// Coloca una planta donde le dicen: elige el modelo, el tamaño y el giro al azar y respeta los claros.
    /// El orden de los números aleatorios fija el bosque: cambiarlo cambia todas las plantas.
    /// </summary>
    public class PlantSower
    {
        private readonly VegetationConfig config;
        private readonly List<PlantModel> models;
        private readonly System.Random rng;
        private readonly PlantGrid grid;

        public int TreeCount { get; private set; }
        public int ShrubCount { get; private set; }
        public int GrassCount { get; private set; }

        public PlantSower(VegetationConfig config, List<PlantModel> models, System.Random rng, PlantGrid grid)
        {
            this.config = config;
            this.models = models;
            this.rng = rng;
            this.grid = grid;
        }

        public void Sow(VegetationKind kind, float worldX, float worldZ, float groundY)
        {
            int index = PickModel(kind);
            if (index < 0) return;
            PlantModel model = models[index];

            Vector2 heightRange = HeightRange(kind);
            float targetHeight = Mathf.Lerp(heightRange.x, heightRange.y, rng.NextFloat());
            float scale = targetHeight / Mathf.Max(0.01f, model.LocalBounds.size.y);
            bool isTree = kind == VegetationKind.Broadleaf || kind == VegetationKind.Conifer;
            float sink = isTree ? config.sinkIntoGround : config.sinkIntoGround * 0.3f;

            Vector3 position = new Vector3(worldX, groundY - sink, worldZ);
            Matrix4x4 plant = Matrix4x4.TRS(position, Quaternion.Euler(0f, rng.NextFloat() * 360f, 0f), Vector3.one * scale);

            // Después de los números aleatorios: así un claro no cambia el resto del bosque.
            if (VegetationClearing.Contains(worldX, worldZ)) return;

            grid.Add(index, plant, plant.TransformBounds(model.LocalBounds));

            if (isTree) TreeCount++;
            else if (kind == VegetationKind.Shrub) ShrubCount++;
            else GrassCount++;
        }

        private Vector2 HeightRange(VegetationKind kind) => kind switch
        {
            VegetationKind.Broadleaf => config.broadleafHeight,
            VegetationKind.Conifer => config.coniferHeight,
            VegetationKind.Shrub => config.shrubHeight,
            _ => config.grassHeight
        };

        /// <summary>Modelo al azar entre los del tipo pedido, según su peso; -1 si no hay ninguno.</summary>
        private int PickModel(VegetationKind kind)
        {
            float total = 0f;
            foreach (PlantModel model in models)
                if (model.Kind == kind) total += model.Weight;
            if (total <= 0f) return -1;

            float r = rng.NextFloat() * total;
            int last = -1;
            for (int i = 0; i < models.Count; i++)
            {
                if (models[i].Kind != kind) continue;
                last = i;
                r -= models[i].Weight;
                if (r <= 0f) return i;
            }
            return last;
        }
    }
}
