using System.Collections.Generic;
using UnityEngine;

namespace Wildwing.Environment
{
    /// <summary>Un río ya trazado, del nacimiento a la desembocadura: por dónde pasa, a qué altura va el agua y su anchura.</summary>
    public sealed class River
    {
        /// <summary>Eje del río; la altura es la de la superficie del agua.</summary>
        public List<Vector3> Points { get; } = new List<Vector3>();
        public List<float> HalfWidths { get; } = new List<float>();
        public float Length => Polyline.Length(Points);
    }
}
