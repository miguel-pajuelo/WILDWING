using System;
using System.Collections.Generic;
using UnityEngine;
using Wildwing.Heist;

namespace Wildwing.Falcon
{
    /// <summary>
    /// Los halcones de un nido. Cada uno caza a su manera (HuntTactic); la bandada solo coordina:
    /// quién vigila el nido, quién puede atacar en cada momento, y que se avisen si uno ve al ladrón.
    /// La partida habla con la bandada, no con cada halcón.
    /// </summary>
    public class FalconFlock : MonoBehaviour
    {
        [SerializeField] private FalconController falconPrefab;
        [Tooltip("Un halcón por elemento. El primero es el líder: la ruta de huida se calcula para poder dejarlo atrás.")]
        [SerializeField] private HuntStyle[] styles = { HuntStyle.Pursuer, HuntStyle.Interceptor, HuntStyle.Charger, HuntStyle.Stalker };
        [Tooltip("Separación que intentan mantener entre ellos (m).")]
        [SerializeField] private float separation = 35f;

        private readonly List<FalconController> falcons = new List<FalconController>();
        private HeistStage stage;
        private bool robbed;
        private float lastAttack;
        private FalconController lastAttacker;
        private float shiftTime;
        private int watcher;

        /// <summary>Un halcón se lanza a por el jugador.</summary>
        public event Action<FalconController> StoopStarted;
        public event Action PreyHit;
        public event Action NearMiss;
        /// <summary>Uno ha cogido el huevo caído y se lo lleva.</summary>
        public event Action EggPickedUp;
        /// <summary>El huevo ha llegado de vuelta al nido.</summary>
        public event Action EggReturned;

        public IReadOnlyList<FalconController> Falcons => falcons;
        public FalconController Leader => falcons[0];
        public IPreyForecast Forecast { get; private set; }
        /// <summary>El que va a por el huevo caído o lo lleva ya de vuelta. Nulo si no hay ninguno caído.</summary>
        public FalconController Carrier { get; private set; }

        /// <summary>¿Hay alguno encima del nido? Si no, es el momento de robar.</summary>
        public bool IsGuardingNest => falcons.Exists(falcon => falcon.IsGuardingNest);

        private void Awake()
        {
            foreach (HuntStyle style in styles)
            {
                FalconController falcon = Instantiate(falconPrefab, transform);
                falcon.Join(this, style);
                falcon.name = falcon.Tactic.Name;
                falcon.StoopStarted += () => StoopStarted?.Invoke(falcon);
                falcon.PreyHit += () => PreyHit?.Invoke();
                falcon.NearMiss += () => NearMiss?.Invoke();
                falcons.Add(falcon);
            }
        }

        public void Initialize(IFalconPrey prey, IPreyForecast forecast, Vector3 nestPosition, Vector3 preyHome)
        {
            Forecast = forecast;
            foreach (FalconController falcon in falcons) falcon.Initialize(prey, nestPosition, preyHome);
        }

        // ------------------------------------------------------------------ avisos de la partida

        /// <summary>Nueva partida: aparecen repartidos alrededor del nido.</summary>
        public void ResetToNest(HeistStage newStage)
        {
            BeginStage(newStage);
            for (int i = 0; i < falcons.Count; i++) falcons[i].ResetToNest(newStage, 360f * i / falcons.Count);
        }

        public void OnEggStolen(Vector3 position, float extraDelay)
        {
            robbed = true;
            Carrier = null;
            // El líder reacciona cuando dice la etapa (con eso se calcula la ruta); los demás, un poco después y nunca a la vez.
            foreach (FalconController falcon in falcons)
                falcon.OnEggStolen(position, falcon == Leader ? extraDelay : extraDelay + UnityEngine.Random.Range(0f, 2f));
        }

        /// <summary>Al jugador se le ha caído el huevo: el más cercano va a por él y los demás lo escoltan.</summary>
        public void OnEggDropped(Transform egg)
        {
            robbed = false;
            Carrier = falcons[0];
            foreach (FalconController falcon in falcons)
                if (Vector3.Distance(falcon.Flight.Position, egg.position) < Vector3.Distance(Carrier.Flight.Position, egg.position)) Carrier = falcon;
            foreach (FalconController falcon in falcons) falcon.OnEggDropped(egg);
        }

        public void NotifyEggPickedUp() => EggPickedUp?.Invoke();
        public void NotifyEggReturned() => EggReturned?.Invoke();

