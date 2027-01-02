using System;
using System.Linq;
using UnityEngine;

namespace Wildwing.Heist
{
    /// <summary>
    /// Controles básicos, abajo en el centro al empezar a volar. Cada uno se marca cuando el jugador lo usa;
    /// se van al probarlos todos o al cabo de un rato.
    /// </summary>
    public sealed class ControlHints
    {
        private const float MaxTime = 30f;
        private const float FadeTime = 0.8f;
        private const float KeyGap = 8f;
        private const float MinHintWidth = 190f;
        private const float HintMargin = 12f;

        private static readonly Color Back = new Color(0.04f, 0.06f, 0.09f, 0.55f);
        private static readonly Color Pending = new Color(1f, 1f, 1f, 0.95f);
        private static readonly Color Done = new Color(0.45f, 1f, 0.6f, 0.95f);

        private readonly Hint[] hints =
        {
            new Hint("Girar", input => Mathf.Abs(input.Turn) > 0.5f, PlayerAction.TurnLeft, PlayerAction.TurnRight),
            new Hint("Aletear y subir", input => input.Flap, PlayerAction.Flap),
            new Hint("Picado", input => input.Dive > 0.5f, PlayerAction.Dive),
            new Hint("Planear", input => input.Forward > 0.5f, PlayerAction.Glide),
            new Hint("Frenar", input => input.Brake > 0.5f, PlayerAction.Brake),
        };
        private readonly HudCanvas canvas;
        private readonly KeyBindings bindings;
        private float shownAt = float.PositiveInfinity;
        private float hideAt = float.PositiveInfinity;

        public ControlHints(HudCanvas canvas, KeyBindings bindings)
        {
            this.canvas = canvas;
            this.bindings = bindings;
            ReadKeys();
            bindings.Changed += ReadKeys;
        }

        /// <summary>Los enseña. Si ya se han enseñado, no hace nada.</summary>
        public void Show()
        {
            if (!float.IsInfinity(shownAt)) return;
            shownAt = Time.time;
            hideAt = shownAt + MaxTime;
        }

        /// <summary>Marca los que el jugador está usando. Se llama en cada paso de física.</summary>
        public void Observe(BirdInput input)
        {
            if (Time.time < shownAt || Time.time > hideAt) return;
            foreach (Hint hint in hints) hint.IsDone |= hint.IsUsedIn(input);
            if (Array.TrueForAll(hints, hint => hint.IsDone)) hideAt = Mathf.Min(hideAt, Time.time + 1.5f);
        }

        public void Draw()
        {
            float visibility = Mathf.Min((Time.time - shownAt) / FadeTime, (hideAt - Time.time) / FadeTime);
            if (visibility <= 0f) return;

            canvas.Begin();
            float width = 0f;
            foreach (Hint hint in hints) width += WidthOf(hint);

            float x = (canvas.Width - width) * 0.5f;
            const float y = HudCanvas.Height - 150f;
            canvas.Fill(new Rect(x - 16f, y - 16f, width + 32f, 132f), HudPalette.Fade(Back, visibility), 18f);
            foreach (Hint hint in hints)
            {
                DrawHint(hint, x, y, visibility);
                x += WidthOf(hint);
            }
        }

        private void DrawHint(Hint hint, float x, float y, float visibility)
        {
            Color color = hint.IsDone ? Done : Pending;
            float width = WidthOf(hint);
            float keyX = x + (width - KeysWidth(hint)) * 0.5f;
            foreach (string key in hint.Keys)
            {
                KeyCap.Draw(canvas, keyX, y, key, color, visibility);
                keyX += KeyCap.WidthOf(key) + KeyGap;
            }
            canvas.Text(new Rect(x, y + KeyCap.Height + 4f, width, 38f), hint.Label, 22, HudPalette.Fade(color, visibility), FontStyle.Normal);
        }

        private static float WidthOf(Hint hint) => Mathf.Max(MinHintWidth, KeysWidth(hint) + HintMargin * 2f);

        private static float KeysWidth(Hint hint)
        {
            float width = -KeyGap;
            foreach (string key in hint.Keys) width += KeyCap.WidthOf(key) + KeyGap;
            return width;
        }

        private void ReadKeys()
        {
            foreach (Hint hint in hints)
                hint.Keys = hint.Actions.Select(action => KeyNames.Of(bindings.KeyFor(action))).ToArray();
        }

        private sealed class Hint
        {
            public Hint(string label, Func<BirdInput, bool> isUsedIn, params PlayerAction[] actions)
            {
                Label = label;
                IsUsedIn = isUsedIn;
                Actions = actions;
            }

            public string Label { get; }
            public Func<BirdInput, bool> IsUsedIn { get; }
            public PlayerAction[] Actions { get; }
            public string[] Keys { get; set; }
            public bool IsDone { get; set; }
        }
    }
}
