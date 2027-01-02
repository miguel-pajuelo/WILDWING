using System.Collections.Generic;
using UnityEngine;
using Wildwing.Falcon;
using Wildwing.Rings;

namespace Wildwing.Escape
{
    /// <summary>
    /// Coloca en el mundo los aros de una EscapeRoute, impulsa al pájaro al cruzarlos y sigue su progreso.
    /// Vale cualquier aro encendido (naranja, verde o dorado), en el orden que sea: cruzarlo enciende los siguientes.
    /// Los aros se reutilizan de una ruta a otra (object pool).
    /// </summary>
    public class EscapeRings : MonoBehaviour, IPreyForecast
    {
        [SerializeField] private FlightRing ringPrefab;
        [SerializeField] private EscapeRouteSettings settings = new EscapeRouteSettings();

        [Header("Recorrido")]
        [Tooltip("Aros encendidos por delante del siguiente: también se pueden cruzar.")]
        [SerializeField, Range(0, 3)] private int reachableAhead = 2;
        [Tooltip("Aros visibles por delante del siguiente.")]
        [SerializeField, Range(1, 12)] private int visibleAhead = 6;
        [Tooltip("Un aro que se ha saltado sigue encendido hasta que lo deja esta distancia atrás (m).")]
        [SerializeField] private float keepLitBehind = 130f;
        [Tooltip("Segundos sin cruzar ninguno hasta que se rompe la cadena.")]
        [SerializeField] private float chainTime = 5f;
        [Tooltip("Si se aleja más que esto de la ruta, se da por perdida (m).")]
        [SerializeField] private float lostDistance = 260f;

        [Header("Corriente de aire")]
        [Tooltip("Durante el impulso, una corriente lleva al pájaro hacia la altura de la ruta. Velocidad máxima (m/s).")]
        [SerializeField] private float maxUpdraft = 18f;
        [Tooltip("Distancia horizontal a la ruta hasta la que ayuda la corriente (m).")]
        [SerializeField] private float updraftWidth = 60f;
        [Tooltip("Velocidad extra por cada aro de la cadena (m/s).")]
        [SerializeField] private float chainBonus = 0.3f;

        private readonly List<FlightRing> pool = new List<FlightRing>();
        private readonly HashSet<int> crossed = new HashSet<int>();
        private EscapeRoute route;
        private BirdController bird;
        private int nextRing;     // el primero que tiene por delante
        private int firstLit;     // los anteriores ya han quedado muy atrás
        private float lastCrossing;
        private float progress;
        private float offRoute;

        public EscapeRouteSettings Settings => settings;
        public bool IsActive => route != null;
        /// <summary>Aros cruzados seguidos, sin dejar pasar demasiado tiempo entre uno y otro.</summary>
        public int Chain { get; private set; }
        public bool HasNextRing => IsActive && nextRing < route.RingDistances.Count;
        public Vector3 NextRingPosition => pool[nextRing].transform.position;
        /// <summary>¿Se ha alejado tanto que la ruta ya no le sirve?</summary>
        public bool IsLost => IsActive && offRoute > lostDistance;

        /// <summary>Punto de la ruta que queda unos metros por delante del jugador, si la está siguiendo.</summary>
        public bool TryForecast(float metresAhead, out Vector3 point)
        {
            const float followingDistance = 120f;
            bool isFollowing = IsActive && offRoute < followingDistance;
            point = isFollowing ? route.PositionAt(Mathf.Min(progress + metresAhead, route.Length)) : Vector3.zero;
            return isFollowing;
        }

        public void Begin(EscapeRoute newRoute, BirdController target)
        {
            End();
            route = newRoute;
            bird = target;
            nextRing = firstLit = 0;
            crossed.Clear();
            progress = 0f;
            offRoute = 0f;
            Chain = 0;

            for (int i = 0; i < route.RingDistances.Count; i++)
            {
                float distance = route.RingDistances[i];
                FlightRing ring = Ring(i);
                ring.Track(bird);
                ring.transform.SetPositionAndRotation(route.PositionAt(distance), Quaternion.LookRotation(route.DirectionAt(distance)));
            }
            RefreshRings();
        }

