using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Wildwing.Heist
{
    /// <summary>
    /// Menú de pausa. Esc lo abre en cualquier momento: volando, en la presentación o con la partida terminada.
    /// Dentro, Esc vuelve a la página anterior y desde la primera sigue el juego. También se abre si se cambia de ventana volando.
    /// </summary>
    [DefaultExecutionOrder(1000)] // el último: al cerrarlo, lo que se ha pulsado ya no cuenta como pulsado para el pájaro ni para la partida
    [RequireComponent(typeof(HeistGame), typeof(GamePause), typeof(GameSession))]
    public sealed class PauseMenu : MonoBehaviour
    {
        [SerializeField] private PlayerControls controls;

        private readonly Stack<MenuPage> pages = new Stack<MenuPage>();
        private MenuView view;
        private HeistGame game;
        private GamePause pause;
        private GameSession session;

        private void Awake()
        {
            view = new MenuView();
            game = GetComponent<HeistGame>();
            pause = GetComponent<GamePause>();
            session = GetComponent<GameSession>();
            useGUILayout = false;
        }

        private void Update()
        {
            if (session.IsLeaving) return;
            if (pages.Count > 0) Navigate(pages.Peek());
            else if (MenuInput.Back) Open();
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (!hasFocus && pages.Count == 0 && game.Phase is PlayingState) Open();
        }

        private void OnGUI()
        {
            if (pages.Count == 0 || Event.current.type != EventType.Repaint) return;
            view.Draw(pages.Peek());
            if (session.IsLeaving) view.DrawDarkness(session.Darkness);
        }

        private void Navigate(MenuPage page)
        {
            if (Keyboard.current != null && page.Capture(Keyboard.current)) return;

            if (MenuInput.Back) GoBack();
            else if (MenuInput.Accept) page.Choose();
            else if (MenuInput.Step != 0) page.Move(MenuInput.Step);
            else Point(page);
        }

        /// <summary>El ratón solo cambia la opción marcada si se mueve: así no estorba al que usa el teclado.</summary>
        private void Point(MenuPage page)
        {
            if (!MenuInput.PointerMoved && !MenuInput.Clicked) return;
            int option = view.OptionAt(page, MenuInput.Pointer);
            if (option < 0) return;
            page.Select(option);
            if (MenuInput.Clicked) page.Choose();
        }

        private void Open()
        {
            pause.Pause();
            pages.Push(new MenuPage("PAUSA",
                new MenuOption(game.Phase is GameOverState ? "Volver" : "Seguir jugando", Close),
                new MenuOption("Cambiar los controles", () => pages.Push(new ControlsPage(controls.Bindings, GoBack))),
                new MenuOption("Reiniciar la ronda", RestartMatch),
                new MenuOption("Empezar de cero", session.StartOver),
                new MenuOption("Salir del juego", session.Quit)));
        }

        private void GoBack()
        {
            if (pages.Count > 1) pages.Pop();
            else Close();
        }

        private void Close()
        {
            pages.Clear();
            pause.Resume();
        }

        private void RestartMatch()
        {
            Close();
            game.RestartMatch();
        }
    }
}
