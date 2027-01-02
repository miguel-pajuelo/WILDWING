using System;
using UnityEngine;

namespace Wildwing.Environment
{
    /// <summary>
    /// Mapa de lo cerca que está el río: metros hasta la orilla desde cada cuadrícula de 2 m (0 dentro del agua).
    /// Lo consulta la vegetación por cada planta, así que tiene que ser rápido.
    /// </summary>
    [Serializable]
    public sealed class WaterProximityMap
    {
        private const float CellSize = 2f;
        private const byte Far = 255;

        // Serializado para sobrevivir a una recompilación durante Play.
        [SerializeField] private byte[] metres;
        [SerializeField] private int width;
        [SerializeField] private int height;
        [SerializeField] private Vector3 origin;

        public void Initialize(Vector3 mapOrigin, Vector3 mapSize)
        {
            origin = mapOrigin;
            width = Mathf.CeilToInt(mapSize.x / CellSize);
            height = Mathf.CeilToInt(mapSize.z / CellSize);
            metres = new byte[width * height];
            Array.Fill(metres, Far);
        }

        /// <summary>Metros hasta la orilla más cercana; 0 dentro del agua; infinito si está lejos o no hay ríos.</summary>
        public float DistanceAt(float worldX, float worldZ)
        {
            if (!TryGetCell(worldX, worldZ, out int cell)) return float.PositiveInfinity;
            byte distance = metres[cell];
            return distance == Far ? float.PositiveInfinity : distance;
        }

        /// <summary>Anota la distancia a un río; si ese punto ya tenía otro más cerca, no cambia.</summary>
        public void Report(float worldX, float worldZ, float distance)
        {
            if (!TryGetCell(worldX, worldZ, out int cell)) return;
            byte rounded = (byte)Mathf.Min(Far - 1, Mathf.FloorToInt(distance));
            if (rounded < metres[cell]) metres[cell] = rounded;
        }

        private bool TryGetCell(float worldX, float worldZ, out int cell)
        {
            int x = Mathf.FloorToInt((worldX - origin.x) / CellSize);
            int z = Mathf.FloorToInt((worldZ - origin.z) / CellSize);
            cell = z * width + x;
            return x >= 0 && z >= 0 && x < width && z < height;
        }
    }
}