        public void End()
        {
            route = null;
            foreach (FlightRing ring in pool) ring.Hide();
            if (bird != null) bird.Updraft = 0f;
        }

        private FlightRing Ring(int index)
        {
            while (pool.Count <= index)
            {
                FlightRing ring = Instantiate(ringPrefab, transform);
                ring.name = $"Aro {pool.Count + 1}";
                ring.Crossed += OnRingCrossed;
                pool.Add(ring);
            }
            return pool[index];
        }

        private void OnRingCrossed(FlightRing ring)
        {
            int index = pool.IndexOf(ring);
            if (!IsActive || index >= route.RingDistances.Count || !crossed.Add(index)) return;

            Chain++;
            lastCrossing = Time.time;
            nextRing = Mathf.Max(nextRing, index + 1); // si vuelve a por uno que se saltó, no pierde los de delante
            bird.ApplyBoost(route.BoostSpeed + chainBonus * (Chain - 1), settings.boostDuration);
            FlightRingAudio.PlayRingPass(1f + 0.06f * Mathf.Min(Chain, 10));
            RefreshRings();
        }

        private void RefreshRings()
        {
            int count = route.RingDistances.Count;
            for (int i = 0; i < pool.Count; i++)
            {
                bool visible = i < count && i >= firstLit && i <= nextRing + visibleAhead && !crossed.Contains(i);
                if (!visible)
                {
                    pool[i].Hide();
                    continue;
                }

                RingRole role = i == count - 1 && i <= nextRing + reachableAhead ? RingRole.Finish
                              : i == nextRing ? RingRole.Next
                              : i <= nextRing + reachableAhead ? RingRole.Start
                              : RingRole.Future;
                pool[i].Show(role);
            }
        }

        private void FixedUpdate()
        {
            if (!IsActive) return;

            TrackProgress();
            PassRings();
            if (Time.time > lastCrossing + chainTime) Chain = 0;

            float error = route.PositionAt(progress).y - bird.transform.position.y;
            bool helps = bird.IsBoosted && offRoute < updraftWidth;
            float wanted = helps ? Mathf.Clamp(error * 0.9f, -maxUpdraft, maxUpdraft) : 0f;
            bird.Updraft = Mathf.MoveTowards(bird.Updraft, wanted, 60f * Time.fixedDeltaTime);
        }

        /// <summary>Busca el punto de la ruta más cercano, solo cerca del último: si la ruta se cruza a sí misma, no salta.</summary>
        private void TrackProgress()
        {
            Vector3 position = bird.transform.position;
            float bestDistance = float.MaxValue, best = progress;
            for (float d = Mathf.Max(0f, progress - 20f); d <= Mathf.Min(route.Length, progress + 90f); d += 5f)
            {
                Vector3 offset = route.PositionAt(d) - position;
                offset.y = 0f;
                if (offset.sqrMagnitude >= bestDistance) continue;
                bestDistance = offset.sqrMagnitude;
                best = d;
            }
            progress = best;
            offRoute = Mathf.Sqrt(bestDistance);
        }

        /// <summary>Avanza con el jugador aunque no cruce los aros.</summary>
        private void PassRings()
        {
            const float passed = 25f;
            int next = Mathf.Max(nextRing, CountPassed(passed));
            int lit = CountPassed(keepLitBehind);
            if (next == nextRing && lit == firstLit) return;

            nextRing = next;
            firstLit = lit;
            RefreshRings();
        }

        /// <summary>Cuántos aros ha dejado ya a más de esa distancia por detrás.</summary>
        private int CountPassed(float metresBehind)
        {
            int count = 0;
            while (count < route.RingDistances.Count && progress > route.RingDistances[count] + metresBehind) count++;
            return count;
        }
    }
}
