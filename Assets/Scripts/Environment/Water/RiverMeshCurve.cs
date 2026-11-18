using System.Collections.Generic;
using UnityEngine;

namespace Wildwing.Environment
{
    [ExecuteInEditMode]
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    [AddComponentMenu("Wildwing/Environment/River Mesh Curve")]
    public class RiverMeshCurve : MonoBehaviour
    {
        [Header("Propiedades del Río")]
        [Tooltip("Anchura del cauce del río en metros.")]
        public float riverWidth = 14.0f;

        [Tooltip("Elevación ligera sobre el terreno para evitar parpadeos Z-fighting.")]
        public float heightOffset = 0.20f;

        [Tooltip("Titulado de textura a lo largo de la corriente.")]
        public float textureTiling = 0.04f;

        [Tooltip("Material de agua con corriente.")]
        public Material riverMaterial;

        [Tooltip("Terreno sobre el que se amolda la corriente.")]
        public Terrain targetTerrain;

        [Header("Colisión")]
        [Tooltip("Añade un MeshCollider (no convexo) con la forma exacta del río. " +
                 "Un collider convexo sobre una cinta sinuosa cubriría todo el valle y está limitado a 255 triángulos.")]
        public bool addCollider = false;

        [Header("Trazado del Río")]
        public List<Vector3> waypoints = new List<Vector3>();

        // Malla generada por este componente (se reutiliza en cada regeneración para no filtrar memoria).
        [SerializeField, HideInInspector] private Mesh generatedMesh;

        private MeshFilter meshFilter;
        private MeshRenderer meshRenderer;

        private void OnEnable()
        {
            if (targetTerrain == null) targetTerrain = Terrain.activeTerrain;
            if (meshFilter == null) meshFilter = GetComponent<MeshFilter>();
            if (meshRenderer == null) meshRenderer = GetComponent<MeshRenderer>();
        }

        public void GenerateMesh()
        {
            if (targetTerrain == null) targetTerrain = Terrain.activeTerrain;
            if (waypoints == null || waypoints.Count < 2) return;

            if (meshFilter == null) meshFilter = GetComponent<MeshFilter>();
            if (meshRenderer == null) meshRenderer = GetComponent<MeshRenderer>();

            // Crear o reutilizar malla
            if (generatedMesh == null) generatedMesh = new Mesh { name = "River_Ribbon_Mesh" };
            Mesh mesh = generatedMesh;
            mesh.Clear();

            // Subdividir suavemente entre puntos (spline catmull-rom)
            List<Vector3> smoothPath = GenerateSmoothPath(waypoints, 6);
            int count = smoothPath.Count;

            List<Vector3> vertices = new List<Vector3>();
            List<Vector2> uvs = new List<Vector2>();
            List<Vector3> normals = new List<Vector3>();
            List<int> triangles = new List<int>();

            float currentDistance = 0.0f;

            for (int i = 0; i < count; i++)
            {
                Vector3 current = smoothPath[i];
                if (i > 0)
                {
                    currentDistance += Vector3.Distance(smoothPath[i - 1], current);
                }

                // Dirección tangente
                Vector3 forward;
                if (i == 0) forward = (smoothPath[1] - smoothPath[0]).normalized;
                else if (i == count - 1) forward = (smoothPath[count - 1] - smoothPath[count - 2]).normalized;
                else forward = (smoothPath[i + 1] - smoothPath[i - 1]).normalized;

                forward.y = 0;
                forward.Normalize();

                Vector3 right = Vector3.Cross(Vector3.up, forward).normalized;

                // 3 vértices por sección transversal (Izquierda, Centro, Derecha)
                Vector3 posLeft = current - right * (riverWidth * 0.5f);
                Vector3 posCenter = current;
                Vector3 posRight = current + right * (riverWidth * 0.5f);

                // Adaptar altura a la superficie del terreno
                posLeft.y = GetTerrainHeight(posLeft) + heightOffset + 0.05f;
                posCenter.y = GetTerrainHeight(posCenter) + heightOffset;
                posRight.y = GetTerrainHeight(posRight) + heightOffset + 0.05f;

                // Convertir a espacio local del río
                vertices.Add(transform.InverseTransformPoint(posLeft));
                vertices.Add(transform.InverseTransformPoint(posCenter));
                vertices.Add(transform.InverseTransformPoint(posRight));

                float v = currentDistance * textureTiling;
                uvs.Add(new Vector2(0.0f, v));
                uvs.Add(new Vector2(0.5f, v));
                uvs.Add(new Vector2(1.0f, v));

                normals.Add(Vector3.up);
                normals.Add(Vector3.up);
                normals.Add(Vector3.up);

                // Triángulos para la tira de quads (2 quads por segmento transversal)
                if (i < count - 1)
                {
                    int row = i * 3;
                    int nextRow = (i + 1) * 3;

                    // Quad izquierdo: (row, nextRow, nextRow+1) y (row, nextRow+1, row+1)
                    triangles.Add(row);
                    triangles.Add(nextRow);
                    triangles.Add(nextRow + 1);

                    triangles.Add(row);
                    triangles.Add(nextRow + 1);
                    triangles.Add(row + 1);

                    // Quad derecho: (row+1, nextRow+1, nextRow+2) y (row+1, nextRow+2, row+2)
                    triangles.Add(row + 1);
                    triangles.Add(nextRow + 1);
                    triangles.Add(nextRow + 2);

                    triangles.Add(row + 1);
                    triangles.Add(nextRow + 2);
                    triangles.Add(row + 2);
                }
            }

            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uvs);
            mesh.SetNormals(normals);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();

            meshFilter.sharedMesh = mesh;

            if (riverMaterial != null)
            {
                meshRenderer.sharedMaterial = riverMaterial;
            }

            // Colisión opcional con la forma exacta del río (no convexa, no trigger).
            var col = GetComponent<MeshCollider>();
            if (addCollider)
            {
                if (col == null) col = gameObject.AddComponent<MeshCollider>();
                col.convex = false;
                col.isTrigger = false;
                col.sharedMesh = null; // fuerza a recocinar la malla actualizada
                col.sharedMesh = mesh;
            }
            else if (col != null)
            {
                DestroyImmediate(col);
            }
        }

        private float GetTerrainHeight(Vector3 worldPos)
        {
            if (targetTerrain == null) return worldPos.y;
            return targetTerrain.SampleHeight(worldPos) + targetTerrain.transform.position.y;
        }

        private List<Vector3> GenerateSmoothPath(List<Vector3> pts, int subdivisions)
        {
            List<Vector3> result = new List<Vector3>();
            if (pts.Count < 2) return pts;

            for (int i = 0; i < pts.Count - 1; i++)
            {
                Vector3 p0 = i > 0 ? pts[i - 1] : pts[i];
                Vector3 p1 = pts[i];
                Vector3 p2 = pts[i + 1];
                Vector3 p3 = (i + 2 < pts.Count) ? pts[i + 2] : p2;

                for (int s = 0; s < subdivisions; s++)
                {
                    float t = (float)s / subdivisions;
                    result.Add(CatmullRom(p0, p1, p2, p3, t));
                }
            }
            result.Add(pts[pts.Count - 1]);
            return result;
        }

        private Vector3 CatmullRom(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float t)
        {
            float t2 = t * t;
            float t3 = t2 * t;
            return 0.5f * (
                (2.0f * p1) +
                (-p0 + p2) * t +
                (2.0f * p0 - 5.0f * p1 + 4.0f * p2 - p3) * t2 +
                (-p0 + 3.0f * p1 - 3.0f * p2 + p3) * t3
            );
        }
    }
}
