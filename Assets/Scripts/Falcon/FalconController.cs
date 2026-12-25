using System;
using UnityEngine;
using Wildwing.Core;
using Wildwing.Heist;

namespace Wildwing.Falcon
{
    /// <summary>
    /// Halcón enemigo: protege su nido y persigue a quien le roba los huevos, con su propia táctica de caza (HuntTactic).
    /// En cada paso de física percibe (FalconPerception), decide (el estado activo) y vuela (FalconFlightModel).
    /// Los estados eligen a dónde ir; esta clase se encarga de no chocar con el terreno.
    /// </summary>
    public class FalconController : MonoBehaviour
    {
        [SerializeField] private FalconPerception perception = new FalconPerception();

        [Header("Territorio")]
        [Tooltip("Radio de las vueltas que da vigilando el nido (m).")] [SerializeField] private float watchRadius = 90f;
        [Tooltip("Altura sobre el nido a la que vigila (m).")] [SerializeField] private float watchHeight = 40f;
        [Tooltip("Distancia al nido de las rondas: mínima y máxima (m).")] [SerializeField] private Vector2 patrolRadius = new Vector2(240f, 380f);
        [Tooltip("A más distancia que esta, el nido se considera sin vigilar (m).")] [SerializeField] private float unguardedDistance = 170f;
        [Tooltip("Si no le han robado nada, deja de perseguir a esta distancia del nido (m).")] [SerializeField] private float territoryRadius = 480f;
        [Tooltip("Escoltando un huevo, ataca a quien se acerque a esta distancia del que lo lleva (m).")] [SerializeField] private float convoyRadius = 160f;
        [Tooltip("Velocidad de vuelta al nido (m/s). El jugador sube a unos 60: con más, el halcón siempre llega antes.")] [SerializeField] private float returnSpeed = 125f;

        [Header("Ataque")]
        [Tooltip("Distancia a la que golpea (m).")] [SerializeField] private float hitRadius = 4.5f;
        [Tooltip("Pasar a menos de esta distancia sin golpear cuenta como esquiva (m).")] [SerializeField] private float nearMissRadius = 16f;

        [Header("Terreno")]
        [Tooltip("Altura mínima que intenta mantener (m).")] [SerializeField] private float minClearance = 14f;

        private readonly StateMachine machine = new StateMachine();
        private readonly FalconFlightModel flight = new FalconFlightModel();
        private TerrainProbe terrain;
        private HeistStage stage;
        private Vector3 previousPosition;  // las del paso de física anterior, para dibujar entre medias
        private Vector3 previousDirection;
        private FalconFlightSettings settings;        // lanzado
        private FalconFlightSettings chaseSettings;   // el resto del tiempo

        /// <summary>Empieza un ataque en picado.</summary>
        public event Action StoopStarted;
        /// <summary>Ha golpeado al jugador.</summary>
        public event Action PreyHit;
        /// <summary>El jugador ha esquivado un ataque por poco.</summary>
        public event Action NearMiss;
        /// <summary>Ha aparecido en otro sitio sin volar hasta él.</summary>
        public event Action Teleported;

        public FalconPerception Perception => perception;
        public FalconFlightModel Flight => flight;
        public HeistStage Stage => stage;
        public FalconFlock Flock { get; private set; }
        public HuntTactic Tactic { get; private set; }
        public IFalconPrey Prey { get; private set; }
        public Vector3 NestPosition { get; private set; }
        /// <summary>A dónde lleva el jugador los huevos: donde el halcón le corta el paso si lo pierde.</summary>
        public Vector3 PreyHome { get; private set; }

        /// <summary>¿Le falta un huevo? Entonces persigue fuera de su territorio.</summary>
        public bool IsRobbed { get; private set; }
        public bool IsStooping => machine.Current is StoopState;
        private bool IsCommitted => machine.Current is StoopState { IsCommitted: true };
        public bool IsHunting => machine.Current is ChaseState || IsStooping;
        public bool IsTucked { get; private set; }

        // La física va a 50 pasos por segundo y la pantalla a más: se dibuja entre los dos últimos pasos para que no vaya a saltos.
        public Vector3 ViewPosition => Vector3.Lerp(previousPosition, flight.Position, StepFraction);
        public Vector3 ViewDirection => Vector3.Slerp(previousDirection, flight.Direction, StepFraction);
        private static float StepFraction => Mathf.Clamp01((Time.time - Time.fixedTime) / Time.fixedDeltaTime);

        public string StateName => machine.Current?.GetType().Name ?? "-";

