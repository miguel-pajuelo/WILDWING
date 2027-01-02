using System.Collections.Generic;
using UnityEngine;

namespace Wildwing.Environment.Vegetation
{
    /// <summary>
    /// Decide en cada fotograma qué plantas se ven y con qué detalle: descarta celdas enteras contra el frustum de la
    /// cámara y, en las cercanas, mira planta a planta. Reutiliza sus listas, así que no genera basura.
    /// </summary>
    public class PlantCuller
    {
        private readonly List<PlantModel> models;
        private readonly Plane[] frustum = new Plane[6];

        /// <summary>Resultado del último Collect, en el mismo orden que los modelos.</summary>
        public VisiblePlants[] Visible { get; }

        public PlantCuller(List<PlantModel> models)
        {
            this.models = models;
            Visible = new VisiblePlants[models.Count];
            for (int i = 0; i < Visible.Length; i++) Visible[i] = new VisiblePlants();
        }

        public void Collect(PlantCell[] cells, Camera cam, float shadowDistance)
        {
            Vector3 camPos = cam.transform.position;
            GeometryUtility.CalculateFrustumPlanes(cam, frustum);
            foreach (VisiblePlants visible in Visible) visible.Clear();

            foreach (PlantCell cell in cells)
            {
                float distance = Mathf.Sqrt(cell.Bounds.SqrDistance(camPos));
                bool inView = GeometryUtility.TestPlanesAABB(frustum, cell.Bounds);
                if (!inView && distance > shadowDistance) continue; // ni se ve ni puede dar sombra en lo que se ve

                for (int k = 0; k < Visible.Length; k++)
                {
                    Matrix4x4[] plants = cell.Instances[k];
                    if (plants == null) continue;
                    PlantModel model = models[k];
                    if (distance > model.Range.MaxDistance) continue;

                    if (distance <= model.Range.MeshDistance) CollectOneByOne(model, plants, camPos, shadowDistance, Visible[k]);
                    else if (inView && model.Impostor != null) Visible[k].Far.AddRange(plants);
                }
            }
        }

        /// <summary>
        /// Reparte los ejemplares de una celda cercana, uno a uno: descarta los que quedan fuera de la imagen y asigna
        /// a los demás su nivel de detalle (o el impostor). La sombra va en un lote aparte, siempre con la madera
        /// simplificada, y se guarda también para los que no se ven: su sombra sí puede entrar en la imagen.
        /// </summary>
        private void CollectOneByOne(PlantModel model, Matrix4x4[] plants, Vector3 camPos, float shadowDistance, VisiblePlants visible)
        {
            PlantViewRange range = model.Range;
            float mesh2 = range.MeshDistance * range.MeshDistance, max2 = range.MaxDistance * range.MaxDistance;
            float high2 = range.LodDistances.x * range.LodDistances.x, medium2 = range.LodDistances.y * range.LodDistances.y;
            float shadow2 = range.CastShadows ? shadowDistance * shadowDistance : -1f;
            float centerY = model.LocalBounds.center.y, radius = model.LocalBounds.extents.magnitude;
            bool hasImpostor = model.Impostor != null;
            InstanceBuffer high = visible.Near[0], medium = visible.Near[1], low = visible.Near[2];

            for (int i = 0; i < plants.Length; i++)
            {
                ref Matrix4x4 m = ref plants[i];
                float dx = m.m03 - camPos.x, dy = m.m13 - camPos.y, dz = m.m23 - camPos.z;
                float d2 = dx * dx + dy * dy + dz * dz;

                if (d2 <= shadow2) visible.Shadow.Add(ref m);
                if (d2 > max2) continue;

                float scale = m.m11; // giro solo en Y y escala uniforme
                if (!SphereInFrustum(m.m03, m.m13 + centerY * scale, m.m23, radius * scale)) continue;

                if (d2 <= high2) high.Add(ref m);
                else if (d2 <= medium2) medium.Add(ref m);
                else if (d2 <= mesh2) low.Add(ref m);
                else if (hasImpostor) visible.Far.Add(ref m);
            }
        }

        private bool SphereInFrustum(float x, float y, float z, float radius)
        {
            for (int i = 0; i < 6; i++)
            {
                Vector3 n = frustum[i].normal;
                if (n.x * x + n.y * y + n.z * z + frustum[i].distance < -radius) return false;
            }
            return true;
        }
    }
}
