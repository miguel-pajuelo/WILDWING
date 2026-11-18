using System;

namespace Wildwing.Environment.Vegetation
{
    /// <summary>
    /// Pinta por CPU las imágenes 2D ("impostores") de los árboles lejanos: la copa vista desde arriba y la silueta
    /// lateral. C# puro (sin API de Unity) para poder probarlo fuera del editor y que sea determinista.
    ///
    /// Formato de salida: RGBA de 8 bits por canal, fila 0 = abajo (el mismo orden que Texture2D.SetPixelData).
    /// Las imágenes van en blanco y negro de iluminación sobre el color de hoja dado; el alfa es 0 o 255 con
    /// borde suavizado de 1 píxel (para alpha clipping).
    /// </summary>
    public static class CanopyImpostorPainter
    {
        public enum Shape { Broadleaf, Conifer }

        // Luz "pintada" (arriba a la izquierda, algo frontal) para dar volumen a la copa.
        private static readonly float[] TopLight = Normalize(-0.45f, 0.55f, 0.70f);   // (x, y, z) con z = hacia la cámara
        private static readonly float[] SideLight = Normalize(-0.40f, 0.80f, 0.45f);

        // ------------------------------------------------------------------ API

        /// <summary>Copa vista desde arriba.</summary>
        public static byte[] PaintTop(Shape shape, int size, float r, float g, float b, int seed)
        {
            var img = new byte[size * size * 4];
            if (shape == Shape.Broadleaf) PaintBroadleafTop(img, size, r, g, b, seed);
            else PaintConiferTop(img, size, r, g, b, seed);
            return img;
        }

        /// <summary>Silueta lateral (tronco abajo, copa arriba).</summary>
        public static byte[] PaintSide(Shape shape, int size, float leafR, float leafG, float leafB,
                                       float barkR, float barkG, float barkB, int seed)
        {
            var img = new byte[size * size * 4];
            if (shape == Shape.Broadleaf) PaintBroadleafSide(img, size, leafR, leafG, leafB, barkR, barkG, barkB, seed);
            else PaintConiferSide(img, size, leafR, leafG, leafB, barkR, barkG, barkB, seed);
            return img;
        }

        // ------------------------------------------------------------------ frondosa

        private struct Blob { public float x, y, r; }

        private static Blob[] MakeBlobs(Random rng, int count, float cx, float cy, float rx, float ry, float minR, float maxR)
        {
            var blobs = new Blob[count];
            blobs[0] = new Blob { x = cx, y = cy, r = Math.Min(rx, ry) * 0.62f };
            for (int i = 1; i < count; i++)
            {
                double a = rng.NextDouble() * Math.PI * 2;
                float d = (float)Math.Sqrt(rng.NextDouble()) * 0.72f;
                float br = Lerp(minR, maxR, (float)rng.NextDouble()) * Math.Min(rx, ry);
                // Mantener el grumo dentro de la elipse de la copa.
                float px = cx + (float)Math.Cos(a) * d * (rx - br);
                float py = cy + (float)Math.Sin(a) * d * (ry - br);
                blobs[i] = new Blob { x = px, y = py, r = br };
            }
            return blobs;
        }

        /// <summary>
        /// Copa formada por grumos esféricos. Devuelve false si el píxel queda fuera.
        /// nx, ny, nz: normal del grumo dominante; cover: cuántos grumos tapan el píxel (para oclusión).
        /// </summary>
        private static bool SampleBlobs(Blob[] blobs, float u, float v, int seed, float edgeNoiseFreq,
                                        out float nx, out float ny, out float nz, out float edge, out int cover)
        {
            nx = ny = 0f; nz = 1f; edge = 0f; cover = 0;
            float best = -1f;
            float jitter = (Fbm(u * edgeNoiseFreq, v * edgeNoiseFreq, seed + 11, 3) - 0.5f) * 0.22f;
            foreach (Blob bl in blobs)
            {
                float dx = (u - bl.x) / bl.r, dy = (v - bl.y) / bl.r;
                float d2 = dx * dx + dy * dy;
                float limit = (1f + jitter) * (1f + jitter);
                if (d2 >= limit) continue;
                cover++;
                float h = (float)Math.Sqrt(Math.Max(0f, 1f - d2 / limit)); // altura de la semiesfera
                // El grumo más "alto" (más cerca de la cámara) es el visible.
                float score = h * bl.r;
                if (score > best)
                {
                    best = score;
                    nx = dx / (1f + jitter); ny = dy / (1f + jitter); nz = h;
                    edge = (limit - d2) * bl.r; // distancia aproximada al borde
                }
            }
            return best >= 0f;
        }

