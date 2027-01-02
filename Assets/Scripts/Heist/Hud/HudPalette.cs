using UnityEngine;

namespace Wildwing.Heist
{
    /// <summary>Colores comunes a toda la interfaz.</summary>
    public static class HudPalette
    {
        public static readonly Color Panel = new Color(0.05f, 0.07f, 0.1f, 0.72f);
        public static readonly Color Gold = new Color(1f, 0.82f, 0.3f);
        public static readonly Color Danger = new Color(1f, 0.25f, 0.2f);
        public static readonly Color Calm = new Color(0.8f, 0.85f, 0.9f);

        public static Color Fade(Color color, float visibility)
        {
            color.a *= Mathf.Clamp01(visibility);
            return color;
        }
    }
}
