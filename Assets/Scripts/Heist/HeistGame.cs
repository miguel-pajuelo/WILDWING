using System;
using UnityEngine;
using Wildwing.Core;
using Wildwing.Environment;
using Wildwing.Escape;
using Wildwing.Falcon;
using Wildwing.Rings;
using Random = System.Random;

namespace Wildwing.Heist
{
    /// <summary>
    /// Partida: robar los huevos del halcón de uno en uno y llevarlos al nido propio.
    /// Guarda el marcador y conecta las piezas; lo que pasa en cada fase está en su estado (Heist/States).
    /// La interfaz se entera por los eventos.
    /// </summary>
    public class HeistGame : MonoBehaviour
    {
        [SerializeField] private HeistConfig config;

        [Header("Mundo")]
        [SerializeField] private BirdNest falconNest;
        [SerializeField] private BirdNest homeNest;
        [Tooltip("De aquí sale la pareja de sitios de cada partida.")]
        [SerializeField] private NestSites sites;
        [Tooltip("Altura sobre el nido propio a la que empieza el jugador (m).")]
        [SerializeField] private float spawnHeight = 28f;

        [Header("Piezas")]
        [SerializeField] private PlayerThief thief;
        [SerializeField] private FalconFlock falcons;
        [SerializeField] private EscapeRings rings;
        [SerializeField] private DroppedEgg droppedEgg;
        [SerializeField] private ObjectiveBeacon beacon;

        private readonly StateMachine machine = new StateMachine();
        private readonly Random random = new Random();
        private EscapeRouteGenerator routes;

        /// <summary>Mensaje para el jugador: texto y segundos en pantalla.</summary>
        public event Action<string, float> Announced;
        /// <summary>El jugador ha recibido un golpe.</summary>
        public event Action PlayerHit;

        public HeistConfig Config => config;
        public PlayerThief Thief => thief;
        public FalconFlock Falcons => falcons;
        public EscapeRings Rings => rings;
        public DroppedEgg DroppedEgg => droppedEgg;
        public ObjectiveBeacon Beacon => beacon;
        public TerrainProbe Terrain { get; private set; }
        public Vector3 FalconNestPosition => falconNest.transform.position;
        public Vector3 HomePosition => homeNest.transform.position;

        public int DeliveredEggs { get; private set; }
        public int Lives { get; private set; }
        public float TimeLeft { get; private set; }
        public HeistStage Stage => config.StageFor(DeliveredEggs);
        public IState Phase => machine.Current;

        /// <summary>A dónde tiene que ir ahora el jugador, para la interfaz.</summary>
        public Vector3 Objective { get; private set; }
        public string ObjectiveName { get; private set; } = "";

        private void Awake()
        {
            Terrain = new TerrainProbe(UnityEngine.Terrain.activeTerrain);
            routes = new EscapeRouteGenerator(Terrain, rings.Settings);
        }

        private void OnEnable()
        {
            falcons.PreyHit += OnPreyHit;
            falcons.NearMiss += OnNearMiss;
            falcons.StoopStarted += OnStoopStarted;
        }

        private void OnDisable()
        {
            falcons.PreyHit -= OnPreyHit;
            falcons.NearMiss -= OnNearMiss;
            falcons.StoopStarted -= OnStoopStarted;
            Time.timeScale = 1f;
        }

        private void Start()
        {
            ResetMatch();
            machine.ChangeState(new ReadyState(this));
        }

        private void Update()
        {
            machine.Tick(Time.deltaTime);
            if (Phase is not PlayingState) return;

            TimeLeft -= Time.deltaTime;
            if (TimeLeft <= 0f) EndMatch(false, "Se ha hecho de noche.");
        }

        // ------------------------------------------------------------------ marcador

        /// <summary>Partida nueva, en otra zona del mapa. No queda nada de la anterior.</summary>
        public void ResetMatch()
        {
            DeliveredEggs = 0;
            Lives = config.lives;
            TimeLeft = config.timeLimit;

            (falconNest.transform.position, homeNest.transform.position) = sites.Pick(random);
            falcons.Initialize(thief, rings, FalconNestPosition, HomePosition);
            falconNest.SetEggs(config.EggCount);
            homeNest.SetEggs(0);
            rings.End();
            droppedEgg.Hide();
            beacon.Hide();

            Vector3 toNest = FalconNestPosition - HomePosition;
            thief.Respawn(HomePosition + Vector3.up * spawnHeight, Mathf.Atan2(toNest.x, toNest.z) * Mathf.Rad2Deg);
            falcons.ResetToNest(Stage);
        }

