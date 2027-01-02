using System.Collections.Generic;
using UnityEngine;

namespace Wildwing.Environment
{
    /// <summary>
    /// Por dónde correría el agua de lluvia: análisis del relieve sobre una rejilla de unos 4 m.
    ///  1. Lagos = celdas por debajo del nivel del agua.
    ///  2. "Priority-flood" desde los lagos: rellena las hondonadas cerradas y ordena las celdas de abajo arriba.
    ///  3. Cada celda desagua en la vecina de mayor pendiente. Acumulando el área que drena por cada una salen los
    ///     cauces naturales: las líneas del fondo de los valles.
    /// Las celdas se identifican por su índice en la rejilla.
    /// </summary>
    public sealed class DrainageMap
    {
        private const float Diagonal = 1.41421f;

        private readonly int side; // celdas por lado
        private readonly float cellX, cellZ, cellArea;
        private readonly Vector3 origin;

        private readonly float[] heights;
        private readonly bool[] lakes;
        private readonly float[] filled;     // alturas con las hondonadas rellenas
        private readonly int[] receivers;    // celda a la que desagua cada una (-1 = ninguna)
        private readonly float[] drained;    // área (m²) cuya agua pasa por la celda

        private int[] lakeIds;
        private List<int> lakeSizes;         // en celdas
        private int[] firstTributary;        // los afluentes de la celda i son tributaries[firstTributary[i] .. firstTributary[i + 1]]
        private int[] tributaries;

        public DrainageMap(TerrainData terrain, Vector3 origin, int resolution, float waterLevel)
        {
            this.origin = origin;
            side = resolution;
            cellX = terrain.size.x / side;
            cellZ = terrain.size.z / side;
            cellArea = cellX * cellZ;
            CellSize = (cellX + cellZ) * 0.5f;

            CellCount = side * side;
            heights = new float[CellCount];
            lakes = new bool[CellCount];
            receivers = new int[CellCount];
            drained = new float[CellCount];
            for (int z = 0; z < side; z++)
                for (int x = 0; x < side; x++)
                    heights[z * side + x] = origin.y + terrain.GetInterpolatedHeight((x + 0.5f) / side, (z + 0.5f) / side);
            for (int i = 0; i < CellCount; i++)
            {
                lakes[i] = heights[i] < waterLevel;
                HasLakes |= lakes[i];
            }
            filled = (float[])heights.Clone();
            if (!HasLakes) return;

            LabelLakes();
            int[] order = FloodFromLakes(out int[] floodParents);
            ChooseReceivers(floodParents);
            AccumulateArea(order);
            ListTributaries();
        }

        public int CellCount { get; }
        /// <summary>Lado medio de una celda (m).</summary>
        public float CellSize { get; }
        public bool HasLakes { get; }

        public float HeightAt(int cell) => heights[cell];
        /// <summary>Metros que habría que rellenar para que el agua saliese de esa celda.</summary>
        public float FillAt(int cell) => filled[cell] - heights[cell];
        public float DrainedAreaAt(int cell) => drained[cell];

        /// <summary>¿Es la última celda de un cauce que desemboca en un lago de al menos esa superficie (m²)?</summary>
        public bool IsMouth(int cell, float minLakeArea)
        {
            int receiver = receivers[cell];
            return receiver >= 0 && !lakes[cell] && lakes[receiver] && lakeSizes[lakeIds[receiver]] * cellArea >= minLakeArea;
        }

        /// <summary>Afluente por el que llega más agua, o -1 si es el principio del cauce.</summary>
        public int MainTributaryOf(int cell)
        {
            int main = -1;
            float mostArea = -1f;
            for (int k = firstTributary[cell]; k < firstTributary[cell + 1]; k++)
            {
                int tributary = tributaries[k];
                if (drained[tributary] <= mostArea) continue;
                mostArea = drained[tributary];
                main = tributary;
            }
            return main;
        }

        public Vector2 WorldPositionOf(int cell) =>
            new Vector2(origin.x + (cell % side + 0.5f) * cellX, origin.z + (cell / side + 0.5f) * cellZ);

        /// <summary>Distancia al cuadrado entre dos celdas, en celdas.</summary>
        public int SquaredCellDistance(int a, int b)
        {
            int dx = a % side - b % side, dz = a / side - b / side;
            return dx * dx + dz * dz;
        }

        // ------------------------------------------------------------------ análisis

