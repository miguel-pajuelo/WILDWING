using UnityEngine;

namespace Wildwing.Falcon
{
    /// <summary>
    /// Ataque (casi siempre en picado) hacia donde va a estar el jugador. A esa velocidad casi no puede girar:
    /// un quiebro en el último momento lo hace fallar.
    /// </summary>
    public sealed class StoopState : FalconState
    {
        private const float MaxDuration = 7f;
        private const float TurnInTime = 1.6f;

        private float closest = float.MaxValue;

        public StoopState(FalconController falcon) : base(falcon) { }

        /// <summary>¿Ya se ha encarado y va lanzado? Hasta entonces gira bien; después casi no puede corregir.</summary>
        public bool IsCommitted { get; private set; }

        public override void Enter() => Falcon.RaiseStoopStarted();

        protected override void Update(float deltaTime)
        {
            FalconPerception perception = Falcon.Perception;
            FalconFlightModel flight = Falcon.Flight;

            Falcon.FlyTowards(Falcon.Tactic.AimPoint(out _), Falcon.Tactic.AttackSpeedFactor, true, deltaTime);

            Vector3 toPrey = Falcon.Prey.Body.position - flight.Position;
            float distance = toPrey.magnitude;
            if (Vector3.Angle(flight.Direction, toPrey) < 30f) IsCommitted = true;
            if (IsCommitted) closest = Mathf.Min(closest, distance);

            if (distance < Falcon.HitRadius && Falcon.Prey.IsVulnerable)
            {
                Falcon.ChangeState(new RecoverState(Falcon));
                Falcon.RaisePreyHit(); // después: si se le cae un huevo, la bandada puede mandar a este mismo a por él
                return;
            }

            bool passed = IsCommitted && Vector3.Dot(flight.Direction, toPrey) < 0f && distance > closest + 3f;
            bool outrun = IsCommitted && distance > closest + 25f; // se le escapa: deja el turno a otro
            bool tooLate = TimeInState > (IsCommitted ? MaxDuration : TurnInTime);
            if (!passed && !outrun && !tooLate && perception.TracksPrey) return;

            if (passed && closest < Falcon.NearMissRadius) Falcon.RaiseNearMiss();
            Falcon.ChangeState(new RecoverState(Falcon));
        }
    }
}
