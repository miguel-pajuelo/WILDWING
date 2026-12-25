using UnityEngine;

namespace Wildwing.Heist
{
    /// <summary>Subir hasta el nido del halcón y coger un huevo.</summary>
    public sealed class StealState : PlayingState
    {
        public StealState(HeistGame game) : base(game) { }

        public override void Enter()
        {
            Game.Beacon.Show(Game.FalconNestPosition, new Color(1f, 0.45f, 0.2f));
        }

        public override void Tick(float deltaTime)
        {
            Game.SetObjective(Game.FalconNestPosition, Game.Falcons.IsGuardingNest ? "Nido vigilado" : "¡Nido sin vigilar!");
            if (Game.Thief.IsVulnerable && DistanceTo(Game.FalconNestPosition) < Game.Config.stealRadius) Game.StealEgg();
        }
    }

    /// <summary>Huir con el huevo hasta el nido propio.</summary>
    public sealed class EscapeState : PlayingState
    {
        public EscapeState(HeistGame game) : base(game) { }

        public override void Enter()
        {
            Game.Beacon.Show(Game.HomePosition, new Color(0.4f, 1f, 0.5f));
            Game.Announce("¡Tienes el huevo! Sigue los aros", 3f);
        }

        public override void Tick(float deltaTime)
        {
            if (Game.Rings.IsLost)
                Game.Rings.Begin(Game.PlanRoute(DistanceTo(Game.HomePosition) * 1.25f), Game.Thief.Bird);

            if (Game.Rings.HasNextRing) Game.SetObjective(Game.Rings.NextRingPosition, "Aro");
            else Game.SetObjective(Game.HomePosition, "Tu nido");

            if (DistanceTo(Game.HomePosition) < Game.Config.deliverRadius) Game.DeliverEgg();
        }

        public override void Exit() => Game.Rings.End();
    }

    /// <summary>El halcón le ha hecho soltar el huevo: hay unos segundos para recuperarlo.</summary>
    public sealed class DroppedEggState : PlayingState
    {
        private float timeLeft;

        public DroppedEggState(HeistGame game) : base(game) { }

        public override void Enter()
        {
            timeLeft = Game.Config.droppedEggLifetime;
            Game.Announce("¡Se te ha caído el huevo! Recupéralo", 3f);
        }

        public override void Tick(float deltaTime)
        {
            Vector3 egg = Game.DroppedEgg.transform.position;
            timeLeft -= deltaTime;
            Game.SetObjective(egg, $"Huevo ({Mathf.CeilToInt(timeLeft)} s)");
            Game.Beacon.Show(egg, new Color(1f, 0.9f, 0.3f));

            if (DistanceTo(egg) < Game.Config.recoverRadius && Game.Thief.IsVulnerable) Game.RecoverEgg();
            else if (timeLeft <= 0f) Game.ReturnEgg();
        }
    }
}
