using UnityEngine;

namespace Wildwing.Environment
{
    /// <summary>Aviso en la parte baja de la pantalla al entrar en el viento del borde del mapa.</summary>
    public sealed class BoundaryWarning
    {
        private static readonly Vector2 Size = new Vector2(360f, 36f);

        private GUIStyle style;

        /// <summary>Solo se puede llamar desde OnGUI.</summary>
        /// <param name="strength">Fuerza del viento (0..1): cuanto más fuerte, más se ve.</param>
        public void Draw(float strength)
        {
            style ??= new GUIStyle(GUI.skin.label) { fontSize = 15, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            var area = new Rect((Screen.width - Size.x) * 0.5f, Screen.height - 80f, Size.x, Size.y);
            float alpha = Mathf.Clamp01(strength * 1.4f);

            Color previous = GUI.color;
            GUI.color = new Color(0.08f, 0.12f, 0.18f, strength * 0.75f);
            GUI.DrawTexture(new Rect(area.x - 10f, area.y - 4f, area.width + 20f, area.height + 8f), Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 8f);

            GUI.color = new Color(1f, 0.85f, 0.35f, alpha);
            style.normal.textColor = new Color(1f, 0.90f, 0.40f, alpha);
            GUI.Label(area, "⚠️ Límite del Mapa — Viento en contra", style);
            GUI.color = previous;
        }
    }
}
