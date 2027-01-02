using System.Collections.Generic;
using UnityEngine;

namespace Wildwing.Environment.Vegetation
{
    /// <summary>
    /// Recorre el terreno con una rejilla irregular y decide qué crece en cada punto según su bioma:
    ///  - Agua / orilla: nada (por cota bajo el nivel del agua o color azulado del cauce en la máscara).
    ///  - Montaña: color rocoso en la máscara, altitud por encima de la línea de árboles o pendiente fuerte
    ///    -> pinos dispersos y arbustos; cumbres y paredes muy empinadas peladas.
    ///  - Pradera: manchas definidas por ruido Perlin en zonas llanas y no muy altas -> hierba, arbustos y algún árbol suelto.
    ///  - Bosque: el resto del terreno verde -> denso; frondosas abajo y pinos según sube la altitud.
    ///  - Ribera: junto a los ríos, cualquiera de los anteriores con más árboles y arbustos.
    /// Con la misma semilla sale siempre el mismo bosque: no cambies el orden en que se piden los números aleatorios.
    /// </summary>
    public class VegetationPlanter
    {
        private readonly VegetationConfig config;
        private readonly PlantingGround ground;
        private readonly System.Random rng;
        private readonly PlantGrid grid;
        private readonly PlantSower sower;
        private readonly float spacing;
        private readonly Vector2 noiseOffset;

        public VegetationPlanter(VegetationConfig config, List<PlantModel> models, Terrain terrain, RiverSystem rivers)
        {
            this.config = config;
            ground = new PlantingGround(config, terrain, rivers);
            rng = new System.Random(config.seed);
            grid = new PlantGrid(ground.Origin, ground.Size, Mathf.Max(20f, config.cellSize), models.Count);
            sower = new PlantSower(config, models, rng, grid);
            spacing = Mathf.Max(1f, config.sampleSpacing);
            noiseOffset.x = rng.NextFloat() * 1000f;
            noiseOffset.y = rng.NextFloat() * 1000f;
        }

        public PlantedVegetation Plant()
        {
            int columns = Mathf.FloorToInt(ground.Size.x / spacing), rows = Mathf.FloorToInt(ground.Size.z / spacing);
            for (int i = 0; i < columns; i++)
                for (int j = 0; j < rows; j++)
                    PlantAround((i + rng.NextFloat()) * spacing, (j + rng.NextFloat()) * spacing);

            Bounds bounds = new Bounds(ground.Origin + ground.Size * 0.5f, ground.Size + new Vector3(0f, 120f, 0f));
            return new PlantedVegetation(grid.Close(), bounds, sower.TreeCount, sower.ShrubCount, sower.GrassCount);
        }

        private void PlantAround(float x, float z)
        {
            float height = ground.HeightAt(x, z);
            if (!ground.IsDry(x, z, height)) return;

            float riparian = ground.RiparianAt(x, z);
            if (riparian > 0.25f && Chance(config.riparianTreeDensity * riparian * 0.6f)) PlantExtraRiversideTree(x, z);

            if (!ground.TryReadSurface(x, z, height, out PlantingGround.Surface surface)) return;

            if (IsMountain(surface)) PlantMountain(x, z, height, surface, riparian);
            else PlantLowland(x, z, height, surface, riparian);
        }

        private bool IsMountain(PlantingGround.Surface surface) =>
            surface.Altitude > config.treeLine || surface.Slope > config.mountainSlope || surface.Rock > 0.5f;

        /// <summary>La rejilla sola se queda corta para una ribera frondosa.</summary>
        private void PlantExtraRiversideTree(float x, float z)
        {
            ScatterNear(ref x, ref z);
            float height = ground.HeightAt(x, z);
            if (ground.IsDry(x, z, height)) Sow(Chance(0.3f) ? VegetationKind.Conifer : VegetationKind.Broadleaf, x, z, height);
        }

