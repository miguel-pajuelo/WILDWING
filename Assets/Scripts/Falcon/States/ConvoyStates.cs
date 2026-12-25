using UnityEngine;

namespace Wildwing.Falcon
{
    /// <summary>
    /// Va a por el huevo que ha soltado el jugador. Si es él quien lo ha golpeado, lo tiene al lado y se lo lleva en el acto;
    /// si no, tiene que llegar antes que el jugador.
    /// </summary>
    public sealed class FetchEggState : FalconState
    {
        private const float GrabDistance = 22f;

        private readonly Transform egg;

        public FetchEggState(FalconController falcon, Transform egg) : base(falcon) => this.egg = egg;

        protected override void Update(float deltaTime)
        {
            FalconFlightModel flight = Falcon.Flight;
            Vector3 toEgg = egg.position - flight.Position;
            float distance = toEgg.magnitude;
            float reach = GrabDistance * (TimeInState > 15f ? 3f : 1f); // en un sitio difícil, se conforma con acercarse
            if (distance < reach)
            {
                Falcon.ChangeState(new CarryEggState(Falcon));
                Falcon.Flock.NotifyEggPickedUp();
                return;
            }

            // Más cerca de lo que puede girar se quedaría dando vueltas alrededor: si no lo tiene de frente, se aleja y entra otra vez.
            bool mustGoAround = distance < 70f && Vector3.Angle(flight.Direction, toEgg) > 45f;
            Vector3 target = mustGoAround ? flight.Position + flight.Direction * 100f : egg.position;
            Falcon.FlyTowards(target, distance > 110f ? Falcon.ReturnSpeedFactor : 0.8f, false, deltaTime);
        }
    }

    /// <summary>Lleva el huevo de vuelta al nido, más despacio que el jugador para que pueda intentar quitárselo.</summary>
    public sealed class CarryEggState : FalconState
    {
        private const float ConvoySpeed = 44f;
        private const float MaxDuration = 120f;

        public CarryEggState(FalconController falcon) : base(falcon) { }

        protected override void Update(float deltaTime)
        {
            Vector3 nest = Falcon.NestPosition + Vector3.up * 22f;
            Falcon.FlyTowards(nest, ConvoySpeed / Falcon.CruiseSpeed, false, deltaTime);

            bool arrived = Vector3.Distance(Falcon.Flight.Position, nest) < 60f; // más cerca, podría quedarse girando alrededor
            if (arrived || TimeInState > MaxDuration) Falcon.Flock.NotifyEggReturned();
        }
    }

    /// <summary>
    /// Escolta al que lleva el huevo, en formación. Si el jugador se acerca, se lanza a por él desde su puesto,
    /// sin preparar el ataque, y después vuelve.
    /// </summary>
    public sealed class EscortState : FalconState
    {
        public EscortState(FalconController falcon) : base(falcon) { }

        protected override void Update(float deltaTime)
        {
            if (Falcon.CanAttack && Falcon.Flock.RequestAttack(Falcon))
            {
                Falcon.ChangeState(new StoopState(Falcon));
                return;
            }

            FalconFlightModel carrier = Falcon.Flock.Carrier.Flight;
            Quaternion heading = Quaternion.Euler(0f, Mathf.Atan2(carrier.Direction.x, carrier.Direction.z) * Mathf.Rad2Deg, 0f);
            Vector3 slot = carrier.Position + heading * Falcon.Flock.EscortSlot(Falcon);

            // Apunta algo por delante de su puesto y corre lo justo para no pasarse ni quedarse atrás.
            float behind = Vector3.Dot(slot - Falcon.Flight.Position, carrier.Direction);
            float speed = Mathf.Clamp((carrier.Speed + behind * 0.5f) / Falcon.CruiseSpeed, 0.35f, Falcon.ReturnSpeedFactor);
            Falcon.FlyTowards(slot + carrier.Velocity * 1.5f, speed, false, deltaTime);
        }
    }
}
