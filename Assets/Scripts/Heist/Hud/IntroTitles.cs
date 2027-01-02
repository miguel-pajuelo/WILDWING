using UnityEngine;
using Wildwing.Falcon;

namespace Wildwing.Heist
{
    /// <summary>Lo que se superpone a la presentación: bandas de cine, título, nombres, frases y fundidos a negro.</summary>
    public sealed class IntroTitles
    {
        private const float BarHeight = 118f;

        private readonly HudCanvas canvas;

        public IntroTitles(HudCanvas canvas) => this.canvas = canvas;

        public void Draw(IntroState intro)
        {
            canvas.Begin();
            float time = intro.ShotTime, duration = intro.Shot.Duration;

            if (intro.Shot.HasTitle) DrawTitle(time, duration);
            if (intro.Shot.Introduces != null) DrawName(intro.Shot.Introduces, time, duration);
            DrawCaption(intro.Shot.Captions, time, duration);
            canvas.Cover(new Color(0f, 0f, 0f, intro.Darkness));

            // Al final las bandas se retiran: ya se está jugando.
            float bars = BarHeight * (intro.IsLastShot ? Mathf.SmoothStep(1f, 0f, (time - duration + 1.6f) / 1.4f) : 1f);
            canvas.Fill(new Rect(0f, 0f, canvas.Width, bars), Color.black);
            canvas.Fill(new Rect(0f, HudCanvas.Height - bars, canvas.Width, bars), Color.black);
            if (!intro.IsLastShot)
                canvas.Text(new Rect(canvas.Width - 430f, HudCanvas.Height - 82f, 400f, 46f), "ESC  menú      ENTER  saltar", 22, new Color(1f, 1f, 1f, 0.45f), FontStyle.Normal);
        }

        private void DrawTitle(float time, float duration)
        {
            float title = Visibility(time, 0.8f, duration, 1.2f);
            float credits = Visibility(time, 2.1f, duration, 1f);
            canvas.Text(new Rect(0f, 215f, canvas.Width, 190f), "W I L D W I N G", 140, new Color(1f, 1f, 1f, title), FontStyle.Normal);
            float line = 520f * title;
            canvas.Fill(new Rect((canvas.Width - line) * 0.5f, 412f, line, 3f), HudPalette.Fade(HudPalette.Gold, title));
            canvas.Text(new Rect(0f, 424f, canvas.Width, 60f), "un juego de Miguel Pajuelo y Jorge Ois", 30, new Color(1f, 1f, 1f, 0.85f * credits), FontStyle.Normal);
        }

        private void DrawName(HuntTactic falcon, float time, float duration)
        {
            Color color = HudPalette.Fade(falcon.Color, Visibility(time, 0.2f, duration, 0.4f));
            canvas.Text(new Rect(0f, HudCanvas.Height - BarHeight - 215f, canvas.Width, 100f), falcon.Name, 72, color, FontStyle.Normal);
        }

        private void DrawCaption(string[] captions, float time, float duration)
        {
            if (captions.Length == 0) return;
            float each = duration / captions.Length;
            int index = Mathf.Min((int)(time / each), captions.Length - 1);
            float visibility = Visibility(time - index * each, 0.4f, each, 0.5f);
            canvas.Text(new Rect(0f, HudCanvas.Height - BarHeight - 120f, canvas.Width, 80f), captions[index], 46, new Color(1f, 1f, 1f, visibility), FontStyle.Normal);
        }

        /// <summary>Aparece a partir de un momento y desaparece antes de que acabe el plano.</summary>
        private static float Visibility(float time, float start, float end, float fade) =>
            Mathf.Clamp01((time - start) / fade) * Mathf.Clamp01((end - time) / 0.5f);
    }
}
