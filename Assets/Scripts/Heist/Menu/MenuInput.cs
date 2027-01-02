using UnityEngine;
using UnityEngine.InputSystem;

namespace Wildwing.Heist
{
    /// <summary>Lo que se pide al menú con el teclado o con el ratón.</summary>
    public static class MenuInput
    {
        public static bool Back => WasPressed(Key.Escape);
        public static bool Accept => WasPressed(Key.Enter) || WasPressed(Key.NumpadEnter);
        /// <summary>1 = siguiente opción, -1 = anterior, 0 = ninguna.</summary>
        public static int Step => (WasPressed(Key.DownArrow) ? 1 : 0) - (WasPressed(Key.UpArrow) ? 1 : 0);

        /// <summary>En píxeles, con el origen abajo a la izquierda.</summary>
        public static Vector2 Pointer => Mouse.current != null ? Mouse.current.position.ReadValue() : Vector2.negativeInfinity;
        public static bool PointerMoved => Mouse.current != null && Mouse.current.delta.ReadValue() != Vector2.zero;
        public static bool Clicked => Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;

        private static bool WasPressed(Key key) => Keyboard.current != null && Keyboard.current[key].wasPressedThisFrame;
    }
}
