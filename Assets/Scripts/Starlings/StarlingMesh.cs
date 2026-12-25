using UnityEngine;

namespace Wildwing.Starlings
{
    /// <summary>Estornino de 14 triángulos: cuerpo, cola y dos alas en punta. Se ven miles a la vez y de lejos.</summary>
    public static class StarlingMesh
    {
        // En uv.x va cuánto se mueve cada vértice al aletear (0 = cuerpo, 1 = punta del ala): lo usa el shader.
        private static readonly Vector3[] Vertices =
        {
            new Vector3(0f, 0f, 0.42f),       // 0 pico
            new Vector3(0f, 0.09f, 0.1f),     // 1 lomo
            new Vector3(0.08f, 0f, 0.08f),    // 2 costado derecho
            new Vector3(-0.08f, 0f, 0.08f),   // 3 costado izquierdo
            new Vector3(0f, -0.08f, 0.08f),   // 4 vientre
            new Vector3(0f, 0.01f, -0.25f),   // 5 base de la cola
            new Vector3(0.1f, 0.01f, -0.46f), // 6 cola derecha
            new Vector3(-0.1f, 0.01f, -0.46f),// 7 cola izquierda
            new Vector3(0.06f, 0.03f, 0.2f),  // 8 ala derecha: delante
            new Vector3(0.06f, 0.03f, -0.1f), // 9 detrás
            new Vector3(0.36f, 0.03f, 0.16f), // 10 codo
            new Vector3(0.72f, 0.03f, -0.12f),// 11 punta
            new Vector3(-0.06f, 0.03f, 0.2f), // 12 ala izquierda: delante
            new Vector3(-0.06f, 0.03f, -0.1f),// 13 detrás
            new Vector3(-0.36f, 0.03f, 0.16f),// 14 codo
            new Vector3(-0.72f, 0.03f, -0.12f),// 15 punta
        };

        private static readonly int[] Triangles =
        {
            0, 1, 2,   0, 3, 1,   0, 2, 4,   0, 4, 3,   // cabeza
            5, 2, 1,   5, 1, 3,   5, 4, 2,   5, 3, 4,   // cuerpo
            5, 7, 6,                                    // cola
            8, 10, 9,  10, 11, 9,                       // ala derecha
            12, 13, 14, 14, 13, 15,                     // ala izquierda
        };

        public static Mesh Build()
        {
            var flap = new Vector2[Vertices.Length];
            for (int i = 8; i < Vertices.Length; i++) flap[i] = new Vector2(Mathf.InverseLerp(0.06f, 0.72f, Mathf.Abs(Vertices[i].x)), 0f);

            var mesh = new Mesh { name = "Estornino", vertices = Vertices, uv = flap, triangles = Triangles };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            mesh.UploadMeshData(true);
            return mesh;
        }
    }
}
