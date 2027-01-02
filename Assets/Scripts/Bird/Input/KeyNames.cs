using System.Collections.Generic;
using UnityEngine.InputSystem;

/// <summary>Cómo se escribe cada tecla en pantalla, en español y según el teclado que haya conectado.</summary>
public static class KeyNames
{
    private static readonly Dictionary<Key, string> Names = new Dictionary<Key, string>
    {
        [Key.Space] = "ESPACIO",
        [Key.Enter] = "ENTER",
        [Key.NumpadEnter] = "ENTER",
        [Key.Escape] = "ESC",
        [Key.LeftShift] = "MAYÚS",
        [Key.RightShift] = "MAYÚS DER.",
        [Key.LeftCtrl] = "CTRL",
        [Key.RightCtrl] = "CTRL DER.",
        [Key.LeftAlt] = "ALT",
        [Key.RightAlt] = "ALT GR",
        [Key.Tab] = "TAB",
        [Key.CapsLock] = "BLOQ MAYÚS",
        [Key.Backspace] = "RETROCESO",
        [Key.Insert] = "INSERT",
        [Key.Delete] = "SUPR",
        [Key.Home] = "INICIO",
        [Key.End] = "FIN",
        [Key.PageUp] = "RE PÁG",
        [Key.PageDown] = "AV PÁG",
        [Key.LeftArrow] = "←",
        [Key.RightArrow] = "→",
        [Key.UpArrow] = "↑",
        [Key.DownArrow] = "↓",
        [Key.NumpadPlus] = "NUM +",
        [Key.NumpadMinus] = "NUM -",
        [Key.NumpadMultiply] = "NUM *",
        [Key.NumpadDivide] = "NUM /",
        [Key.NumpadPeriod] = "NUM .",
        [Key.NumpadEquals] = "NUM =",
    };

    public static string Of(Key key)
    {
        if (Names.TryGetValue(key, out string name)) return name;

        name = key >= Key.Numpad0 && key <= Key.Numpad9 ? "NUM " + (key - Key.Numpad0) : Printed(key);
        Names[key] = name; // se pregunta en cada fotograma: así solo se escribe una vez
        return name;
    }

    /// <summary>Lo que lleva impreso la tecla: con un teclado español, la de la derecha de la L es la Ñ.</summary>
    private static string Printed(Key key)
    {
        string label = Keyboard.current?[key].displayName;
        return string.IsNullOrEmpty(label) ? key.ToString().ToUpperInvariant() : label.ToUpperInvariant();
    }
}
