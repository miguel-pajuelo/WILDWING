using UnityEngine;

namespace Wildwing.Heist
{
    /// <summary>
    /// Para el juego entero: el tiempo, el sonido y lo que seguiría en marcha con el tiempo parado.
    /// Al reanudar lo deja como estaba, así que también sirve con la partida terminada, que ya tiene el tiempo parado.
    /// </summary>
    public sealed class GamePause : MonoBehaviour
    {
        [Tooltip("Lo que no depende del tiempo: lee el teclado o el ratón por su cuenta, o dibuja en pantalla.")]
        [SerializeField] private Behaviour[] stopped;

        private float previousTimeScale;
        private bool previousCursorVisible;
        private CursorLockMode previousCursorLock;

        public bool IsPaused { get; private set; }

        public void Pause()
        {
            if (IsPaused) return;
            IsPaused = true;
            previousTimeScale = Time.timeScale;
            previousCursorVisible = Cursor.visible;
            previousCursorLock = Cursor.lockState;

            Time.timeScale = 0f;
            AudioListener.pause = true;
            Cursor.visible = true;
            Cursor.lockState = CursorLockMode.None;
            foreach (Behaviour behaviour in stopped) behaviour.enabled = false;
        }

        public void Resume()
        {
            if (!IsPaused) return;
            foreach (Behaviour behaviour in stopped) behaviour.enabled = true;
            RestoreGlobals(previousTimeScale);
        }

        // Al recargar la escena en pausa, el tiempo y el sonido de la nueva no pueden empezar parados.
        private void OnDestroy()
        {
            if (IsPaused) RestoreGlobals(1f);
        }

        private void RestoreGlobals(float timeScale)
        {
            IsPaused = false;
            Time.timeScale = timeScale;
            AudioListener.pause = false;
            Cursor.visible = previousCursorVisible;
            Cursor.lockState = previousCursorLock;
        }
    }
}
