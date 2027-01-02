using System;

namespace Wildwing.Heist
{
    /// <summary>Una opción del menú: lo que pone y lo que hace al elegirla (patrón Command).</summary>
    public sealed class MenuOption
    {
        private readonly Action execute;
        private readonly Func<string> key;

        /// <param name="key">Tecla que se enseña al lado. Nulo = ninguna.</param>
        public MenuOption(string label, Action execute, Func<string> key = null)
        {
            Label = label;
            this.execute = execute;
            this.key = key;
        }

        public string Label { get; }
        public string Key => key?.Invoke();

        public void Execute() => execute();
    }
}
