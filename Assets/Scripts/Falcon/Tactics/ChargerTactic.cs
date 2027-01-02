using UnityEngine;

namespace Wildwing.Falcon
{
    /// <summary>
    /// Embestidor: adelanta al jugador (atajando si la ruta da rodeos), se aleja, da media vuelta y viene hacia él de frente.
    /// Se le ve crecer durante toda la embestida; hay que aguantar y apartarse en el último momento.
    /// </summary>
    public sealed class ChargerTactic : HuntTactic
    {
        private const float RunUp = 300f;       // ventaja que coge antes de darse la vuelta
        private const float ShortestRun = 140f; // más cerca ya no hay embestida: vuelve a adelantar
        private const float PassingDistance = 28f;

        private bool hasTurned;
        private float side;

        public ChargerTactic(FalconController falcon) : base(falcon) { }

        public override string Name => "Embestidor";
        public override string Summary => "Te adelanta, da la vuelta y viene a por ti de frente";
        public override Color Color => new Color(0.35f, 0.85f, 1f);
        public override float SpeedFactor => hasTurned ? 0.9f : 1.55f; // corre para adelantar; al encararse, frena
        public override float AttackSpeedFactor => 0.9f; // no viene más deprisa para que dé tiempo a verlo venir
        public override float ChaseAgility => 3f; // la media vuelta es muy cerrada

        public override bool WaitsForTurn => false;

        public override FalconFlightSettings Adapt(FalconFlightSettings stage)
        {
            stage.chaseTurnRate *= 1.2f;
            stage.diveTurnRate *= 1.5f;
            return stage;
        }

        public override void Begin()
        {
            hasTurned = false;
            side = SideOfPrey;
        }

        public override Vector3 ChooseTarget()
        {
            hasTurned = IsInFront && ToPrey.magnitude > (hasTurned ? ShortestRun : RunUp);
            if (hasTurned) return AimPoint(out _);

            if (!TryCutOff(RunUp, out Vector3 meeting)) meeting = Falcon.PredictPrey(RunUp + 100f);
            return meeting + PreyRight * (side * PassingDistance) + Vector3.up * 10f;
        }

        public override bool IsInPosition(float chaseTime) => 
            hasTurned && Vector3.Angle(Falcon.Flight.Direction, AimPoint(out float seconds) - Position) < 10f && seconds < 4.5f;

        protected override Vector3 PreyIn(float seconds) => PreyAlongRoute(seconds);

        private bool IsInFront => Vector3.Angle(PreyHeading, -ToPrey) < 50f;
    }
}
