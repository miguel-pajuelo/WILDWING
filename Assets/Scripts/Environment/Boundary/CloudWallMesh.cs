using UnityEngine;

namespace Wildwing.Environment
{
    /// <summary>
    /// Malla del banco de nubes que tapa el vacío de alrededor del mapa: dos paredes verticales y circulares, una dentro de
    /// otra, para que tenga algo de profundidad.
    /// </summary>
    public static class CloudWallMesh
    {
        private const int Segments = 128;
        private const int RowLength = Segments + 1;
        private const float WallGap = 80f; // entre una pared y otra (m)

        /// <summary>El centro de la malla es el del mapa.</summary>
        public static Mesh Build(float radius, float bottom, float top)
        {
            var vertices = new Vector3[RowLength * 4];
            var normals = new Vector3[RowLength * 4];
            var uvs = new Vector2[RowLength * 4];
            var triangles = new int[Segments * 2 * 6];
            AddWall(0, radius - WallGap);
            AddWall(1, radius);

            var mesh = new Mesh { name = "CloudWall", vertices = vertices, uv = uvs, normals = normals, triangles = triangles };
            mesh.RecalculateBounds();
            return mesh;

            void AddWall(int wall, float wallRadius)
            {
                int lower = wall * 2 * RowLength, upper = lower + RowLength;
                for (int i = 0; i <= Segments; i++)
                {
                    float around = (float)i / Segments, angle = around * Mathf.PI * 2f;
                    var outwards = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                    vertices[lower + i] = outwards * wallRadius + Vector3.up * bottom;
                    vertices[upper + i] = outwards * wallRadius + Vector3.up * top;
                    normals[lower + i] = normals[upper + i] = -outwards;
                    uvs[lower + i] = new Vector2(around * 12f, 0f);
                    uvs[upper + i] = new Vector2(around * 12f, 1f);
                }

                int t = wall * Segments * 6;
                for (int i = 0; i < Segments; i++)
                {
                    triangles[t++] = lower + i; triangles[t++] = upper + i; triangles[t++] = lower + i + 1;
                    triangles[t++] = lower + i + 1; triangles[t++] = upper + i; triangles[t++] = upper + i + 1;
                }
            }
        }
    }
}
