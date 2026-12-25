using UnityEngine;

namespace Wildwing.Falcon
{
    /// <summary>
    /// Ha perdido al jugador. Rodea el último sitio donde lo vio, cada vez más lejos. Si le falta un huevo,
    /// desplaza la búsqueda hacia el nido del jugador; en las etapas difíciles va directo a cortarle el paso.
    /// </summary>
    public sealed class SearchState : FalconState
    {
        private const float GiveUpTime = 12f;
        private const float SearchHeight = 60f;
        private const float DriftSpeed = 30f;
        private const float AmbushDistance = 200f;

        private Vector3 center;

        public SearchState(FalconController falcon) : base(falcon) { }

        public override void Enter()
        {
            center = Falcon.Perception.PreyPosition + Vector3.up * SearchHeight;
            if (!Falcon.IsRobbed || !Falcon.Stage.ambushes) return;

            Vector3 fromHome = Falcon.Flight.Position - Falcon.PreyHome;
            fromHome.y = 0f;
            center = Falcon.PreyHome + fromHome.normalized * AmbushDistance + Vector3.up * SearchHeight * 1.5f;
        }

        protected override void Update(float deltaTime)
        {
            if (Falcon.Perception.TracksPrey && TimeInState > 0.5f && Falcon.IsPreyInTerritory)
            {
                Falcon.ChangeState(new ChaseState(Falcon));
                return;
            }

            if (Falcon.IsRobbed)
            {
                Vector3 home = Falcon.PreyHome + Vector3.up * SearchHeight;
                if (Vector3.Distance(center, home) > AmbushDistance) center = Vector3.MoveTowards(center, home, DriftSpeed * deltaTime);
            }
            else if (TimeInState > GiveUpTime)
            {
                Falcon.ChangeState(new ReturnState(Falcon));
                return;
            }

            Orbit(center, Mathf.Min(70f + 10f * TimeInState, 180f), 0.85f, deltaTime);
        }
    }
}
