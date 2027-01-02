using UnityEngine;

namespace Wildwing.Environment.Vegetation
{
    /// <summary>
    /// Árbol lejano = dos imágenes 2D con recorte alfa (4 triángulos):
    ///  - Copa vista desde arriba, tumbada a la altura de la copa (lo que más se ve volando).
    ///  - Silueta lateral vertical que se orienta hacia la cámara cada fotograma (billboard).
    /// </summary>
    public class TreeImpostor
    {
        public const int Triangles = 4;

        public Mesh TopMesh { get; }
        public Material TopMaterial { get; }
        public Mesh SideMesh { get; }
        public Material SideMaterial { get; }
        /// <summary>true = foto del modelo real; false = imagen pintada de respaldo.</summary>
        public bool IsPhoto { get; }

        public TreeImpostor(Mesh topMesh, Material topMaterial, Mesh sideMesh, Material sideMaterial, bool isPhoto)
        {
            TopMesh = topMesh;
            TopMaterial = topMaterial;
            SideMesh = sideMesh;
            SideMaterial = sideMaterial;
            IsPhoto = isPhoto;
        }
    }
}
