using UnityEngine;

namespace Wildwing.Falcon
{
    /// <summary>
    /// Interceptor: no persigue, se adelanta. Recorre la ruta de aros que le queda al jugador (y al final, su nido)
    /// y vuela al primer punto al que puede llegar antes que él, para atacarle de frente.
    /// </summary>
    public sealed class InterceptorTactic : HuntTactic
    {
        private const float Patience = 14f;

        public InterceptorTactic(FalconController falcon) : base(falcon) { }

        public override string Name => "Interceptor";
        public override string Summary => "Mira por dónde vas y te corta el paso";
        public override Color Color => new Color(1f, 0.5f, 0.85f);
        public override float SpeedFactor => 1.1f;

        public override Vector3 ChooseTarget() => TryCutOff(0f, out Vector3 point)
            ? point + Vector3.up * 15f
            : Falcon.PreyHome + Vector3.up * 50f; // no llega a cortarle: le espera en su nido

        public override bool IsInPosition(float chaseTime)
        {
            bool inFront = Vector3.Dot(PreyHeading, -ToPrey.normalized) > 0.3f;
            return (inFront || chaseTime > Patience) && IsFacingPrey(50f) && CanReach(2.6f);
        }

        protected override Vector3 PreyIn(float seconds) => PreyAlongRoute(seconds);
    }
}
