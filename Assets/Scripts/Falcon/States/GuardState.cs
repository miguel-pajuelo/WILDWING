using UnityEngine;

namespace Wildwing.Falcon
{
    /// <summary>
    /// Protege el nido alternando dos cosas: vigila dando vueltas pegado a él y, cada cierto tiempo, sale de ronda
    /// a mirar los alrededores. La ronda deja el nido solo unos segundos: es el momento de entrar.
    /// </summary>
    public sealed class GuardState : FalconState
    {
        private const float MaxPatrolTime = 14f;

        private float phaseTime;
        private bool patrolling;
        private Vector3 patrolPoint;

        public GuardState(FalconController falcon) : base(falcon) { }

        protected override void Update(float deltaTime)
        {
            if (Falcon.CanAttack)
            {
                Falcon.ChangeState(new ChaseState(Falcon));
                return;
            }

            phaseTime += deltaTime;
            if (patrolling) Patrol(deltaTime);
            else Watch(deltaTime);
        }

        private void Watch(float deltaTime)
        {
            Orbit(Falcon.NestPosition + Vector3.up * Falcon.WatchHeight, Falcon.WatchRadius, 0.5f, deltaTime);
            if (phaseTime < Falcon.Stage.watchTime) return;

            patrolling = true;
            phaseTime = 0f;
            patrolPoint = Falcon.PickPatrolPoint();
        }

        private void Patrol(float deltaTime)
        {
            Falcon.FlyTowards(patrolPoint, 0.7f, false, deltaTime);
            if (Vector3.Distance(Falcon.Flight.Position, patrolPoint) < 60f || phaseTime > MaxPatrolTime)
                Falcon.ChangeState(new ReturnState(Falcon));
        }
    }
}
