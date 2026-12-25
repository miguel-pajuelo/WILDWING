using UnityEngine;
using Wildwing.Core;

namespace Wildwing.Starlings
{
    /// <summary>
    /// Una bandada que recorre el mapa. Aquí solo está el punto al que siguen sus pájaros: a dónde va y a qué velocidad.
    /// Los pájaros (Murmuration) solo existen para la bandada más cercana al jugador, así que las demás no cuestan nada.
    /// </summary>
    public sealed class StarlingFlock
    {
        private const float WanderSpeed = 27f;
        private const float WanderAcceleration = 9f;
        private const float EscortSpeed = 130f;
        private const float EscortAcceleration = 75f;
        private const float MapMargin = 180f;
        private const float MinClearance = 38f;
        private const float EscortClearance = 16f;
        private const float WelcomeDistance = 190f;

        private readonly TerrainProbe terrain;
        private Vector3 waypoint;
        private Vector3 lastGuestVelocity;
        private float escortLeft;
        private float restLeft;

        public StarlingFlock(TerrainProbe terrain, Vector3 position)
        {
            this.terrain = terrain;
            Position = position;
            waypoint = position;
        }

        public Vector3 Position { get; private set; }
        public Vector3 Velocity { get; private set; }

        /// <summary>¿Va arropando al jugador?</summary>
        public bool IsEscorting => escortLeft > 0f;
        /// <summary>¿Vuela a la velocidad del jugador, porque lo arropa o porque lo ve venir?</summary>
        public bool IsMatchingGuest { get; private set; }
        /// <summary>Lo que acaba de cambiar la velocidad del jugador. Los pájaros lo copian al arroparlo: así giran y suben con él.</summary>
        public Vector3 GuestImpulse { get; private set; }
        /// <summary>Después de arropar a alguien se aleja y durante un rato no vuelve a esconder a nadie.</summary>
        public bool IsTired => restLeft > 0f;

        /// <summary>Acompaña al jugador unos segundos. Desde ese momento él es el centro de la bandada, entre por donde entre.</summary>
        public void BeginEscort(Vector3 guestPosition, Vector3 guestVelocity, float seconds)
        {
            Position = guestPosition;
            Velocity = lastGuestVelocity = guestVelocity;
            escortLeft = seconds;
        }

        public void EndEscort(float rest)
        {
            escortLeft = 0f;
            restLeft = rest;
        }

        public void Tick(Vector3 guestPosition, Vector3 guestVelocity, float deltaTime)
        {
            restLeft = Mathf.Max(0f, restLeft - deltaTime);
            Vector3 fromGuest = Position - guestPosition;
            bool isComing = !IsTired && fromGuest.magnitude < WelcomeDistance && Vector3.Dot(fromGuest, guestVelocity) > 0f;
            IsMatchingGuest = IsEscorting || isComing;
            GuestImpulse = IsEscorting ? guestVelocity - lastGuestVelocity : Vector3.zero;
            lastGuestVelocity = guestVelocity;
            if (IsEscorting)
            {
                escortLeft -= deltaTime;
                Velocity += GuestImpulse;
                Vector3 gap = guestPosition + guestVelocity * 0.1f - Position;
                Move(guestVelocity + gap * 2f, EscortSpeed, EscortAcceleration, EscortClearance, deltaTime);
                return;
            }
            if (isComing)
            {
                // Echa a volar en su misma dirección, más deprisa cuanto más cerca lo tiene, y se pone en su camino.
                // Si lo esperase parada, el jugador la atravesaría en un segundo.
                float pace = Mathf.Lerp(0.75f, 0.3f, fromGuest.magnitude / WelcomeDistance);
                Vector3 aside = Vector3.ProjectOnPlane(-fromGuest, guestVelocity.normalized);
                Move(guestVelocity * pace + Vector3.ClampMagnitude(aside, 30f), EscortSpeed, EscortAcceleration, EscortClearance, deltaTime);
                return;
            }

            Vector3 toWaypoint = waypoint - Position;
            if (new Vector2(toWaypoint.x, toWaypoint.z).magnitude < 60f) waypoint = PickWaypoint();
            Move(toWaypoint.normalized * WanderSpeed, WanderSpeed, WanderAcceleration, MinClearance, deltaTime);
        }

        /// <summary>Punto al azar del mapa, entre 45 y 80 m por encima del terreno.</summary>
        private Vector3 PickWaypoint() => terrain.RandomPoint(MapMargin, Random.Range(45f, 80f));

        private void Move(Vector3 desired, float maxSpeed, float acceleration, float clearance, float deltaTime)
        {
            // Mira lo que hay dos segundos por delante para empezar a subir antes de llegar a la ladera.
            float ground = Mathf.Max(terrain.HeightAt(Position), terrain.HeightAt(Position + Velocity * 2f));
            float missing = ground + clearance - Position.y;
            if (missing > 0f) desired.y = Mathf.Max(desired.y, missing);

            // Si venía de acompañar al jugador, frena poco a poco hasta su velocidad de paseo.
            Velocity = Vector3.MoveTowards(Velocity, Vector3.ClampMagnitude(desired, maxSpeed), acceleration * deltaTime);
            Position += Velocity * deltaTime;
        }
    }
}
