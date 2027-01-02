using UnityEngine;

namespace Wildwing.Environment.Vegetation
{
    /// <summary>Resultado de plantar todo el terreno.</summary>
    public class PlantedVegetation
    {
        public PlantCell[] Cells { get; }
        /// <summary>Caja que contiene todo el terreno, con margen para los árboles.</summary>
        public Bounds Bounds { get; }
        public int TreeCount { get; }
        public int ShrubCount { get; }
        public int GrassCount { get; }

        public PlantedVegetation(PlantCell[] cells, Bounds bounds, int treeCount, int shrubCount, int grassCount)
        {
            Cells = cells;
            Bounds = bounds;
            TreeCount = treeCount;
            ShrubCount = shrubCount;
            GrassCount = grassCount;
        }
    }
}
