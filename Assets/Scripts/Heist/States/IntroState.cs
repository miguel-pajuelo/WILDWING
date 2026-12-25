using UnityEngine;

namespace Wildwing.Heist
{
    /// <summary>
    /// Presentación, rodada con la propia partida: los huevos, los halcones, un robo y la salida desde el nido.
    /// El último plano acaba en la cámara del juego y ahí empieza la partida. Enter la salta hasta ese plano.
    /// </summary>
    public sealed class IntroState : HeistState
    {
        private const float FadeTime = 0.45f;
        private const float HandOverTime = 1f;

        private readonly IntroShot[] shots;
        private int current;
        private int next = -1; // plano al que va mientras se oscurece la pantalla

        public IntroState(HeistGame game) : base(game)
        {
            Vector3 nest = game.FalconNestPosition;
            Vector3 toHome = game.HomePosition - nest;
            float home = Mathf.Atan2(toHome.x, toHome.z) * Mathf.Rad2Deg;
            shots = new IntroShot[]
            {
                OpenView(nest, home),
                new OrbitShot(game, 5f, nest, new Orbit(home + 60f, 38f, 16f), new Orbit(home + 150f, 9f, 5f), false, "Esos huevos tienen que acabar en tu nido"),
                new FalconShot(game, 5f, "El problema son ellos"),
                new RobberyShot(game, 9f, "Pasa por encima del nido y coge uno", "Coge los aros, que ellos corren más que tú"),
                new DepartureShot(game, 5.5f, "Este es tu nido, de momento vacío"),
            };
        }

        public IntroShot Shot => shots[current];
        public float ShotTime => Game.Cinematic.ShotTime;
        /// <summary>0 = se ve; 1 = pantalla en negro.</summary>
        public float Darkness { get; private set; } = 1f;
        /// <summary>El plano que acaba detrás del pájaro: es el momento de enseñar los controles.</summary>
        public bool IsLastShot => current == shots.Length - 1;

        public override void Enter()
        {
            // Hasta que le toque salir, el pájaro da vueltas cerca de su nido, por el lado contrario al borde del mapa.
            Transform bird = Game.Thief.transform;
            Vector3 center = Vector3.MoveTowards(Game.HomePosition, Game.FalconNestPosition, 150f);
            Game.Pilot.TakeOver(Game.Thief.Bird, Game.Terrain, () =>
            {
                Vector3 side = bird.position - center;
                side.y = 0f;
                return center + Quaternion.Euler(0f, 45f, 0f) * side.normalized * 60f + Vector3.up * 40f;
            });
            Show(0);
        }

        public override void Exit()
        {
            if (!IsLastShot) Game.PrepareMatch(); // la han cortado a medias: no queda nada del ensayo
            Game.Pilot.Release();
            Game.Cinematic.Release(HandOverTime);
        }

        public override void Tick(float deltaTime)
        {
            float step = Mathf.Min(deltaTime, 0.05f) / FadeTime;
            if (IsLastShot)
            {
                Darkness = Mathf.MoveTowards(Darkness, 0f, step);
                if (ShotTime >= Shot.Duration) Game.StartMatch();
                return;
            }

            if (IsEnterPressed) next = shots.Length - 1;
            else if (next < 0 && ShotTime >= Shot.Duration - FadeTime) next = current + 1;

            Darkness = Mathf.MoveTowards(Darkness, next < 0 ? 0f : 1f, step);
            if (next >= 0 && Darkness >= 1f) Show(next);
        }

        /// <summary>Vista lejana del nido, desde el lado del jugador o el más parecido en el que no la tape ninguna montaña.</summary>
        private OrbitShot OpenView(Vector3 nest, float home)
        {
            const float enoughClearance = 25f;
            OrbitShot best = null;
            float bestClearance = float.MinValue;
            for (int i = 0; i < 18 && bestClearance < enoughClearance; i++)
            {
                float side = home + (i % 2 == 0 ? 10f : -10f) * i;
                var shot = new OrbitShot(Game, 6f, nest, new Orbit(side - 18f, 330f, 110f), new Orbit(side + 12f, 190f, 55f), true);
                float clearance = shot.SightClearance();
                if (clearance <= bestClearance) continue;
                best = shot;
                bestClearance = clearance;
            }
            return best;
        }

        private void Show(int index)
        {
            current = index;
            next = -1;
            Shot.Begin();
            Game.Cinematic.Show(Shot);
        }
    }
}
