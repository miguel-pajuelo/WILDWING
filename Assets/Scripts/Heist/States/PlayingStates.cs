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

    /// <summary>
    /// Un golpe le ha hecho soltar el huevo. Puede recogerlo antes que los halcones, quitárselo en el aire al que se lo lleva
    /// o esperar a que llegue a su nido y volver a robarlo.
    /// </summary>
    public sealed class LostEggState : PlayingState
    {
        public LostEggState(HeistGame game) : base(game) { }

        public override void Enter() => Game.Announce("¡Te han hecho soltar el huevo!", 3f);

        public override void Tick(float deltaTime)
        {
            DroppedEgg egg = Game.DroppedEgg;
            Vector3 position = egg.transform.position;
            Game.SetObjective(position, egg.IsCarried ? "Se llevan el huevo" : "Huevo caído");
            Game.Beacon.Show(position, new Color(1f, 0.9f, 0.3f));

            float reach = egg.IsCarried ? Game.Config.snatchRadius : Game.Config.recoverRadius;
            if (DistanceTo(position) < reach && Game.Thief.IsVulnerable) Game.RecoverEgg();
        }
    }
}
