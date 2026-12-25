using UnityEngine;

namespace Wildwing.Falcon
{
    /// <summary>Por dónde va a pasar el jugador si sigue su ruta. Los aros se ven, así que los halcones también los siguen.</summary>
    public interface IPreyForecast
    {
        /// <returns>false si ahora mismo no hay ruta o el jugador no la está siguiendo.</returns>
        bool TryForecast(float metresAhead, out Vector3 point);
    }
}
