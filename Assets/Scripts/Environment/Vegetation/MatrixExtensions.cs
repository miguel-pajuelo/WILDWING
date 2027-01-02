using UnityEngine;

namespace Wildwing.Environment.Vegetation
{
    public static class MatrixExtensions
    {
        public static bool IsNearIdentity(this Matrix4x4 m)
        {
            Matrix4x4 id = Matrix4x4.identity;
            for (int i = 0; i < 16; i++)
                if (Mathf.Abs(m[i] - id[i]) > 1e-5f) return false;
            return true;
        }

        /// <summary>Caja alineada con los ejes que envuelve a la caja b transformada por la matriz.</summary>
        public static Bounds TransformBounds(this Matrix4x4 m, Bounds b)
        {
            Vector3 c = m.MultiplyPoint3x4(b.center);
            Vector3 e = b.extents;
            Vector3 ax = m.MultiplyVector(new Vector3(e.x, 0f, 0f));
            Vector3 ay = m.MultiplyVector(new Vector3(0f, e.y, 0f));
            Vector3 az = m.MultiplyVector(new Vector3(0f, 0f, e.z));
            Vector3 ext = new Vector3(
                Mathf.Abs(ax.x) + Mathf.Abs(ay.x) + Mathf.Abs(az.x),
                Mathf.Abs(ax.y) + Mathf.Abs(ay.y) + Mathf.Abs(az.y),
                Mathf.Abs(ax.z) + Mathf.Abs(ay.z) + Mathf.Abs(az.z));
            return new Bounds(c, ext * 2f);
        }
    }
}
