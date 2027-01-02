using System;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>Guarda los controles en las preferencias del juego, para que sigan igual la próxima vez.</summary>
public static class KeyBindingsStorage
{
    public static KeyBindings Load()
    {
        var bindings = new KeyBindings();
        foreach (PlayerAction action in KeyBindings.Actions)
        {
            string saved = PlayerPrefs.GetString(EntryFor(action), "");
            if (Enum.TryParse(saved, out Key key) && KeyBindings.IsAllowed(key) && key != bindings.KeyFor(action))
                bindings.Assign(action, key);
        }
        return bindings;
    }

    public static void Save(KeyBindings bindings)
    {
        foreach (PlayerAction action in KeyBindings.Actions)
            PlayerPrefs.SetString(EntryFor(action), bindings.KeyFor(action).ToString());
        PlayerPrefs.Save();
    }

    private static string EntryFor(PlayerAction action) => "Controles." + action;
}
