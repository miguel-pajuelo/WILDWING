using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Wildwing.Environment.Vegetation
{
    /// <summary>
    /// Dibuja las plantas visibles con Graphics.RenderMeshInstanced (cientos por llamada): las cercanas con su malla,
    /// las lejanas con su impostor y las sombras en un lote aparte.
    /// </summary>
    public class PlantRenderer
    {
        private const int MaxInstancesPerDraw = 1023;

        private readonly List<PlantModel> models;
        private Matrix4x4[] scratch = new Matrix4x4[256]; // matrices calculadas al vuelo; se reutiliza
        private Bounds worldBounds;
        private int layer;
        private PlantDrawStats stats;

        public PlantRenderer(List<PlantModel> models) => this.models = models;

        /// <param name="visible">Plantas de cada modelo, en el mismo orden que los modelos.</param>
        public PlantDrawStats Draw(VisiblePlants[] visible, Transform cam, Bounds worldBounds, float shadowDistance, int layer)
        {
            this.worldBounds = worldBounds;
            this.layer = layer;
            stats = default;

            // Límites ajustados para el lote de sombras: así URP solo lo mete en las cascadas que lo tocan.
            Bounds shadowBounds = new Bounds(cam.position, Vector3.one * (2f * shadowDistance + 80f));
            Quaternion billboard = BillboardRotation(cam);

            for (int k = 0; k < visible.Length; k++)
            {
                PlantModel model = models[k];
                VisiblePlants plants = visible[k];
                for (int detail = 0; detail < PlantPart.DetailLevels; detail++)
                {
                    stats.Near += plants.Near[detail].Count;
                    DrawMeshes(model, plants.Near[detail], detail, ShadowCastingMode.Off, worldBounds);
                }
                DrawMeshes(model, plants.Shadow, PlantPart.ShadowDetail, ShadowCastingMode.ShadowsOnly, shadowBounds);
                stats.Far += plants.Far.Count;
                if (model.Impostor != null) DrawImpostors(model.Impostor, plants.Far, billboard);
            }
            return stats;
        }

        /// <summary>Todas las siluetas laterales miran en la dirección horizontal de la cámara (billboard cilíndrico).</summary>
        private static Quaternion BillboardRotation(Transform cam)
        {
            Vector3 flatForward = Vector3.ProjectOnPlane(cam.forward, Vector3.up);
            if (flatForward.sqrMagnitude < 1e-4f) flatForward = Vector3.ProjectOnPlane(cam.up, Vector3.up);
            return Quaternion.LookRotation(flatForward.normalized, Vector3.up);
        }

        private void DrawMeshes(PlantModel model, InstanceBuffer plants, int detail, ShadowCastingMode shadows, Bounds bounds)
        {
            int count = plants.Count;
            if (count == 0) return;

            foreach (PlantPart part in model.Parts)
            {
                Matrix4x4[] matrices = part.IsAtRoot ? plants.Data : PartMatrices(plants, part.Local);
                for (int sub = 0; sub < part.Materials.Length; sub++)
                {
                    Material material = part.Materials[sub];
                    if (material == null) continue;
                    RenderParams rp = new RenderParams(material)
                    {
                        worldBounds = bounds,
                        shadowCastingMode = shadows,
                        receiveShadows = true,
                        layer = layer,
                        forceMeshLod = (short)part.MeshLod(detail)
                    };
                    DrawInstanced(rp, part.Mesh, sub, matrices, count);
                }
                stats.Triangles += count * part.Triangles(detail);
            }
        }

        private void DrawImpostors(TreeImpostor impostor, InstanceBuffer trees, Quaternion billboard)
        {
            int count = trees.Count;
            if (count == 0) return;

            // La copa usa la matriz del árbol tal cual (con su giro aleatorio); la silueta mira a la cámara.
            DrawInstanced(ImpostorParams(impostor.TopMaterial), impostor.TopMesh, 0, trees.Data, count);
            DrawInstanced(ImpostorParams(impostor.SideMaterial), impostor.SideMesh, 0, BillboardMatrices(trees, billboard), count);
            stats.Triangles += count * TreeImpostor.Triangles;
        }

        private RenderParams ImpostorParams(Material material) => new RenderParams(material)
        {
            worldBounds = worldBounds,
            shadowCastingMode = ShadowCastingMode.Off,
            receiveShadows = true,
            layer = layer
        };

        // ------------------------------------------------------------------ matrices

        private Matrix4x4[] PartMatrices(InstanceBuffer plants, Matrix4x4 local)
        {
            ReserveScratch(plants.Count);
            Matrix4x4[] data = plants.Data;
            for (int i = 0; i < plants.Count; i++) scratch[i] = data[i] * local;
            return scratch;
        }

        /// <summary>Misma posición y escala que cada árbol, pero con el giro hacia la cámara.</summary>
        private Matrix4x4[] BillboardMatrices(InstanceBuffer trees, Quaternion billboard)
        {
            int count = trees.Count;
            ReserveScratch(count);
            Matrix4x4[] data = trees.Data;
            Vector3 right = billboard * Vector3.right, forward = billboard * Vector3.forward;
            for (int i = 0; i < count; i++)
            {
                ref Matrix4x4 m = ref data[i];
                ref Matrix4x4 o = ref scratch[i];
                float s = m.m11; // giro solo en Y y escala uniforme
                o.m00 = right.x * s;   o.m10 = right.y * s;   o.m20 = right.z * s;   o.m30 = 0f;
                o.m01 = 0f;            o.m11 = s;             o.m21 = 0f;            o.m31 = 0f;
                o.m02 = forward.x * s; o.m12 = forward.y * s; o.m22 = forward.z * s; o.m32 = 0f;
                o.m03 = m.m03;         o.m13 = m.m13;         o.m23 = m.m23;         o.m33 = 1f;
            }
            return scratch;
        }

        private void ReserveScratch(int count)
        {
            if (scratch.Length < count) scratch = new Matrix4x4[Mathf.NextPowerOfTwo(count)];
        }

        private static void DrawInstanced(RenderParams rp, Mesh mesh, int submesh, Matrix4x4[] matrices, int count)
        {
            for (int start = 0; start < count; start += MaxInstancesPerDraw)
                Graphics.RenderMeshInstanced(rp, mesh, submesh, matrices, Mathf.Min(MaxInstancesPerDraw, count - start), start);
        }
    }
}
