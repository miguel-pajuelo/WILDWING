using UnityEngine;
using UnityEngine.Rendering;

namespace Wildwing.Environment.Vegetation
{
    /// <summary>
    /// Monta el impostor de cada árbol: consigue las dos imágenes, les hace su material y las pone en sus planos.
    ///
    /// Las imágenes son FOTOS del propio modelo 3D (mismas texturas de hoja y corteza) tomadas al arrancar con una
    /// cámara ortográfica, para que al acercarse el cambio a la malla real sea casi imperceptible.
    /// Si la captura falla en algún equipo, se usan imágenes pintadas por CPU (ICanopyPainter) como respaldo.
    /// </summary>
    public class TreeImpostorFactory
    {
        private static readonly string[] UnusedMaps = { "_BumpMap", "_MetallicGlossMap", "_SpecGlossMap", "_OcclusionMap", "_EmissionMap" };

        private readonly VegetationConfig config;
        private readonly RuntimeAssets assets;
        private readonly TreePhotographer photographer;

        public TreeImpostorFactory(VegetationConfig config, RuntimeAssets assets)
        {
            this.config = config;
            this.assets = assets;
            photographer = new TreePhotographer(assets);
        }

        /// <summary>Devuelve null si el árbol no tiene ningún material del que partir.</summary>
        public TreeImpostor Create(PlantModel tree, int modelIndex)
        {
            FindMaterials(tree, out Material foliage, out Material trunk);
            if (foliage == null && trunk == null) return null;

            Color leaf = PlantMaterials.AverageColor(foliage != null ? foliage : trunk);
            Color bark = PlantMaterials.AverageColor(trunk != null ? trunk : foliage);
            int size = Mathf.ClosestPowerOfTwo(Mathf.Clamp(config.impostorResolution, 32, 512));

            byte[] top = photographer.Photograph(tree, ImpostorView.Top, size, leaf);
            byte[] side = top != null ? photographer.Photograph(tree, ImpostorView.Side, size, leaf) : null;
            bool isPhoto = top != null && side != null;
            if (!isPhoto)
            {
                ICanopyPainter painter = PainterFor(tree.Kind);
                int seed = config.seed * 31 + modelIndex * 7919;
                top = painter.PaintTop(size, leaf, seed);
                side = painter.PaintSide(size, leaf, bark, seed);
            }

            Material template = trunk != null ? trunk : foliage;
            Bounds b = tree.LocalBounds;
            float radius = Mathf.Max(b.extents.x, b.extents.z);
            float crownHeight = b.min.y + b.size.y * (tree.Kind == VegetationKind.Conifer ? 0.55f : 0.78f);
            return new TreeImpostor(
                assets.Own(ImpostorQuads.Top(new Vector3(b.center.x, crownHeight, b.center.z), radius)),
                CreateMaterial(template, ImpostorTexture.Create(top, size, "ImpostorTop")),
                assets.Own(ImpostorQuads.Side(radius, b.min.y, b.max.y)),
                CreateMaterial(template, ImpostorTexture.Create(side, size, "ImpostorSide")),
                isPhoto);
        }

        private static ICanopyPainter PainterFor(VegetationKind kind) =>
            kind == VegetationKind.Conifer ? new ConiferPainter() : new BroadleafPainter();

        private static void FindMaterials(PlantModel tree, out Material foliage, out Material trunk)
        {
            foliage = trunk = null;
            foreach (PlantPart part in tree.Parts)
                foreach (Material m in part.Materials)
                {
                    if (m == null) continue;
                    if (PlantMaterials.IsAlphaClipped(m)) { if (foliage == null) foliage = m; }
                    else if (trunk == null) trunk = m;
                }
        }

        /// <summary>Material URP Lit con recorte alfa y doble cara, a partir de un material del propio pack.</summary>
        private Material CreateMaterial(Material template, Texture2D texture)
        {
            assets.Own(texture);
            Material m = assets.Own(new Material(template) { name = template.name + " Impostor", enableInstancing = true });
            foreach (string map in UnusedMaps)
                if (m.HasProperty(map)) m.SetTexture(map, null);
            m.DisableKeyword("_NORMALMAP");
            m.DisableKeyword("_METALLICSPECGLOSSMAP");
            m.DisableKeyword("_OCCLUSIONMAP");
            m.DisableKeyword("_EMISSION");

            Color tint = Color.white * config.farColorMultiplier;
            tint.a = 1f;
            if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", texture);
            if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", texture);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", tint);
            if (m.HasProperty("_Color")) m.SetColor("_Color", tint);

            if (m.HasProperty("_Surface")) m.SetFloat("_Surface", 0f);
            if (m.HasProperty("_AlphaClip")) m.SetFloat("_AlphaClip", 1f);
            if (m.HasProperty("_Cutoff")) m.SetFloat("_Cutoff", 0.5f);
            m.EnableKeyword("_ALPHATEST_ON");
            if (m.HasProperty("_Cull")) m.SetFloat("_Cull", 0f); // doble cara
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0f);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0f);
            m.SetOverrideTag("RenderType", "TransparentCutout");
            m.renderQueue = (int)RenderQueue.AlphaTest;
            return m;
        }
    }
}
