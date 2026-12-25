using UnityEngine;

namespace Wildwing.Falcon
{
    /// <summary>
    /// Flanqueador: se coloca en el costado contrario al perseguidor y entra de lado.
    /// Corre algo menos, pero gira mucho mejor: no basta con un quiebro corto para quitárselo de encima.
    /// </summary>
    public sealed class FlankerTactic : HuntTactic
    {
        private const float SideDistance = 85f;
        private const float Patience = 7f;

        public FlankerTactic(FalconController falcon) : base(falcon) { }

        public override string Name => "Flanqueador";
        public override Color Color => new Color(1f, 0.65f, 0.15f);
        public override float SpeedFactor => 1.12f;

        public override FalconFlightSettings Adapt(FalconFlightSettings stage)
        {
            stage.chaseTurnRate *= 1.45f;
            stage.diveTurnRate *= 1.15f;
            stage.diveSpeed *= 0.88f;
            return stage;
        }

        public override Vector3 ChooseTarget()
        {
            Vector3 right = Vector3.Cross(Vector3.up, PreyHeading);
            return Falcon.PredictPrey(110f) + right * (Side(right) * SideDistance) + Vector3.up * 20f;
        }

        public override bool IsInPosition(float chaseTime)
        {
            float crossing = Vector3.Angle(PreyHeading, ToPrey); // 90 = le entra justo de lado
            bool fromSide = crossing > 40f && crossing < 140f;
            return (fromSide || chaseTime > Patience) && IsFacingPrey(70f) && CanReach(2.6f);
        }

        /// <summary>1 = derecha del jugador, -1 = izquierda. Si el perseguidor no está cazando, se queda en su lado.</summary>
        private float Side(Vector3 right)
        {
            FalconController leader = Falcon.Flock.Leader;
            bool avoidLeader = leader != Falcon && leader.IsHunting;
            float side = avoidLeader ? -Vector3.Dot(leader.Flight.Position - Prey, right) : -Vector3.Dot(ToPrey, right);
            return side >= 0f ? 1f : -1f;
        }
    }
}
