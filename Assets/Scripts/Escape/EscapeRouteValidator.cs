using UnityEngine;
using Wildwing.Falcon;

namespace Wildwing.Escape
{
    /// <summary>
    /// Ajusta el impulso de los aros para que una ruta sirva para dejar atrás al perseguidor: simula a un jugador que cruza todos los aros
    /// contra un halcón que no se despista nunca, con su mismo modelo de vuelo.
    /// Solo cuenta al perseguidor: de los que atacan de frente, de lado o desde arriba tiene que librarse el jugador.
    /// </summary>
    public sealed class EscapeRouteValidator
    {
        private const float TimeStep = 0.05f;
        private const float StartSpeed = 45f;
        private const float UnboostedSpeed = 60f;
        private const float SpeedLoss = 5f; // m/s² que pierde el jugador planeando al acabarse el impulso

        private readonly EscapeRouteSettings settings;

        public EscapeRouteValidator(EscapeRouteSettings settings) => this.settings = settings;

        /// <summary>
        /// Busca el impulso más bajo con el que el halcón no alcanza al jugador, para que gane por poco.
        /// Si no basta ni el máximo, le da más ventaja de salida.
        /// </summary>
        /// <param name="requiredGap">Lo cerca que puede llegar el halcón (m).</param>
        public void MakeWinnable(EscapeRoute route, in FalconFlightSettings falcon, Vector3 falconStart, float reactionDelay, float requiredGap)
        {
            const int searchSteps = 4;
            const float maxExtraHeadStart = 6f;

            float tooSlow = settings.boostSpeed.x, enough = settings.boostSpeed.y;
            route.ExtraHeadStart = 0f;
            route.BoostSpeed = enough;
            route.SimulatedGap = SimulateGap(route, falcon, falconStart, reactionDelay);

            while (route.SimulatedGap < requiredGap && route.ExtraHeadStart < maxExtraHeadStart)
            {
                route.ExtraHeadStart += 1f;
                route.SimulatedGap = SimulateGap(route, falcon, falconStart, reactionDelay + route.ExtraHeadStart);
            }
            if (route.ExtraHeadStart > 0f) return;

            for (int step = 0; step < searchSteps; step++)
            {
                route.BoostSpeed = (tooSlow + enough) * 0.5f;
                float gap = SimulateGap(route, falcon, falconStart, reactionDelay);
                if (gap >= requiredGap)
                {
                    enough = route.BoostSpeed;
                    route.SimulatedGap = gap;
                }
                else tooSlow = route.BoostSpeed;
            }
            route.BoostSpeed = enough;
        }

        /// <summary>Distancia mínima (m) entre el jugador y el halcón desde que reacciona hasta el final de la ruta.</summary>
        public float SimulateGap(EscapeRoute route, in FalconFlightSettings falconSettings, Vector3 falconStart, float reactionDelay)
        {
            var falcon = new FalconFlightModel();
            falcon.Reset(falconStart, route.PositionAt(0f) - falconStart, falconSettings.chaseSpeed * 0.6f);

            float gap = float.MaxValue, travelled = 0f, speed = StartSpeed, boost = 0f, time = 0f;
            int nextRing = 0;

            while (travelled < route.Length && time < 120f)
            {
                time += TimeStep;
                boost -= TimeStep;
                speed = boost > 0f
                    ? Mathf.MoveTowards(speed, route.BoostSpeed, BirdController.BoostAcceleration * TimeStep)
                    : Mathf.MoveTowards(speed, UnboostedSpeed, SpeedLoss * TimeStep);
                if (time > route.TurnAroundTime) travelled += speed * TimeStep;

                if (nextRing < route.RingDistances.Count && travelled >= route.RingDistances[nextRing])
                {
                    nextRing++;
                    boost = settings.boostDuration;
                }
                if (time < reactionDelay) continue;

                float at = Mathf.Min(travelled, route.Length);
                Vector3 prey = route.PositionAt(at);
                Vector3 target = FalconFlightModel.LeadPoint(falcon.Position, falcon.Speed, prey, route.DirectionAt(at) * speed, 2f);
                falcon.Step(target - falcon.Position, falconSettings.chaseSpeed, true, falconSettings, TimeStep);
                gap = Mathf.Min(gap, Vector3.Distance(falcon.Position, prey));
            }
            return gap;
        }
    }
}
