using System.Collections.Generic;
using UnityEngine;
using Wildwing.Falcon;

namespace Wildwing.Heist
{
    /// <summary>Interfaz de la partida: marcador, avisos, dónde está el objetivo, por dónde vienen los halcones, presentación y pantalla final.</summary>
    [DefaultExecutionOrder(10)] // después de BirdController: así ve lo que el jugador está pulsando en este paso
    [RequireComponent(typeof(HeistGame), typeof(HeistTension))]
    public class HeistHud : MonoBehaviour
    {
        private static readonly Color Panel = new Color(0.05f, 0.07f, 0.1f, 0.72f);
        private static readonly Color Gold = new Color(1f, 0.82f, 0.3f);
        private static readonly Color Danger = new Color(1f, 0.25f, 0.2f);
        private static readonly Color Calm = new Color(0.8f, 0.85f, 0.9f);
        private static readonly Color Shelter = new Color(0.6f, 1f, 0.75f);

        private readonly HudCanvas canvas = new HudCanvas();
        private readonly List<Rect> labels = new List<Rect>(); // las ya colocadas en este fotograma
        private HeistGame game;
        private HeistTension tension;
        private IntroTitles introTitles;
        private ControlHints controlHints;
        private Camera view;
        private string message = "";
        private float messageUntil;
        private float hitFlash;

        private void Awake()
        {
            game = GetComponent<HeistGame>();
            tension = GetComponent<HeistTension>();

            // Se usa la primera letra que tenga el sistema; si no hay ninguna, Unity pone la suya.
            var titles = new HudCanvas(Font.CreateDynamicFontFromOSFont(new[] { "Bahnschrift", "Avenir Next", "Segoe UI" }, 48));
            introTitles = new IntroTitles(titles);
            controlHints = new ControlHints(titles);
        }

        private void OnEnable()
        {
            game.Announced += ShowMessage;
            game.PlayerHit += FlashScreen;
        }

        private void OnDisable()
        {
            game.Announced -= ShowMessage;
            game.PlayerHit -= FlashScreen;
        }

        private void ShowMessage(string newMessage, float seconds)
        {
            message = newMessage;
            messageUntil = Time.time + seconds;
        }

        private void FlashScreen() => hitFlash = 1f;

        private void Update() => hitFlash = Mathf.MoveTowards(hitFlash, 0f, Time.deltaTime * 1.5f);

        private void FixedUpdate()
        {
            if (game.Phase is PlayingState) controlHints.Observe(game.Thief.Bird.CurrentInput);
        }

        private void OnGUI()
        {
            if (Event.current.type != EventType.Repaint) return;
            if (view == null) view = Camera.main;
            canvas.Begin();

            switch (game.Phase)
            {
                case IntroState intro: DrawIntro(intro); break;
                case GameOverState over: DrawGameOver(over); break;
                case PlayingState _: DrawPlaying(); break;
            }
        }

        // ------------------------------------------------------------------ pantallas

        private void DrawIntro(IntroState intro)
        {
            const float controlsDelay = 2.2f; // primero se ve el nido; cuando la cámara llega detrás del pájaro, los controles
            introTitles.Draw(intro);
            if (intro.IsLastShot && intro.ShotTime > controlsDelay) controlHints.Show();
            controlHints.Draw();
        }

        private void DrawGameOver(GameOverState over)
        {
            Rect box = canvas.Centered(800f, 400f);
            canvas.Fill(box, Panel);
            canvas.Text(new Rect(box.x, box.y + 35f, box.width, 80f), over.Won ? "¡HAS GANADO!" : "HAS PERDIDO", 60, over.Won ? Gold : Danger);
            canvas.Text(new Rect(box.x, box.y + 130f, box.width, 50f), over.Reason, 30, Color.white);
            canvas.Text(new Rect(box.x, box.y + 190f, box.width, 50f),
                  $"Huevos: {game.DeliveredEggs} de {game.Config.EggCount}      Tiempo restante: {Clock(game.TimeLeft)}", 26, Calm);
            canvas.Text(new Rect(box.x, box.y + 300f, box.width, 60f), "Pulsa ENTER para volver a jugar", 34, Gold);
        }

