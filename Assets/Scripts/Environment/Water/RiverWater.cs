using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Wildwing.Environment
{
    /// <summary>El agua que se ve: una cinta de malla por río y el material que comparten. Hay que llamar a Dispose para liberarlos.</summary>
    [Serializable]
    public sealed class RiverWater : IDisposable
    {
        private const int Across = 5;             // vértices de orilla a orilla
        private const float WidthFactor = 1.15f;  // los bordes se meten bajo la orilla: sin cantos visibles

        // Serializado para sobrevivir a una recompilación durante Play.
        [SerializeField] private Material material;
        [SerializeField] private List<Mesh> meshes = new List<Mesh>();

        /// <summary>
        /// Copia del material de agua del lago (mismo aspecto) con menos espuma de orilla: el lago la pinta hasta 3 m de
        /// profundidad y un río de 1,5 m quedaría blanco de orilla a orilla.
        /// </summary>
        public void CreateMaterial(RiverConfig config)
        {
            Shader shader = Shader.Find("Wildwing/URP_StylizedWater");
            material = shader != null
                ? new Material(shader)
                : UrpMaterialUtil.CreateTransparentUnlit(new Color(0.16f, 0.45f, 0.6f, 0.8f));
            if (material == null) return;
            material.name = "River Water";
            if (material.HasProperty("_FoamDistance")) material.SetFloat("_FoamDistance", config.foamDistance);
            if (material.HasProperty("_DepthDistance")) material.SetFloat("_DepthDistance", config.depthDistance);
        }

        public void CreateRiver(River river, string name, Transform parent)
        {
            Vector3 center = Vector3.zero;
            foreach (Vector3 point in river.Points) center += point;
            center /= Mathf.Max(1, river.Points.Count);

            Mesh mesh = BuildMesh(river, center);
            mesh.name = name;
            meshes.Add(mesh);

            var go = new GameObject(name) { layer = parent.gameObject.layer };
            go.transform.SetParent(parent, false);
            go.transform.position = center;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }

        public void Dispose()
        {
            if (material != null) Object.Destroy(material);
            foreach (Mesh mesh in meshes) if (mesh != null) Object.Destroy(mesh);
            meshes.Clear();
        }

        /// <summary>Una fila de vértices de orilla a orilla en cada punto del río, unida con la anterior.</summary>
        private static Mesh BuildMesh(River river, Vector3 center)
        {
            List<Vector3> points = river.Points;
            var vertices = new List<Vector3>(points.Count * Across);
            var uvs = new List<Vector2>(points.Count * Across);
            var normals = new List<Vector3>(points.Count * Across);
            var triangles = new List<int>((points.Count - 1) * (Across - 1) * 6);

            float along = 0f;
            for (int i = 0; i < points.Count; i++)
            {
                Vector3 point = points[i];
                if (i > 0) along += Vector2.Distance(new Vector2(point.x, point.z), new Vector2(points[i - 1].x, points[i - 1].z));
                Vector3 forward = points[Mathf.Min(i + 1, points.Count - 1)] - points[Mathf.Max(i - 1, 0)];
                forward.y = 0f;
                forward = forward.sqrMagnitude > 1e-6f ? forward.normalized : Vector3.forward;
                Vector3 right = Vector3.Cross(Vector3.up, forward);
                float half = river.HalfWidths[i] * WidthFactor;

                for (int j = 0; j < Across; j++)
                {
                    float u = j / (float)(Across - 1);
                    vertices.Add(point + right * Mathf.Lerp(-half, half, u) - center);
                    uvs.Add(new Vector2(u, along * 0.05f));
                    normals.Add(Vector3.up);
                }
                if (i > 0) JoinRows(triangles, (i - 1) * Across, i * Across);
            }

            var mesh = new Mesh();
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uvs);
            mesh.SetNormals(normals);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        private static void JoinRows(List<int> triangles, int row, int next)
        {
            for (int j = 0; j < Across - 1; j++)
            {
                triangles.Add(row + j); triangles.Add(next + j); triangles.Add(next + j + 1);
                triangles.Add(row + j); triangles.Add(next + j + 1); triangles.Add(row + j + 1);
            }
        }
    }
}
