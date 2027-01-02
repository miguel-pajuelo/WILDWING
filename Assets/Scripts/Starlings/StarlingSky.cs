using System;
using System.Collections.Generic;
using UnityEngine;
using Wildwing.Core;

namespace Wildwing.Starlings
{
    /// <summary>
    /// Bandadas de estorninos que recorren el mapa. Solo se ve, y solo se calcula, la más cercana al jugador.
    /// Quien se mete dentro queda cubierto: la bandada lo acompaña unos segundos y luego se marcha a descansar.
    /// No sabe nada de la partida: solo avisa de cuándo empieza y termina la cobertura.
    /// </summary>
    public class StarlingSky : MonoBehaviour
    {
        [SerializeField] private Material material;

        [Header("Bandadas")]
        [SerializeField, Range(1, 12)] private int flockCount = 6;
        [Tooltip("Pájaros de la bandada que se ve.")]
        [SerializeField, Range(100, 8000)] private int birdCount = 4000;
        [Tooltip("Tamaño de la bandada (m): mitad del ancho, del alto y del largo.")]
        [SerializeField] private Vector3 size = new Vector3(66f, 30f, 56f);
        [Tooltip("A más distancia no se dibuja ni se calcula (m).")]
        [SerializeField] private float viewDistance = 650f;
        [SerializeField] private float birdSize = 1.25f;
        [SerializeField] private BoidRules rules = BoidRules.Default;

        [Header("Cobertura")]
        [Tooltip("El jugador está cubierto si tiene suficientes pájaros a esta distancia (m).")]
        [SerializeField] private float coverRadius = 18f;
        [SerializeField] private int birdsToCover = 40;
        [Tooltip("Segundos que lo acompañan.")] [SerializeField] private float escortTime = 6f;
        [Tooltip("Segundos hasta que esa bandada puede volver a cubrir a alguien.")] [SerializeField] private float restTime = 20f;

        [Header("De quién se apartan")]
        [SerializeField] private float falconFearRadius = 30f;
        [SerializeField] private float guestSpace = 8f;

        private readonly List<StarlingFlock> flocks = new List<StarlingFlock>();
        private readonly List<Vector4> dangers = new List<Vector4>();
        private TerrainProbe terrain;
        private Murmuration birds;
        private Rigidbody guest;
        private IReadOnlyList<Transform> falcons;
        private StarlingFlock visible;
        private float visibility; // 0..1: los pájaros crecen y encogen para no aparecer de golpe
        private float uncoveredTime;

        public event Action CoverStarted;
        public event Action CoverEnded;

        /// <summary>¿Está el jugador escondido dentro de una bandada?</summary>
        public bool IsCovering { get; private set; }

        /// <summary>Bandada cercana en la que el jugador se puede esconder ahora mismo.</summary>
        public bool TryGetShelter(out Vector3 position)
        {
            position = visible != null ? birds.Heart : Vector3.zero;
            return visible != null && visibility > 0.5f && !visible.IsTired && !IsCovering;
        }

        /// <summary>Reparte las bandadas por el mapa.</summary>
        public void Begin(Rigidbody newGuest, IReadOnlyList<Transform> newFalcons)
        {
            guest = newGuest;
            falcons = newFalcons;
            terrain ??= new TerrainProbe(Terrain.activeTerrain);
            birds ??= new Murmuration(birdCount, size, terrain);

            EndCover();
            visible = null;
            visibility = 0f;
            flocks.Clear();
            for (int i = 0; i < flockCount; i++) flocks.Add(new StarlingFlock(terrain, PickStart()));
        }

        /// <summary>Trae una bandada, ya formada, a ese sitio.</summary>
        public void Gather(Vector3 position)
        {
            EndCover();
            flocks.Remove(Nearest(out _));
            visible = new StarlingFlock(terrain, position);
            flocks.Add(visible);
            visibility = 1f;
            birds.MoveTo(visible);
        }

        /// <summary>Centro de la bandada que se ve: ahí siempre hay pájaros.</summary>
        public Vector3 Heart => birds.Heart;