        private void DrawPlaying()
        {
            if (hitFlash > 0f) canvas.Fill(new Rect(0f, 0f, canvas.Width, HudCanvas.Height), new Color(0.8f, 0f, 0f, 0.4f * hitFlash));

            var bar = new Rect(canvas.Width * 0.5f - 270f, 16f, 540f, 54f);
            canvas.Fill(bar, Panel);
            canvas.Text(new Rect(bar.x, bar.y, 180f, bar.height), $"Huevos {game.DeliveredEggs}/{game.Config.EggCount}", 26, Gold);
            canvas.Text(new Rect(bar.x + 180f, bar.y, 180f, bar.height), Clock(game.TimeLeft), 30, game.TimeLeft < 60f ? Danger : Color.white);
            canvas.Text(new Rect(bar.x + 360f, bar.y, 180f, bar.height), $"Vidas {game.Lives}", 26, game.Lives == 1 ? Danger : Color.white);

            if (game.Rings.IsActive && game.Rings.Chain > 1)
                canvas.Text(new Rect(canvas.Width * 0.5f - 200f, 74f, 400f, 40f), $"Cadena x{game.Rings.Chain}", 26, Gold);

            labels.Clear();
            float distance = Vector3.Distance(game.Thief.Body.position, game.Objective);
            // Los aros ya se ven: solo se señalan si quedan fuera de la pantalla, para no tapar al pájaro.
            DrawMarker(game.Objective, $"{game.ObjectiveName}\n{distance:F0} m", Gold, onlyOffScreen: game.Rings.HasNextRing);
            foreach (FalconController falcon in game.Falcons.Falcons) DrawFalconMarker(falcon);
            if (tension.Level > 0f && game.Starlings.TryGetShelter(out Vector3 shelter))
                DrawMarker(shelter, $"Estorninos\n{Vector3.Distance(game.Thief.Body.position, shelter):F0} m", Shelter);

            if (Time.time < messageUntil)
            {
                var banner = new Rect(canvas.Width * 0.5f - 380f, 150f, 760f, 96f);
                canvas.Fill(banner, Panel);
                canvas.Text(banner, message, 30, Color.white);
            }
            controlHints.Draw();
        }

        private void DrawFalconMarker(FalconController falcon)
        {
            // Solo se marca si te persigue o está cerca: si no, encontrarlo es cosa del jugador.
            Vector3 position = falcon.Flight.Position;
            float distance = Vector3.Distance(game.Thief.Body.position, position);
            if (!falcon.IsHunting && distance > 350f) return;

            Color color = falcon.IsHunting ? falcon.Tactic.Color : Calm;
            if (falcon.IsStooping && Mathf.Repeat(Time.time * 6f, 1f) < 0.35f) color.a = 0.4f;
            DrawMarker(position, $"{falcon.Tactic.Name}\n{distance:F0} m", color);
        }

        /// <summary>Etiqueta sobre un punto del mundo; si queda fuera de la pantalla, se pega al borde en su dirección.</summary>
        private void DrawMarker(Vector3 world, string label, Color color, bool onlyOffScreen = false)
        {
            if (view == null) return;
            Vector3 local = view.transform.InverseTransformPoint(world);
            Vector3 screen = view.WorldToScreenPoint(world);
            var point = new Vector2(screen.x / canvas.Scale, HudCanvas.Height - screen.y / canvas.Scale);
            var center = new Vector2(canvas.Width * 0.5f, HudCanvas.Height * 0.5f);

            var safe = new Rect(125f, 150f, canvas.Width - 250f, HudCanvas.Height - 230f);
            if (local.z <= 0f || !safe.Contains(point))
            {
                var direction = new Vector2(local.x, -local.y);
                // Lo que queda detrás se marca en la parte de abajo.
                if (local.z <= 0f) direction.y = Mathf.Max(Mathf.Abs(direction.x), Mathf.Abs(direction.y), 0.1f);
                if (direction.sqrMagnitude < 1e-4f) direction = Vector2.up;
                direction.Normalize();
                float reach = Mathf.Min(safe.width * 0.5f / Mathf.Max(Mathf.Abs(direction.x), 1e-3f),
                                        safe.height * 0.5f / Mathf.Max(Mathf.Abs(direction.y), 1e-3f));
                point = center + direction * reach;
            }
            else if (onlyOffScreen)
            {
                return;
            }

            canvas.Fill(new Rect(point.x - 6f, point.y - 6f, 12f, 12f), color);
            canvas.Text(FreePlace(new Rect(point.x - 110f, point.y - 68f, 220f, 56f)), label, 20, color);
        }

        /// <summary>Si la etiqueta pisa a otra, la sube hasta que quepa.</summary>
        private Rect FreePlace(Rect label)
        {
            for (int i = 0; i < labels.Count; i++)
            {
                if (!labels[i].Overlaps(label)) continue;
                label.y = labels[i].y - label.height;
                i = -1; // en el sitio nuevo puede pisar a otra: se vuelve a mirar desde el principio
            }
            labels.Add(label);
            return label;
        }

        // ------------------------------------------------------------------ utilidades

        private static string Clock(float seconds)
        {
            int total = Mathf.Max(0, Mathf.CeilToInt(seconds));
            return $"{total / 60}:{total % 60:00}";
        }
    }
}
