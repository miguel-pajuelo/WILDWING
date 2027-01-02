using UnityEngine;

namespace Wildwing.Environment.Vegetation
{
    /// <summary>Pino: pisos de ramas apilados, en estrella desde arriba y en triángulos desde el lado.</summary>
    public class ConiferPainter : ICanopyPainter
    {
        private const float SideCrownBottom = 0.10f;
        private const float SideTrunkHalf = 0.028f;
        private const int SideTiers = 4;

        public byte[] PaintTop(int size, Color leaf, int seed)
        {
            const float radius = 0.47f;
            float phase = seed * 0.37f;
            var canvas = new CanopyCanvas(size);
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float u = canvas.ToUv(x), v = canvas.ToUv(y);
                    float dx = u - 0.5f, dy = v - 0.5f;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float ang = Mathf.Atan2(dy, dx);

                    // Borde en estrella irregular (ramas)
                    float spikes = 0.5f + 0.5f * (float)System.Math.Sin(ang * 11f + phase); // en double: la fase puede ser grande
                    float rough = ValueNoise.Fbm(Mathf.Cos(ang) * 3f + 7f, Mathf.Sin(ang) * 3f + 7f, seed, 3);
                    float edge = radius * (0.74f + 0.16f * spikes + 0.16f * (rough - 0.5f));
                    if (d >= edge) continue;

                    float h = 1f - d / edge; // 1 en la punta (centro)
                    // Normal de un cono visto desde arriba: inclinada hacia fuera
                    float inv = d > 1e-4f ? 1f / d : 0f;
                    Vector3 normal = new Vector3(dx * inv * 0.75f, dy * inv * 0.75f, 0.66f);
                    float shade = 0.50f + 0.60f * Mathf.Clamp01(Vector3.Dot(normal, CanopyCanvas.TopLight));
                    float tier = (h * 4.2f) % 1f; // anillos de pisos de ramas
                    shade *= 0.78f + 0.22f * tier;
                    shade *= 0.80f + 0.35f * ValueNoise.Fbm(u * 34f, v * 34f, seed + 4, 2);
                    shade *= 0.85f + 0.25f * h;

                    canvas.Put(x, y, leaf * shade, canvas.EdgeAlpha((edge - d) * 0.6f));
                }
            return canvas.Pixels;
        }

        public byte[] PaintSide(int size, Color leaf, Color bark, int seed)
        {
            var canvas = new CanopyCanvas(size);
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float u = canvas.ToUv(x), v = canvas.ToUv(y);
                    float dx = u - 0.5f;

                    if (SampleTiers(u, v, seed, out float edge, out float tierV))
                    {
                        float side = Mathf.Clamp01(0.5f - dx * 1.6f); // luz desde la izquierda
                        float shade = 0.55f + 0.45f * side;
                        shade *= 0.70f + 0.30f * tierV;               // sombra bajo cada piso
                        shade *= 0.80f + 0.35f * ValueNoise.Fbm(u * 30f, v * 30f, seed + 6, 2);
                        canvas.Put(x, y, leaf * shade, canvas.EdgeAlpha(edge * 0.5f));
                    }
                    else if (v < SideCrownBottom + 0.08f && Mathf.Abs(dx) < SideTrunkHalf) // tronco corto
                    {
                        float shade = 0.75f + 0.25f * Mathf.Clamp01(0.5f - dx / SideTrunkHalf * 0.5f);
                        canvas.Put(x, y, bark * shade);
                    }
                }
            return canvas.Pixels;
        }

        /// <summary>
        /// Pisos de ramas: triángulos apilados que se solapan. Devuelve false si el píxel queda fuera de todos;
        /// si no, la distancia al borde y la altura dentro de su piso (0 abajo, 1 arriba).
        /// </summary>
        private static bool SampleTiers(float u, float v, int seed, out float edge, out float tierV)
        {
            edge = tierV = 0f;
            for (int k = 0; k < SideTiers; k++)
            {
                float span = (1f - SideCrownBottom) / SideTiers;
                float y0 = SideCrownBottom + k * span * 0.92f;
                float y1 = (k == SideTiers - 1) ? 1f : y0 + span * 1.75f;
                if (v < y0 || v > y1) continue;
                float t = (v - y0) / (y1 - y0);
                float baseHalf = 0.46f * (1f - k / (float)SideTiers * 0.62f);
                float jag = (ValueNoise.Fbm(u * 18f, v * 40f, seed + k * 13, 2) - 0.5f) * 0.10f;
                float e = baseHalf * (1f - t) + jag * (1f - t) - Mathf.Abs(u - 0.5f);
                if (e > edge) { edge = e; tierV = t; }
            }
            return edge > 0f;
        }
    }
}
