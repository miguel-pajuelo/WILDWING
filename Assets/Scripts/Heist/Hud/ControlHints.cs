using System;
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
        private const float KeyHeight = 58f;
        private const float KeyGap = 8f;
        private const float HintWidth = 190f;

        private static readonly Color Pending = new Color(1f, 1f, 1f, 0.95f);
        private static readonly Color Done = new Color(0.45f, 1f, 0.6f, 0.95f);

        private readonly Hint[] hints =
        {
            new Hint("Girar", input => Mathf.Abs(input.Turn) > 0.5f, "A", "D"),
            new Hint("Aletear y subir", input => input.Flap, "ESPACIO"),
            new Hint("Picado", input => input.Dive > 0.5f, "SHIFT"),
            new Hint("Planear", input => input.Forward > 0.5f, "W"),
            new Hint("Frenar", input => input.Brake > 0.5f, "S"),
        };
        private readonly HudCanvas canvas;
        private float shownAt = float.PositiveInfinity;
        private float hideAt = float.PositiveInfinity;

        public ControlHints(HudCanvas canvas) => this.canvas = canvas;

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
            float x = (canvas.Width - HintWidth * hints.Length) * 0.5f;
            const float y = HudCanvas.Height - 150f;
            canvas.Fill(new Rect(x - 16f, y - 16f, HintWidth * hints.Length + 32f, 132f), Fade(new Color(0.04f, 0.06f, 0.09f, 0.55f), visibility), 18f);
            foreach (Hint hint in hints)
            {
                DrawHint(hint, x, y, visibility);
                x += HintWidth;
            }
        }

        private void DrawHint(Hint hint, float x, float y, float visibility)
        {
            Color color = Fade(hint.IsDone ? Done : Pending, visibility);
            float width = -KeyGap;
            foreach (string key in hint.Keys) width += KeyWidth(key) + KeyGap;

            float keyX = x + (HintWidth - width) * 0.5f;
            foreach (string key in hint.Keys)
            {
                var cap = new Rect(keyX, y, KeyWidth(key), KeyHeight);
                canvas.Fill(cap, Fade(new Color(0.1f, 0.13f, 0.18f, 0.9f), visibility), 10f);
                canvas.Outline(cap, color, 2.5f, 10f);
                canvas.Text(cap, key, 24, color);
                keyX += cap.width + KeyGap;
            }
            canvas.Text(new Rect(x, y + KeyHeight + 4f, HintWidth, 38f), hint.Action, 22, color, FontStyle.Normal);
        }

        private static float KeyWidth(string key) => key.Length == 1 ? KeyHeight : 34f + 17f * key.Length;

        private static Color Fade(Color color, float visibility)
        {
            color.a *= Mathf.Clamp01(visibility);
            return color;
        }

        private sealed class Hint
        {
            public Hint(string action, Func<BirdInput, bool> isUsedIn, params string[] keys)
            {
                Action = action;
                IsUsedIn = isUsedIn;
                Keys = keys;
            }

            public string Action { get; }
            public Func<BirdInput, bool> IsUsedIn { get; }
            public string[] Keys { get; }
            public bool IsDone { get; set; }
        }
    }
}
