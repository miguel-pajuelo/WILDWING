using UnityEngine;

namespace Wildwing.Environment.Vegetation
{
    /// <summary>Convierte los píxeles de un impostor en una textura que no se "adelgaza" a lo lejos.</summary>
    public static class ImpostorTexture
    {
        private const byte AlphaCutoff = 128;

        public static Texture2D Create(byte[] rgba, int size, string textureName)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, true, false)
            {
                name = textureName,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Trilinear,
                anisoLevel = 2
            };
            tex.SetPixelData(rgba, 0);
            tex.Apply(true, false);
            PreserveAlphaCoverage(tex);
            tex.Apply(false, true); // subir los mips corregidos y liberar la copia en CPU
            return tex;
        }

        /// <summary>
        /// Con recorte alfa, los mips promedian el alfa y el árbol se va "comiendo" con la distancia. Se reescala el
        /// alfa de cada mip para que el porcentaje de píxeles visibles sea el mismo que en la imagen original.
        /// </summary>
        private static void PreserveAlphaCoverage(Texture2D tex)
        {
            float target = AlphaCoverage(tex.GetPixels32(0), 1f);
            for (int mip = 1; mip < tex.mipmapCount; mip++)
            {
                Color32[] px = tex.GetPixels32(mip);
                float lo = 0.5f, hi = 8f;
                for (int it = 0; it < 12; it++)
                {
                    float mid = (lo + hi) * 0.5f;
                    if (AlphaCoverage(px, mid) < target) lo = mid; else hi = mid;
                }
                for (int i = 0; i < px.Length; i++)
                    px[i].a = (byte)Mathf.Min(255, Mathf.RoundToInt(px[i].a * hi));
                tex.SetPixels32(px, mip);
            }
        }

        private static float AlphaCoverage(Color32[] px, float scale)
        {
            int count = 0;
            for (int i = 0; i < px.Length; i++)
                if (px[i].a * scale > AlphaCutoff) count++;
            return px.Length > 0 ? count / (float)px.Length : 0f;
        }
    }
}