        /// <summary>Separa los lagos entre sí y cuenta cuántas celdas tiene cada uno.</summary>
        private void LabelLakes()
        {
            lakeIds = new int[CellCount];
            for (int i = 0; i < CellCount; i++) lakeIds[i] = -1;
            lakeSizes = new List<int>();

            var pending = new Stack<int>();
            for (int start = 0; start < CellCount; start++)
            {
                if (!lakes[start] || lakeIds[start] >= 0) continue;

                int id = lakeSizes.Count, size = 0;
                lakeIds[start] = id;
                pending.Push(start);
                while (pending.Count > 0)
                {
                    int cell = pending.Pop(), x = cell % side, z = cell / side;
                    size++;
                    for (int direction = 0; direction < 8; direction++)
                    {
                        if (!TryGetNeighbour(x, z, direction, out int neighbour) || !lakes[neighbour] || lakeIds[neighbour] >= 0) continue;
                        lakeIds[neighbour] = id;
                        pending.Push(neighbour);
                    }
                }
                lakeSizes.Add(size);
            }
        }

        /// <summary>Inunda el mapa desde los lagos, siempre por la celda más baja. Devuelve las celdas en ese orden.</summary>
        private int[] FloodFromLakes(out int[] floodParents)
        {
            floodParents = new int[CellCount];
            var order = new int[CellCount];
            var reached = (bool[])lakes.Clone();
            var frontier = new MinHeap(CellCount);
            for (int i = 0; i < CellCount; i++)
            {
                floodParents[i] = -1;
                if (lakes[i]) frontier.Push(heights[i], i);
            }

            for (int next = 0; frontier.Count > 0; next++)
            {
                frontier.Pop(out float level, out int cell);
                order[next] = cell;
                int x = cell % side, z = cell / side;
                for (int direction = 0; direction < 8; direction++)
                {
                    if (!TryGetNeighbour(x, z, direction, out int neighbour) || reached[neighbour]) continue;
                    reached[neighbour] = true;
                    filled[neighbour] = Mathf.Max(heights[neighbour], level);
                    floodParents[neighbour] = cell;
                    frontier.Push(filled[neighbour], neighbour);
                }
            }
            return order;
        }

        /// <summary>El agua va hacia la máxima pendiente del relieve ya relleno; en lo llano, hacia la salida.</summary>
        private void ChooseReceivers(int[] floodParents)
        {
            for (int cell = 0; cell < CellCount; cell++)
            {
                receivers[cell] = floodParents[cell];
                if (floodParents[cell] < 0) continue; // los lagos no desaguan

                int x = cell % side, z = cell / side;
                float steepest = 0f;
                for (int direction = 0; direction < 8; direction++)
                {
                    if (!TryGetNeighbour(x, z, direction, out int neighbour)) continue;
                    float distance = NeighbourX[direction] != 0 && NeighbourZ[direction] != 0 ? CellSize * Diagonal : CellSize;
                    float slope = (filled[cell] - filled[neighbour]) / distance;
                    if (slope <= steepest) continue;
                    steepest = slope;
                    receivers[cell] = neighbour;
                }
            }
        }

        /// <summary>Recorre las celdas de arriba abajo: cuando le toca a una, ya tiene toda el agua que le llega.</summary>
        private void AccumulateArea(int[] floodOrder)
        {
            for (int i = 0; i < CellCount; i++) drained[i] = lakes[i] ? 0f : cellArea;
            for (int k = floodOrder.Length - 1; k >= 0; k--)
            {
                int cell = floodOrder[k];
                if (receivers[cell] >= 0) drained[receivers[cell]] += drained[cell];
            }
        }

        private void ListTributaries()
        {
            firstTributary = new int[CellCount + 1];
            for (int i = 0; i < CellCount; i++) if (receivers[i] >= 0) firstTributary[receivers[i] + 1]++;
            for (int i = 0; i < CellCount; i++) firstTributary[i + 1] += firstTributary[i];

            tributaries = new int[firstTributary[CellCount]];
            var next = (int[])firstTributary.Clone();
            for (int i = 0; i < CellCount; i++) if (receivers[i] >= 0) tributaries[next[receivers[i]]++] = i;
        }

        // ------------------------------------------------------------------ vecinas

        private static readonly int[] NeighbourX = { -1, 0, 1, -1, 1, -1, 0, 1 };
        private static readonly int[] NeighbourZ = { -1, -1, -1, 0, 0, 1, 1, 1 };

        private bool TryGetNeighbour(int x, int z, int direction, out int neighbour)
        {
            x += NeighbourX[direction];
            z += NeighbourZ[direction];
            neighbour = z * side + x;
            return x >= 0 && z >= 0 && x < side && z < side;
        }
    }
}
