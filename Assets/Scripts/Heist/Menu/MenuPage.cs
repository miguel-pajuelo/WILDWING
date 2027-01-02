using System.Collections.Generic;
using UnityEngine.InputSystem;

namespace Wildwing.Heist
{
    /// <summary>Una pantalla del menú: su lista de opciones y cuál está marcada.</summary>
    public class MenuPage
    {
        public MenuPage(string title, params MenuOption[] options)
        {
            Title = title;
            Options = options;
        }

        public string Title { get; }
        public IReadOnlyList<MenuOption> Options { get; protected set; }
        public int Selected { get; private set; }
        /// <summary>Aclaración que sale debajo de las opciones.</summary>
        public virtual string Note => "";

        public void Select(int index) => Selected = index;

        /// <summary>Pasa a la siguiente opción o a la anterior; de la última se vuelve a la primera.</summary>
        public void Move(int step) => Selected = (Selected + step + Options.Count) % Options.Count;

        public void Choose() => Options[Selected].Execute();

        /// <summary>Deja que la página se quede con lo que se pulse en vez de usarlo para moverse por el menú.</summary>
        /// <returns>Si se lo ha quedado.</returns>
        public virtual bool Capture(Keyboard keyboard) => false;
    }
}
