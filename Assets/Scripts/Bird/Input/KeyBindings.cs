using System;
using System.Collections.Generic;
using UnityEngine.InputSystem;

/// <summary>
/// Qué tecla hace cada cosa. Cada acción tiene la suya y dos acciones nunca comparten tecla.
/// No sabe dónde se guarda (<see cref="KeyBindingsStorage"/>) ni cómo se escribe cada tecla (<see cref="KeyNames"/>).
/// </summary>
public sealed class KeyBindings
{
    private static readonly IReadOnlyDictionary<PlayerAction, Key> Defaults = new Dictionary<PlayerAction, Key>
    {
        [PlayerAction.TurnLeft] = Key.A,
        [PlayerAction.TurnRight] = Key.D,
        [PlayerAction.Flap] = Key.Space,
        [PlayerAction.Dive] = Key.LeftShift,
        [PlayerAction.Glide] = Key.W,
        [PlayerAction.Brake] = Key.S,
        [PlayerAction.SwitchCamera] = Key.C,
        [PlayerAction.RecenterCamera] = Key.R,
    };

    /// <summary>Teclas que también valen, mientras el jugador no les dé otro uso.</summary>
    private static readonly IReadOnlyDictionary<PlayerAction, Key> Alternatives = new Dictionary<PlayerAction, Key>
    {
        [PlayerAction.TurnLeft] = Key.LeftArrow,
        [PlayerAction.TurnRight] = Key.RightArrow,
        [PlayerAction.Dive] = Key.RightShift,
        [PlayerAction.Glide] = Key.UpArrow,
        [PlayerAction.Brake] = Key.DownArrow,
    };

    /// <summary>Las usan el menú, el panel de datos del vuelo, la vegetación o Windows.</summary>
    private static readonly HashSet<Key> Reserved = new HashSet<Key>
    {
        Key.None, Key.Escape, Key.Enter, Key.NumpadEnter, Key.H,
        Key.F1, Key.F2, Key.F3, Key.F4, Key.F5, Key.F6, Key.F7, Key.F8, Key.F9, Key.F10, Key.F11, Key.F12,
        Key.LeftMeta, Key.RightMeta, Key.ContextMenu, Key.PrintScreen, Key.CapsLock, Key.NumLock, Key.ScrollLock, Key.Pause,
    };

    private readonly Dictionary<PlayerAction, Key> keys = new Dictionary<PlayerAction, Key>(Defaults);

    public event Action Changed;

    public static IEnumerable<PlayerAction> Actions => Defaults.Keys;

    public static bool IsAllowed(Key key) => !Reserved.Contains(key);

    public Key KeyFor(PlayerAction action) => keys[action];

    /// <summary>Cambia la tecla de una acción. Si ya la tenía otra, se las intercambian.</summary>
    /// <returns>La acción que se ha quedado con la tecla antigua, si la hay.</returns>
    public PlayerAction? Assign(PlayerAction action, Key key)
    {
        if (!IsAllowed(key)) throw new ArgumentException($"La tecla {key} está reservada.", nameof(key));

        PlayerAction? swapped = null;
        foreach (PlayerAction other in Actions)
            if (other != action && keys[other] == key) swapped = other;

        if (swapped.HasValue) keys[swapped.Value] = keys[action];
        keys[action] = key;
        Changed?.Invoke();
        return swapped;
    }

    public void RestoreDefaults()
    {
        foreach (PlayerAction action in Actions) keys[action] = Defaults[action];
        Changed?.Invoke();
    }

    public bool IsHeld(PlayerAction action, Keyboard keyboard) =>
        keyboard[keys[action]].isPressed || (TryGetAlternative(action, out Key other) && keyboard[other].isPressed);

    public bool WasPressed(PlayerAction action, Keyboard keyboard) =>
        keyboard[keys[action]].wasPressedThisFrame || (TryGetAlternative(action, out Key other) && keyboard[other].wasPressedThisFrame);

    private bool TryGetAlternative(PlayerAction action, out Key key) =>
        Alternatives.TryGetValue(action, out key) && !keys.ContainsValue(key);
}
