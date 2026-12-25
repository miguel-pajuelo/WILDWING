using UnityEngine;

namespace Wildwing.Falcon
{
    /// <summary>
    /// Protege el nido. Los halcones se turnan: uno vigila dando vueltas pegado a él y los demás rondan los alrededores.
    /// En el relevo el nido se queda solo unos segundos: es el momento de entrar.
    /// </summary>
    public sealed class GuardState : FalconState
    {
        private const float MaxLegTime = 14f;

        private float legTime = MaxLegTime;
        private Vector3 patrolPoint;

        public GuardState(FalconController falcon) : base(falcon) { }

        protected override void Update(float deltaTime)
        {
            if (Falcon.CanAttack) Falcon.ChangeState(new ChaseState(Falcon));
            else if (Falcon.Flock.IsOnWatch(Falcon)) Watch(deltaTime);
            else Patrol(deltaTime);
        }

        private void Watch(float deltaTime)
        {
            legTime = MaxLegTime; // al acabar el turno, sale hacia un punto nuevo
            Vector3 post = Falcon.NestPosition + Vector3.up * Falcon.WatchHeight;
            bool farAway = Vector3.Distance(Falcon.Flight.Position, post) > Falcon.WatchRadius * 2f;
            Orbit(post, Falcon.WatchRadius, farAway ? 1f : 0.5f, deltaTime);
        }

        private void Patrol(float deltaTime)
        {
            legTime += deltaTime;
            if (legTime >= MaxLegTime || Vector3.Distance(Falcon.Flight.Position, patrolPoint) < 60f)
            {
                patrolPoint = Falcon.PickPatrolPoint();
                legTime = 0f;
            }
            Falcon.FlyTowards(patrolPoint, 0.7f, false, deltaTime);
        }
    }
}
