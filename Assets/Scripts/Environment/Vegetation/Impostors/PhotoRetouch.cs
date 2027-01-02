using UnityEngine;

namespace Wildwing.Environment.Vegetation
{
    /// <summary>Retoques a la foto de un árbol (RGBA, fila 0 = abajo) antes de convertirla en textura.</summary>
    public static class PhotoRetouch
    {
        /// <summary>Reduce a la mitad promediando 2x2 (color ponderado por alfa).</summary>
        public static byte[] HalfSize(byte[] src, int srcSize)
        {
            int size = srcSize / 2;
            byte[] dst = new byte[size * size * 4];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float r = 0, g = 0, b = 0, a = 0;
                    for (int dy = 0; dy < 2; dy++)
                        for (int dx = 0; dx < 2; dx++)
                        {
                            int i = ((y * 2 + dy) * srcSize + (x * 2 + dx)) * 4;
                            float w = src[i + 3] / 255f;
                            r += src[i] * w; g += src[i + 1] * w; b += src[i + 2] * w; a += w;
                        }
                    int o = (y * size + x) * 4;
                    if (a > 0f) { dst[o] = (byte)(r / a); dst[o + 1] = (byte)(g / a); dst[o + 2] = (byte)(b / a); }
                    dst[o + 3] = (byte)Mathf.RoundToInt(a / 4f * 255f);
                }
            return dst;
        }

        /// <summary>Fracción de píxeles opacos.</summary>
        public static float Coverage(byte[] px)
        {
            int n = px.Length / 4, count = 0;
            for (int i = 0; i < n; i++) if (px[i * 4 + 3] > 127) count++;
            return n > 0 ? count / (float)n : 0f;
        }

        /// <summary>
        /// La foto no tiene luz. Se añade una oclusión suave para dar volumen: de lado, la parte baja de la copa más
        /// oscura; desde arriba, el borde de la copa más oscuro que el centro.
        /// </summary>
        public static void AddOcclusion(byte[] px, int size, ImpostorView view)
        {
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    int i = (y * size + x) * 4;
                    if (px[i + 3] == 0) continue;
                    float u = (x + 0.5f) / size - 0.5f, v = (y + 0.5f) / size;
                    float shade = view == ImpostorView.Top
                        ? Mathf.Lerp(1.0f, 0.78f, Mathf.Clamp01(Mathf.Sqrt(u * u + (v - 0.5f) * (v - 0.5f)) * 2f))
                        : Mathf.Lerp(0.72f, 1.0f, Mathf.Pow(v, 0.7f));
                    px[i] = (byte)(px[i] * shade);
                    px[i + 1] = (byte)(px[i + 1] * shade);
                    px[i + 2] = (byte)(px[i + 2] * shade);
                }
        }

        /// <summary>Los píxeles transparentes toman el color medio de la hoja: así el filtrado no mete bordes negros.</summary>
        public static void FillTransparent(byte[] px, Color color)
        {
            byte r = (byte)(Mathf.Clamp01(color.r) * 255f), g = (byte)(Mathf.Clamp01(color.g) * 255f), b = (byte)(Mathf.Clamp01(color.b) * 255f);
            for (int i = 0; i < px.Length; i += 4)
                if (px[i + 3] == 0) { px[i] = r; px[i + 1] = g; px[i + 2] = b; }
        }
    }
}
