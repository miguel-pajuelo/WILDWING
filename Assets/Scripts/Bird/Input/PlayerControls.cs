using UnityEngine;

/// <summary>Los controles que usa el jugador: los carga al empezar y los guarda cada vez que cambian.</summary>
public sealed class PlayerControls : MonoBehaviour
{
    private KeyBindings bindings;

    public KeyBindings Bindings => bindings ??= Load();

    private static KeyBindings Load()
    {
        KeyBindings loaded = KeyBindingsStorage.Load();
        loaded.Changed += () => KeyBindingsStorage.Save(loaded);
        return loaded;
    }
}
