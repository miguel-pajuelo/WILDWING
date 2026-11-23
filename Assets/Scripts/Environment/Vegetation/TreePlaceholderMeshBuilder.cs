using System.Collections.Generic;
using UnityEngine;

namespace Wildwing.Environment.Vegetation
{
    /// <summary>
    /// Generador procedural de mallas ultra-ligeras para los árboles placeholder en el editor.
    /// Crea siluetas low-poly (árbol frondoso y pino) de solo ~40 triángulos por árbol,
    /// sin transparencias ni sobrecoste de submallas.
    /// </summary>
    public static class TreePlaceholderMeshBuilder
    {
        public static Mesh BuildLowPolyTree(bool isPine = false)
        {
            Mesh mesh = new Mesh { name = isPine ? "TreePlaceholder_Pine" : "TreePlaceholder_Deciduous" };

            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var colors = new List<Color>();
            var triangles = new List<int>();

            int sides = 6;
            float trunkRadius = 0.28f;
            float trunkHeight = 1.8f;
            Color trunkColor = new Color(0.42f, 0.28f, 0.16f); // Marrón tronco

            int trunkBaseIdx = vertices.Count;
            for (int i = 0; i < sides; i++)
            {
                float angle = i * Mathf.PI * 2f / sides;
                float x = Mathf.Cos(angle) * trunkRadius;
                float z = Mathf.Sin(angle) * trunkRadius;

                vertices.Add(new Vector3(x, 0f, z));
                normals.Add(new Vector3(x, 0f, z).normalized);
                uvs.Add(new Vector2((float)i / sides, 0f));
                colors.Add(trunkColor);

                vertices.Add(new Vector3(x, trunkHeight, z));
                normals.Add(new Vector3(x, 0f, z).normalized);
                uvs.Add(new Vector2((float)i / sides, 1f));
                colors.Add(trunkColor);
            }

            for (int i = 0; i < sides; i++)
            {
                int next = (i + 1) % sides;
                int b0 = trunkBaseIdx + i * 2;
                int t0 = trunkBaseIdx + i * 2 + 1;
                int b1 = trunkBaseIdx + next * 2;
                int t1 = trunkBaseIdx + next * 2 + 1;

                triangles.Add(b0); triangles.Add(t0); triangles.Add(t1);
                triangles.Add(b0); triangles.Add(t1); triangles.Add(b1);
            }

            Color leafColor = isPine ? new Color(0.15f, 0.45f, 0.22f) : new Color(0.25f, 0.65f, 0.28f);

            if (isPine)
            {
                AddCone(vertices, normals, uvs, colors, triangles, sides, 1.4f, 1.8f, 4.5f, leafColor);
                AddCone(vertices, normals, uvs, colors, triangles, sides, 2.8f, 1.4f, 6.2f, leafColor * 1.05f);
                AddCone(vertices, normals, uvs, colors, triangles, sides, 4.5f, 1.0f, 7.8f, leafColor * 1.1f);
            }
            else
            {
                AddCone(vertices, normals, uvs, colors, triangles, sides, 1.2f, 2.2f, 4.6f, leafColor);
                AddCone(vertices, normals, uvs, colors, triangles, sides, 2.6f, 1.7f, 6.2f, leafColor * 1.08f);
            }

            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetColors(colors);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        private static void AddCone(List<Vector3> vertices, List<Vector3> normals, List<Vector2> uvs, List<Color> colors,
                                    List<int> triangles, int sides, float baseY, float radius, float topY, Color color)
        {
            int baseIdx = vertices.Count;
            Vector3 apex = new Vector3(0f, topY, 0f);

            for (int i = 0; i < sides; i++)
            {
                float angle = i * Mathf.PI * 2f / sides;
                float x = Mathf.Cos(angle) * radius;
                float z = Mathf.Sin(angle) * radius;

                Vector3 pos = new Vector3(x, baseY, z);
                Vector3 normal = (pos - new Vector3(0, baseY, 0)).normalized + Vector3.up * 0.3f;
                vertices.Add(pos);
                normals.Add(normal.normalized);
                uvs.Add(new Vector2((float)i / sides, 0f));
                colors.Add(color);
            }

            int apexIdx = vertices.Count;
            vertices.Add(apex);
            normals.Add(Vector3.up);
            uvs.Add(new Vector2(0.5f, 1f));
            colors.Add(color);

            for (int i = 0; i < sides; i++)
            {
                int next = (i + 1) % sides;
                triangles.Add(baseIdx + i);
                triangles.Add(apexIdx);
                triangles.Add(baseIdx + next);
            }

            int centerIdx = vertices.Count;
            vertices.Add(new Vector3(0f, baseY, 0f));
            normals.Add(Vector3.down);
            uvs.Add(new Vector2(0.5f, 0.5f));
            colors.Add(color * 0.7f);

            for (int i = 0; i < sides; i++)
            {
                int next = (i + 1) % sides;
                triangles.Add(centerIdx);
                triangles.Add(baseIdx + next);
                triangles.Add(baseIdx + i);
            }
        }
    }
}
