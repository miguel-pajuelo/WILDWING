using UnityEngine;

namespace Wildwing.Environment.Vegetation
{
    /// <summary>Trozo cuadrado del terreno con sus plantas ya colocadas: la unidad que se descarta o se dibuja de golpe.</summary>
    public class PlantCell
    {
        public Bounds Bounds { get; }
        /// <summary>Matrices de las plantas de cada modelo (mismo orden que la lista de modelos); null = ninguna.</summary>
        public Matrix4x4[][] Instances { get; }

        public PlantCell(Bounds bounds, Matrix4x4[][] instances)
        {
            Bounds = bounds;
            Instances = instances;
        }
    }
}
