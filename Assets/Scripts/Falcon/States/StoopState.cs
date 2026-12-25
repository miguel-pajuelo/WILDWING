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

            Vector3 target = FalconFlightModel.LeadPoint(flight.Position, flight.Speed, perception.PreyPosition, perception.PreyVelocity, 2f);
            Falcon.FlyTowards(target, 1f, true, deltaTime);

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
            if (!passed && perception.TracksPrey && TimeInState < MaxDuration) return;

            if (passed && closest < Falcon.NearMissRadius) Falcon.RaiseNearMiss();
            Falcon.ChangeState(new RecoverState(Falcon));
        }
    }
}
