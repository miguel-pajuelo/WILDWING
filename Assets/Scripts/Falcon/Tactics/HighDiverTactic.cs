using UnityEngine;

namespace Wildwing.Falcon
{
    /// <summary>
    /// Cazador de altura: acompaña al jugador desde muy arriba y se deja caer casi en vertical.
    /// Es el más rápido en picado y el que peor gira: se le esquiva mejor, pero hay que verlo venir.
    /// </summary>
    public sealed class HighDiverTactic : HuntTactic
    {
        private const float Patience = 9f;
        private const float LeadTime = 1.8f; // lo que tarda en caer

        private readonly float height;

        public HighDiverTactic(FalconController falcon) : base(falcon) => height = Random.Range(110f, 150f);

        public override string Name => "Cazador de altura";
        public override Color Color => new Color(0.35f, 0.85f, 1f);
        public override float SpeedFactor => 1.2f;
        public override float RecoverFactor => 1.3f;

        public override FalconFlightSettings Adapt(FalconFlightSettings stage)
        {
            stage.chaseTurnRate *= 1.3f; // antes de coger velocidad apunta bien; después ya no corrige
            stage.diveSpeed *= 1.15f;
            stage.diveGravity *= 1.3f;
            stage.diveTurnRate *= 0.85f;
            return stage;
        }

        public override Vector3 ChooseTarget() => Falcon.PredictPrey(PreyVelocity.magnitude * LeadTime) + Vector3.up * height;

        public override bool IsInPosition(float chaseTime)
        {
            float above = -ToPrey.y;
            float aside = new Vector2(ToPrey.x, ToPrey.z).magnitude;
            float needed = chaseTime > Patience ? height * 0.35f : height * 0.6f;
            return above > needed && aside < above * 1.3f && CanReach(3.2f);
        }

        protected override Vector3 PreyIn(float seconds) => PreyAlongRoute(seconds);
    }
}
