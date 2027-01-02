using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Wildwing.Heist
{
    /// <summary>Vuelve a cargar el juego desde el principio, presentación incluida, o sale de él.</summary>
    public sealed class GameSession : MonoBehaviour
    {
        private const float FadeTime = 0.45f;

        /// <summary>Ya se va a recargar: no hay vuelta atrás.</summary>
        public bool IsLeaving { get; private set; }
        /// <summary>0 = se ve; 1 = pantalla en negro. La presentación también empieza en negro, así que no se nota el cambio.</summary>
        public float Darkness { get; private set; }

        public void StartOver()
        {
            if (!IsLeaving) StartCoroutine(Reload());
        }

        public void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        private IEnumerator Reload()
        {
            IsLeaving = true;
            while (Darkness < 1f)
            {
                Darkness = Mathf.MoveTowards(Darkness, 1f, Time.unscaledDeltaTime / FadeTime);
                yield return null;
            }
            yield return null; // la carga congela la imagen: antes tiene que haberse dibujado en negro del todo
            SceneManager.LoadScene(SceneManager.GetActiveScene().name);
        }
    }
}
