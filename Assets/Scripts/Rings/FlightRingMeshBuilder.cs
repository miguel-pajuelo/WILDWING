using UnityEngine;

namespace Wildwing.Rings
{
    /// <summary>Mallas de los aros: el tubo y el disco interior, en el plano XY. Todos los aros del mismo tamaño comparten la misma.</summary>
    public static class FlightRingMeshBuilder
    {
        private const int RadialSegments = 36;
        private const int TubularSegments = 16;
        private const int DiscSegments = 32;

        private static Mesh torus;
        private static Vector2 torusSize;
        private static Mesh disc;
        private static float discRadius;

        public static Mesh GetTorus(float ringRadius, float tubeRadius)
        {
            var size = new Vector2(ringRadius, tubeRadius);
            if (torus != null && torusSize == size) return torus;
            torusSize = size;
            return torus = BuildTorus(ringRadius, tubeRadius);
        }

        public static Mesh GetDisc(float radius)
        {
            if (disc != null && Mathf.Approximately(discRadius, radius)) return disc;
            discRadius = radius;
            return disc = BuildDisc(radius);
        }

        private static Mesh BuildTorus(float ringRadius, float tubeRadius)
        {
            int vertexCount = (RadialSegments + 1) * (TubularSegments + 1);
            var vertices = new Vector3[vertexCount];
            var normals = new Vector3[vertexCount];
            var uvs = new Vector2[vertexCount];
            var triangles = new int[RadialSegments * TubularSegments * 6];

            int vertex = 0;
            for (int i = 0; i <= RadialSegments; i++)
            {
                float u = (float)i / RadialSegments * Mathf.PI * 2f;
                var outwards = new Vector3(Mathf.Cos(u), Mathf.Sin(u), 0f);
                Vector3 tubeCenter = outwards * ringRadius;
                for (int j = 0; j <= TubularSegments; j++, vertex++)
                {
                    float v = (float)j / TubularSegments * Mathf.PI * 2f;
                    Vector3 normal = Mathf.Cos(v) * outwards + Mathf.Sin(v) * Vector3.forward;
                    vertices[vertex] = tubeCenter + normal * tubeRadius;
                    normals[vertex] = normal;
                    uvs[vertex] = new Vector2((float)i / RadialSegments * 4f, (float)j / TubularSegments);
                }
            }

            int index = 0;
            for (int i = 0; i < RadialSegments; i++)
            {
                for (int j = 0; j < TubularSegments; j++)
                {
                    int current = i * (TubularSegments + 1) + j;
                    int next = current + TubularSegments + 1;
                    triangles[index++] = current;
                    triangles[index++] = next;
                    triangles[index++] = next + 1;
                    triangles[index++] = current;
                    triangles[index++] = next + 1;
                    triangles[index++] = current + 1;
                }
            }

            var mesh = new Mesh { name = "FlightRing_Torus", vertices = vertices, normals = normals, uv = uvs, triangles = triangles };
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>Se ve por las dos caras.</summary>
        private static Mesh BuildDisc(float radius)
        {
            var vertices = new Vector3[DiscSegments + 1];
            var uvs = new Vector2[DiscSegments + 1];
            var triangles = new int[DiscSegments * 6];

            uvs[0] = new Vector2(0.5f, 0.5f);
            for (int i = 0; i < DiscSegments; i++)
            {
                float angle = (float)i / DiscSegments * Mathf.PI * 2f;
                var direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                vertices[i + 1] = direction * radius;
                uvs[i + 1] = (direction + Vector2.one) * 0.5f;
            }

            for (int i = 0; i < DiscSegments; i++)
            {
                int current = i + 1, next = (i + 1) % DiscSegments + 1;
                int front = i * 3, back = (DiscSegments + i) * 3;
                triangles[front + 1] = current;
                triangles[front + 2] = next;
                triangles[back + 1] = next;
                triangles[back + 2] = current;
            }

            var mesh = new Mesh { name = "FlightRing_InnerDisc", vertices = vertices, uv = uvs, triangles = triangles };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
