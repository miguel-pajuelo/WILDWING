namespace Wildwing.Falcon
{
    /// <summary>Persigue al jugador como diga su táctica y, cuando está bien colocado y le toca, se lanza en picado.</summary>
    public sealed class ChaseState : FalconState
    {
        public ChaseState(FalconController falcon) : base(falcon) { }

        public override void Enter()
        {
            Falcon.Flock.NoticeIntruder();
            Falcon.Tactic.Begin();
        }

        protected override void Update(float deltaTime)
        {
            if (!Falcon.IsPreyInTerritory)
            {
                Falcon.StopHunting();
                return;
            }
            if (!Falcon.Perception.TracksPrey)
            {
                Falcon.ChangeState(new SearchState(Falcon));
                return;
            }

            HuntTactic tactic = Falcon.Tactic;
            Falcon.FlyTowards(tactic.ChooseTarget(), tactic.SpeedFactor, true, deltaTime);

            bool canStoop = Falcon.Perception.SeesPrey && Falcon.Prey.IsVulnerable && tactic.IsInPosition(TimeInState);
            if (canStoop && Falcon.Flock.RequestAttack(Falcon)) Falcon.ChangeState(new StoopState(Falcon));
        }
    }
}
