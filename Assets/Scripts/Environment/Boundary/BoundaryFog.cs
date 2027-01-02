using UnityEngine;

namespace Wildwing.Environment
{
    /// <summary>La niebla de la escena, que se espesa al acercarse al borde del mapa.</summary>
    public sealed class BoundaryFog
    {
        private const float ThickStart = 100f, ThickEnd = 320f; // distancias (m) en el borde

        private readonly float clearStart = RenderSettings.fogStartDistance;
        private readonly float clearEnd = RenderSettings.fogEndDistance;

        /// <param name="amount">0 = la de la escena, 1 = la del borde.</param>
        public void Thicken(float amount)
        {
            RenderSettings.fogStartDistance = Mathf.Lerp(clearStart, ThickStart, amount);
            RenderSettings.fogEndDistance = Mathf.Lerp(clearEnd, ThickEnd, amount);
        }
    }
}
