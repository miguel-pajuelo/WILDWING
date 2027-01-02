using System.IO;
using UnityEditor;
using UnityEngine;

namespace Wildwing.Editor
{
    /// <summary>Texturas y materiales URP Lit del modelo del nido.</summary>
    public static class NestMaterials
    {
        private const string TexturesDir = "Assets/robin-nest-free-download/textures";
        private const string MaterialsDir = "Assets/robin-nest-free-download/Materials";

        public static Material Nest => CreateOrUpdate("M_RobinsNest", "albedo", "normal", bumpScale: 1.2f, smoothness: 0.18f); // ramas secas, poco brillantes
        public static Material Eggs => CreateOrUpdate("M_RobinsEggShell", "RobinsEggShell_Albedo", "RobinsEggShell_Normal", bumpScale: 1f, smoothness: 0.65f); // cáscara satinada

        private static Material CreateOrUpdate(string name, string albedo, string normal, float bumpScale, float smoothness)
        {
            Directory.CreateDirectory(MaterialsDir);
            string path = $"{MaterialsDir}/{name}.mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(material, path);
            }

            material.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexturesDir}/{albedo}.png"));
            material.SetTexture("_BumpMap", LoadNormalMap($"{TexturesDir}/{normal}.png"));
            material.EnableKeyword("_NORMALMAP");
            material.SetFloat("_BumpScale", bumpScale);
            material.SetFloat("_Smoothness", smoothness);
            material.SetFloat("_Metallic", 0f);
            material.SetColor("_BaseColor", Color.white);
            EditorUtility.SetDirty(material);
            return material;
        }

        private static Texture2D LoadNormalMap(string path)
        {
            if (AssetImporter.GetAtPath(path) is TextureImporter importer && importer.textureType != TextureImporterType.NormalMap)
            {
                importer.textureType = TextureImporterType.NormalMap;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }
    }
}
