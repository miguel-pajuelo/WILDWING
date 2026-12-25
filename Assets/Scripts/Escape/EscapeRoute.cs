using System.Collections.Generic;
using UnityEngine;

namespace Wildwing.Escape
{
    /// <summary>Ruta de huida ya calculada: la línea de vuelo y los aros repartidos sobre ella.</summary>
    public sealed class EscapeRoute
    {
        /// <summary>Separación entre puntos consecutivos de <see cref="Points"/> (m), medida en horizontal.</summary>
        public const float SampleStep = 12f;

        public EscapeRoute(List<Vector3> points, float firstRing, float ringSpacing, float lastGap)
        {
            Points = points;
            distances = new float[points.Count];
            for (int i = 1; i < points.Count; i++)
                distances[i] = distances[i - 1] + Vector3.Distance(points[i - 1], points[i]);

            // Los aros se reparten para que el primero y el último queden siempre a la misma distancia de los extremos.
            float usable = Mathf.Max(0f, Length - firstRing - lastGap);
            int gaps = Mathf.RoundToInt(usable / ringSpacing);
            for (int i = 0; i <= gaps; i++) RingDistances.Add(firstRing + usable * i / Mathf.Max(1, gaps));
        }

        private readonly float[] distances;

        public IReadOnlyList<Vector3> Points { get; }
        public List<float> RingDistances { get; } = new List<float>();
        public float Length => distances[distances.Length - 1];

        /// <summary>Velocidad de impulso (m/s) que hace falta en esta ruta para dejar atrás al halcón.</summary>
        public float BoostSpeed { get; set; }

        /// <summary>Menor distancia a la que se acercó el halcón en la simulación (m).</summary>
        public float SimulatedGap { get; set; }

        /// <summary>Retraso extra del halcón (s) si ni con el impulso máximo se podía ganar.</summary>
        public float ExtraHeadStart { get; set; }

        /// <summary>Segundos que tarda el jugador en darse la vuelta hacia la ruta: suele llegar al nido en sentido contrario.</summary>
        public float TurnAroundTime { get; set; }

        public Vector3 PositionAt(float distance)
        {
            int i = SegmentAt(distance);
            return Vector3.Lerp(Points[i], Points[i + 1], Mathf.InverseLerp(distances[i], distances[i + 1], distance));
        }

        public Vector3 DirectionAt(float distance)
        {
            Vector3 before = PositionAt(Mathf.Max(0f, distance - SampleStep));
            Vector3 after = PositionAt(Mathf.Min(Length, distance + SampleStep));
            return (after - before).normalized;
        }

        private int SegmentAt(float distance)
        {
            int low = 0, high = distances.Length - 2;
            while (low < high)
            {
                int middle = (low + high + 1) / 2;
                if (distances[middle] <= distance) low = middle;
                else high = middle - 1;
            }
            return low;
        }
    }
}
