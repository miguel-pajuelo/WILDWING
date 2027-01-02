using UnityEngine;

namespace Wildwing.Environment.Vegetation
{
    /// <summary>Una especie de planta lista para plantar y dibujar: sus mallas, su tamaño y hasta dónde se ve.</summary>
    public class PlantModel
    {
        public VegetationKind Kind { get; }
        /// <summary>Probabilidad relativa frente a otros modelos del mismo tipo.</summary>
        public float Weight { get; }
        public PlantPart[] Parts { get; }
        public Bounds LocalBounds { get; }
        public PlantViewRange Range { get; }
        /// <summary>Versión 2D para verlo de lejos (null = no tiene: hierba y arbustos).</summary>
        public TreeImpostor Impostor { get; set; }

        public PlantModel(VegetationKind kind, float weight, PlantPart[] parts, PlantViewRange range)
        {
            Kind = kind;
            Weight = weight;
            Parts = parts;
            Range = range;

            Bounds bounds = parts[0].LocalBounds;
            for (int i = 1; i < parts.Length; i++) bounds.Encapsulate(parts[i].LocalBounds);
            LocalBounds = bounds;
        }
    }
}
