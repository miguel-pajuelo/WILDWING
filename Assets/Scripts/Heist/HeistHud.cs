using System.Collections.Generic;
using UnityEngine;
using Wildwing.Falcon;

namespace Wildwing.Heist
{
    /// <summary>Interfaz de la partida: marcador, avisos, dónde está el objetivo, por dónde vienen los halcones y pantallas de inicio y fin.</summary>
    [RequireComponent(typeof(HeistGame), typeof(HeistTension))]
    public class HeistHud : MonoBehaviour
    {
        private const float ReferenceHeight = 1080f;

        private static readonly Color Panel = new Color(0.05f, 0.07f, 0.1f, 0.72f);
        private static readonly Color Gold = new Color(1f, 0.82f, 0.3f);
        private static readonly Color Danger = new Color(1f, 0.25f, 0.2f);
        private static readonly Color Calm = new Color(0.8f, 0.85f, 0.9f);
        private static readonly Color Shelter = new Color(0.6f, 1f, 0.75f);

        private readonly List<Rect> labels = new List<Rect>(); // las ya colocadas en este fotograma
        private HeistGame game;
        private HeistTension tension;
        private Camera view;
        private GUIStyle text;
        private string message = "";
        private float messageUntil;
        private float hitFlash;
        private float width;

        private void Awake()
        {
            game = GetComponent<HeistGame>();
            tension = GetComponent<HeistTension>();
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

        private void OnGUI()
        {
            if (Event.current.type != EventType.Repaint) return;
            text ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, wordWrap = true };
            if (view == null) view = Camera.main;

            float scale = Screen.height / ReferenceHeight;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            width = Screen.width / scale;

            switch (game.Phase)
            {
                case ReadyState _: DrawReady(); break;
                case GameOverState over: DrawGameOver(over); break;
                case PlayingState _: DrawPlaying(scale); break;
            }
        }

        // ------------------------------------------------------------------ pantallas

        private void DrawReady()
        {
            Rect box = Centered(900f, 600f);
            Fill(box, Panel);
            Label(new Rect(box.x, box.y + 30f, box.width, 80f), "WILDWING", 64, Gold);
            Label(new Rect(box.x + 50f, box.y + 115f, box.width - 100f, 210f),
                  $"Roba los {game.Config.EggCount} huevos de los halcones y llévalos a tu nido, de uno en uno.\n" +
                  "Los aros te impulsan, pero no bastan: cada halcón caza a su manera.\n" +
                  "Son más rápidos que tú y giran peor: esquívalos en el último momento.\n" +
                  "Y si ves una bandada de estorninos, métete dentro: te esconde y te empuja.", 26, Color.white);
            Label(new Rect(box.x + 50f, box.y + 335f, box.width - 100f, 150f),
                  "A / D  girar      Espacio  aletear y subir      Shift  picado\nW  planear      S  frenar", 24, Calm);
            Label(new Rect(box.x, box.y + 500f, box.width, 60f), "Pulsa ENTER para empezar", 34, Gold);
        }

        private void DrawGameOver(GameOverState over)
        {
            Rect box = Centered(800f, 400f);
            Fill(box, Panel);
            Label(new Rect(box.x, box.y + 35f, box.width, 80f), over.Won ? "¡HAS GANADO!" : "HAS PERDIDO", 60, over.Won ? Gold : Danger);
            Label(new Rect(box.x, box.y + 130f, box.width, 50f), over.Reason, 30, Color.white);
            Label(new Rect(box.x, box.y + 190f, box.width, 50f),
                  $"Huevos: {game.DeliveredEggs} de {game.Config.EggCount}      Tiempo restante: {Clock(game.TimeLeft)}", 26, Calm);
            Label(new Rect(box.x, box.y + 300f, box.width, 60f), "Pulsa ENTER para volver a jugar", 34, Gold);
        }

