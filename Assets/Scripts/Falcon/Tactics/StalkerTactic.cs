using UnityEngine;

namespace Wildwing.Falcon
{
    /// <summary>
    /// Acosador: vuela al lado del jugador, a la vista y a su misma velocidad, y se le va arrimando.
    /// Cuando se abre de golpe es que va a atacar: coge distancia y entra de lado. Si no le toca, se cruza y repite por el otro lado.
    /// </summary>
    public sealed class StalkerTactic : HuntTactic
    {
        private const float CreepTime = 4f;      // lo que tarda en arrimarse
        private const float WindUpTime = 3.5f;   // lo que espera abierto a que le toque atacar
        private const float FarSide = 34f;
        private const float NearSide = 12f;
        private const float WindUpDistance = 52f;

        private float stalkTime;
        private float side;

        public StalkerTactic(FalconController falcon) : base(falcon) { }

        public override string Name => "Acosador";
        public override string Summary => "Se pone a tu lado y se va arrimando hasta que ataca";
        public override Color Color => new Color(1f, 0.65f, 0.15f);
        public override float AttackSpeedFactor => 1.1f;
        public override float ChaseAgility => 2.2f; // imita los giros del jugador

        /// <summary>La justa para quedarse a la altura del jugador.</summary>
        public override float SpeedFactor
        {
            get
            {
                float behind = Vector3.Dot(Slot - Position, PreyHeading);
                return Mathf.Clamp((PreyVelocity.magnitude + behind * 0.8f) / Falcon.CruiseSpeed, 0.5f, 1.65f);
            }
        }

        private bool IsWindingUp => stalkTime > CreepTime;

        /// <summary>Su sitio junto al jugador: algo por delante, para que se le vea.</summary>
        private Vector3 Slot
        {
            get
            {
                float aside = IsWindingUp ? WindUpDistance : Mathf.Lerp(FarSide, NearSide, stalkTime / CreepTime);
                float ahead = IsWindingUp ? 45f : 24f;
                return Prey + PreyRight * (side * aside) + PreyHeading * ahead + Vector3.up * 2f;
            }
        }

        public override FalconFlightSettings Adapt(FalconFlightSettings stage)
        {
            stage.chaseTurnRate *= 1.45f;
            stage.diveTurnRate *= 1.15f;
            stage.diveSpeed *= 0.88f;
            return stage;
        }

        public override void Begin()
        {
            stalkTime = 0f;
            side = SideOfPrey;
        }

        public override Vector3 ChooseTarget()
        {
            if (ToPrey.magnitude < 90f) stalkTime += Time.fixedDeltaTime;
            if (stalkTime > CreepTime + WindUpTime)
            {
                stalkTime = 0f;
                side = -side;
            }
            return Slot + PreyVelocity * 0.8f;
        }

        /// <summary>Lo ha estado observando de cerca: cuenta con que seguirá su ruta. Un quiebro lo descoloca.</summary>
        protected override Vector3 PreyIn(float seconds) => PreyAlongRoute(seconds);

        public override bool IsInPosition(float chaseTime) =>
            IsWindingUp && Mathf.Abs(Vector3.Dot(ToPrey, PreyRight)) > WindUpDistance * 0.75f && CanReach(2.6f);
    }
}
