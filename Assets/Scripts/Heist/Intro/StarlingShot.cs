using UnityEngine;

namespace Wildwing.Heist
{
    /// <summary>
    /// Sigue la huida del plano anterior: el pájaro se mete en una bandada y los halcones lo pierden.
    /// La cámara va con él hasta el borde y se queda fuera.
    /// </summary>
    public sealed class StarlingShot : ChaseShot
    {
        private const float FlockDistance = 185f;
        private const float Margin = 22f; // lo que se queda la cámara por detrás del último estornino (m)

        private Vector3 back;

        public StarlingShot(HeistGame game, float duration, params string[] captions)
            : base(game, duration, new Orbit(172f, 9f, 2.6f), new Orbit(180f, 9f, 3.2f), captions) { }

        public override bool HasStarlings => true;

        public override void Begin()
        {
            Transform bird = Game.Thief.transform;
            Vector3 ahead = ClearestWay(bird);
            back = -ahead;
            Game.Thief.Bird.TeleportTo(bird.position, Mathf.Atan2(ahead.x, ahead.z) * Mathf.Rad2Deg);

            Vector3 flock = bird.position + ahead * FlockDistance;
            flock.y = Mathf.Max(bird.position.y, Game.Terrain.HeightAt(flock) + 50f);
            Game.Rings.End();
            Game.Starlings.Gather(flock);
            Game.Thief.Bird.ApplyBoost(62f, Duration);
            Game.Pilot.TakeOver(Game.Thief.Bird, Game.Terrain,
                () => Game.Starlings.IsCovering ? bird.position + ahead * 300f : Game.Starlings.Heart);
            Follow(bird);
        }

        public override Pose PoseAt(float time)
        {
            Pose behindBird = base.PoseAt(time);
            float inside = Mathf.Max(0f, Margin - Game.Starlings.GapBehind(behindBird.position, back));
            Vector3 aim = Vector3.Lerp(behindBird.position + behindBird.forward * 9f, Game.Starlings.Heart, inside / 50f);
            return LookAt(behindBird.position + back * inside + Vector3.up * (inside * 0.12f), aim);
        }

        /// <summary>El rumbo más parecido al que lleva por el que no tiene montañas delante ni se sale del mapa.</summary>
        private Vector3 ClearestWay(Transform bird)
        {
            const int ways = 24;
            const float farthest = 700f, step = 35f, enough = 40f, mapMargin = 200f;
            Vector3 best = Vector3.zero;
            float bestClearance = float.MinValue;
            for (int i = 0; i < ways && bestClearance < enough; i++)
            {
                float turn = (i % 2 == 0 ? 1f : -1f) * ((i + 1) / 2) * (360f / ways);
                Vector3 way = Quaternion.Euler(0f, bird.eulerAngles.y + turn, 0f) * Vector3.forward;
                float clearance = float.MaxValue;
                for (float distance = step; distance <= farthest; distance += step)
                {
                    Vector3 point = bird.position + way * distance;
                    clearance = Mathf.Min(clearance, Game.Terrain.Clearance(point));
                    if (!Game.Terrain.IsInside(point, mapMargin)) clearance = Mathf.Min(clearance, distance - farthest - step); // cuanto antes se salga, peor
                }
                if (clearance <= bestClearance) continue;
                best = way;
                bestClearance = clearance;
            }
            return best;
        }
    }
}