        /// <summary>¿Está encima del nido? Si no, es el momento de robar.</summary>
        public bool IsGuardingNest => !IsHunting && Vector3.Distance(flight.Position, NestPosition) < unguardedDistance;
        /// <summary>¿Ve a un jugador al que puede atacar?</summary>
        public bool CanAttack => perception.SeesPrey && Prey.IsVulnerable && IsPreyInTerritory && Flock.MayChase(this);

        public float WatchRadius => watchRadius;
        public float WatchHeight => watchHeight;
        public float ReturnSpeedFactor => returnSpeed / settings.chaseSpeed;
        public float CruiseSpeed => settings.chaseSpeed;
        public float RecoverTime => stage.recoverTime * Tactic.RecoverFactor * (Flock.Carrier != null ? 0.6f : 1f);
        public float HitRadius => hitRadius;
        public float NearMissRadius => nearMissRadius;

        /// <summary>Entra en la bandada con su forma de cazar.</summary>
        public void Join(FalconFlock flock, HuntStyle style)
        {
            Flock = flock;
            Tactic = HuntTactic.Create(style, this);
        }

        public void Initialize(IFalconPrey prey, Vector3 nestPosition, Vector3 preyHome)
        {
            Prey = prey;
            NestPosition = nestPosition;
            PreyHome = preyHome;
            terrain = new TerrainProbe(Terrain.activeTerrain);
        }

        // ------------------------------------------------------------------ avisos de la partida

        /// <summary>Nueva partida: aparece vigilando. El ángulo 0 es el lado del nido contrario al jugador.</summary>
        public void ResetToNest(HeistStage newStage, float angle)
        {
            SetStage(newStage);
            IsRobbed = false;
            perception.Forget();

            Vector3 away = NestPosition - PreyHome;
            away.y = 0f;
            away = Quaternion.Euler(0f, angle, 0f) * away.normalized;
            Vector3 position = NestPosition + away * watchRadius + Vector3.up * watchHeight;
            flight.Reset(position, Vector3.Cross(Vector3.up, away), settings.chaseSpeed * 0.5f);
            RememberStep();
            Teleported?.Invoke();
            machine.ChangeState(new GuardState(this));
        }

        public void OnEggStolen(Vector3 position, float extraDelay)
        {
            IsRobbed = true;
            perception.Alert(position);
            machine.ChangeState(new AlarmedState(this, stage.reactionDelay + extraDelay));
        }

        /// <summary>El jugador ha soltado el huevo: uno baja a cogerlo y los demás lo escoltan.</summary>
        public void OnEggDropped(Transform egg)
        {
            IsRobbed = false;
            machine.ChangeState(Flock.Carrier == this ? new FetchEggState(this, egg) : new EscortState(this));
        }

        /// <summary>El huevo ya no está en juego (entregado o devuelto): vuelve deprisa a proteger los que quedan.</summary>
        public void StandDown(HeistStage newStage)
        {
            SetStage(newStage);
            IsRobbed = false;
            perception.Forget();
            machine.ChangeState(new ReturnState(this));
        }

        private void SetStage(HeistStage newStage)
        {
            stage = newStage;
            settings = chaseSettings = Tactic.Adapt(newStage.flight);
            chaseSettings.chaseTurnRate *= Tactic.ChaseAgility;
            chaseSettings.diveTurnRate *= Tactic.ChaseAgility;
        }

        // ------------------------------------------------------------------ API para los estados

        public void ChangeState(IState next) => machine.ChangeState(next);

        /// <summary>Después de un ataque, sigue con la caza o, si hay un huevo que escoltar, vuelve a la formación.</summary>
        public void ResumeHunt() => machine.ChangeState(Flock.Carrier != null ? new EscortState(this) : new ChaseState(this));

        /// <summary>Deja la caza y vuelve a lo suyo: escoltar el huevo si lo llevan de vuelta, o vigilar el nido.</summary>
        public void StopHunting() => machine.ChangeState(Flock.Carrier != null ? new EscortState(this) : new ReturnState(this));

        /// <summary>¿Está el jugador donde lo persigue? Con un huevo robado, en cualquier parte; si no, cerca del huevo que escolta o del nido.</summary>
        public bool IsPreyInTerritory => IsRobbed || (Flock.Carrier != null
            ? Vector3.Distance(perception.PreyPosition, Flock.Carrier.Flight.Position) < convoyRadius
            : Vector3.Distance(perception.PreyPosition, NestPosition) < territoryRadius);

