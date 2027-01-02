using UnityEngine;

namespace Wildwing.Environment.Vegetation
{
    /// <summary>Array de matrices que crece y se reutiliza cada fotograma (sin generar basura).</summary>
    public class InstanceBuffer
    {
        private Matrix4x4[] data = new Matrix4x4[256];
        private int count;

        public Matrix4x4[] Data => data;
        public int Count => count;

        public void Clear() => count = 0;

        public void Add(ref Matrix4x4 m)
        {
            if (count == data.Length) System.Array.Resize(ref data, count * 2);
            data[count++] = m;
        }

        public void AddRange(Matrix4x4[] source)
        {
            int needed = count + source.Length;
            if (needed > data.Length) System.Array.Resize(ref data, Mathf.NextPowerOfTwo(needed));
            System.Array.Copy(source, 0, data, count, source.Length);
            count = needed;
        }
    }
}
