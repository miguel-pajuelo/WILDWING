using System;
using System.Collections.Generic;
using UnityEngine;
using Wildwing.Falcon;
using Wildwing.Rings;

namespace Wildwing.Escape
{
    /// <summary>
    /// Coloca en el mundo los aros de una EscapeRoute, impulsa al pájaro al cruzarlos y sigue su progreso.
    /// Los aros se reutilizan de una ruta a otra (object pool).
    /// </summary>
    public class EscapeRings : MonoBehaviour, IPreyForecast
    {
        [SerializeField] private FlightRing ringPrefab;
        [SerializeField] private EscapeRouteSettings settings = new EscapeRouteSettings();

        [Header("Recorrido")]
        [Tooltip("Aros por delante del siguiente que ya se pueden cruzar, por si el jugador se salta uno.")]
        [SerializeField, Range(0, 3)] private int reachableAhead = 2;
        [Tooltip("Aros visibles por delante del siguiente.")]
        [SerializeField, Range(1, 12)] private int visibleAhead = 6;
        [Tooltip("Si se aleja más que esto de la ruta, se da por perdida (m).")]
        [SerializeField] private float lostDistance = 260f;

        [Header("Corriente de aire")]
        [Tooltip("Durante el impulso, una corriente lleva al pájaro hacia la altura de la ruta. Velocidad máxima (m/s).")]
        [SerializeField] private float maxUpdraft = 18f;
        [Tooltip("Distancia horizontal a la ruta hasta la que ayuda la corriente (m).")]
        [SerializeField] private float updraftWidth = 60f;
        [Tooltip("Velocidad extra por cada aro seguido sin fallar (m/s).")]
        [SerializeField] private float chainBonus = 0.3f;

        private readonly List<FlightRing> pool = new List<FlightRing>();
        private EscapeRoute route;
        private BirdController bird;
        private int nextRing;
        private float progress;
        private float offRoute;

        /// <summary>Aro cruzado; el parámetro es cuántos lleva seguidos.</summary>
        public event Action<int> RingCrossed;

        public EscapeRouteSettings Settings => settings;
        public bool IsActive => route != null;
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
            nextRing = 0;
            progress = 0f;
            offRoute = 0f;
            Chain = 0;

            for (int i = 0; i < route.RingDistances.Count; i++)
            {
                float distance = route.RingDistances[i];
                Ring(i).transform.SetPositionAndRotation(route.PositionAt(distance), Quaternion.LookRotation(route.DirectionAt(distance)));
            }
            RefreshRings();
        }

        public void End()
        {
            route = null;
            foreach (FlightRing ring in pool) ring.SetVisible(false);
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
            if (!IsActive || index < nextRing || index >= route.RingDistances.Count) return;

            Chain = index == nextRing ? Chain + 1 : 1;
            nextRing = index + 1;
            bird.ApplyBoost(route.BoostSpeed + chainBonus * (Chain - 1), settings.boostDuration);
            FlightRingAudio.PlayRingPass(1f + 0.06f * Mathf.Min(Chain, 10));
            RefreshRings();
            RingCrossed?.Invoke(Chain);
        }

        private void RefreshRings()
        {
            int count = route.RingDistances.Count;
            for (int i = 0; i < pool.Count; i++)
            {
                bool visible = i >= nextRing && i < count && i <= nextRing + visibleAhead;
                pool[i].SetVisible(visible);
                if (!visible) continue;

                RingRole role = i == count - 1 && i <= nextRing + reachableAhead ? RingRole.Finish
                              : i == nextRing ? RingRole.Next
                              : i <= nextRing + reachableAhead ? RingRole.Start
                              : RingRole.Future;
                pool[i].SetRole(role);
            }
        }

        private void FixedUpdate()
        {
            if (!IsActive) return;

            TrackProgress();
            SkipMissedRings();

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

        private void SkipMissedRings()
        {
            const float passed = 25f;
            int before = nextRing;
            while (nextRing < route.RingDistances.Count && progress > route.RingDistances[nextRing] + passed) nextRing++;
            if (nextRing == before) return;

            Chain = 0;
            RefreshRings();
        }
    }
}
