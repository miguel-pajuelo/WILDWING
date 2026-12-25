using System;
using UnityEngine;
using Wildwing.Core;

namespace Wildwing.Heist
{
    /// <summary>Vuela el pájaro hacia un destino con los mismos mandos que el jugador. Lo usa la presentación.</summary>
    public sealed class AutoPilot : BirdInputSource
    {
        private const float FlapInterval = 0.33f;

        private BirdController bird;
        private Rigidbody body;
        private TerrainProbe terrain;
        private Func<Vector3> destination;
        private float nextFlap;

        /// <param name="newDestination">A dónde ir en cada momento: puede ser un punto que se mueve.</param>
        public void TakeOver(BirdController newBird, TerrainProbe newTerrain, Func<Vector3> newDestination)
        {
            bird = newBird;
            body = bird.GetComponent<Rigidbody>();
            terrain = newTerrain;
            destination = newDestination;
            bird.Pilot = this;
        }

        public void Release()
        {
            if (bird != null) bird.Pilot = null;
        }

        public override BirdInput ReadInput()
        {
            const float cruiseSpeed = 48f, slowSpeed = 34f;
            Vector3 position = bird.transform.position;
            Vector3 way = destination() - position;

            float turn = Mathf.DeltaAngle(bird.transform.eulerAngles.y, Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg);
            float climb = SlopeOf(way);
            climb = Mathf.Max(climb, SteepestSlopeAhead(position));
            float climbing = SlopeOf(body.linearVelocity);

            var input = new BirdInput { Turn = Mathf.Clamp(turn / 18f, -1f, 1f) };
            if (climb < -16f)
            {
                input.Dive = 1f;
            }
            else if (climbing < climb && (climb > 6f || bird.Speed < slowSpeed))
            {
                input.Flap = Time.time >= nextFlap;
                if (input.Flap) nextFlap = Time.time + FlapInterval;
            }
            else
            {
                input.Forward = bird.Speed < cruiseSpeed ? 1f : 0f;
            }
            return input;
        }

        private static float SlopeOf(Vector3 direction) => Mathf.Atan2(direction.y, new Vector2(direction.x, direction.z).magnitude) * Mathf.Rad2Deg;

        /// <summary>Ángulo que tiene que subir para pasar por encima del terreno que tiene delante.</summary>
        private float SteepestSlopeAhead(Vector3 position)
        {
            const float safeHeight = 18f, farthest = 240f, step = 40f;
            Vector3 forward = bird.transform.forward;
            forward.y = 0f;
            forward.Normalize();

            float steepest = -90f;
            for (float distance = step; distance <= farthest; distance += step)
            {
                float rise = terrain.HeightAt(position + forward * distance) + safeHeight - position.y;
                steepest = Mathf.Max(steepest, Mathf.Atan2(rise, distance) * Mathf.Rad2Deg);
            }
            return steepest;
        }
    }
}
