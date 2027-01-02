using UnityEngine;

namespace Wildwing.Environment.Vegetation
{
    /// <summary>
    /// Lo que hay que saber del suelo para plantar: altura, pendiente, roca y cercanía del agua. Las posiciones son
    /// relativas a la esquina del terreno.
    /// </summary>
    public class PlantingGround
    {
        private readonly VegetationConfig config;
        private readonly TerrainData terrain;
        private readonly RiverSystem rivers; // null = sin ríos
        private readonly BiomeMask mask;
        private readonly float maxHeight;

        public Vector3 Origin { get; }
        public Vector3 Size { get; }

        public PlantingGround(VegetationConfig config, Terrain terrain, RiverSystem rivers)
        {
            this.config = config;
            this.terrain = terrain.terrainData;
            this.rivers = rivers;
            mask = new BiomeMask(config);
            Origin = terrain.GetPosition();
            Size = this.terrain.size;
            maxHeight = Origin.y + this.terrain.bounds.max.y;
        }

        /// <summary>Altura del suelo (m, en el mundo).</summary>
        public float HeightAt(float x, float z) => Origin.y + terrain.GetInterpolatedHeight(x / Size.x, z / Size.z);

        /// <summary>false bajo el nivel del agua, en la orilla o dentro de un río.</summary>
        public bool IsDry(float x, float z, float height) =>
            height >= config.fallbackWaterLevel + config.shoreMargin && (rivers == null || !rivers.IsBlocked(Origin.x + x, Origin.z + z));

        /// <summary>Cercanía a un río: 1 = pegado al agua, 0 = fuera de la franja de ribera.</summary>
        public float RiparianAt(float x, float z)
        {
            if (rivers == null) return 0f;
            float distance = rivers.DistanceToWater(Origin.x + x, Origin.z + z);
            return distance < config.riparianWidth ? 1f - distance / Mathf.Max(1f, config.riparianWidth) : 0f;
        }

        /// <summary>Lee roca, pendiente y altitud. Devuelve false si ahí no crece nada (cauce pintado, cumbre o pared).</summary>
        public bool TryReadSurface(float x, float z, float height, out Surface surface)
        {
            surface = default;
            float u = x / Size.x, v = z / Size.z;
            if (!mask.TryGetRock(u, v, out surface.Rock)) return false;

            surface.Slope = terrain.GetSteepness(u, v);
            surface.Altitude = Mathf.InverseLerp(config.fallbackWaterLevel, maxHeight, height);
            return surface.Altitude <= config.bareLine && surface.Slope <= config.bareSlope;
        }

        public struct Surface
        {
            /// <summary>0 = tierra, 1 = roca.</summary>
            public float Rock;
            /// <summary>Grados.</summary>
            public float Slope;
            /// <summary>0 = nivel del agua, 1 = cumbre más alta.</summary>
            public float Altitude;
        }
    }
}
