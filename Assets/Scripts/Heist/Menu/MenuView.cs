using UnityEngine;

namespace Wildwing.Heist
{
    /// <summary>Dibuja las páginas del menú y dice qué opción hay debajo del ratón.</summary>
    public sealed class MenuView
    {
        private const float TitleHeight = 170f;
        private const float RowHeight = 64f;
        private const float RowGap = 4f;
        private const float GroupGap = 22f; // entre las teclas y el resto de opciones
        private const float NoteHeight = 70f;
        private const float PlainWidth = 560f;
        private const float KeysWidth = 760f;
        private const float Margin = 30f;

        private static readonly Color Shade = new Color(0.02f, 0.03f, 0.05f, 0.62f);
        private static readonly Color Marked = HudPalette.Fade(HudPalette.Gold, 0.14f);
        private static readonly Color Help = new Color(1f, 1f, 1f, 0.45f);

        private readonly HudCanvas canvas = HudCanvas.ForTitles();

        public void Draw(MenuPage page)
        {
            canvas.Begin();
            canvas.Cover(Shade);

            float width = WidthOf(page), top = TopOf(page), middle = canvas.Width * 0.5f;
            canvas.Text(new Rect(0f, top, canvas.Width, 100f), string.Join(" ", page.Title.ToCharArray()), 70, Color.white, FontStyle.Normal);
            canvas.Fill(new Rect(middle - 150f, top + 110f, 300f, 3f), HudPalette.Gold);

            for (int i = 0; i < page.Options.Count; i++) DrawOption(page.Options[i], RowOf(page, i), i == page.Selected);

            float bottom = RowOf(page, page.Options.Count - 1).yMax;
            canvas.Text(new Rect(middle - width, bottom, width * 2f, NoteHeight), page.Note, 24, HudPalette.Calm, FontStyle.Normal);
            canvas.Text(new Rect(0f, HudCanvas.Height - 58f, canvas.Width, 40f), "↑ ↓  elegir      ENTER  aceptar      ESC  volver", 22, Help, FontStyle.Normal);
        }

        /// <summary>Oscurece la pantalla mientras se vuelve a cargar el juego.</summary>
        public void DrawDarkness(float darkness)
        {
            canvas.Begin();
            canvas.Cover(new Color(0f, 0f, 0f, darkness));
        }

        /// <param name="pixels">Posición en la pantalla, con el origen abajo.</param>
        /// <returns>El índice de la opción, o -1 si ahí no hay ninguna.</returns>
        public int OptionAt(MenuPage page, Vector2 pixels)
        {
            Vector2 point = canvas.FromScreen(pixels);
            for (int i = 0; i < page.Options.Count; i++)
                if (RowOf(page, i).Contains(point)) return i;
            return -1;
        }

        private void DrawOption(MenuOption option, Rect row, bool isSelected)
        {
            Color color = isSelected ? HudPalette.Gold : Color.white;
            if (isSelected) canvas.Fill(row, Marked, 12f);

            string key = option.Key;
            if (key == null)
            {
                canvas.Text(row, option.Label, 34, color, FontStyle.Normal);
                return;
            }
            canvas.Text(new Rect(row.x + Margin, row.y, row.width, row.height), option.Label, 30, color, FontStyle.Normal, TextAnchor.MiddleLeft);
            KeyCap.Draw(canvas, row.xMax - Margin - KeyCap.WidthOf(key), row.center.y - KeyCap.Height * 0.5f, key, color);
        }

        private Rect RowOf(MenuPage page, int index)
        {
            float width = WidthOf(page);
            float y = TopOf(page) + TitleHeight + index * (RowHeight + RowGap);
            if (HasKeys(page) && page.Options[index].Key == null) y += GroupGap;
            return new Rect((canvas.Width - width) * 0.5f, y, width, RowHeight);
        }

        private static float TopOf(MenuPage page) =>
            (HudCanvas.Height - TitleHeight - page.Options.Count * (RowHeight + RowGap) - NoteHeight) * 0.5f - 12f;

        private static float WidthOf(MenuPage page) => HasKeys(page) ? KeysWidth : PlainWidth;

        private static bool HasKeys(MenuPage page) => page.Options[0].Key != null;
    }
}
