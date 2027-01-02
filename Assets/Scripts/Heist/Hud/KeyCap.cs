using UnityEngine;

namespace Wildwing.Heist
{
    /// <summary>Dibujo de una tecla con su nombre. Se ve igual en los controles del principio y en el menú.</summary>
    public static class KeyCap
    {
        public const float Height = 58f;

        private static readonly Color Body = new Color(0.1f, 0.13f, 0.18f, 0.9f);

        public static float WidthOf(string key) => key.Length == 1 ? Height : 34f + 17f * key.Length;

        public static void Draw(HudCanvas canvas, float x, float y, string key, Color color, float visibility = 1f)
        {
            var cap = new Rect(x, y, WidthOf(key), Height);
            Color line = HudPalette.Fade(color, visibility);
            canvas.Fill(cap, HudPalette.Fade(Body, visibility), 10f);
            canvas.Outline(cap, line, 2.5f, 10f);
            canvas.Text(cap, key, 24, line);
        }
    }
}
