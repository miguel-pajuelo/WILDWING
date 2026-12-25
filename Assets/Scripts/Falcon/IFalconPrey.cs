using UnityEngine;

namespace Wildwing.Falcon
{
    /// <summary>Lo que el halcón necesita de su presa. Así la IA no depende del resto de la partida.</summary>
    public interface IFalconPrey
    {
        Rigidbody Body { get; }
        bool HasEgg { get; }
        /// <summary>Falso durante unos segundos después de cada golpe.</summary>
        bool IsVulnerable { get; }
    }
}
