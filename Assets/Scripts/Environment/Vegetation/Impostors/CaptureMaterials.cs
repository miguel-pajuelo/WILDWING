using System.Collections.Generic;
using UnityEngine;

namespace Wildwing.Environment.Vegetation
{
    /// <summary>Materiales sin iluminación para la foto, con la textura, el tinte y el recorte alfa de los originales.</summary>
    public class CaptureMaterials
    {
        private const string TemplatePath = "WildwingFX/WW_CutoutUnlit";

        private readonly RuntimeAssets assets;
        private readonly Dictionary<Material, Material> cache = new Dictionary<Material, Material>();
        private Material template;

        public CaptureMaterials(RuntimeAssets assets) => this.assets = assets;

        /// <summary>Versión para la foto de un material de la planta (blanca si no tiene), o null si falta la plantilla.</summary>
        public Material For(Material source)
        {
            if (source == null) return White();
            if (cache.TryGetValue(source, out Material cached)) return cached;

            Material m = CreateFromTemplate();
            if (m == null) return null;

            UrpMaterialUtil.SetTexture(m, PlantMaterials.BaseTexture(source));
            UrpMaterialUtil.SetColor(m, PlantMaterials.BaseTint(source));
            SetAlphaClip(m, PlantMaterials.IsAlphaClipped(source));
            if (m.HasProperty("_Cutoff")) m.SetFloat("_Cutoff", source.HasProperty("_Cutoff") ? source.GetFloat("_Cutoff") : 0.5f);
            cache[source] = m;
            return m;
        }

        public Material White()
        {
            Material m = CreateFromTemplate();
            if (m == null) return null;

            UrpMaterialUtil.SetTexture(m, Texture2D.whiteTexture);
            UrpMaterialUtil.SetColor(m, Color.white);
            SetAlphaClip(m, false);
            return m;
        }

        private Material CreateFromTemplate()
        {
            if (template == null) template = Resources.Load<Material>(TemplatePath);
            if (template == null) return null;

            Material m = assets.Own(new Material(template) { name = "ImpostorCapture" });
            if (m.HasProperty("_Cull")) m.SetFloat("_Cull", 0f); // las hojas son planos de doble cara
            return m;
        }

        private static void SetAlphaClip(Material m, bool clip)
        {
            if (m.HasProperty("_AlphaClip")) m.SetFloat("_AlphaClip", clip ? 1f : 0f);
            if (clip) m.EnableKeyword("_ALPHATEST_ON"); else m.DisableKeyword("_ALPHATEST_ON");
        }
    }
}
