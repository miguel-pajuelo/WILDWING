using UnityEngine;
using Wildwing.Core;

namespace Wildwing.Falcon
{
    /// <summary>Evita que el halcón se estrelle: mira el terreno que tiene por delante y, si se va a acercar demasiado, corrige hacia arriba.</summary>
    public sealed class TerrainAvoidance
    {
        private const float MinHeight = 3f;

        private readonly TerrainProbe terrain;
        private readonly FalconFlightModel flight;

        public TerrainAvoidance(TerrainProbe terrain, FalconFlightModel flight)
        {
            this.terrain = terrain;
            this.flight = flight;
        }

        /// <summary>Levanta <paramref name="desired"/> si hace falta para pasar por encima. Devuelve si lo ha corregido.</summary>
        /// <param name="clearance">Altura sobre el suelo que intenta mantener (m).</param>
        /// <param name="farthest">Hasta qué distancia mira (m).</param>
        public bool Correct(ref Vector3 desired, float clearance, float farthest)
        {
            float needed = 0f;
            for (int i = 1; i <= 4; i++)
            {
                float distance = Mathf.Min(flight.Speed * 0.35f * i, farthest);
                Vector3 ahead = flight.Position + Vector3.Slerp(flight.Direction, desired, 0.5f) * distance;
                float missing = clearance - terrain.Clearance(ahead);
                if (missing > 0f) needed = Mathf.Max(needed, missing / Mathf.Max(distance, 1f));
            }
            if (needed <= 0f) return false;

            desired.y = Mathf.Max(desired.y, 0f) + needed * 1.5f;
            desired.Normalize();
            return true;
        }

        /// <summary>Último recurso: nunca queda por debajo del suelo.</summary>
        public void KeepAboveGround()
        {
            float floor = terrain.HeightAt(flight.Position) + MinHeight;
            if (flight.Position.y < floor) flight.Position.y = floor;
        }
    }
}
