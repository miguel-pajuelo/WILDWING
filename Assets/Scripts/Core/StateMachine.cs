namespace Wildwing.Core
{
    /// <summary>Estado de una máquina de estados (patrón State).</summary>
    public interface IState
    {
        void Enter();
        void Tick(float deltaTime);
        void Exit();
    }

    /// <summary>
    /// Máquina de estados mínima. La comparten la partida (HeistGame) y la IA del halcón (FalconController):
    /// cada comportamiento vive en su clase y solo hay uno activo.
    /// </summary>
    public sealed class StateMachine
    {
        public IState Current { get; private set; }

        public void ChangeState(IState next)
        {
            Current?.Exit();
            Current = next;
            Current?.Enter();
        }

        public void Tick(float deltaTime) => Current?.Tick(deltaTime);
    }
}