        /// <summary>Metros que hay, en esa dirección, entre el último pájaro de la bandada que se ve y un punto. Negativo: está más adentro.</summary>
        public float GapBehind(Vector3 point, Vector3 direction) => Vector3.Dot(point, direction) - birds.ReachTowards(direction);

        private void OnDisable() => birds?.Finish();

        private void OnDestroy() => birds?.Dispose();

        private void Update()
        {
            if (guest == null || Time.deltaTime <= 0f) return;

            foreach (StarlingFlock flock in flocks) flock.Tick(guest.position, guest.linearVelocity, Time.deltaTime);
            ChooseVisible();
            if (visible == null) return;

            dangers.Clear();
            dangers.Add(WithRadius(guest.transform.position, guestSpace));
            foreach (Transform falcon in falcons) dangers.Add(WithRadius(falcon.position, falconFearRadius));
            birds.Begin(visible, dangers, rules, birdSize * visibility, Mathf.Min(Time.deltaTime, 0.05f));
        }

        private void LateUpdate()
        {
            if (visible == null) return;
            birds.Finish();
            birds.Draw(material, visible.Position);
            if (Time.deltaTime > 0f) UpdateCover();
        }

        // ------------------------------------------------------------------ qué bandada se ve

        private void ChooseVisible()
        {
            const float fadeTime = 1.2f;
            const float advantage = 0.8f; // para cambiar, la otra tiene que estar bastante más cerca

            StarlingFlock nearest = Nearest(out float nearestDistance);
            bool change = visible == null || (visible != nearest && !IsCovering && nearestDistance < DistanceTo(visible) * advantage);
            bool show = visible != null && !change && DistanceTo(visible) < viewDistance;
            visibility = Mathf.MoveTowards(visibility, show ? 1f : 0f, Time.deltaTime / fadeTime);
            if (visibility > 0f) return;

            visible = nearestDistance < viewDistance ? nearest : null;
            if (visible != null) birds.MoveTo(visible);
        }

        private StarlingFlock Nearest(out float distance)
        {
            StarlingFlock nearest = null;
            distance = float.MaxValue;
            foreach (StarlingFlock flock in flocks)
            {
                if (DistanceTo(flock) >= distance) continue;
                nearest = flock;
                distance = DistanceTo(flock);
            }
            return nearest;
        }

        private float DistanceTo(StarlingFlock flock) => Vector3.Distance(flock.Position, guest.position);

        /// <summary>De varios puntos al azar, el más alejado del jugador y de las demás bandadas: así quedan repartidas.</summary>
        private Vector3 PickStart()
        {
            Vector3 best = Vector3.zero;
            float bestSpace = -1f;
            for (int attempt = 0; attempt < 8; attempt++)
            {
                Vector3 point = terrain.RandomPoint(180f, 60f);
                float space = Vector3.Distance(point, guest.position);
                foreach (StarlingFlock flock in flocks) space = Mathf.Min(space, Vector3.Distance(point, flock.Position));
                if (space <= bestSpace) continue;
                best = point;
                bestSpace = space;
            }
            return best;
        }

        // ------------------------------------------------------------------ cobertura

        private void UpdateCover()
        {
            const float grace = 1.2f; // un hueco momentáneo entre los pájaros no lo descubre

            bool surrounded = !visible.IsTired && birds.CountNear(guest.transform.position, coverRadius) >= birdsToCover;
            uncoveredTime = surrounded ? 0f : uncoveredTime + Time.deltaTime;

            if (!IsCovering && surrounded)
            {
                IsCovering = true;
                visible.BeginEscort(guest.position, guest.linearVelocity, escortTime);
                CoverStarted?.Invoke();
            }
            else if (IsCovering && (uncoveredTime > grace || !visible.IsEscorting))
            {
                EndCover();
            }
        }

        private void EndCover()
        {
            if (!IsCovering) return;
            IsCovering = false;
            visible.EndEscort(restTime);
            CoverEnded?.Invoke();
        }

        private static Vector4 WithRadius(Vector3 position, float radius) => new Vector4(position.x, position.y, position.z, radius);
    }
}
