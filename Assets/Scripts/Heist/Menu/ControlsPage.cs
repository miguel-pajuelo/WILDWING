using System;
using System.Collections.Generic;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace Wildwing.Heist
{
    /// <summary>Página de los controles: al elegir una acción se queda esperando a que se pulse su tecla nueva.</summary>
    public sealed class ControlsPage : MenuPage
    {
        private const string Help = "Las flechas también sirven para volar, y el clic izquierdo para aletear";

        private static readonly IReadOnlyDictionary<PlayerAction, string> Labels = new Dictionary<PlayerAction, string>
        {
            [PlayerAction.TurnLeft] = "Girar a la izquierda",
            [PlayerAction.TurnRight] = "Girar a la derecha",
            [PlayerAction.Flap] = "Aletear y subir",
            [PlayerAction.Dive] = "Picado",
            [PlayerAction.Glide] = "Planear",
            [PlayerAction.Brake] = "Frenar",
            [PlayerAction.SwitchCamera] = "Cambiar de cámara",
            [PlayerAction.RecenterCamera] = "Centrar la cámara",
        };

        private readonly KeyBindings bindings;
        private PlayerAction? waiting;
        private string note = Help;

        public ControlsPage(KeyBindings bindings, Action goBack) : base("CONTROLES")
        {
            this.bindings = bindings;
            var options = new List<MenuOption>();
            foreach (PlayerAction action in KeyBindings.Actions)
                options.Add(new MenuOption(Labels[action], () => WaitForKey(action), () => KeyOf(action)));
            options.Add(new MenuOption("Restablecer los controles", RestoreDefaults));
            options.Add(new MenuOption("Atrás", goBack));
            Options = options;
        }

        public override string Note => note;

        public override bool Capture(Keyboard keyboard)
        {
            if (!waiting.HasValue) return false;
            if (keyboard.escapeKey.wasPressedThisFrame) StopWaiting(Help);
            else if (TryGetPressed(keyboard, out Key key)) Assign(waiting.Value, key);
            return true;
        }

        private string KeyOf(PlayerAction action) => waiting == action ? "..." : KeyNames.Of(bindings.KeyFor(action));

        private void WaitForKey(PlayerAction action)
        {
            waiting = action;
            note = "Pulsa la tecla nueva, o ESC para dejarlo como estaba";
        }

        private void StopWaiting(string newNote)
        {
            waiting = null;
            note = newNote;
        }

        private void Assign(PlayerAction action, Key key)
        {
            if (!KeyBindings.IsAllowed(key))
            {
                note = $"{KeyNames.Of(key)} no se puede usar. Prueba con otra";
                return;
            }

            PlayerAction? swapped = bindings.Assign(action, key);
            StopWaiting(swapped.HasValue
                ? $"Esa tecla era de «{Labels[swapped.Value]}», que ahora usa {KeyNames.Of(bindings.KeyFor(swapped.Value))}"
                : Help);
        }

        private void RestoreDefaults()
        {
            bindings.RestoreDefaults();
            note = "Los controles vuelven a ser los del principio";
        }

        private static bool TryGetPressed(Keyboard keyboard, out Key pressed)
        {
            foreach (KeyControl control in keyboard.allKeys)
            {
                if (control == null || !control.wasPressedThisFrame) continue;
                pressed = control.keyCode;
                return true;
            }
            pressed = Key.None;
            return false;
        }
    }
}
