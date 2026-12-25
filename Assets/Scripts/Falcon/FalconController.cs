using System;
using UnityEngine;
using Wildwing.Core;
using Wildwing.Heist;

namespace Wildwing.Falcon
{
    /// <summary>
    /// Halcón enemigo: protege su nido y persigue a quien le roba los huevos.
    /// En cada paso de física percibe (FalconPerception), decide (el estado activo) y vuela (FalconFlightModel).
    /// Los estados eligen a dónde ir; esta clase se encarga de no chocar con el terreno.
    /// </summary>
    public class FalconController : MonoBehaviour
    {
        [SerializeField] private FalconPerception perception = new FalconPerception();

        [Header("Territorio")]
        [Tooltip("Radio de las vueltas que da vigilando el nido (m).")] [SerializeField] private float watchRadius = 90f;
        [Tooltip("Altura sobre el nido a la que vigila (m).")] [SerializeField] private float watchHeight = 40f;
        [Tooltip("Hasta dónde se aleja del nido cuando sale de ronda (m).")] [SerializeField] private float patrolRadius = 330f;
        [Tooltip("A más distancia que esta, el nido se considera sin vigilar (m).")] [SerializeField] private float unguardedDistance = 170f;
        [Tooltip("Si no le han robado nada, deja de perseguir a esta distancia del nido (m).")] [SerializeField] private float territoryRadius = 480f;
        [Tooltip("Velocidad de vuelta al nido (m/s). El jugador sube a unos 60: con más, el halcón siempre llega antes.")] [SerializeField] private float returnSpeed = 125f;

        [Header("Ataque")]
        [Tooltip("Distancia desde la que se lanza en picado (m).")] [SerializeField] private float stoopRange = 300f;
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
        public IFalconPrey Prey { get; private set; }
        public Vector3 NestPosition { get; private set; }
        /// <summary>A dónde lleva el jugador los huevos: donde el halcón le corta el paso si lo pierde.</summary>
        public Vector3 PreyHome { get; private set; }

        /// <summary>¿Le falta un huevo? Entonces persigue fuera de su territorio.</summary>
        public bool IsRobbed { get; private set; }
        public bool IsStooping => machine.Current is StoopState;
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
        public bool CanAttack => perception.SeesPrey && Prey.IsVulnerable && IsPreyInTerritory;

        public float WatchRadius => watchRadius;
        public float WatchHeight => watchHeight;
        public float ReturnSpeedFactor => returnSpeed / stage.flight.chaseSpeed;
        public float StoopRange => stoopRange;
        public float HitRadius => hitRadius;
        public float NearMissRadius => nearMissRadius;

        public void Initialize(IFalconPrey prey, Vector3 nestPosition, Vector3 preyHome)
        {
            Prey = prey;
            NestPosition = nestPosition;
            PreyHome = preyHome;
            terrain = new TerrainProbe(Terrain.activeTerrain);
        }

        // ------------------------------------------------------------------ avisos de la partida

        /// <summary>Nueva partida: aparece vigilando, en el lado del nido contrario al jugador.</summary>
        public void ResetToNest(HeistStage newStage)
        {
            stage = newStage;
            IsRobbed = false;
            perception.Forget();

            Vector3 away = NestPosition - PreyHome;
            away.y = 0f;
            away.Normalize();
            Vector3 position = NestPosition + away * watchRadius + Vector3.up * watchHeight;
            flight.Reset(position, Vector3.Cross(Vector3.up, away), stage.flight.chaseSpeed * 0.5f);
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

        /// <summary>El huevo ya no está en juego (entregado o devuelto): vuelve deprisa a proteger los que quedan.</summary>
        public void StandDown(HeistStage newStage)
        {
            stage = newStage;
            IsRobbed = false;
            perception.Forget();
            machine.ChangeState(new ReturnState(this));
        }

        // ------------------------------------------------------------------ API para los estados

        public void ChangeState(IState next) => machine.ChangeState(next);

        public bool IsPreyInTerritory => IsRobbed || Vector3.Distance(perception.PreyPosition, NestPosition) < territoryRadius;

        /// <summary>Punto al azar de los alrededores del nido, dentro del mapa, para una ronda.</summary>
        public Vector3 PickPatrolPoint()
        {
            const float mapMargin = 80f;
            Vector3 point = NestPosition;
            for (int attempt = 0; attempt < 12; attempt++)
            {
                point = NestPosition + Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f) * Vector3.forward * patrolRadius;
                if (terrain.IsInside(point, mapMargin)) break;
            }
            point.y = Mathf.Max(NestPosition.y - 60f, terrain.HeightAt(point) + watchHeight);
            return point;
        }

        /// <summary>Vuela hacia un punto. Con <paramref name="tucked"/> pliega las alas y cae.</summary>
        public void FlyTowards(Vector3 target, float speedFactor, bool tucked, float deltaTime)
        {
            Vector3 desired = AvoidTerrain((target - flight.Position).normalized, ref tucked);
            IsTucked = tucked && desired.y < -0.05f;
            flight.Step(desired, stage.flight.chaseSpeed * speedFactor, tucked, stage.flight, deltaTime);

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
            perception.Sense(flight.Position, flight.Direction, Prey.Body, Prey.HasEgg, stage.sightRange, deltaTime);
            machine.Tick(deltaTime);
        }

        private void RememberStep()
        {
            previousPosition = flight.Position;
            previousDirection = flight.Direction;
        }

        /// <summary>Mira el terreno que tiene por delante y, si se va a acercar demasiado, corrige hacia arriba.</summary>
        private Vector3 AvoidTerrain(Vector3 desired, ref bool tucked)
        {
            float needed = 0f;
            for (int i = 1; i <= 4; i++)
            {
                float distance = flight.Speed * 0.35f * i;
                Vector3 ahead = flight.Position + Vector3.Slerp(flight.Direction, desired, 0.5f) * distance;
                float missing = minClearance - terrain.Clearance(ahead);
                if (missing > 0f) needed = Mathf.Max(needed, missing / distance);
            }
            if (needed <= 0f) return desired;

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
