using System.Collections.Generic;
using UnityEngine;

namespace Wildwing.Environment.Vegetation
{
    /// <summary>
    /// Materiales, texturas y mallas creados en tiempo de ejecución: Unity no los libera solos, así que se apuntan aquí
    /// para destruirlos juntos.
    /// </summary>
    public class RuntimeAssets
    {
        private readonly List<Object> owned = new List<Object>();

        public T Own<T>(T asset) where T : Object
        {
            owned.Add(asset);
            return asset;
        }

        public void DestroyAll()
        {
            foreach (Object asset in owned)
                if (asset != null) Object.Destroy(asset);
            owned.Clear();
        }
    }
}
