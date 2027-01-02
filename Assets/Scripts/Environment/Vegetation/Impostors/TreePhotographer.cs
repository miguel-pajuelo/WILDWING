using UnityEngine;

namespace Wildwing.Environment.Vegetation
{
    public enum ImpostorView { Top, Side }

    /// <summary>
    /// Fotografía un árbol con una cámara ortográfica (desde arriba o de lado) usando sus propias texturas, sin
    /// iluminación (solo el color: la luz la pone luego la escena sobre el impostor).
    /// </summary>
    public class TreePhotographer
    {
        private const float MinCoverage = 0.005f; // por debajo, la foto ha salido vacía

        private readonly CaptureMaterials materials;
        private readonly CaptureTarget target;

        public TreePhotographer(RuntimeAssets assets)
        {
            materials = new CaptureMaterials(assets);
            target = new CaptureTarget(materials);
        }

        /// <summary>Píxeles RGBA de size x size (fila 0 = abajo), o null si la captura falla.</summary>
        public byte[] Photograph(PlantModel tree, ImpostorView view, int size, Color bleedColor)
        {
            if (!target.IsSupported) return null;

            FrameTree(tree.LocalBounds, view, out Matrix4x4 viewMatrix, out Matrix4x4 projection);

            // Supermuestreo x2 para bordes más limpios.
            int captureSize = size * 2;
            byte[] large = target.Capture(captureSize, viewMatrix, projection, cb =>
            {
                foreach (PlantPart part in tree.Parts)
                    for (int sub = 0; sub < part.Mesh.subMeshCount; sub++)
                    {
                        Material mat = materials.For(part.Materials[sub]);
                        if (mat != null) cb.DrawMesh(part.Mesh, part.Local, mat, sub, 0);
                    }
            });
            if (large == null) return null;

            byte[] photo = PhotoRetouch.HalfSize(large, captureSize);
            if (PhotoRetouch.Coverage(photo) < MinCoverage) return null;

            PhotoRetouch.AddOcclusion(photo, size, view);
            PhotoRetouch.FillTransparent(photo, bleedColor);
            return photo;
        }

        /// <summary>Encuadre igual al de las UV de ImpostorQuads, para que la foto encaje justo en su plano.</summary>
        private static void FrameTree(Bounds b, ImpostorView view, out Matrix4x4 viewMatrix, out Matrix4x4 projection)
        {
            Vector3 c = b.center;
            float radius = Mathf.Max(b.extents.x, b.extents.z);
            if (view == ImpostorView.Top)
            {
                // Desde arriba: derecha de la imagen = +X, arriba de la imagen = +Z.
                viewMatrix = ViewFrom(c + Vector3.up * (b.extents.y + 5f), Quaternion.LookRotation(Vector3.down, Vector3.forward));
                projection = Matrix4x4.Ortho(-radius, radius, -radius, radius, 0.1f, b.size.y + 10f);
            }
            else
            {
                // De lado (mirando hacia +Z): derecha = +X, arriba = +Y.
                viewMatrix = ViewFrom(new Vector3(c.x, c.y, c.z - (radius + 5f)), Quaternion.identity);
                projection = Matrix4x4.Ortho(-radius, radius, -b.extents.y, b.extents.y, 0.1f, radius * 2f + 10f);
            }
        }

        private static Matrix4x4 ViewFrom(Vector3 position, Quaternion rotation) =>
            Matrix4x4.TRS(position, rotation, new Vector3(1f, 1f, -1f)).inverse;
    }
}
