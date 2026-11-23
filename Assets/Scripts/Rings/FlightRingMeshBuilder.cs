using UnityEngine;

namespace Wildwing.Rings
{
    /// <summary>
    /// Generador procedural de geometrías para los aros de vuelo (Torus 3D y disco interior de energía).
    /// Genera mallas suaves con normales perfectas y UVs para URP.
    /// </summary>
    public static class FlightRingMeshBuilder
    {
        private static Mesh cachedTorusMesh;
        private static float cachedTorusRadius = -1f;
        private static float cachedTorusTube = -1f;

        private static Mesh cachedInnerDiscMesh;
        private static float cachedInnerRadius = -1f;

        /// <summary>
        /// Obtiene o genera una malla toroidal 3D con orientación frontal hacia +Z.
        /// Modelo a 10m de radio (diámetro 20m) y tubo 0.6m.
        /// </summary>
        public static Mesh GetOrCreateTorusMesh(float ringRadius = 10.0f, float tubeRadius = 0.6f, int radialSegments = 36, int tubularSegments = 16)
        {
            if (cachedTorusMesh != null && Mathf.Approximately(cachedTorusRadius, ringRadius) && Mathf.Approximately(cachedTorusTube, tubeRadius))
            {
                return cachedTorusMesh;
            }

            cachedTorusRadius = ringRadius;
            cachedTorusTube = tubeRadius;
            cachedTorusMesh = BuildTorusMesh(ringRadius, tubeRadius, radialSegments, tubularSegments);
            return cachedTorusMesh;
        }

        /// <summary>
        /// Genera una malla toroidal 3D centrada en (0,0,0) en el plano XY, con la abertura orientada hacia +Z.
        /// </summary>
        public static Mesh BuildTorusMesh(float ringRadius = 10.0f, float tubeRadius = 0.6f, int radialSegments = 36, int tubularSegments = 16)
        {
            Mesh mesh = new Mesh { name = "FlightRing_Torus" };

            int vertCount = (radialSegments + 1) * (tubularSegments + 1);
            Vector3[] vertices = new Vector3[vertCount];
            Vector3[] normals = new Vector3[vertCount];
            Vector2[] uvs = new Vector2[vertCount];
            int[] triangles = new int[radialSegments * tubularSegments * 6];

            int vIdx = 0;
            for (int i = 0; i <= radialSegments; i++)
            {
                float u = (float)i / radialSegments * Mathf.PI * 2f;
                float cosU = Mathf.Cos(u);
                float sinU = Mathf.Sin(u);

                // Centro del tubo en el ángulo u (plano XY)
                Vector3 center = new Vector3(cosU * ringRadius, sinU * ringRadius, 0f);
                // Vector radial desde el centro del aro hacia afuera
                Vector3 radialDir = new Vector3(cosU, sinU, 0f);
                // Normal del plano del aro (+Z)
                Vector3 normalZ = Vector3.forward;

                for (int j = 0; j <= tubularSegments; j++)
                {
                    float v = (float)j / tubularSegments * Mathf.PI * 2f;
                    float cosV = Mathf.Cos(v);
                    float sinV = Mathf.Sin(v);

                    Vector3 normal = cosV * radialDir + sinV * normalZ;
                    Vector3 pos = center + normal * tubeRadius;

                    vertices[vIdx] = pos;
                    normals[vIdx] = normal;
                    uvs[vIdx] = new Vector2((float)i / radialSegments * 4f, (float)j / tubularSegments);
                    vIdx++;
                }
            }

            int tIdx = 0;
            for (int i = 0; i < radialSegments; i++)
            {
                for (int j = 0; j < tubularSegments; j++)
                {
                    int current = i * (tubularSegments + 1) + j;
                    int next = (i + 1) * (tubularSegments + 1) + j;

                    triangles[tIdx++] = current;
                    triangles[tIdx++] = next;
                    triangles[tIdx++] = next + 1;

                    triangles[tIdx++] = current;
                    triangles[tIdx++] = next + 1;
                    triangles[tIdx++] = current + 1;
                }
            }

            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.uv = uvs;
            mesh.triangles = triangles;
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>
        /// Disco circular semi-transparente para el interior del aro (campo de energía).
        /// Radio por defecto 9.5m para aro de 10m.
        /// </summary>
        public static Mesh GetOrCreateInnerDiscMesh(float radius = 9.5f, int segments = 32)
        {
            if (cachedInnerDiscMesh != null && Mathf.Approximately(cachedInnerRadius, radius))
            {
                return cachedInnerDiscMesh;
            }

            cachedInnerRadius = radius;
            cachedInnerDiscMesh = BuildInnerDiscMesh(radius, segments);
            return cachedInnerDiscMesh;
        }

        public static Mesh BuildInnerDiscMesh(float radius = 9.5f, int segments = 32)
        {
            Mesh mesh = new Mesh { name = "FlightRing_InnerDisc" };
            Vector3[] vertices = new Vector3[segments + 1];
            Vector2[] uvs = new Vector2[segments + 1];
            int[] triangles = new int[segments * 6];

            vertices[0] = Vector3.zero;
            uvs[0] = new Vector2(0.5f, 0.5f);

            for (int i = 0; i < segments; i++)
            {
                float angle = (float)i / segments * Mathf.PI * 2f;
                float x = Mathf.Cos(angle) * radius;
                float y = Mathf.Sin(angle) * radius;
                vertices[i + 1] = new Vector3(x, y, 0f);
                uvs[i + 1] = new Vector2((x / radius + 1f) * 0.5f, (y / radius + 1f) * 0.5f);
            }

            int tIdx = 0;
            // Cara frontal
            for (int i = 0; i < segments; i++)
            {
                int next = (i + 1) % segments;
                triangles[tIdx++] = 0;
                triangles[tIdx++] = i + 1;
                triangles[tIdx++] = next + 1;
            }
            // Cara trasera
            for (int i = 0; i < segments; i++)
            {
                int next = (i + 1) % segments;
                triangles[tIdx++] = 0;
                triangles[tIdx++] = next + 1;
                triangles[tIdx++] = i + 1;
            }

            mesh.vertices = vertices;
            mesh.uv = uvs;
            mesh.triangles = triangles;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
