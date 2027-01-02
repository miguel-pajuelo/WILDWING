using System;
using System.Linq;
using UnityEngine;
using Wildwing.Core;
using Wildwing.Environment;
using Wildwing.Escape;
using Wildwing.Falcon;
using Wildwing.Rings;
using Wildwing.Starlings;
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
        [SerializeField] private StarlingSky starlings;
        [SerializeField] private EscapeRings rings;
        [SerializeField] private DroppedEgg droppedEgg;
        [SerializeField] private ObjectiveBeacon beacon;

        [Header("Presentación")]
        [SerializeField] private CinematicCamera cinematic;
        [SerializeField] private AutoPilot pilot;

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
        public StarlingSky Starlings => starlings;
        public EscapeRings Rings => rings;
        public DroppedEgg DroppedEgg => droppedEgg;
        public ObjectiveBeacon Beacon => beacon;
        public CinematicCamera Cinematic => cinematic;
        public AutoPilot Pilot => pilot;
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
            falcons.EggPickedUp += OnEggPickedUp;
            falcons.EggReturned += ReturnEgg;
            starlings.CoverStarted += OnCoverStarted;
            starlings.CoverEnded += OnCoverEnded;
        }

        private void OnDisable()
        {
            falcons.PreyHit -= OnPreyHit;
            falcons.NearMiss -= OnNearMiss;
            falcons.StoopStarted -= OnStoopStarted;
            falcons.EggPickedUp -= OnEggPickedUp;
            falcons.EggReturned -= ReturnEgg;
            starlings.CoverStarted -= OnCoverStarted;
            starlings.CoverEnded -= OnCoverEnded;
        }

        private void OnDestroy() => Time.timeScale = 1f;

        private void Start()
        {
            ResetMatch();
            machine.ChangeState(new IntroState(this));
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
            (falconNest.transform.position, homeNest.transform.position) = sites.Pick(random);
            PrepareMatch();
        }

        /// <summary>Deja todo listo para empezar, sin cambiar los nidos de sitio.</summary>
        public void PrepareMatch()
        {
            DeliveredEggs = 0;
            Lives = config.lives;
            TimeLeft = config.timeLimit;

            falcons.Initialize(thief, rings, FalconNestPosition, HomePosition);
            falconNest.SetEggs(config.EggCount);
            homeNest.SetEggs(0);
            rings.End();
            droppedEgg.Hide();
            beacon.Hide();

            Vector3 toNest = FalconNestPosition - HomePosition;
            thief.Respawn(HomePosition + Vector3.up * spawnHeight, Mathf.Atan2(toNest.x, toNest.z) * Mathf.Rad2Deg);
            falcons.ResetToNest(Stage);
            starlings.Begin(thief.Body, falcons.Falcons.Select(falcon => falcon.transform).ToList());
        }

        /// <summary>Empieza la partida que ha dejado preparada la presentación.</summary>
        public void StartMatch() => machine.ChangeState(new StealState(this));

        /// <summary>Otra partida desde el principio, sin presentación, se haya quedado donde se haya quedado la anterior.</summary>
        public void RestartMatch()
        {
            ResetMatch();
            StartMatch();
            cinematic.Cut();
            Announce("", 0f); // que no quede en pantalla un aviso de la anterior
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

        /// <summary>Los halcones han llevado el huevo de vuelta a su nido.</summary>
        private void ReturnEgg()
        {
            if (Phase is not LostEggState) return;
            droppedEgg.Hide();
            falconNest.SetEggs(falconNest.EggCount + 1);
            falcons.StandDown(Stage);
            Announce("El huevo está otra vez en su nido", 3.5f);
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
            Flee(length, alarmPosition, 0f);
            machine.ChangeState(new EscapeState(this));
        }

        /// <summary>Un robo para la presentación: es como los de verdad, pero no cuenta y los halcones ya vienen detrás.</summary>
        public void RehearseRobbery()
        {
            Vector3 toHome = HomePosition - FalconNestPosition;
            thief.Respawn(FalconNestPosition + Vector3.up * 18f, Mathf.Atan2(toHome.x, toHome.z) * Mathf.Rad2Deg);
            thief.Bird.ApplyBoost(65f, 1.5f);
            falconNest.SetEggs(config.EggCount - 1);
            Flee(toHome.magnitude * Stage.routeDetour, FalconNestPosition, -Stage.reactionDelay);
        }

        /// <summary>El jugador se lleva un huevo: se encienden los aros y salen los halcones.</summary>
        private void Flee(float length, Vector3 alarmPosition, float extraDelay)
        {
            EscapeRoute route = PlanRoute(length);
            thief.TakeEgg(Stage.eggDrag);
            falcons.OnEggStolen(alarmPosition, route.ExtraHeadStart + extraDelay);
            rings.Begin(route, thief.Bird);
            FlightRingAudio.PlayStartChime();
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
            machine.ChangeState(new LostEggState(this));
            falcons.OnEggDropped(droppedEgg.transform);
        }

        private void OnEggPickedUp()
        {
            if (Phase is not LostEggState) return;
            droppedEgg.AttachTo(falcons.Carrier.transform);
            Announce($"El {falcons.Carrier.Tactic.Name} se lleva el huevo\nQuítaselo en el aire o espera en su nido", 4f);
        }

        private void OnNearMiss()
        {
            if (Phase is not PlayingState) return;
            thief.Bird.ApplyBoost(Mathf.Max(80f, thief.Bird.Speed + 10f), 0.9f);
            Announce("¡Esquivado!", 1.2f);
        }

        private void OnStoopStarted(FalconController falcon)
        {
            if (Phase is PlayingState) Announce($"¡{falcon.Tactic.Name} al ataque!\nGira en el último momento", 1.4f);
        }

        // ------------------------------------------------------------------ estorninos

        private void OnCoverStarted()
        {
            thief.IsHidden = true;
            if (Phase is not PlayingState) return;
            thief.Bird.ApplyBoost(Mathf.Max(config.coverBoostSpeed, thief.Bird.Speed + 8f), config.coverBoostTime);
            Announce("Escondido entre los estorninos\nLos halcones no te ven", 2f);
        }

        private void OnCoverEnded() => thief.IsHidden = false;
    }
}
