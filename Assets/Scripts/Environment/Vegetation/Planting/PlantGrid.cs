using System.Collections.Generic;
using UnityEngine;

namespace Wildwing.Environment.Vegetation
{
    /// <summary>Reparte las plantas en celdas cuadradas mientras se van colocando, para poder descartarlas en grupo al dibujar.</summary>
    public class PlantGrid
    {
        private class OpenCell
        {
            public Bounds bounds;
            public List<Matrix4x4>[] plants; // por modelo; null = ninguna
        }

        private readonly Vector3 origin;
        private readonly float cellSize;
        private readonly int modelCount;
        private readonly OpenCell[,] cells;

        public PlantGrid(Vector3 origin, Vector3 size, float cellSize, int modelCount)
        {
            this.origin = origin;
            this.cellSize = cellSize;
            this.modelCount = modelCount;
            cells = new OpenCell[Mathf.CeilToInt(size.x / cellSize), Mathf.CeilToInt(size.z / cellSize)];
        }

        public void Add(int modelIndex, Matrix4x4 plant, Bounds plantBounds)
        {
            int x = Mathf.Clamp(Mathf.FloorToInt((plant.m03 - origin.x) / cellSize), 0, cells.GetLength(0) - 1);
            int z = Mathf.Clamp(Mathf.FloorToInt((plant.m23 - origin.z) / cellSize), 0, cells.GetLength(1) - 1);

            OpenCell cell = cells[x, z];
            if (cell == null)
            {
                cell = new OpenCell { bounds = plantBounds, plants = new List<Matrix4x4>[modelCount] };
                cells[x, z] = cell;
            }
            else cell.bounds.Encapsulate(plantBounds);

            if (cell.plants[modelIndex] == null) cell.plants[modelIndex] = new List<Matrix4x4>();
            cell.plants[modelIndex].Add(plant);
        }

        /// <summary>Celdas definitivas (solo las que tienen plantas), con las matrices en arrays compactos.</summary>
        public PlantCell[] Close()
        {
            var closed = new List<PlantCell>();
            foreach (OpenCell cell in cells)
                if (cell != null)
                    closed.Add(new PlantCell(cell.bounds, System.Array.ConvertAll(cell.plants, list => list?.ToArray())));
            return closed.ToArray();
        }
    }
}
