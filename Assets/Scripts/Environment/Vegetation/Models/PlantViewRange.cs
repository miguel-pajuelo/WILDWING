using UnityEngine;

namespace Wildwing.Environment.Vegetation
{
    /// <summary>A qué distancias (m) cambia de detalle una planta y hasta dónde se dibuja.</summary>
    public readonly struct PlantViewRange
    {
        /// <summary>Hasta aquí se dibuja la malla real; más allá, el impostor si lo tiene.</summary>
        public readonly float MeshDistance;
        public readonly float MaxDistance;
        /// <summary>Hasta x, detalle alto; hasta y, medio; más allá, bajo.</summary>
        public readonly Vector2 LodDistances;
        public readonly bool CastShadows;

        private PlantViewRange(float meshDistance, float maxDistance, Vector2 lodDistances, bool castShadows)
        {
            MeshDistance = meshDistance;
            MaxDistance = maxDistance;
            LodDistances = lodDistances;
            CastShadows = castShadows;
        }

        public static PlantViewRange For(VegetationKind kind, VegetationConfig config)
        {
            switch (kind)
            {
                case VegetationKind.Broadleaf:
                case VegetationKind.Conifer:
                    return new PlantViewRange(config.treeNearDistance, Mathf.Max(config.treeNearDistance, config.treeFarDistance),
                                              config.treeLodDistances, config.treeShadows);
                case VegetationKind.Shrub:
                    return new PlantViewRange(config.shrubDistance, config.shrubDistance, config.shrubLodDistances, false);
                default: // la hierba ya es una malla mínima: siempre detalle alto
                    return new PlantViewRange(config.grassDistance, config.grassDistance, Vector2.one * config.grassDistance, false);
            }
        }
    }
}
