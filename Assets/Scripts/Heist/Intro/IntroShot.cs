using UnityEngine;
using Wildwing.Falcon;

namespace Wildwing.Heist
{
    /// <summary>Un plano de la presentación: prepara la escena y dice dónde está la cámara en cada momento.</summary>
    public abstract class IntroShot
    {
        private const float GroundClearance = 2.5f;

        protected IntroShot(HeistGame game, float duration, params string[] captions)
        {
            Game = game;
            Duration = duration;
            Captions = captions;
        }

        protected HeistGame Game { get; }
        public float Duration { get; }
        /// <summary>Textos del plano: se reparten su duración.</summary>
        public string[] Captions { get; }
        /// <summary>¿Lleva el nombre del juego en grande?</summary>
        public virtual bool HasTitle => false;
        /// <summary>Halcón al que presenta. Nulo si no presenta a ninguno.</summary>
        public virtual HuntTactic Introduces => null;
        /// <summary>¿Salen bandadas de estorninos? En los demás planos no hay ninguna, para que la cámara no se meta en medio.</summary>
        public virtual bool HasStarlings => false;

        /// <summary>Se llama con la pantalla en negro, justo antes de verse.</summary>
        public virtual void Begin() { }

        /// <param name="time">Segundos desde que empezó el plano. Puede pasar de <see cref="Duration"/>.</param>
        public abstract Pose PoseAt(float time);

        /// <summary>Avance del plano (0..1), sin arrancar ni parar de golpe.</summary>
        protected float Progress(float time) => Mathf.SmoothStep(0f, 1f, time / Duration);

        /// <summary>Cámara en un punto mirando a otro, siempre por encima del suelo.</summary>
        protected Pose LookAt(Vector3 position, Vector3 target)
        {
            position.y = Mathf.Max(position.y, Game.Terrain.HeightAt(position) + GroundClearance);
            return new Pose(position, Quaternion.LookRotation(target - position, Vector3.up));
        }
    }

    /// <summary>Da la vuelta alrededor de un punto fijo mientras se acerca o se aleja.</summary>
    public sealed class OrbitShot : IntroShot
    {
        private readonly Vector3 center;
        private readonly Orbit from, to;
        private readonly bool hasTitle;

        public OrbitShot(HeistGame game, float duration, Vector3 center, Orbit from, Orbit to, bool hasTitle, params string[] captions)
            : base(game, duration, captions)
        {
            this.center = center;
            this.from = from;
            this.to = to;
            this.hasTitle = hasTitle;
        }

        public override bool HasTitle => hasTitle;

        public override Pose PoseAt(float time) => LookAt(center + Orbit.Lerp(from, to, Progress(time)).Offset(0f), center);

        /// <summary>Lo más cerca que pasa del suelo la vista entre la cámara y el centro (m). Negativo: lo tapa una montaña.</summary>
        public float SightClearance()
        {
            const int steps = 12;
            float clearance = float.MaxValue;
            for (int moment = 0; moment <= 4; moment++)
            {
                Vector3 camera = center + Orbit.Lerp(from, to, moment / 4f).Offset(0f);
                for (int i = 0; i < steps - 1; i++) // sin llegar al centro, que está en el suelo
                    clearance = Mathf.Min(clearance, Game.Terrain.Clearance(Vector3.Lerp(camera, center, (float)i / steps)));
            }
            return clearance;
        }
    }

    /// <summary>Da la vuelta alrededor de algo que vuela. Ángulo 0: lo mira de frente; 180: va detrás de él.</summary>
    public abstract class ChaseShot : IntroShot
    {
        private readonly Orbit from, to;
        private Transform subject;
        private float heading;

        protected ChaseShot(HeistGame game, float duration, Orbit from, Orbit to, params string[] captions) : base(game, duration, captions)
        {
            this.from = from;
            this.to = to;
        }

        protected void Follow(Transform newSubject)
        {
            subject = newSubject;
            heading = subject.eulerAngles.y;
        }

        public override Pose PoseAt(float time)
        {
            const float smoothing = 5f, aimHeight = 0.35f;
            heading = Mathf.LerpAngle(heading, subject.eulerAngles.y, 1f - Mathf.Exp(-smoothing * Time.deltaTime));
            return LookAt(subject.position + Orbit.Lerp(from, to, Progress(time)).Offset(heading), subject.position + Vector3.up * aimHeight);
        }
    }

