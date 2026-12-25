using UnityEngine;

namespace Wildwing.Falcon
{
    /// <summary>
    /// Picado hacia donde va a estar el jugador. A esa velocidad casi no puede girar:
    /// un quiebro en el último momento lo hace fallar.
    /// </summary>
    public sealed class StoopState : FalconState
    {
        private const float MaxDuration = 7f;

        private float closest = float.MaxValue;

        public StoopState(FalconController falcon) : base(falcon) { }

        public override void Enter() => Falcon.RaiseStoopStarted();

        protected override void Update(float deltaTime)
        {
            FalconPerception perception = Falcon.Perception;
            FalconFlightModel flight = Falcon.Flight;

            Falcon.FlyTowards(Falcon.Tactic.AimPoint(out _), Falcon.Tactic.SpeedFactor, true, deltaTime);

            Vector3 toPrey = Falcon.Prey.Body.position - flight.Position;
            float distance = toPrey.magnitude;
            closest = Mathf.Min(closest, distance);

            if (distance < Falcon.HitRadius && Falcon.Prey.IsVulnerable)
            {
                Falcon.RaisePreyHit();
                Falcon.ChangeState(new RecoverState(Falcon));
                return;
            }

            bool passed = Vector3.Dot(flight.Direction, toPrey) < 0f && distance > closest + 3f;
            bool outrun = distance > closest + 25f; // se le escapa: deja el turno a otro
            if (!passed && !outrun && perception.TracksPrey && TimeInState < MaxDuration) return;

            if (passed && closest < Falcon.NearMissRadius) Falcon.RaiseNearMiss();
            Falcon.ChangeState(new RecoverState(Falcon));
        }
    }
}
