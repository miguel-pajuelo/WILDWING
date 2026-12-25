using UnityEngine;

namespace Wildwing.Core
{
    /// <summary>Consultas de altura del terreno activo en coordenadas de mundo.</summary>
    public sealed class TerrainProbe
    {
        private readonly Terrain terrain;
        private readonly Vector3 origin;
        private readonly Vector3 size;

        public TerrainProbe(Terrain terrain)
        {
            this.terrain = terrain;
            origin = terrain.GetPosition();
            size = terrain.terrainData.size;
        }

        public float HeightAt(Vector3 position) => origin.y + terrain.SampleHeight(position);

        public float Clearance(Vector3 position) => position.y - HeightAt(position);

        /// <summary>Punto al azar del mapa, a más de <paramref name="margin"/> metros del borde y a esa altura del suelo.</summary>
        public Vector3 RandomPoint(float margin, float clearance)
        {
            var point = new Vector3(origin.x + Random.Range(margin, size.x - margin), 0f, origin.z + Random.Range(margin, size.z - margin));
            point.y = HeightAt(point) + clearance;
            return point;
        }

        /// <summary>¿Está dentro del mapa, a más de <paramref name="margin"/> metros del borde?</summary>
        public bool IsInside(Vector3 position, float margin)
        {
            float x = position.x - origin.x, z = position.z - origin.z;
            return x > margin && z > margin && x < size.x - margin && z < size.z - margin;
        }
    }
}
