using System.Collections.Generic;
using UnityEngine;

namespace Wildwing.Environment
{
    /// <summary>Operaciones con líneas de puntos: medir, suavizar y repartir los puntos.</summary>
    public static class Polyline
    {
        public static float Length(List<Vector2> points)
        {
            float length = 0f;
            for (int i = 1; i < points.Count; i++) length += Vector2.Distance(points[i - 1], points[i]);
            return length;
        }

        public static float Length(List<Vector3> points)
        {
            float length = 0f;
            for (int i = 1; i < points.Count; i++) length += Vector3.Distance(points[i - 1], points[i]);
            return length;
        }

        /// <summary>Media gaussiana de cada punto con sus vecinos (sigma en nº de puntos); los extremos no se mueven.</summary>
        public static List<Vector2> GaussianSmooth(List<Vector2> points, float sigma)
        {
            if (sigma < 0.5f || points.Count < 3) return points;
            int radius = Mathf.CeilToInt(sigma * 2.5f);
            var weights = new float[radius + 1];
            for (int k = 0; k <= radius; k++) weights[k] = Mathf.Exp(-0.5f * (k / sigma) * (k / sigma));

            var smoothed = new List<Vector2>(points.Count);
            for (int i = 0; i < points.Count; i++)
            {
                // Ventana simétrica que se estrecha cerca de los extremos (así el río sigue naciendo y desembocando donde toca)
                int reach = Mathf.Min(radius, Mathf.Min(i, points.Count - 1 - i));
                Vector2 sum = points[i] * weights[0];
                float weightSum = weights[0];
                for (int k = 1; k <= reach; k++)
                {
                    sum += (points[i - k] + points[i + k]) * weights[k];
                    weightSum += 2f * weights[k];
                }
                smoothed.Add(sum / weightSum);
            }
            return smoothed;
        }

        /// <summary>Redondea las esquinas: cambia cada una por dos puntos (algoritmo de Chaikin).</summary>
        public static List<Vector2> Chaikin(List<Vector2> points)
        {
            if (points.Count < 3) return points;
            var rounded = new List<Vector2>(points.Count * 2) { points[0] };
            for (int i = 0; i + 1 < points.Count; i++)
            {
                rounded.Add(Vector2.Lerp(points[i], points[i + 1], 0.25f));
                rounded.Add(Vector2.Lerp(points[i], points[i + 1], 0.75f));
            }
            rounded.Add(points[points.Count - 1]);
            return rounded;
        }

        /// <summary>La misma línea con los puntos a distancia constante.</summary>
        public static List<Vector2> Resample(List<Vector2> points, float spacing)
        {
            var even = new List<Vector2> { points[0] };
            float carry = 0f;
            for (int i = 0; i + 1 < points.Count; i++)
            {
                Vector2 a = points[i], b = points[i + 1];
                float length = Vector2.Distance(a, b), position = spacing - carry;
                while (position <= length)
                {
                    even.Add(Vector2.Lerp(a, b, position / length));
                    position += spacing;
                }
                carry = length - (position - spacing);
            }

            Vector2 last = points[points.Count - 1];
            if (Vector2.Distance(even[even.Count - 1], last) > spacing * 0.25f) even.Add(last);
            return even;
        }
    }
}
