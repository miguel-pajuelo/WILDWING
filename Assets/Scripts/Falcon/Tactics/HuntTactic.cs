using UnityEngine;

namespace Wildwing.Falcon
{
    /// <summary>Forma de cazar de cada halcón, como los fantasmas del Pac-Man.</summary>
    public enum HuntStyle { Pursuer, Interceptor, HighDiver, Flanker }

    /// <summary>
    /// Algoritmo de caza (patrón Strategy). Todos los halcones comparten vuelo, visión y estados;
    /// lo que cambia es a dónde van mientras persiguen, cuándo atacan y sus aptitudes de vuelo.
    /// </summary>
    public abstract class HuntTactic
    {
        protected HuntTactic(FalconController falcon) => Falcon = falcon;

        protected FalconController Falcon { get; }

        /// <summary>Nombre para la interfaz.</summary>
        public abstract string Name { get; }
        public abstract Color Color { get; }

        /// <summary>Velocidad de persecución respecto a la de la etapa.</summary>
        public virtual float SpeedFactor => 1f;
        /// <summary>Tiempo de respiro tras un ataque respecto al de la etapa.</summary>
        public virtual float RecoverFactor => 1f;

        /// <summary>Aptitudes propias a partir de las de la etapa.</summary>
        public virtual FalconFlightSettings Adapt(FalconFlightSettings stage) => stage;

        /// <summary>Punto al que volar mientras persigue.</summary>
        public abstract Vector3 ChooseTarget();

        /// <summary>¿Está bien colocado para lanzarse?</summary>
        /// <param name="chaseTime">Segundos que lleva persiguiendo: con el tiempo se conforma con menos.</param>
        public abstract bool IsInPosition(float chaseTime);

        /// <summary>Dónde se cruzará con el jugador si se lanza ahora, y cuántos segundos faltan.</summary>
        public Vector3 AimPoint(out float seconds)
        {
            const float diveGain = 1.15f; // en el picado irá algo más rápido que ahora
            float speed = Mathf.Max(Falcon.Flight.Speed, Falcon.CruiseSpeed) * diveGain;
            Vector3 point = Prey;
            seconds = 0f;
            for (int pass = 0; pass < 4; pass++) // cada pasada afina la anterior
            {
                seconds = Mathf.Min(Vector3.Distance(Position, point) / speed, 5f);
                point = PreyIn(seconds);
            }
            return point;
        }

        /// <summary>Dónde cree que estará el jugador. Por defecto, siguiendo recto; los más listos cuentan con los aros.</summary>
        protected virtual Vector3 PreyIn(float seconds) => Prey + PreyVelocity * seconds;

        /// <summary>El jugador avanza por su ruta de aros, a la misma distancia de ella que ahora.</summary>
        protected Vector3 PreyAlongRoute(float seconds) =>
            Falcon.PredictPrey(PreyVelocity.magnitude * seconds) + (Prey - Falcon.PredictPrey(0f));

        /// <summary>¿Lo alcanzaría a tiempo? Descarta los ataques sin opciones, como perseguirlo por detrás en pleno impulso.</summary>
        protected bool CanReach(float maxSeconds)
        {
            AimPoint(out float seconds);
            return seconds < maxSeconds;
        }

        public static HuntTactic Create(HuntStyle style, FalconController falcon) => style switch
        {
            HuntStyle.Interceptor => new InterceptorTactic(falcon),
            HuntStyle.HighDiver => new HighDiverTactic(falcon),
            HuntStyle.Flanker => new FlankerTactic(falcon),
            _ => new PursuerTactic(falcon),
        };

        // ------------------------------------------------------------------ datos que usan todas

        protected Vector3 Position => Falcon.Flight.Position;
        protected Vector3 Prey => Falcon.Perception.PreyPosition;
        protected Vector3 PreyVelocity => Falcon.Perception.PreyVelocity;
        protected Vector3 ToPrey => Prey - Position;

        protected bool IsFacingPrey(float maxAngle) => Vector3.Angle(Falcon.Flight.Direction, ToPrey) < maxAngle;

        /// <summary>Hacia dónde avanza el jugador, en horizontal.</summary>
        protected Vector3 PreyHeading
        {
            get
            {
                Vector3 heading = new Vector3(PreyVelocity.x, 0f, PreyVelocity.z);
                return heading.sqrMagnitude > 1f ? heading.normalized : Falcon.Flight.Direction;
            }
        }
    }
}
