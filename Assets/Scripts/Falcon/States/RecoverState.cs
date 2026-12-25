using UnityEngine;

namespace Wildwing.Falcon
{
    /// <summary>Después de un picado remonta y recupera altura. No ataca: es el respiro del jugador.</summary>
    public sealed class RecoverState : FalconState
    {
        public RecoverState(FalconController falcon) : base(falcon) { }

        protected override void Update(float deltaTime)
        {
            FalconFlightModel flight = Falcon.Flight;
            Vector3 toPrey = Falcon.Perception.PreyPosition - flight.Position;
            toPrey.y = 0f;
            Vector3 climb = toPrey.normalized * 100f + Vector3.up * 55f;
            Falcon.FlyTowards(flight.Position + climb, 0.8f, false, deltaTime);

            if (TimeInState >= Falcon.Stage.recoverTime) Falcon.ChangeState(new ChaseState(Falcon));
        }
    }
}
