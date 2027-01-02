using UnityEngine;

namespace Wildwing.Heist
{
    /// <summary>Dibuja la interfaz como si la pantalla midiera siempre 1080 de alto, sea cual sea la resolución.</summary>
    public sealed class HudCanvas
    {
        public const float Height = 1080f;

        private readonly Font font;
        private GUIStyle style;

        /// <param name="font">Tipo de letra. Nulo = la de Unity.</param>
        public HudCanvas(Font font = null) => this.font = font;

        public float Width => Screen.width / Scale;
        /// <summary>Píxeles reales por unidad.</summary>
        public float Scale => Screen.height / Height;

        /// <summary>Con la letra de los títulos: la primera que tenga el sistema y, si no hay ninguna, la de Unity.</summary>
        public static HudCanvas ForTitles() =>
            new HudCanvas(Font.CreateDynamicFontFromOSFont(new[] { "Bahnschrift", "Avenir Next", "Segoe UI" }, 48));

        /// <summary>Hay que llamarlo en cada OnGUI antes de dibujar.</summary>
        public void Begin()
        {
            style ??= new GUIStyle(GUI.skin.label) { wordWrap = true };
            if (font != null) style.font = font;
            GUI.matrix = Matrix4x4.Scale(new Vector3(Scale, Scale, 1f));
        }

        public Rect Centered(float width, float height) => new Rect((Width - width) * 0.5f, (Height - height) * 0.5f, width, height);

        /// <summary>Pasa un punto en píxeles, con el origen abajo (ratón, cámara), a las medidas de la interfaz.</summary>
        public Vector2 FromScreen(Vector2 pixels) => new Vector2(pixels.x / Scale, Height - pixels.y / Scale);

        public void Cover(Color color) => Fill(new Rect(0f, 0f, Width, Height), color);

        public void Fill(Rect rect, Color color, float cornerRadius = 0f) =>
            GUI.DrawTexture(rect, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, color, 0f, cornerRadius);

        public void Outline(Rect rect, Color color, float thickness, float cornerRadius) =>
            GUI.DrawTexture(rect, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, color, thickness, cornerRadius);

        public void Text(Rect rect, string content, int size, Color color, FontStyle weight = FontStyle.Bold, TextAnchor anchor = TextAnchor.MiddleCenter)
        {
            style.fontSize = size;
            style.fontStyle = weight;
            style.alignment = anchor;
            style.normal.textColor = new Color(0f, 0f, 0f, 0.7f * color.a);
            GUI.Label(new Rect(rect.x + 2f, rect.y + 2f, rect.width, rect.height), content, style);
            style.normal.textColor = color;
            GUI.Label(rect, content, style);
        }
    }
}
