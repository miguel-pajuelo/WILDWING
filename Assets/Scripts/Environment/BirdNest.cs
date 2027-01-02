using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Wildwing.Environment
{
    /// <summary>
    /// Nido con hasta 4 huevos visibles. Solo muestra los que hay: quién los pone o los quita lo decide la partida
    /// (HeistGame), que usa un nido para el halcón y otro para el jugador.
    /// </summary>
    [SelectionBase]
    [AddComponentMenu("Wildwing/Environment/Bird Nest")]
    public class BirdNest : MonoBehaviour
    {
        [Tooltip("Los huevos del modelo, en el orden en que aparecen. Al añadir el componente se buscan solos.")]
        [SerializeField] private List<GameObject> eggObjects = new List<GameObject>();
        [Tooltip("Huevos que hay ahora en el nido. Se puede cambiar en el Inspector para ver cómo queda.")]
        [Range(0, 4)]
        [SerializeField] private int unlockedEggs = 0;
        [Tooltip("Destellos al aparecer un huevo nuevo.")]
        [SerializeField] private ParticleSystem eggSpawnParticles;

        private Vector3[] eggScales;

        public int EggCount => unlockedEggs;
        public int MaxEggs => eggObjects.Count;

        private void Awake() => ShowEggs();

        /// <summary>Cambia cuántos huevos hay. Si se añade uno con <paramref name="animate"/>, aparece con rebote y destellos.</summary>
        public void SetEggs(int count, bool animate = false)
        {
            count = Mathf.Clamp(count, 0, MaxEggs);
            bool added = count > unlockedEggs;
            unlockedEggs = count;
            ShowEggs();
            if (!animate || !added || !Application.isPlaying) return;

            GameObject egg = eggObjects[count - 1];
            StartCoroutine(PopIn(egg.transform, eggScales[count - 1]));
            eggSpawnParticles.transform.position = egg.transform.position;
            eggSpawnParticles.Play();
        }

        private void ShowEggs()
        {
            if (eggScales == null || eggScales.Length != eggObjects.Count)
                eggScales = eggObjects.ConvertAll(egg => egg.transform.localScale).ToArray();

            for (int i = 0; i < eggObjects.Count; i++)
            {
                eggObjects[i].SetActive(i < unlockedEggs);
                eggObjects[i].transform.localScale = eggScales[i];
            }
        }

        /// <summary>El huevo crece de golpe, se pasa un poco de tamaño y vuelve al suyo.</summary>
        private static IEnumerator PopIn(Transform egg, Vector3 targetScale)
        {
            const float duration = 0.65f;
            const float overshoot = 1.25f;
            const float growing = 0.65f; // parte del tiempo que tarda en llegar al máximo

            egg.localScale = Vector3.zero;
            for (float elapsed = Time.deltaTime; elapsed < duration; elapsed += Time.deltaTime)
            {
                float t = elapsed / duration;
                float scale = t < growing
                    ? Mathf.Lerp(0f, overshoot, Mathf.Sin(t / growing * Mathf.PI * 0.5f))
                    : Mathf.Lerp(overshoot, 1f, Mathf.Sin((t - growing) / (1f - growing) * Mathf.PI * 0.5f));
                egg.localScale = targetScale * scale;
                yield return null;
            }
            egg.localScale = targetScale;
        }

#if UNITY_EDITOR
        /// <summary>Al añadir el componente: los huevos son los hijos llamados Egg, Egg.001, Egg.002...</summary>
        private void Reset()
        {
            eggObjects.Clear();
            foreach (MeshRenderer part in GetComponentsInChildren<MeshRenderer>(true))
                if (part.name.StartsWith("Egg")) eggObjects.Add(part.gameObject);
            eggObjects.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
            eggSpawnParticles = GetComponentInChildren<ParticleSystem>(true);
        }

        private void OnValidate()
        {
            if (eggObjects.TrueForAll(egg => egg != null)) ShowEggs();
        }
#endif
    }
}