        /// <summary>El huevo ya no está en juego: vuelven a proteger los que quedan.</summary>
        public void StandDown(HeistStage newStage)
        {
            BeginStage(newStage);
            foreach (FalconController falcon in falcons) falcon.StandDown(newStage);
        }

        private void BeginStage(HeistStage newStage)
        {
            stage = newStage;
            robbed = false;
            Carrier = null;
            shiftTime = 0f;
            watcher = UnityEngine.Random.Range(0, falcons.Count);
        }

        // ------------------------------------------------------------------ coordinación

        /// <summary>¿Le toca vigilar pegado al nido? Entre turno y turno hay unos segundos en los que no le toca a nadie.</summary>
        public bool IsOnWatch(FalconController falcon) => falcons[watcher] == falcon && shiftTime < stage.watchTime;

        /// <summary>
        /// Si le han robado un huevo, van todos. Escoltando uno, salen hasta dos y otro se queda con el que lo lleva.
        /// Si no falta ninguno, solo sale uno a echar al intruso.
        /// </summary>
        public bool MayChase(FalconController falcon)
        {
            if (robbed) return true;
            int hunting = 0;
            foreach (FalconController other in falcons) if (other != falcon && other.IsHunting) hunting++;
            return hunting < (Carrier != null ? 2 : 1);
        }

        /// <summary>Puesto en la formación, respecto al que lleva el huevo: uno a cada lado y otro por encima y detrás.</summary>
        public Vector3 EscortSlot(FalconController falcon)
        {
            int place = 0;
            foreach (FalconController other in falcons)
            {
                if (other == falcon) break;
                if (other != Carrier) place++;
            }
            return place switch
            {
                0 => new Vector3(-38f, 4f, -14f),
                1 => new Vector3(38f, 4f, -14f),
                _ => new Vector3(0f, 18f, -40f),
            };
        }

        /// <summary>
        /// Pide turno para atacar. Limita cuántos se lanzan a la vez para que siempre se pueda esquivar, y al último
        /// que atacó le toca esperar el doble: así se alternan. Mientras no falten huevos tienen más paciencia, y escoltando uno, mucha menos.
        /// </summary>
        public bool RequestAttack(FalconController falcon)
        {
            if (robbed && !falcon.Tactic.WaitsForTurn)
            {
                lastAttack = Time.time;
                return true;
            }

            const float patience = 1.8f;
            const float urgency = 0.35f; // el ladrón ha venido a por el huevo: no hay tiempo que perder
            float wait = stage.attackGap * (robbed ? 1f : Carrier != null ? urgency : patience);
            if (falcon == lastAttacker) wait *= 2f;
            if (Time.time < lastAttack + wait) return false;

            int attacking = 0;
            foreach (FalconController other in falcons) if (other.IsStooping) attacking++;
            if (attacking >= (Carrier != null ? 2 : stage.maxAttackers)) return false;

            lastAttack = Time.time;
            lastAttacker = falcon;
            return true;
        }

        /// <summary>Uno ha visto a un intruso y sale a echarlo. Antes de atacar le deja unos segundos: los justos para entrar deprisa.</summary>
        public void NoticeIntruder()
        {
            if (!robbed && Carrier == null) lastAttack = Time.time;
        }

        /// <summary>Hacia dónde apartarse para no volar pegado a otro halcón (0 = no hay nadie cerca).</summary>
        public Vector3 SeparationFor(FalconController falcon)
        {
            Vector3 push = Vector3.zero;
            foreach (FalconController other in falcons)
            {
                Vector3 away = falcon.Flight.Position - other.Flight.Position;
                float distance = away.magnitude;
                if (other != falcon && distance < separation && distance > 0.01f) push += away / distance * (1f - distance / separation);
            }
            return push;
        }

        private void FixedUpdate()
        {
            if (stage == null) return;

            shiftTime += Time.fixedDeltaTime;
            if (shiftTime > stage.watchTime + stage.watchGap)
            {
                shiftTime = 0f;
                watcher = (watcher + 1) % falcons.Count;
            }
            if (robbed) ShareSighting();
        }

        /// <summary>El que ve al ladrón avisa a los demás de por dónde va.</summary>
        private void ShareSighting()
        {
            FalconController spotter = falcons.Find(falcon => falcon.Perception.SeesPrey);
            if (spotter == null) return;
            foreach (FalconController falcon in falcons)
                if (!falcon.Perception.SeesPrey) falcon.Perception.Report(spotter.Perception.PreyPosition, spotter.Perception.PreyVelocity);
        }
    }
}
