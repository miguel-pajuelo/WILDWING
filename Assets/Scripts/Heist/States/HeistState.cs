using UnityEngine;
using UnityEngine.InputSystem;
using Wildwing.Core;

namespace Wildwing.Heist
{
    /// <summary>Base de las fases de la partida.</summary>
    public abstract class HeistState : IState
    {
        protected HeistState(HeistGame game) => Game = game;

        protected HeistGame Game { get; }

        public virtual void Enter() { }
        public virtual void Exit() { }
        public abstract void Tick(float deltaTime);

        protected static bool IsEnterPressed
        {
            get
            {
                Keyboard keyboard = Keyboard.current;
                return keyboard != null && (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame);
            }
        }
    }

    /// <summary>Fases en las que se vuela: corre el tiempo y el halcón puede golpear.</summary>
    public abstract class PlayingState : HeistState
    {
        protected PlayingState(HeistGame game) : base(game) { }

        protected float DistanceTo(Vector3 position) => Vector3.Distance(Game.Thief.Body.position, position);
    }
}