        private static void PaintBroadleafTop(byte[] img, int size, float r, float g, float b, int seed)
        {
            var rng = new Random(seed);
            Blob[] blobs = MakeBlobs(rng, 18, 0.5f, 0.5f, 0.47f, 0.47f, 0.22f, 0.40f);
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) / size, v = (y + 0.5f) / size;
                    if (!SampleBlobs(blobs, u, v, seed, 9f, out float nx, out float ny, out float nz, out float edge, out int cover))
                        continue;

                    float light = Dot(nx, ny, nz, TopLight);
                    float shade = 0.50f + 0.62f * Clamp01(light);
                    shade *= 0.80f + 0.20f * Math.Min(1f, cover / 3f);                     // huecos más oscuros
                    float clumps = Fbm(u * 26f, v * 26f, seed + 3, 3);
                    shade *= 0.80f + 0.38f * clumps;                                       // racimos de hojas
                    float hue = Fbm(u * 6f, v * 6f, seed + 7, 2) - 0.5f;

                    Put(img, size, x, y,
                        r * shade * (1f - hue * 0.15f), g * shade * (1f + hue * 0.12f), b * shade,
                        EdgeAlpha(edge, size));
                }
        }

        private static void PaintBroadleafSide(byte[] img, int size, float lr, float lg, float lb,
                                               float br, float bg, float bb, int seed)
        {
            var rng = new Random(seed + 101);
            const float crownBottom = 0.30f;
            float cy = (1f + crownBottom) * 0.5f, ry = (1f - crownBottom) * 0.5f;
            Blob[] blobs = MakeBlobs(rng, 16, 0.5f, cy, 0.47f, ry, 0.24f, 0.42f);

            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) / size, v = (y + 0.5f) / size;

                    if (SampleBlobs(blobs, u, v, seed + 101, 9f, out float nx, out float ny, out float nz, out float edge, out int cover))
                    {
                        float light = Dot(nx, ny, nz, SideLight);
                        float shade = 0.45f + 0.65f * Clamp01(light);
                        shade *= 0.72f + 0.28f * Clamp01((v - crownBottom) / (1f - crownBottom) + 0.25f); // parte baja en sombra
                        shade *= 0.80f + 0.20f * Math.Min(1f, cover / 3f);
                        shade *= 0.80f + 0.38f * Fbm(u * 26f, v * 26f, seed + 5, 3);
                        Put(img, size, x, y, lr * shade, lg * shade, lb * shade, EdgeAlpha(edge, size));
                        continue;
                    }

                    // Tronco
                    float trunkHalf = 0.035f * (1.25f - v);
                    float dxT = Math.Abs(u - 0.5f);
                    if (v < crownBottom + 0.12f && dxT < trunkHalf)
                    {
                        float shade = 0.7f + 0.5f * (0.5f - (u - 0.5f) / trunkHalf * 0.5f) * 0.6f;
                        shade *= 0.85f + 0.3f * Fbm(u * 60f, v * 8f, seed + 9, 2);
                        Put(img, size, x, y, br * shade, bg * shade, bb * shade, EdgeAlpha((trunkHalf - dxT) * 0.5f, size));
                    }
                }
        }

        // ------------------------------------------------------------------ conífera

        private static void PaintConiferTop(byte[] img, int size, float r, float g, float b, int seed)
        {
            const float radius = 0.47f;
            float phase = seed * 0.37f;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) / size, v = (y + 0.5f) / size;
                    float dx = u - 0.5f, dy = v - 0.5f;
                    float d = (float)Math.Sqrt(dx * dx + dy * dy);
                    float ang = (float)Math.Atan2(dy, dx);

                    // Borde en estrella irregular (ramas)
                    float spikes = 0.5f + 0.5f * (float)Math.Sin(ang * 11f + phase);
                    float rough = Fbm((float)Math.Cos(ang) * 3f + 7f, (float)Math.Sin(ang) * 3f + 7f, seed, 3);
                    float rEdge = radius * (0.74f + 0.16f * spikes + 0.16f * (rough - 0.5f));
                    if (d >= rEdge) continue;

                    float h = 1f - d / rEdge; // 1 en la punta (centro)
                    // Normal de un cono visto desde arriba: inclinada hacia fuera
                    float inv = d > 1e-4f ? 1f / d : 0f;
                    float nx = dx * inv * 0.75f, ny = dy * inv * 0.75f, nz = 0.66f;
                    float light = Dot(nx, ny, nz, TopLight);
                    float shade = 0.50f + 0.60f * Clamp01(light);
                    float tiers = (h * 4.2f) % 1f;                    // anillos de pisos de ramas
                    shade *= 0.78f + 0.22f * tiers;
                    shade *= 0.80f + 0.35f * Fbm(u * 34f, v * 34f, seed + 4, 2);
                    shade *= 0.85f + 0.25f * h;

                    Put(img, size, x, y, r * shade, g * shade, b * shade, EdgeAlpha((rEdge - d) * 0.6f, size));
                }
        }

        private static void PaintConiferSide(byte[] img, int size, float lr, float lg, float lb,
                                             float br, float bg, float bb, int seed)
        {
            const float crownBottom = 0.10f;
            const int tiers = 4;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) / size, v = (y + 0.5f) / size;
                    float dx = u - 0.5f;

                    // Pisos de ramas: triángulos apilados que se solapan
                    bool inside = false;
                    float edge = 0f, tierV = 0f;
                    for (int k = 0; k < tiers; k++)
                    {
                        float span = (1f - crownBottom) / tiers;
                        float y0 = crownBottom + k * span * 0.92f;
                        float y1 = (k == tiers - 1) ? 1f : y0 + span * 1.75f;
                        if (v < y0 || v > y1) continue;
                        float t = (v - y0) / (y1 - y0);                                       // 0 abajo, 1 arriba del piso
                        float baseHalf = 0.46f * (1f - k / (float)tiers * 0.62f);
                        float jag = (Fbm(u * 18f, v * 40f, seed + k * 13, 2) - 0.5f) * 0.10f;
                        float half = baseHalf * (1f - t) + jag * (1f - t);
                        float e = half - Math.Abs(dx);
                        if (e > 0f && e > edge) { inside = true; edge = e; tierV = t; }
                    }

                    if (inside)
                    {
                        float side = Clamp01(0.5f - dx * 1.6f);                              // luz desde la izquierda
                        float shade = 0.55f + 0.45f * side;
                        shade *= 0.70f + 0.30f * tierV;                                    // sombra bajo cada piso
                        shade *= 0.80f + 0.35f * Fbm(u * 30f, v * 30f, seed + 6, 2);
                        Put(img, size, x, y, lr * shade, lg * shade, lb * shade, EdgeAlpha(edge * 0.5f, size));
                        continue;
                    }

                    // Tronco corto
                    const float trunkHalf = 0.028f;
                    if (v < crownBottom + 0.08f && Math.Abs(dx) < trunkHalf)
                    {
                        float shade = 0.75f + 0.25f * Clamp01(0.5f - dx / trunkHalf * 0.5f);
                        Put(img, size, x, y, br * shade, bg * shade, bb * shade, 255);
                    }
                }
        }

        // ------------------------------------------------------------------ utilidades

        private static void Put(byte[] img, int size, int x, int y, float r, float g, float b, int alpha)
        {
            int i = (y * size + x) * 4;
            img[i] = ToByte(r);
            img[i + 1] = ToByte(g);
            img[i + 2] = ToByte(b);
            img[i + 3] = (byte)Math.Max(0, Math.Min(255, alpha));
        }

        /// <summary>Alfa con borde suavizado de ~1 píxel (edge en unidades de UV).</summary>
        private static int EdgeAlpha(float edge, int size) => (int)(Clamp01(edge * size * 1.5f) * 255f);

        private static byte ToByte(float c) => (byte)Math.Max(0, Math.Min(255, (int)(c * 255f + 0.5f)));
        private static float Clamp01(float x) => x < 0f ? 0f : (x > 1f ? 1f : x);
        private static float Lerp(float a, float b, float t) => a + (b - a) * t;
        private static float Dot(float x, float y, float z, float[] l) => x * l[0] + y * l[1] + z * l[2];

        private static float[] Normalize(float x, float y, float z)
        {
            float m = (float)Math.Sqrt(x * x + y * y + z * z);
            return new[] { x / m, y / m, z / m };
        }

        // Ruido de valor 2D determinista (sin dependencias)
        private static float Hash(int x, int y, int seed)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + seed * 2147483647);
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;
                return (h & 0xFFFFFF) / 16777215f;
            }
        }

        private static float ValueNoise(float x, float y, int seed)
        {
            int x0 = (int)Math.Floor(x), y0 = (int)Math.Floor(y);
            float fx = x - x0, fy = y - y0;
            fx = fx * fx * (3f - 2f * fx);
            fy = fy * fy * (3f - 2f * fy);
            float a = Hash(x0, y0, seed), b = Hash(x0 + 1, y0, seed);
            float c = Hash(x0, y0 + 1, seed), d = Hash(x0 + 1, y0 + 1, seed);
            return Lerp(Lerp(a, b, fx), Lerp(c, d, fx), fy);
        }

        private static float Fbm(float x, float y, int seed, int octaves)
        {
            float sum = 0f, amp = 0.5f, norm = 0f;
            for (int i = 0; i < octaves; i++)
            {
                sum += ValueNoise(x, y, seed + i * 31) * amp;
                norm += amp;
                x *= 2.03f; y *= 2.03f; amp *= 0.5f;
            }
            return sum / norm;
        }
    }
}
