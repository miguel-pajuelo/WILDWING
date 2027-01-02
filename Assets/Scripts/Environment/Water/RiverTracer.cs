using System.Collections.Generic;
using UnityEngine;

namespace Wildwing.Environment
{
    /// <summary>
    /// Elige por dónde van los ríos: remonta cada cauce que llega a un lago hasta el pie de la montaña, descarta los que
    /// obligarían a excavar mucho y se queda con los mejores, separados entre sí.
    /// </summary>
    public sealed class RiverTracer
    {
        private const float SlopeWindow = 40f;       // metros de cauce con los que se mide su pendiente
        private const float MinMouthLength = 150f;   // cerca del lago no se mira la pendiente

        private struct Candidate
        {
            public float score;
            public List<int> path; // celdas, del nacimiento a la desembocadura
        }

        private readonly DrainageMap drainage;
        private readonly RiverConfig config;
        private readonly float waterLevel;
        private readonly float altitudeRange;

        /// <param name="maxHeight">Altura de la cumbre más alta (m).</param>
        public RiverTracer(DrainageMap drainage, RiverConfig config, float waterLevel, float maxHeight)
        {
            this.drainage = drainage;
            this.config = config;
            this.waterLevel = waterLevel;
            altitudeRange = Mathf.Max(1f, maxHeight - waterLevel);
        }

        /// <summary>Los cauces elegidos, como listas de celdas del nacimiento a la desembocadura.</summary>
        public List<List<int>> Trace()
        {
            var chosen = new List<List<int>>();
            if (!drainage.HasLakes) return chosen;

            foreach (Candidate candidate in FindCandidates())
            {
                if (chosen.Count >= config.riverCount) break;
                if (!chosen.Exists(other => AreTooClose(candidate.path, other))) chosen.Add(candidate.path);
            }
            return chosen;
        }

        private List<Candidate> FindCandidates()
        {
            var candidates = new List<Candidate>();
            for (int cell = 0; cell < drainage.CellCount; cell++)
            {
                if (!drainage.IsMouth(cell, config.minLakeArea) || drainage.DrainedAreaAt(cell) < config.minCatchment) continue;

                List<int> path = FollowUpstream(cell);
                float length = path.Count * drainage.CellSize;
                if (length < config.riverLength.x) continue;

                float score = Score(path, length);
                path.Reverse();
                candidates.Add(new Candidate { score = score, path = path });
            }
            candidates.Sort((a, b) => b.score.CompareTo(a.score));
            return candidates;
        }

        /// <summary>Sube desde la desembocadura por el afluente principal hasta que el cauce deja de servir para un río.</summary>
        private List<int> FollowUpstream(int mouth)
        {
            float cellSize = drainage.CellSize;
            int maxCells = Mathf.Max(2, Mathf.CeilToInt(config.riverLength.y / cellSize));
            int windowCells = Mathf.Max(1, Mathf.RoundToInt(SlopeWindow / cellSize));

            var path = new List<int> { mouth };
            int cell = mouth;
            while (path.Count < maxCells)
            {
                int up = drainage.MainTributaryOf(cell);
                if (up < 0 || drainage.DrainedAreaAt(up) < config.minCatchment) break;

                float height = drainage.HeightAt(up);
                int windowStart = Mathf.Max(0, path.Count - windowCells);
                float rise = height - drainage.HeightAt(path[windowStart]);
                float slope = Mathf.Atan(rise / ((path.Count - windowStart) * cellSize)) * Mathf.Rad2Deg;
                float altitude = (height - waterLevel) / altitudeRange;
                bool isMountain = slope > config.maxChannelSlope || altitude > config.maxSourceAltitude;
                if (isMountain && path.Count * cellSize > MinMouthLength) break;
                if (drainage.FillAt(up) > config.maxCarveDepth) break;

                path.Add(up);
                cell = up;
            }
            return path;
        }

        /// <summary>Mejor cuanto más largo, con menos pendiente, con más caudal y sin tener que excavar.</summary>
        private float Score(List<int> upstreamPath, float length)
        {
            int mouth = upstreamPath[0], source = upstreamPath[upstreamPath.Count - 1];
            float drop = Mathf.Max(0f, drainage.HeightAt(source) - drainage.HeightAt(mouth));
            float meanSlope = Mathf.Atan(drop / length) * Mathf.Rad2Deg;
            float maxFill = 0f;
            foreach (int cell in upstreamPath) maxFill = Mathf.Max(maxFill, drainage.FillAt(cell));

            return length - 15f * meanSlope + 400f * Mathf.Sqrt(drainage.DrainedAreaAt(mouth) / 1e6f) - 10f * maxFill;
        }

        private bool AreTooClose(List<int> path, List<int> other)
        {
            const int step = 3; // con mirar una de cada tres celdas basta
            float separation = config.minSeparation / drainage.CellSize;
            float minSquared = separation * separation;
            for (int i = 0; i < path.Count; i += step)
                foreach (int cell in other)
                    if (drainage.SquaredCellDistance(path[i], cell) < minSquared) return true;
            return false;
        }
    }
}
