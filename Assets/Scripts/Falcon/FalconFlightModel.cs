using System;
using UnityEngine;

namespace Wildwing.Falcon
{
    /// <summary>Límites de vuelo del halcón. Más rápido que el jugador, pero cuanto más corre, peor gira.</summary>
    [Serializable]
    public struct FalconFlightSettings
    {
        [Tooltip("Velocidad máxima en horizontal (m/s).")] public float chaseSpeed;
        [Tooltip("Velocidad máxima en picado (m/s).")] public float diveSpeed;
        [Tooltip("Giro (grados/s) a velocidad de persecución. El jugador gira a 90.")] public float chaseTurnRate;
        [Tooltip("Giro (grados/s) a velocidad máxima de picado.")] public float diveTurnRate;
        [Tooltip("Aceleración aleteando (m/s²).")] public float acceleration;
        [Tooltip("Cuánto acelera la gravedad con las alas plegadas (1 = real).")] public float diveGravity;
    }

    /// <summary>
    /// Vuelo del halcón, separado de Unity: solo posición, dirección y velocidad.
    /// Lo usan el halcón de la escena y la simulación que valida las rutas de huida (EscapeRouteValidator),
    /// así que lo que se comprueba al generar una ruta es el mismo halcón que persigue al jugador.
    /// </summary>
    public sealed class FalconFlightModel
    {
        private const float Gravity = 9.81f;

        public Vector3 Position;
        public Vector3 Direction;
        public float Speed;

        public Vector3 Velocity => Direction * Speed;

        /// <summary>Giro del último paso: el eje, con longitud en grados/s. Solo sirve para inclinar el modelo.</summary>
        public Vector3 TurnRate { get; private set; }

        public void Reset(Vector3 position, Vector3 direction, float speed)
        {
            Position = position;
            Direction = direction.normalized;
            Speed = speed;
            TurnRate = Vector3.zero;
        }

        /// <summary>Avanza un paso hacia <paramref name="desired"/>.</summary>
        /// <param name="targetSpeed">Velocidad que busca aleteando.</param>
        /// <param name="tucked">Alas plegadas: no aletea, la gravedad lo acelera hasta diveSpeed.</param>
        public void Step(Vector3 desired, float targetSpeed, bool tucked, in FalconFlightSettings settings, float deltaTime)
        {
            if (desired.sqrMagnitude > 1e-6f)
            {
                Vector3 previous = Direction;
                float maxRadians = TurnRateAt(Speed, settings) * Mathf.Deg2Rad * deltaTime;
                Direction = Vector3.RotateTowards(Direction, desired.normalized, maxRadians, 0f).normalized;
                TurnRate = Vector3.Cross(previous, Direction) * Mathf.Rad2Deg / Mathf.Max(deltaTime, 1e-5f);
            }

            float downhill = -Direction.y; // 1 = cayendo a plomo, -1 = subiendo a plomo
            if (tucked && downhill > 0.05f)
            {
                Speed += Gravity * settings.diveGravity * downhill * deltaTime;
            }
            else
            {
                float limit = targetSpeed * (1f - 0.35f * Mathf.Clamp01(-downhill));
                float rate = Speed > limit ? settings.acceleration * 0.6f : settings.acceleration;
                Speed = Mathf.MoveTowards(Speed, limit, rate * deltaTime);
            }

            Speed = Mathf.Clamp(Speed, 12f, Mathf.Max(settings.diveSpeed, targetSpeed));
            Position += Direction * (Speed * deltaTime);
        }

        public static float TurnRateAt(float speed, in FalconFlightSettings settings) =>
            Mathf.Lerp(settings.chaseTurnRate, settings.diveTurnRate,
                       Mathf.InverseLerp(settings.chaseSpeed * 0.8f, settings.diveSpeed, speed));

        /// <summary>Punto donde interceptar a una presa que mantiene su velocidad.</summary>
        public static Vector3 LeadPoint(Vector3 from, float speed, Vector3 prey, Vector3 preyVelocity, float maxLeadTime)
        {
            float time = Vector3.Distance(from, prey) / Mathf.Max(speed, 1f);
            // Una segunda pasada con la distancia ya corregida acerca bastante la estimación.
            time = Vector3.Distance(from, prey + preyVelocity * Mathf.Min(time, maxLeadTime)) / Mathf.Max(speed, 1f);
            return prey + preyVelocity * Mathf.Min(time, maxLeadTime);
        }
    }
}
