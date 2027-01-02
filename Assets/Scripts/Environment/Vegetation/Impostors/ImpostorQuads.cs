using UnityEngine;

namespace Wildwing.Environment.Vegetation
{
    /// <summary>Los dos planos del impostor, en espacio local del árbol.</summary>
    public static class ImpostorQuads
    {
        private static readonly Vector2[] Uvs = { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f) };
        private static readonly int[] Triangles = { 0, 2, 1, 0, 3, 2 };

        /// <summary>Plano horizontal (copa vista desde arriba).</summary>
        public static Mesh Top(Vector3 center, float radius) => Build("ImpostorTopQuad", new[]
        {
            center + new Vector3(-radius, 0f, -radius), center + new Vector3(radius, 0f, -radius),
            center + new Vector3(radius, 0f, radius),   center + new Vector3(-radius, 0f, radius)
        }, Vector3.up);

        /// <summary>Plano vertical (silueta lateral) apoyado en la base; se orienta a la cámara cada fotograma.</summary>
        public static Mesh Side(float radius, float yMin, float yMax) => Build("ImpostorSideQuad", new[]
        {
            new Vector3(-radius, yMin, 0f), new Vector3(radius, yMin, 0f),
            new Vector3(radius, yMax, 0f),  new Vector3(-radius, yMax, 0f)
        }, new Vector3(0f, 0.5f, -0.87f).normalized); // algo inclinada hacia arriba: recibe luz del sol como una copa, no como una pared

        private static Mesh Build(string name, Vector3[] vertices, Vector3 normal)
        {
            Mesh mesh = new Mesh { name = name };
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, Uvs);
            mesh.SetNormals(new[] { normal, normal, normal, normal });
            mesh.SetTriangles(Triangles, 0);
            mesh.RecalculateBounds();
            mesh.UploadMeshData(true);
            return mesh;
        }
    }
}
