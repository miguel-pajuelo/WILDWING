using System.Collections.Generic;
using UnityEngine;

namespace Wildwing.Environment.Vegetation
{
    /// <summary>Una malla de la planta (tronco, copa...) con sus materiales y el nivel Mesh LOD que usa en cada detalle.</summary>
    public class PlantPart
    {
        public const int DetailLevels = 3;            // alto, medio, bajo
        public const int ShadowDetail = DetailLevels; // nivel extra, solo para el mapa de sombras

        // Fracción de triángulos que se busca en cada detalle (se elige el nivel Mesh LOD que la cumple).
        // Solo se simplifican la corteza y las ramas, que son la mayor parte de los triángulos y casi no se ven bajo las
        // hojas. En las hojas, simplificar es quitar hojas: la copa clarea y se nota, así que se dibujan siempre enteras.
        private static readonly float[] WoodDetail = { 1f, 0.5f, 0.25f, 0.13f };
        private static readonly float[] FoliageDetail = { 1f, 1f, 1f, 1f };

        private readonly int[] lodByDetail = new int[DetailLevels + 1];
        private readonly int[] trianglesByDetail = new int[DetailLevels + 1];

        public Mesh Mesh { get; }
        /// <summary>Uno por submalla.</summary>
        public Material[] Materials { get; }
        /// <summary>Posición relativa a la raíz del prefab.</summary>
        public Matrix4x4 Local { get; }
        public bool IsAtRoot { get; }
        public Bounds LocalBounds => Local.TransformBounds(Mesh.bounds);

        public PlantPart(Mesh mesh, Material[] materials, Matrix4x4 local)
        {
            Mesh = mesh;
            Materials = materials;
            Local = local;
            IsAtRoot = local.IsNearIdentity();
            ChooseMeshLods();
        }

        public int MeshLod(int detail) => lodByDetail[detail];
        public int Triangles(int detail) => trianglesByDetail[detail];

        /// <summary>
        /// Los niveles los genera Unity al importar el FBX ("Generate Mesh LODs"); si una malla no los tiene, siempre se
        /// dibuja entera.
        /// </summary>
        private void ChooseMeshLods()
        {
            float[] fraction = PlantMaterials.IsFoliage(Materials[0]) ? FoliageDetail : WoodDetail;
            var ranges = new List<MeshLodRange>();
            int full = TrianglesAtLod(0, ranges);
            for (int detail = 0; detail <= ShadowDetail; detail++)
            {
                int lod = 0;
                while (lod + 1 < Mesh.lodCount && TrianglesAtLod(lod, ranges) > full * fraction[detail]) lod++;
                lodByDetail[detail] = lod;
                trianglesByDetail[detail] = TrianglesAtLod(lod, ranges);
            }
        }

        private int TrianglesAtLod(int lod, List<MeshLodRange> ranges)
        {
            uint indices = 0;
            for (int sub = 0; sub < Mesh.subMeshCount; sub++)
            {
                Mesh.GetLods(ranges, sub);
                if (ranges.Count > 0) indices += ranges[Mathf.Min(lod, ranges.Count - 1)].indexCount;
            }
            return (int)(indices / 3);
        }
    }
}
