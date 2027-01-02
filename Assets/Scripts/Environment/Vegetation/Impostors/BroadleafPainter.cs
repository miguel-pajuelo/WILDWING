using UnityEngine;
using Random = System.Random;

namespace Wildwing.Environment.Vegetation
{
    /// <summary>Árbol de hoja ancha: copa redondeada hecha de grumos esféricos y tronco visto por debajo.</summary>
    public class BroadleafPainter : ICanopyPainter
    {
        private struct Blob { public float x, y, r; }

        /// <summary>Lo que se ve de la copa en un píxel.</summary>
        private struct CrownPoint
        {
            public Vector3 Normal; // del grumo dominante
            public float Edge;     // distancia aproximada al borde
            public int Cover;      // cuántos grumos tapan el píxel (para oclusión)
        }

        public byte[] PaintTop(int size, Color leaf, int seed)
        {
            var canvas = new CanopyCanvas(size);
            Blob[] blobs = MakeBlobs(new Random(seed), 18, 0.5f, 0.5f, 0.47f, 0.47f, 0.22f, 0.40f);
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float u = canvas.ToUv(x), v = canvas.ToUv(y);
                    if (!SampleCrown(blobs, u, v, seed, out CrownPoint crown)) continue;

                    float shade = 0.50f + 0.62f * Mathf.Clamp01(Vector3.Dot(crown.Normal, CanopyCanvas.TopLight));
                    shade *= 0.80f + 0.20f * Mathf.Min(1f, crown.Cover / 3f);              // huecos más oscuros
                    shade *= 0.80f + 0.38f * ValueNoise.Fbm(u * 26f, v * 26f, seed + 3, 3); // racimos de hojas
                    float hue = ValueNoise.Fbm(u * 6f, v * 6f, seed + 7, 2) - 0.5f;

                    Color color = leaf * shade;
                    color.r *= 1f - hue * 0.15f;
                    color.g *= 1f + hue * 0.12f;
                    canvas.Put(x, y, color, canvas.EdgeAlpha(crown.Edge));
                }
            return canvas.Pixels;
        }

        public byte[] PaintSide(int size, Color leaf, Color bark, int seed)
        {
            const float crownBottom = 0.30f;
            float cy = (1f + crownBottom) * 0.5f, ry = (1f - crownBottom) * 0.5f;
            var canvas = new CanopyCanvas(size);
            Blob[] blobs = MakeBlobs(new Random(seed + 101), 16, 0.5f, cy, 0.47f, ry, 0.24f, 0.42f);

            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float u = canvas.ToUv(x), v = canvas.ToUv(y);
                    if (SampleCrown(blobs, u, v, seed + 101, out CrownPoint crown))
                    {
                        float shade = 0.45f + 0.65f * Mathf.Clamp01(Vector3.Dot(crown.Normal, CanopyCanvas.SideLight));
                        shade *= 0.72f + 0.28f * Mathf.Clamp01((v - crownBottom) / (1f - crownBottom) + 0.25f); // parte baja en sombra
                        shade *= 0.80f + 0.20f * Mathf.Min(1f, crown.Cover / 3f);
                        shade *= 0.80f + 0.38f * ValueNoise.Fbm(u * 26f, v * 26f, seed + 5, 3);
                        canvas.Put(x, y, leaf * shade, canvas.EdgeAlpha(crown.Edge));
                        continue;
                    }

                    // Tronco
                    float trunkHalf = 0.035f * (1.25f - v);
                    float fromCenter = Mathf.Abs(u - 0.5f);
                    if (v < crownBottom + 0.12f && fromCenter < trunkHalf)
                    {
                        float shade = 0.7f + 0.5f * (0.5f - (u - 0.5f) / trunkHalf * 0.5f) * 0.6f;
                        shade *= 0.85f + 0.3f * ValueNoise.Fbm(u * 60f, v * 8f, seed + 9, 2);
                        canvas.Put(x, y, bark * shade, canvas.EdgeAlpha((trunkHalf - fromCenter) * 0.5f));
                    }
                }
            return canvas.Pixels;
        }

        private static Blob[] MakeBlobs(Random rng, int count, float cx, float cy, float rx, float ry, float minR, float maxR)
        {
            var blobs = new Blob[count];
            blobs[0] = new Blob { x = cx, y = cy, r = Mathf.Min(rx, ry) * 0.62f };
            for (int i = 1; i < count; i++)
            {
                double a = rng.NextDouble() * System.Math.PI * 2;
                float d = (float)System.Math.Sqrt(rng.NextDouble()) * 0.72f;
                float br = Mathf.Lerp(minR, maxR, (float)rng.NextDouble()) * Mathf.Min(rx, ry);
                // Mantener el grumo dentro de la elipse de la copa.
                float px = cx + (float)System.Math.Cos(a) * d * (rx - br);
                float py = cy + (float)System.Math.Sin(a) * d * (ry - br);
                blobs[i] = new Blob { x = px, y = py, r = br };
            }
            return blobs;
        }

        /// <summary>Devuelve false si el píxel queda fuera de la copa.</summary>
        private static bool SampleCrown(Blob[] blobs, float u, float v, int seed, out CrownPoint point)
        {
            point = default;
            float best = -1f;
            float jitter = (ValueNoise.Fbm(u * 9f, v * 9f, seed + 11, 3) - 0.5f) * 0.22f; // borde irregular
            float limit = (1f + jitter) * (1f + jitter);
            foreach (Blob blob in blobs)
            {
                float dx = (u - blob.x) / blob.r, dy = (v - blob.y) / blob.r;
                float d2 = dx * dx + dy * dy;
                if (d2 >= limit) continue;
                point.Cover++;
                float h = Mathf.Sqrt(Mathf.Max(0f, 1f - d2 / limit)); // altura de la semiesfera
                // El grumo más "alto" (más cerca de la cámara) es el visible.
                float score = h * blob.r;
                if (score > best)
                {
                    best = score;
                    point.Normal = new Vector3(dx / (1f + jitter), dy / (1f + jitter), h);
                    point.Edge = (limit - d2) * blob.r;
                }
            }
            return best >= 0f;
        }
    }
}