        public void StartMatch()
        {
            if (Phase is GameOverState) ResetMatch(); // la primera partida ya está preparada desde la pantalla inicial
            machine.ChangeState(new StealState(this));
        }

        public void StealEgg()
        {
            falconNest.SetEggs(falconNest.EggCount - 1);
            BeginEscape(Vector3.Distance(FalconNestPosition, HomePosition) * Stage.routeDetour, FalconNestPosition);
        }

        public void RecoverEgg()
        {
            droppedEgg.Hide();
            float direct = Vector3.Distance(thief.Body.position, HomePosition);
            BeginEscape(direct * 1.3f, thief.Body.position);
        }

        /// <summary>El jugador no llegó a tiempo: el huevo caído vuelve al nido del halcón.</summary>
        public void ReturnEgg()
        {
            droppedEgg.Hide();
            falconNest.SetEggs(falconNest.EggCount + 1);
            falcons.StandDown(Stage);
            Announce("El huevo ha vuelto al nido del halcón", 3.5f);
            machine.ChangeState(new StealState(this));
        }

        public void DeliverEgg()
        {
            thief.DropEgg();
            DeliveredEggs++;
            homeNest.SetEggs(DeliveredEggs, animate: true);
            FlightRingAudio.PlayFinishFanfare();

            if (DeliveredEggs >= config.EggCount)
            {
                EndMatch(true, "Has salvado los " + config.EggCount + " huevos.");
                return;
            }

            falcons.StandDown(Stage);
            Announce($"¡Huevo a salvo! {DeliveredEggs} de {config.EggCount}\nLos halcones están más furiosos", 4f);
            machine.ChangeState(new StealState(this));
        }

        /// <summary>Crea una ruta desde el jugador hasta su nido.</summary>
        public EscapeRoute PlanRoute(float length)
        {
            Vector3 start = thief.Body.position;
            Vector3 goal = HomePosition + Vector3.up * spawnHeight;
            return routes.Generate(start, thief.Body.linearVelocity, goal, length, Stage.ringSpacing, Stage.flight, falcons.Leader.Flight.Position, Stage.reactionDelay, random);
        }

        private void BeginEscape(float length, Vector3 alarmPosition)
        {
            EscapeRoute route = PlanRoute(length);
            thief.TakeEgg(Stage.eggDrag);
            falcons.OnEggStolen(alarmPosition, route.ExtraHeadStart);
            rings.Begin(route, thief.Bird);
            FlightRingAudio.PlayStartChime();
            machine.ChangeState(new EscapeState(this));
        }

        private void EndMatch(bool won, string reason)
        {
            rings.End();
            machine.ChangeState(new GameOverState(this, won, reason));
        }

        // ------------------------------------------------------------------ interfaz

        public void SetObjective(Vector3 position, string objectiveName)
        {
            Objective = position;
            ObjectiveName = objectiveName;
        }

        public void Announce(string message, float seconds) => Announced?.Invoke(message, seconds);

        // ------------------------------------------------------------------ halcones

        private void OnPreyHit()
        {
            if (Phase is not PlayingState) return;

            Lives--;
            thief.Protect(config.invulnerableTime);
            PlayerHit?.Invoke();
            FlightRingAudio.PlayTimeoutWarning();

            if (Lives <= 0)
            {
                EndMatch(false, "Los halcones te han cazado.");
                return;
            }

            if (!thief.HasEgg)
            {
                Announce("¡Te ha golpeado!", 2f);
                return;
            }

            thief.DropEgg();
            rings.End();
            droppedEgg.Drop(thief.Body.position, Terrain);
            machine.ChangeState(new DroppedEggState(this));
        }

        private void OnNearMiss()
        {
            if (Phase is not PlayingState) return;
            thief.Bird.ApplyBoost(Mathf.Max(80f, thief.Bird.Speed + 10f), 0.9f);
            Announce("¡Esquivado!", 1.2f);
        }

        private void OnStoopStarted(FalconController falcon)
        {
            if (Phase is PlayingState) Announce($"¡{falcon.Tactic.Name} en picado!\nGira en el último momento", 1.4f);
        }
    }
}
