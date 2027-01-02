using UnityEngine;

namespace Wildwing.Falcon
{
    /// <summary>Perseguidor: va siempre detrás del jugador, ganando altura hasta que tiene un buen picado.</summary>
    public sealed class PursuerTactic : HuntTactic
    {
        private const float WantedAdvantage = 45f;
        private const float Patience = 2.5f;

        public PursuerTactic(FalconController falcon) : base(falcon) { }

        public override string Name => "Perseguidor";
        public override string Summary => "Va siempre detrás de ti, esperando a tenerte a tiro";
        public override Color Color => new Color(1f, 0.3f, 0.25f);

        public override float RecoverFactor => 1.4f; // siempre está cerca: descansa más para dejar sitio a los otros

        public override Vector3 ChooseTarget()
        {
            // Sube sobre la presa mientras está cerca; si está lejos o muy por debajo, aprovecha la caída.
            Vector3 lead = FalconFlightModel.LeadPoint(Position, Falcon.Flight.Speed, Prey, PreyVelocity, 2.5f);
            return lead + Vector3.up * Mathf.Min(WantedAdvantage, ToPrey.magnitude * 0.3f);
        }

        public override bool IsInPosition(float chaseTime)
        {
            bool hasAdvantage = -ToPrey.y > WantedAdvantage * 0.4f || chaseTime > Patience;
            return hasAdvantage && IsFacingPrey(45f) && CanReach(3.5f);
        }
    }
}
