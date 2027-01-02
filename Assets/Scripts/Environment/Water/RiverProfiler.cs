using System.Collections.Generic;
using UnityEngine;

namespace Wildwing.Environment
{
    /// <summary>
    /// Convierte un cauce de la rejilla en un río con curvas amplias. La anchura crece con el caudal (área drenada) y en el
    /// nacimiento empieza como un hilo de agua; la superficie baja o se mantiene río abajo, pero nunca sube.
    /// </summary>
    public sealed class RiverProfiler
    {
        private readonly TerrainData terrain;
        private readonly Vector3 origin;
        private readonly Vector3 size;
        private readonly DrainageMap drainage;
        private readonly RiverConfig config;
        private readonly float waterLevel;

        public RiverProfiler(TerrainData terrain, Vector3 origin, DrainageMap drainage, RiverConfig config, float waterLevel)
        {
            this.terrain = terrain;
            this.origin = origin;
            size = terrain.size;
            this.drainage = drainage;
            this.config = config;
            this.waterLevel = waterLevel;
        }

        /// <param name="path">Celdas del cauce, del nacimiento a la desembocadura.</param>
        public River Build(List<int> path)
        {
            List<Vector2> line = SmoothLine(path);
            var along = new float[line.Count];
            for (int i = 1; i < line.Count; i++) along[i] = along[i - 1] + Vector2.Distance(line[i - 1], line[i]);
            float length = along[line.Count - 1];

            var river = new River();
            float surface = float.MaxValue;
            for (int i = 0; i < line.Count; i++)
            {
                float flow = FlowAt(path, length > 0f ? along[i] / length : 0f);
                float half = WidthAt(flow, along[i]) * 0.5f;

                surface = Mathf.Min(surface, LowestGround(line, i, half) - config.surfaceBelowGround); // río abajo el agua nunca sube
                surface = Mathf.Max(surface, waterLevel - 0.03f);                                      // ...ni baja del nivel del lago

                river.Points.Add(new Vector3(line[i].x, surface, line[i].y));
                river.HalfWidths.Add(half);
            }
            return river;
        }

        private List<Vector2> SmoothLine(List<int> path)
        {
            List<Vector2> line = path.ConvertAll(drainage.WorldPositionOf);

            // Un poco más hacia dentro del lago para que el río se funda con él
            Vector2 mouth = line[line.Count - 1];
            Vector2 direction = (mouth - line[line.Count - 2]).normalized;
            line.Add(mouth + direction * Mathf.Max(6f, drainage.CellSize * 2f));

            float spacing = Mathf.Max(0.1f, Polyline.Length(line) / Mathf.Max(1, line.Count - 1));
            line = Polyline.GaussianSmooth(line, config.smoothingRadius / spacing);
            line = Polyline.Chaikin(Polyline.Chaikin(line));
            return Polyline.Resample(line, Mathf.Max(1f, config.sampleSpacing));
        }

        /// <summary>Área drenada (m²) en un punto del río: 0 = nacimiento, 1 = desembocadura.</summary>
        private float FlowAt(List<int> path, float fraction)
        {
            float index = fraction * path.Count; // el último tramo, ya dentro del lago, lleva el mismo caudal
            int before = Mathf.Min(path.Count - 1, Mathf.FloorToInt(index));
            int after = Mathf.Min(path.Count - 1, before + 1);
            return Mathf.Lerp(drainage.DrainedAreaAt(path[before]), drainage.DrainedAreaAt(path[after]), index - before);
        }

        private float WidthAt(float flow, float metresFromSource)
        {
            float width = Mathf.Lerp(config.sourceWidth, config.mouthWidth,
                                     Mathf.Sqrt(Mathf.Clamp01(flow / Mathf.Max(1f, config.fullWidthCatchment))));
            float taper = Mathf.Clamp01(metresFromSource / Mathf.Max(0.01f, config.sourceTaperLength));
            return width * Mathf.Lerp(0.12f, 1f, taper * taper * (3f - 2f * taper));
        }

        /// <summary>El punto más bajo del terreno entre el eje y las dos orillas.</summary>
        private float LowestGround(List<Vector2> line, int index, float half)
        {
            Vector2 forward = line[Mathf.Min(index + 1, line.Count - 1)] - line[Mathf.Max(index - 1, 0)];
            forward = forward.sqrMagnitude > 1e-6f ? forward.normalized : Vector2.up;
            Vector2 toBank = new Vector2(forward.y, -forward.x) * (half * 1.2f + 0.5f);
            return Mathf.Min(GroundAt(line[index]), Mathf.Min(GroundAt(line[index] + toBank), GroundAt(line[index] - toBank)));
        }

        private float GroundAt(Vector2 world)
        {
            float x = Mathf.Clamp01((world.x - origin.x) / size.x), z = Mathf.Clamp01((world.y - origin.z) / size.z);
            return origin.y + terrain.GetInterpolatedHeight(x, z);
        }
    }
}