    /// <summary>Presenta a un halcón: su nombre, cómo caza y él, volando de cerca.</summary>
    public sealed class FalconShot : ChaseShot
    {
        private readonly FalconController falcon;

        public FalconShot(HeistGame game, float duration, FalconController falcon, Orbit from, Orbit to)
            : base(game, duration, from, to, falcon.Tactic.Summary) => this.falcon = falcon;

        public override HuntTactic Introduces => falcon.Tactic;

        public override void Begin()
        {
            Game.Falcons.ResetToNest(Game.Stage);
            Follow(falcon.transform);
        }
    }

    /// <summary>Un robo de verdad: el pájaro huye por los aros con los halcones detrás.</summary>
    public sealed class RobberyShot : ChaseShot
    {
        public RobberyShot(HeistGame game, float duration, params string[] captions)
            : base(game, duration, new Orbit(-20f, 5.5f, 1.2f), new Orbit(-172f, 7f, 2.4f), captions) { }

        public override void Begin()
        {
            Game.RehearseRobbery();
            Game.Pilot.TakeOver(Game.Thief.Bird, Game.Terrain,
                () => Game.Rings.HasNextRing ? Game.Rings.NextRingPosition : Game.HomePosition + Vector3.up * 40f);
            Follow(Game.Thief.transform);
        }
    }

    /// <summary>
    /// El nido del jugador, vacío. El pájaro pasa por encima y la cámara sube con él hasta quedarse donde va a estar durante la partida.
    /// </summary>
    public sealed class DepartureShot : ChaseShot
    {
        private const float RunUp = 70f; // sale desde detrás para pasar rozando el nido cuando la cámara empieza a moverse
        private const float PassHeight = 20f;
        private const float LiftOffTime = 1.3f, CatchUpTime = 4.2f;

        public DepartureShot(HeistGame game, float duration, params string[] captions)
            : base(game, duration, new Orbit(180f, 5.7f, 2f), new Orbit(180f, 5.7f, 2f), captions) { }

        public override bool HasStarlings => true; // ya es la partida: están por el mapa, lejos de aquí

        private Vector3 Nest => Game.HomePosition;

        public override void Begin()
        {
            Game.PrepareMatch();
            Transform bird = Game.Thief.transform;
            Vector3 start = Nest - bird.forward * RunUp + Vector3.up * PassHeight;
            start.y = Mathf.Max(start.y, Game.Terrain.HeightAt(start) + 15f);
            Vector3 ahead = start + bird.forward * 3000f; // recto y nivelado, salvo que haya una montaña delante
            Game.Thief.Respawn(start, bird.eulerAngles.y);
            Game.Pilot.TakeOver(Game.Thief.Bird, Game.Terrain, () => ahead);
            Follow(bird);
        }

        public override Pose PoseAt(float time)
        {
            Vector3 toFalcons = Game.FalconNestPosition - Nest;
            float heading = Mathf.Atan2(toFalcons.x, toFalcons.z) * Mathf.Rad2Deg;
            Vector3 besideNest = Nest + new Orbit(180f + 14f * (1f - time / Duration), 17f, 10f).Offset(heading);
            Pose behindBird = base.PoseAt(time);

            // Primero lo sigue con la mirada y luego va tras él.
            float move = Mathf.SmoothStep(0f, 1f, (time - LiftOffTime) / (CatchUpTime - LiftOffTime));
            float look = Mathf.SmoothStep(0f, 1f, (time - LiftOffTime) / 1.6f);
            Vector3 aim = Vector3.Lerp(Nest + Vector3.up * 2f, behindBird.position + behindBird.forward * 6f, look);
            return LookAt(Vector3.Lerp(besideNest, behindBird.position, move), aim);
        }
    }

    /// <summary>Posición de la cámara alrededor de algo.</summary>
    public readonly struct Orbit
    {
        private readonly float angle, distance, height;

        /// <param name="angle">Grados respecto al frente de lo que mira.</param>
        public Orbit(float angle, float distance, float height)
        {
            this.angle = angle;
            this.distance = distance;
            this.height = height;
        }

        public Vector3 Offset(float heading) => Quaternion.Euler(0f, heading + angle, 0f) * Vector3.forward * distance + Vector3.up * height;

        public static Orbit Lerp(Orbit a, Orbit b, float t) =>
            new Orbit(Mathf.Lerp(a.angle, b.angle, t), Mathf.Lerp(a.distance, b.distance, t), Mathf.Lerp(a.height, b.height, t));
    }
}
