using UnityEngine;

namespace Wildwing.Environment.Vegetation
{
    /// <summary>Lee en CPU una versión reducida de una textura pasando por la GPU (no hace falta que sea legible).</summary>
    public static class TextureReader
    {
        /// <summary>Píxeles de la textura reescalada a size x size (fila 0 = abajo).</summary>
        public static Color32[] Read(Texture source, int size)
        {
            RenderTexture rt = RenderTexture.GetTemporary(size, size, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            RenderTexture previous = RenderTexture.active;
            Graphics.Blit(source, rt);
            RenderTexture.active = rt;
            Texture2D read = new Texture2D(size, size, TextureFormat.RGBA32, false);
            read.ReadPixels(new Rect(0, 0, size, size), 0, 0);
            read.Apply(false);
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(rt);

            Color32[] pixels = read.GetPixels32();
            Object.Destroy(read);
            return pixels;
        }
    }
}
