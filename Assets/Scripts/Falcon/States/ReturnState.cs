using UnityEngine;

namespace Wildwing.Falcon
{
    /// <summary>
    /// Vuelve al nido a toda prisa. Va más rápido que el jugador a propósito: cuando este llega a por otro huevo,
    /// el halcón ya está vigilando.
    /// </summary>
    public sealed class ReturnState : FalconState
    {
        public ReturnState(FalconController falcon) : base(falcon) { }

        protected override void Update(float deltaTime)
        {
            Vector3 post = Falcon.NestPosition + Vector3.up * Falcon.WatchHeight;
            float distance = Vector3.Distance(Falcon.Flight.Position, post);

            if (Falcon.CanAttack) Falcon.ChangeState(new ChaseState(Falcon));
            else if (distance < Falcon.WatchRadius * 1.5f) Falcon.ChangeState(new GuardState(Falcon));
            else Falcon.FlyTowards(post, distance > 350f ? Falcon.ReturnSpeedFactor : 0.8f, false, deltaTime);
        }
    }
}
