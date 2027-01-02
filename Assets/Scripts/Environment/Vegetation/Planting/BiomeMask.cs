using UnityEngine;

namespace Wildwing.Environment.Vegetation
{
    /// <summary>Máscara de color pintada sobre el terreno: dice dónde hay roca y dónde cauce de río.</summary>
    public class BiomeMask
    {
        private readonly VegetationConfig config;
        private readonly int resolution;
        private readonly Color32[] pixels; // null = sin máscara

        public BiomeMask(VegetationConfig config)
        {
            this.config = config;
            resolution = Mathf.Clamp(config.maskResolution, 64, 2048);
            if (config.biomeMask != null) pixels = TextureReader.Read(config.biomeMask, resolution);
        }

        /// <summary>Cuánta roca hay (0..1) en un punto (coordenadas 0..1 del terreno). Devuelve false si es cauce de río.</summary>
        public bool TryGetRock(float u, float v, out float rock)
        {
            rock = 0f;
            if (pixels == null) return true;

            int x = Mathf.Clamp((int)(u * resolution), 0, resolution - 1);
            int y = Mathf.Clamp((int)(v * resolution), 0, resolution - 1);
            Color32 c = pixels[y * resolution + x];
            float r = c.r / 255f, g = c.g / 255f, b = c.b / 255f;
            if (b - r > config.waterColorThreshold) return false;

            rock = Mathf.InverseLerp(config.rockColorStart, config.rockColorFull, r - g);
            return true;
        }
    }
}
