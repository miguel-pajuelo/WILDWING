using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Crea materiales Unlit transparentes de URP desde código de forma fiable.
///
/// En URP no basta con poner "_Surface = 1": la transparencia depende del keyword
/// _SURFACE_TYPE_TRANSPARENT y de los estados de mezcla (_SrcBlend/_DstBlend/_ZWrite).
/// Además, Shader.Find puede devolver null en una build si ningún material incluido usa ese shader;
/// por eso se parte de las plantillas de Resources/WildwingFX, que obligan a incluirlo.
/// </summary>
public static class UrpMaterialUtil
{
    private const string UnlitTemplate = "WildwingFX/WW_TransparentUnlit";
    private const string ParticleTemplate = "WildwingFX/WW_ParticleUnlit";

    /// <summary>Material Unlit transparente (alpha blending) para mallas.</summary>
    public static Material CreateTransparentUnlit(Color color, Texture texture = null) =>
        Create(UnlitTemplate, "Universal Render Pipeline/Unlit", color, texture);

    /// <summary>Material de partículas Unlit transparente (alpha blending).</summary>
    public static Material CreateTransparentParticle(Color color, Texture texture = null) =>
        Create(ParticleTemplate, "Universal Render Pipeline/Particles/Unlit", color, texture);

    private static Material Create(string templatePath, string shaderName, Color color, Texture texture)
    {
        Material template = Resources.Load<Material>(templatePath);
        Material mat;
        if (template != null)
        {
            mat = new Material(template);
        }
        else
        {
            Shader shader = Shader.Find(shaderName);
            if (shader == null) shader = Shader.Find("Sprites/Default");
            if (shader == null)
            {
                Debug.LogError($"UrpMaterialUtil: no se encuentra el shader '{shaderName}' ni la plantilla '{templatePath}'.");
                return null;
            }
            mat = new Material(shader);
        }

        MakeTransparent(mat);
        SetColor(mat, color);
        if (texture != null) SetTexture(mat, texture);
        return mat;
    }

    /// <summary>Configura un material URP (Unlit/Lit/Particles) como transparente con alpha blending.</summary>
    public static void MakeTransparent(Material mat)
    {
        if (mat == null) return;
        SetFloatIfExists(mat, "_Surface", 1f);   // Transparent
        SetFloatIfExists(mat, "_Blend", 0f);     // Alpha
        SetFloatIfExists(mat, "_SrcBlend", (float)BlendMode.SrcAlpha);
        SetFloatIfExists(mat, "_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        SetFloatIfExists(mat, "_SrcBlendAlpha", (float)BlendMode.One);
        SetFloatIfExists(mat, "_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
        SetFloatIfExists(mat, "_ZWrite", 0f);
        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.SetOverrideTag("RenderType", "Transparent");
        mat.SetShaderPassEnabled("DepthOnly", false);
        mat.SetShaderPassEnabled("ShadowCaster", false);
        mat.renderQueue = (int)RenderQueue.Transparent;
    }

    public static void SetColor(Material mat, Color color)
    {
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
    }

    public static void SetTexture(Material mat, Texture texture)
    {
        if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", texture);
        if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", texture);
    }

    private static void SetFloatIfExists(Material mat, string property, float value)
    {
        if (mat.HasProperty(property)) mat.SetFloat(property, value);
    }
}
