namespace Wildwing.Falcon
{
    /// <summary>Acaban de robarle: tarda un momento en reaccionar y vuelve hacia el nido. Es la ventaja del jugador.</summary>
    public sealed class AlarmedState : FalconState
    {
        private readonly float delay;

        public AlarmedState(FalconController falcon, float delay) : base(falcon) => this.delay = delay;

        protected override void Update(float deltaTime)
        {
            Falcon.FlyTowards(Falcon.NestPosition + UnityEngine.Vector3.up * Falcon.WatchHeight, 0.4f, false, deltaTime);
            if (TimeInState >= delay) Falcon.ChangeState(new ChaseState(Falcon));
        }
    }
}
