using UnityEngine;

namespace Wildwing.Falcon
{
    /// <summary>Persigue ganando altura sobre el jugador hasta que tiene un buen picado.</summary>
    public sealed class ChaseState : FalconState
    {
        private const float WantedAdvantage = 45f;
        private const float PatienceTime = 2.5f;

        public ChaseState(FalconController falcon) : base(falcon) { }

        protected override void Update(float deltaTime)
        {
            FalconPerception perception = Falcon.Perception;
            if (!Falcon.IsPreyInTerritory)
            {
                Falcon.ChangeState(new ReturnState(Falcon));
                return;
            }
            if (!perception.TracksPrey)
            {
                Falcon.ChangeState(new SearchState(Falcon));
                return;
            }

            FalconFlightModel flight = Falcon.Flight;
            Vector3 toPrey = perception.PreyPosition - flight.Position;
            float distance = toPrey.magnitude;

            // Sube sobre la presa mientras está cerca; si está lejos o muy por debajo, aprovecha la caída.
            Vector3 lead = FalconFlightModel.LeadPoint(flight.Position, flight.Speed, perception.PreyPosition, perception.PreyVelocity, 2.5f);
            Vector3 target = lead + Vector3.up * Mathf.Min(WantedAdvantage, distance * 0.3f);
            Falcon.FlyTowards(target, 1f, true, deltaTime);

            bool hasAdvantage = -toPrey.y > WantedAdvantage * 0.4f || TimeInState > PatienceTime;
            bool lined = Vector3.Angle(flight.Direction, toPrey) < 45f;
            if (perception.SeesPrey && Falcon.Prey.IsVulnerable && distance < Falcon.StoopRange && lined && hasAdvantage)
                Falcon.ChangeState(new StoopState(Falcon));
        }
    }
}