        private void DrawPlaying(float scale)
        {
            if (hitFlash > 0f) Fill(new Rect(0f, 0f, width, ReferenceHeight), new Color(0.8f, 0f, 0f, 0.4f * hitFlash));

            var bar = new Rect(width * 0.5f - 270f, 16f, 540f, 54f);
            Fill(bar, Panel);
            Label(new Rect(bar.x, bar.y, 180f, bar.height), $"Huevos {game.DeliveredEggs}/{game.Config.EggCount}", 26, Gold);
            Label(new Rect(bar.x + 180f, bar.y, 180f, bar.height), Clock(game.TimeLeft), 30, game.TimeLeft < 60f ? Danger : Color.white);
            Label(new Rect(bar.x + 360f, bar.y, 180f, bar.height), $"Vidas {game.Lives}", 26, game.Lives == 1 ? Danger : Color.white);

            if (game.Rings.IsActive && game.Rings.Chain > 1)
                Label(new Rect(width * 0.5f - 200f, 74f, 400f, 40f), $"Cadena x{game.Rings.Chain}", 26, Gold);

            labels.Clear();
            float distance = Vector3.Distance(game.Thief.Body.position, game.Objective);
            // Los aros ya se ven: solo se señalan si quedan fuera de la pantalla, para no tapar al pájaro.
            DrawMarker(game.Objective, $"{game.ObjectiveName}\n{distance:F0} m", Gold, scale, onlyOffScreen: game.Rings.HasNextRing);
            foreach (FalconController falcon in game.Falcons.Falcons) DrawFalconMarker(falcon, scale);
            if (tension.Level > 0f && game.Starlings.TryGetShelter(out Vector3 shelter))
                DrawMarker(shelter, $"Estorninos\n{Vector3.Distance(game.Thief.Body.position, shelter):F0} m", Shelter, scale);

            if (Time.time < messageUntil)
            {
                var banner = new Rect(width * 0.5f - 380f, 150f, 760f, 96f);
                Fill(banner, Panel);
                Label(banner, message, 30, Color.white);
            }
        }

        private void DrawFalconMarker(FalconController falcon, float scale)
        {
            // Solo se marca si te persigue o está cerca: si no, encontrarlo es cosa del jugador.
            Vector3 position = falcon.Flight.Position;
            float distance = Vector3.Distance(game.Thief.Body.position, position);
            if (!falcon.IsHunting && distance > 350f) return;

            Color color = falcon.IsHunting ? falcon.Tactic.Color : Calm;
            if (falcon.IsStooping && Mathf.Repeat(Time.time * 6f, 1f) < 0.35f) color.a = 0.4f;
            DrawMarker(position, $"{falcon.Tactic.Name}\n{distance:F0} m", color, scale);
        }

        /// <summary>Etiqueta sobre un punto del mundo; si queda fuera de la pantalla, se pega al borde en su dirección.</summary>
        private void DrawMarker(Vector3 world, string label, Color color, float scale, bool onlyOffScreen = false)
        {
            if (view == null) return;
            Vector3 local = view.transform.InverseTransformPoint(world);
            Vector3 screen = view.WorldToScreenPoint(world);
            var point = new Vector2(screen.x / scale, ReferenceHeight - screen.y / scale);
            var center = new Vector2(width * 0.5f, ReferenceHeight * 0.5f);

            var safe = new Rect(125f, 150f, width - 250f, ReferenceHeight - 230f);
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

            Fill(new Rect(point.x - 6f, point.y - 6f, 12f, 12f), color);
            Label(FreePlace(new Rect(point.x - 110f, point.y - 68f, 220f, 56f)), label, 20, color);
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

        private Rect Centered(float w, float h) => new Rect((width - w) * 0.5f, (ReferenceHeight - h) * 0.5f, w, h);

        private static string Clock(float seconds)
        {
            int total = Mathf.Max(0, Mathf.CeilToInt(seconds));
            return $"{total / 60}:{total % 60:00}";
        }

        private static void Fill(Rect rect, Color color)
        {
            Color previous = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = previous;
        }

        private void Label(Rect rect, string content, int size, Color color)
        {
            text.fontSize = size;
            text.normal.textColor = new Color(0f, 0f, 0f, 0.7f * color.a);
            GUI.Label(new Rect(rect.x + 2f, rect.y + 2f, rect.width, rect.height), content, text);
            text.normal.textColor = color;
            GUI.Label(rect, content, text);
        }
    }
}
