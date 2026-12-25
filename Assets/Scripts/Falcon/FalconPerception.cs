using System;
using UnityEngine;

namespace Wildwing.Falcon
{
    /// <summary>
    /// Lo que el halcón sabe del jugador. No hace trampas: solo conoce su posición si lo tiene en el cono de visión
    /// y sin terreno de por medio, o si lo oye muy cerca. Si lo pierde, recuerda dónde y hacia dónde iba.
    /// </summary>
    [Serializable]
    public sealed class FalconPerception
    {
        [Tooltip("Apertura total del cono de visión (grados).")]
        [SerializeField, Range(30f, 360f)] private float viewAngle = 150f;
        [Tooltip("Distancia a la que oye al jugador aunque no lo vea (m).")]
        [SerializeField] private float hearingRange = 40f;
        [Tooltip("Distancia a la que lo distingue aunque vaya escondido entre los estorninos (m).")]
        [SerializeField] private float hiddenRange = 9f;
        [Tooltip("Cuánto más lejos ve a un jugador que lleva un huevo.")]
        [SerializeField] private float eggSightBonus = 2.4f;
        [Tooltip("Segundos que puede seguir a ciegas al jugador prediciendo su vuelo.")]
        [SerializeField] private float memoryTime = 2f;
        [Tooltip("Capas que tapan la vista (el terreno).")]
        [SerializeField] private LayerMask obstacles = ~0;

        private float timeSinceSeen = float.PositiveInfinity;

        /// <summary>¿Percibe al jugador en este momento?</summary>
        public bool SeesPrey { get; private set; }
        /// <summary>¿Lo ve, o lo ha perdido hace tan poco que aún sabe por dónde va?</summary>
        public bool TracksPrey => SeesPrey || timeSinceSeen < memoryTime;
        /// <summary>Última posición conocida, adelantada con la última velocidad mientras dure la memoria.</summary>
        public Vector3 PreyPosition { get; private set; }
        public Vector3 PreyVelocity { get; private set; }

        public void Forget()
        {
            SeesPrey = false;
            timeSinceSeen = float.PositiveInfinity;
        }

        /// <summary>Aviso desde fuera (por ejemplo, el nido al ser robado): sabe dónde ha pasado, no dónde está el jugador ahora.</summary>
        public void Alert(Vector3 position)
        {
            PreyPosition = position;
            PreyVelocity = Vector3.zero;
            timeSinceSeen = 0f;
        }

        /// <summary>Otro halcón lo está viendo y avisa: sabe por dónde va, pero para atacar tiene que verlo él.</summary>
        public void Report(Vector3 position, Vector3 velocity)
        {
            PreyPosition = position;
            PreyVelocity = velocity;
            timeSinceSeen = 0f;
        }

        public void Sense(Vector3 eye, Vector3 forward, IFalconPrey prey, float sightRange, float deltaTime)
        {
            // Si sabe por dónde anda, mueve la cabeza hacia allí; si no, mira hacia donde vuela.
            Vector3 gaze = TracksPrey ? PreyPosition - eye : forward;
            SeesPrey = CanPerceive(eye, gaze, prey, prey.HasEgg ? sightRange * eggSightBonus : sightRange);
            if (SeesPrey)
            {
                timeSinceSeen = 0f;
                PreyPosition = prey.Body.position;
                PreyVelocity = prey.Body.linearVelocity;
                return;
            }

            // Entre cientos de pájaros iguales no puede seguirlo ni de memoria.
            if (prey.IsHidden) timeSinceSeen = memoryTime;
            if (timeSinceSeen < memoryTime) PreyPosition += PreyVelocity * deltaTime;
            timeSinceSeen += deltaTime;
        }

        private bool CanPerceive(Vector3 eye, Vector3 gaze, IFalconPrey prey, float range)
        {
            Vector3 toTarget = prey.Body.position - eye;
            float distance = toTarget.magnitude;
            if (prey.IsHidden) return distance <= hiddenRange;
            if (distance <= hearingRange) return true;
            if (distance > range || Vector3.Angle(gaze, toTarget) > viewAngle * 0.5f) return false;

            // Se queda corto para no chocar con el propio jugador.
            return !Physics.Raycast(eye, toTarget / distance, distance - 3f, obstacles, QueryTriggerInteraction.Ignore);
        }

        public void DrawGizmos(Vector3 eye, Vector3 forward, float range)
        {
            Gizmos.color = SeesPrey ? Color.red : Color.yellow;
            for (int i = 0; i < 12; i++)
            {
                Vector3 edge = Quaternion.AngleAxis(viewAngle * 0.5f, Vector3.up) * forward;
                Gizmos.DrawRay(eye, Quaternion.AngleAxis(i * 30f, forward) * edge * range);
            }
            Gizmos.DrawWireSphere(eye, hearingRange);
            if (TracksPrey) Gizmos.DrawLine(eye, PreyPosition);
        }
    }
}
