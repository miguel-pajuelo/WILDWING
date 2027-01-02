using System;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Wildwing.Environment.Vegetation
{
    /// <summary>
    /// Dibuja fuera de pantalla y devuelve los píxeles. Comprueba una vez si funciona en esta GPU y si la imagen sale
    /// invertida en vertical (depende de la API gráfica), y en ese caso la endereza.
    /// </summary>
    public class CaptureTarget
    {
        private enum Orientation { Unknown, Upright, Flipped, Unsupported }

        private static Orientation orientation; // depende del equipo, no de la escena

        private readonly CaptureMaterials materials;

        public CaptureTarget(CaptureMaterials materials) => this.materials = materials;

        public bool IsSupported
        {
            get
            {
                if (orientation == Orientation.Unknown) orientation = Calibrate();
                return orientation != Orientation.Unsupported;
            }
        }

        /// <summary>Píxeles RGBA de size x size (fila 0 = abajo), o null si falla.</summary>
        public byte[] Capture(int size, Matrix4x4 view, Matrix4x4 projection, Action<CommandBuffer> draw)
        {
            byte[] pixels = Render(size, view, projection, draw);
            if (pixels != null && orientation == Orientation.Flipped) FlipVertical(pixels, size);
            return pixels;
        }

        private static byte[] Render(int size, Matrix4x4 view, Matrix4x4 projection, Action<CommandBuffer> draw)
        {
            RenderTexture rt = RenderTexture.GetTemporary(size, size, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            RenderTexture previous = RenderTexture.active;
            CommandBuffer cb = new CommandBuffer { name = "Wildwing Impostor Capture" };
            try
            {
                cb.SetRenderTarget(rt);
                cb.ClearRenderTarget(true, true, new Color(0f, 0f, 0f, 0f));
                cb.SetViewProjectionMatrices(view, projection);
                draw(cb);
                Graphics.ExecuteCommandBuffer(cb);

                RenderTexture.active = rt;
                Texture2D read = new Texture2D(size, size, TextureFormat.RGBA32, false);
                read.ReadPixels(new Rect(0, 0, size, size), 0, 0);
                read.Apply(false);
                byte[] data = read.GetRawTextureData();
                Object.Destroy(read);
                return data;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[Wildwing] Captura de impostor fallida, se usan imágenes pintadas: {e.Message}");
                return null;
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(rt);
                cb.Release();
            }
        }

        /// <summary>Dibuja un rectángulo blanco solo en la mitad superior y mira dónde aparece.</summary>
        private Orientation Calibrate()
        {
            Material white = materials.White();
            if (white == null) return Orientation.Unsupported;

            Mesh upperHalf = new Mesh();
            upperHalf.SetVertices(new[] { new Vector3(-1f, 0.05f, 0f), new Vector3(1f, 0.05f, 0f), new Vector3(1f, 1f, 0f), new Vector3(-1f, 1f, 0f) });
            upperHalf.SetTriangles(new[] { 0, 2, 1, 0, 3, 2 }, 0);
            upperHalf.RecalculateBounds();

            const int size = 32;
            Matrix4x4 view = Matrix4x4.TRS(new Vector3(0f, 0f, -5f), Quaternion.identity, new Vector3(1f, 1f, -1f)).inverse;
            Matrix4x4 projection = Matrix4x4.Ortho(-1f, 1f, -1f, 1f, 0.1f, 10f);
            byte[] px = Render(size, view, projection, cb => cb.DrawMesh(upperHalf, Matrix4x4.identity, white, 0, 0));
            Object.Destroy(upperHalf);
            if (px == null) return Orientation.Unsupported;

            int topCount = 0, bottomCount = 0;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                    if (px[(y * size + x) * 4 + 3] > 127) { if (y >= size / 2) topCount++; else bottomCount++; }

            if (topCount > bottomCount * 3 && topCount > 50) return Orientation.Upright;
            if (bottomCount > topCount * 3 && bottomCount > 50) return Orientation.Flipped;

            Debug.LogWarning("[Wildwing] La captura de impostores no funciona en esta GPU: se usan imágenes pintadas.");
            return Orientation.Unsupported;
        }

        private static void FlipVertical(byte[] px, int size)
        {
            int row = size * 4;
            byte[] tmp = new byte[row];
            for (int y = 0; y < size / 2; y++)
            {
                int a = y * row, b = (size - 1 - y) * row;
                Buffer.BlockCopy(px, a, tmp, 0, row);
                Buffer.BlockCopy(px, b, px, a, row);
                Buffer.BlockCopy(tmp, 0, px, b, row);
            }
        }
    }
}