        /// <summary>Punto al azar de los alrededores del nido, dentro del mapa, para una ronda.</summary>
        public Vector3 PickPatrolPoint()
        {
            const float mapMargin = 80f;
            Vector3 point = NestPosition;
            for (int attempt = 0; attempt < 12; attempt++)
            {
                point = NestPosition + Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f) * Vector3.forward * UnityEngine.Random.Range(patrolRadius.x, patrolRadius.y);
                if (terrain.IsInside(point, mapMargin)) break;
            }
            point.y = Mathf.Max(NestPosition.y - 60f, terrain.HeightAt(point) + watchHeight);
            return point;
        }

        /// <summary>
        /// Dónde estará el jugador dentro de unos metros: sobre su ruta de aros si la sigue; si no, camino de su nido;
        /// y si no lleva huevo, en línea recta.
        /// </summary>
        public Vector3 PredictPrey(float metresAhead)
        {
            if (Flock.Forecast.TryForecast(metresAhead, out Vector3 point)) return point;
            return Prey.HasEgg
                ? Vector3.MoveTowards(perception.PreyPosition, PreyHome, metresAhead)
                : perception.PreyPosition + perception.PreyVelocity.normalized * metresAhead;
        }

        /// <summary>Vuela hacia un punto. Con <paramref name="tucked"/> pliega las alas y cae.</summary>
        public void FlyTowards(Vector3 target, float speedFactor, bool tucked, float deltaTime)
        {
            Vector3 desired = (target - flight.Position).normalized;
            if (!IsStooping) desired = (desired + Flock.SeparationFor(this)).normalized;
            desired = AvoidTerrain(desired, ref tucked, out bool avoiding);
            IsTucked = tucked && desired.y < -0.05f;
            flight.Step(desired, settings.chaseSpeed * speedFactor, tucked, avoiding || machine.Current is FetchEggState ? AcrobaticSettings : IsCommitted ? settings : chaseSettings, deltaTime);

            float floor = terrain.HeightAt(flight.Position) + 3f;
            if (flight.Position.y < floor) flight.Position.y = floor;
        }

        public void RaiseStoopStarted() => StoopStarted?.Invoke();
        public void RaisePreyHit() => PreyHit?.Invoke();
        public void RaiseNearMiss() => NearMiss?.Invoke();

        // ------------------------------------------------------------------ bucle

        private void FixedUpdate()
        {
            if (Prey == null || machine.Current == null) return;

            RememberStep();
            float deltaTime = Time.fixedDeltaTime;
            perception.Sense(flight.Position, flight.Direction, Prey, stage.sightRange, deltaTime);
            machine.Tick(deltaTime);
        }

        private void RememberStep()
        {
            previousPosition = flight.Position;
            previousDirection = flight.Direction;
        }

        /// <summary>Para no estrellarse, o para atrapar un huevo que cae, abre las alas de golpe y gira más que nunca.</summary>
        private FalconFlightSettings AcrobaticSettings
        {
            get
            {
                FalconFlightSettings acrobatic = settings;
                acrobatic.chaseTurnRate = acrobatic.diveTurnRate = settings.chaseTurnRate * 2f;
                acrobatic.acceleration *= 3f; // también frena de golpe
                return acrobatic;
            }
        }

        /// <summary>Mira el terreno que tiene por delante y, si se va a acercar demasiado, corrige hacia arriba.</summary>
        private Vector3 AvoidTerrain(Vector3 desired, ref bool tucked, out bool avoiding)
        {
            // En picado solo mira hasta su presa: si mirase más allá, se frenaría siempre antes de llegar.
            float farthest = IsStooping ? Vector3.Distance(flight.Position, perception.PreyPosition) : float.MaxValue;
            float clearance = IsStooping ? minClearance * 0.5f : minClearance;
            float needed = 0f;
            for (int i = 1; i <= 4; i++)
            {
                float distance = Mathf.Min(flight.Speed * 0.35f * i, farthest);
                Vector3 ahead = flight.Position + Vector3.Slerp(flight.Direction, desired, 0.5f) * distance;
                float missing = clearance - terrain.Clearance(ahead);
                if (missing > 0f) needed = Mathf.Max(needed, missing / Mathf.Max(distance, 1f));
            }
            avoiding = needed > 0f;
            if (!avoiding) return desired;

            tucked = false;
            desired.y = Mathf.Max(desired.y, 0f) + needed * 1.5f;
            return desired.normalized;
        }

        private void OnDrawGizmosSelected()
        {
            if (stage != null) perception.DrawGizmos(flight.Position, flight.Direction, stage.sightRange);
        }
    }
}
