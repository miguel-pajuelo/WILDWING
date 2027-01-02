using UnityEngine;

namespace Wildwing.Environment.Vegetation
{
    /// <summary>Preguntas sobre los materiales de los packs de plantas: si son hojas y de qué color son.</summary>
    public static class PlantMaterials
    {
        public static bool IsAlphaClipped(Material m) =>
            (m.HasProperty("_AlphaClip") && m.GetFloat("_AlphaClip") > 0.5f) || m.IsKeywordEnabled("_ALPHATEST_ON");

        /// <summary>Hojas = recorte alfa sin mapa de normales (las ramas del arbusto también recortan, pero sí lo llevan).</summary>
        public static bool IsFoliage(Material m) => m != null && IsAlphaClipped(m) && !m.IsKeywordEnabled("_NORMALMAP");

        public static Texture BaseTexture(Material m) => m.HasProperty("_BaseMap") ? m.GetTexture("_BaseMap") : m.mainTexture;

        public static Color BaseTint(Material m) => m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : m.color;

        /// <summary>Color medio (ponderado por alfa) de la textura base de un material, multiplicado por su tinte.</summary>
        public static Color AverageColor(Material m)
        {
            Color tint = BaseTint(m);
            Texture texture = BaseTexture(m);
            if (texture == null) return tint;

            double r = 0, g = 0, b = 0, w = 0;
            foreach (Color32 c in TextureReader.Read(texture, 32))
            {
                double a = c.a / 255.0;
                r += c.r * a; g += c.g * a; b += c.b * a; w += a;
            }
            if (w < 1e-3) return tint;
            return new Color((float)(r / w / 255.0), (float)(g / w / 255.0), (float)(b / w / 255.0), 1f) * tint;
        }
    }
}
