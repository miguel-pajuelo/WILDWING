using UnityEngine;

namespace Wildwing.Heist
{
    /// <summary>Partida terminada, ganada o perdida. El juego se queda en pausa y Enter empieza otra desde cero.</summary>
    public sealed class GameOverState : HeistState
    {
        public GameOverState(HeistGame game, bool won, string reason) : base(game)
        {
            Won = won;
            Reason = reason;
        }

        public bool Won { get; }
        public string Reason { get; }

        public override void Enter() => Time.timeScale = 0f;
        public override void Exit() => Time.timeScale = 1f;

        public override void Tick(float deltaTime)
        {
            if (IsEnterPressed) Game.RestartMatch();
        }
    }
}
