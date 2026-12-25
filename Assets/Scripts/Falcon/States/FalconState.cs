using UnityEngine;
using Wildwing.Core;

namespace Wildwing.Falcon
{
    /// <summary>Base de los comportamientos del halcón.</summary>
    public abstract class FalconState : IState
    {
        protected FalconState(FalconController falcon) => Falcon = falcon;

        protected FalconController Falcon { get; }
        protected float TimeInState { get; private set; }

        public virtual void Enter() { }
        public virtual void Exit() { }

        public void Tick(float deltaTime)
        {
            TimeInState += deltaTime;
            Update(deltaTime);
        }

        protected abstract void Update(float deltaTime);

        /// <summary>Vuela en círculos alrededor de un punto.</summary>
        protected void Orbit(Vector3 center, float radius, float speedFactor, float deltaTime)
        {
            Vector3 fromCenter = Falcon.Flight.Position - center;
            fromCenter.y = 0f;
            if (fromCenter.sqrMagnitude < 1f) fromCenter = Vector3.right;

            Vector3 next = Quaternion.AngleAxis(25f, Vector3.up) * fromCenter.normalized * radius;
            Falcon.FlyTowards(center + next, speedFactor, false, deltaTime);
        }
    }
}
