using UnityEngine;

namespace Wildwing.Environment
{
    /// <summary>
    /// Encaja un río en el terreno: excava el cauce, suaviza las orillas hasta fundirlas con las laderas y anota en el mapa
    /// de cercanía la distancia al agua de los alrededores.
    /// </summary>
    public sealed class RiverBedCarver
    {
        private readonly TerrainData terrain;
        private readonly Vector3 origin;
        private readonly RiverConfig config;
        private readonly float waterLevel;
        private readonly WaterProximityMap proximity;
        private readonly Vector3 size;
        private readonly int resolution;
        private readonly float stepX, stepZ;

        /// <param name="terrain">Se modifica si config.carveTerrain está activado: tiene que ser una copia, no el asset.</param>
        public RiverBedCarver(TerrainData terrain, Vector3 origin, RiverConfig config, float waterLevel, WaterProximityMap proximity)
        {
            this.terrain = terrain;
            this.origin = origin;
            this.config = config;
            this.waterLevel = waterLevel;
            this.proximity = proximity;
            size = terrain.size;
            resolution = terrain.heightmapResolution;
            stepX = size.x / (resolution - 1);
            stepZ = size.z / (resolution - 1);
        }

        /// <summary>Muestras del mapa de alturas que toca el río y, en cada una, lo más cerca que pasa.</summary>
        private sealed class Footprint
        {
            public RectInt area;
            public float[] distance; // al eje del río (float.MaxValue = no llega)
            public float[] surface;  // altura del agua en el punto más cercano
            public float[] half;     // media anchura en ese punto
        }

        /// <summary>Después del último río hay que llamar a TerrainData.SyncHeightmap.</summary>
        public void Carve(River river)
        {
            Footprint footprint = Measure(river);
            RectInt area = footprint.area;
            float[,] heights = config.carveTerrain ? terrain.GetHeights(area.x, area.y, area.width, area.height) : null;

            for (int z = 0; z < area.height; z++)
            {
                for (int x = 0; x < area.width; x++)
                {
                    int k = z * area.width + x;
                    float distance = footprint.distance[k];
                    if (distance == float.MaxValue) continue;

                    float half = footprint.half[k];
                    float toBank = Mathf.Max(0f, distance - half);
                    if (toBank < config.influenceRadius) proximity.Report(WorldX(area.x + x), WorldZ(area.y + z), toBank);

                    if (heights == null || distance >= half + config.bankWidth) continue;
                    float ground = origin.y + heights[z, x] * size.y;
                    float carved = CarvedHeight(ground, distance, half, footprint.surface[k]);
                    heights[z, x] = Mathf.Clamp01((carved - origin.y) / size.y);
                }
            }
            if (heights != null) terrain.SetHeightsDelayLOD(area.x, area.y, heights);
        }

        private float CarvedHeight(float ground, float distance, float half, float surface)
        {
            float carved;
            if (distance <= half)
            {
                // Cauce: fondo redondeado bajo el agua
                float q = distance / Mathf.Max(0.01f, half);
                carved = surface - 0.15f - config.bedDepth * (1f - q * q);
            }
            else
            {
                // Orilla: sube desde el agua y se funde con el terreno. Rebaja lo que sobra y rellena lo que falta,
                // así el río queda encajado entre dos laderas en vez de colgado de una como una carretera.
                float q = (distance - half) / Mathf.Max(0.01f, config.bankWidth);
                q = q * q * (3f - 2f * q);
                float bank = surface - 0.15f + (distance - half) * config.bankSlope;
                carved = Mathf.Lerp(bank, ground, q);
            }
            return ground < waterLevel - 0.05f ? Mathf.Min(carved, ground) : carved; // no levantar el fondo del lago
        }

        // ------------------------------------------------------------------ distancia al río

        private Footprint Measure(River river)
        {
            float reach = Mathf.Max(config.bankWidth, config.influenceRadius) + 1f;
            RectInt area = SamplesAround(river, reach);
            int count = area.width * area.height;
            var footprint = new Footprint { area = area, distance = new float[count], surface = new float[count], half = new float[count] };
            System.Array.Fill(footprint.distance, float.MaxValue);

            for (int i = 0; i + 1 < river.Points.Count; i++) MeasureSegment(river, i, reach, footprint);
            return footprint;
        }

        private RectInt SamplesAround(River river, float reach)
        {
            float maxHalf = 0f;
            foreach (float half in river.HalfWidths) maxHalf = Mathf.Max(maxHalf, half);

            Vector3 min = river.Points[0], max = river.Points[0];
            foreach (Vector3 point in river.Points)
            {
                min = Vector3.Min(min, point);
                max = Vector3.Max(max, point);
            }

            float margin = maxHalf + reach + 2f;
            return Samples(min, max, margin, new RectInt(0, 0, resolution, resolution));
        }

        /// <summary>Muestras del mapa de alturas entre dos puntos, con un margen, recortadas a <paramref name="limits"/>.</summary>
        private RectInt Samples(Vector3 min, Vector3 max, float margin, RectInt limits)
        {
            int x0 = Mathf.Max(limits.xMin, Mathf.FloorToInt((min.x - margin - origin.x) / stepX));
            int x1 = Mathf.Min(limits.xMax - 1, Mathf.CeilToInt((max.x + margin - origin.x) / stepX));
            int z0 = Mathf.Max(limits.yMin, Mathf.FloorToInt((min.z - margin - origin.z) / stepZ));
            int z1 = Mathf.Min(limits.yMax - 1, Mathf.CeilToInt((max.z + margin - origin.z) / stepZ));
            return new RectInt(x0, z0, x1 - x0 + 1, z1 - z0 + 1);
        }

        private void MeasureSegment(River river, int index, float reach, Footprint footprint)
        {
            Vector3 a = river.Points[index], b = river.Points[index + 1];
            float halfA = river.HalfWidths[index], halfB = river.HalfWidths[index + 1];
            RectInt area = footprint.area;
            RectInt near = Samples(Vector3.Min(a, b), Vector3.Max(a, b), Mathf.Max(halfA, halfB) + reach, area);

            Vector2 start = new Vector2(a.x, a.z), segment = new Vector2(b.x - a.x, b.z - a.z);
            float squaredLength = Mathf.Max(1e-6f, segment.sqrMagnitude);
            for (int z = near.yMin; z < near.yMax; z++)
            {
                for (int x = near.xMin; x < near.xMax; x++)
                {
                    Vector2 sample = new Vector2(WorldX(x), WorldZ(z));
                    float t = Mathf.Clamp01(Vector2.Dot(sample - start, segment) / squaredLength);
                    float distance = Vector2.Distance(sample, start + segment * t);
                    int k = (z - area.y) * area.width + (x - area.x);
                    if (distance >= footprint.distance[k]) continue;

                    footprint.distance[k] = distance;
                    footprint.surface[k] = Mathf.Lerp(a.y, b.y, t);
                    footprint.half[k] = Mathf.Lerp(halfA, halfB, t);
                }
            }
        }

        private float WorldX(int sample) => origin.x + sample * stepX;
        private float WorldZ(int sample) => origin.z + sample * stepZ;
    }
}