        private void PlantMountain(float x, float z, float height, PlantingGround.Surface surface, float riparian)
        {
            // Las riberas de los valles encajados son empinadas: también ahí bosque junto al río
            float trees = Mathf.Max(config.mountainTreeDensity * (1f - 0.6f * surface.Rock), config.riparianTreeDensity * riparian * 0.8f);
            float shrubs = Mathf.Max(config.mountainShrubDensity, config.riparianShrubDensity * riparian);

            if (Chance(trees)) Sow(riparian > 0.3f && Chance(0.5f) ? VegetationKind.Broadleaf : VegetationKind.Conifer, x, z, height);
            else if (Chance(shrubs)) Sow(VegetationKind.Shrub, x, z, height);
        }

        /// <summary>Bosque y pradera, mezclados en el borde.</summary>
        private void PlantLowland(float x, float z, float height, PlantingGround.Surface surface, float riparian)
        {
            float meadow = MeadowAt(x, z, surface);
            float trees = config.forestTreeDensity * (1f - meadow) * (1f - 0.7f * surface.Rock) + config.meadowTreeDensity * meadow;
            float shrubs = config.forestShrubDensity * (1f - meadow) + config.meadowShrubDensity * meadow;
            trees = Mathf.Lerp(trees, Mathf.Max(trees, config.riparianTreeDensity), riparian);
            shrubs = Mathf.Lerp(shrubs, Mathf.Max(shrubs, config.riparianShrubDensity), riparian);

            if (Chance(trees))
            {
                float conifers = Mathf.InverseLerp(config.coniferStart, config.coniferFull, surface.Altitude);
                conifers *= Mathf.Lerp(1f, 0.3f, meadow); // en pradera, sobre todo árboles sueltos de hoja ancha
                conifers *= 1f - 0.5f * riparian;         // ribera: más frondosas
                Sow(Chance(conifers) ? VegetationKind.Conifer : VegetationKind.Broadleaf, x, z, height);
            }
            else if (Chance(shrubs)) Sow(VegetationKind.Shrub, x, z, height);

            if (meadow > 0.35f) PlantGrass(x, z, meadow);
        }

        private void PlantGrass(float x, float z, float meadow)
        {
            for (int k = 0; k < config.meadowGrassPerSample; k++)
            {
                if (!Chance(config.meadowGrassDensity * meadow)) continue;
                float grassX = x, grassZ = z;
                ScatterNear(ref grassX, ref grassZ);
                float height = ground.HeightAt(grassX, grassZ);
                if (ground.IsDry(grassX, grassZ, height)) Sow(VegetationKind.Grass, grassX, grassZ, height);
            }
        }

        /// <summary>1 = pradera, 0 = bosque, con borde difuso. Solo en terreno llano y no muy alto.</summary>
        private float MeadowAt(float x, float z, PlantingGround.Surface surface)
        {
            if (surface.Slope >= config.meadowMaxSlope || surface.Altitude >= config.meadowMaxAltitude) return 0f;

            float worldX = ground.Origin.x + x, worldZ = ground.Origin.z + z;
            float large = config.meadowNoiseScale, small = config.meadowNoiseScale * 0.35f;
            float noise = Mathf.PerlinNoise(worldX / large + noiseOffset.x, worldZ / large + noiseOffset.y) * 0.75f
                        + Mathf.PerlinNoise(worldX / small + noiseOffset.x * 1.7f, worldZ / small + noiseOffset.y * 1.3f) * 0.25f;
            float edge = Mathf.Max(0.001f, config.forestEdgeWidth);
            return Mathf.InverseLerp(config.meadowThreshold - edge, config.meadowThreshold + edge, noise);
        }

        private bool Chance(float probability) => rng.NextFloat() < probability;

        /// <summary>Mueve el punto hasta media casilla en cada dirección, sin salirse del terreno.</summary>
        private void ScatterNear(ref float x, ref float z)
        {
            x = Mathf.Clamp(x + (rng.NextFloat() - 0.5f) * spacing, 0f, ground.Size.x);
            z = Mathf.Clamp(z + (rng.NextFloat() - 0.5f) * spacing, 0f, ground.Size.z);
        }

        private void Sow(VegetationKind kind, float x, float z, float height) =>
            sower.Sow(kind, ground.Origin.x + x, ground.Origin.z + z, height);
    }
}
