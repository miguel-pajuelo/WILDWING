using UnityEngine;

namespace Wildwing.Environment.Vegetation
{
    /// <summary>Lienzo RGBA cuadrado sobre el que pintan los ICanopyPainter, con la luz "pintada" que da volumen a la copa.</summary>
    public class CanopyCanvas
    {
        // Luz de arriba a la izquierda, algo frontal (z = hacia la cámara).
        public static readonly Vector3 TopLight = new Vector3(-0.45f, 0.55f, 0.70f).normalized;
        public static readonly Vector3 SideLight = new Vector3(-0.40f, 0.80f, 0.45f).normalized;

        public int Size { get; }
        public byte[] Pixels { get; }

        public CanopyCanvas(int size)
        {
            Size = size;
            Pixels = new byte[size * size * 4];
        }

        /// <summary>Coordenada 0..1 del centro del píxel.</summary>
        public float ToUv(int pixel) => (pixel + 0.5f) / Size;

        public void Put(int x, int y, Color color, float alpha = 1f)
        {
            int i = (y * Size + x) * 4;
            Pixels[i] = ToByte(color.r);
            Pixels[i + 1] = ToByte(color.g);
            Pixels[i + 2] = ToByte(color.b);
            Pixels[i + 3] = (byte)(alpha * 255f);
        }

        /// <summary>Alfa con borde suavizado de ~1 píxel (distancia al borde en unidades de UV).</summary>
        public float EdgeAlpha(float edge) => Mathf.Clamp01(edge * Size * 1.5f);

        private static byte ToByte(float c) => (byte)Mathf.Clamp((int)(c * 255f + 0.5f), 0, 255);
    }
}
