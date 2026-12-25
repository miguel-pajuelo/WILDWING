namespace Wildwing.Heist
{
    /// <summary>Pantalla inicial, con las instrucciones.</summary>
    public sealed class ReadyState : WaitingState
    {
        public ReadyState(HeistGame game) : base(game) { }
    }

    /// <summary>Partida terminada, ganada o perdida. Enter empieza otra desde cero.</summary>
    public sealed class GameOverState : WaitingState
    {
        public GameOverState(HeistGame game, bool won, string reason) : base(game)
        {
            Won = won;
            Reason = reason;
        }

        public bool Won { get; }
        public string Reason { get; }
    }
}
