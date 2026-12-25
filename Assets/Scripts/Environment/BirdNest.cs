using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Wildwing.Environment
{
    /// <summary>
    /// Nido con hasta 4 huevos visibles. Solo muestra los que hay: quién los pone o los quita lo decide la partida
    /// (HeistGame), que usa un nido para el halcón y otro para el jugador.
    /// </summary>
    [ExecuteInEditMode]
    [SelectionBase]
    [AddComponentMenu("Wildwing/Environment/Bird Nest")]
    public class BirdNest : MonoBehaviour
    {
        [Header("Huevos del Nido")]
        [Tooltip("Lista de los 4 objetos de huevo dentro del nido (Egg, Egg.001, Egg.002, Egg.003).")]
        public List<GameObject> eggObjects = new List<GameObject>();

        [Tooltip("Huevos que hay ahora en el nido (0 a 4). Modificable en el Inspector para previsualizar.")]
        [Range(0, 4)]
        [SerializeField] private int unlockedEggs = 0;

        [Header("Efectos Visuales")]
        [Tooltip("Efecto de partículas o destellos al aparecer un nuevo huevo.")]
        public ParticleSystem eggSpawnParticles;

        private Vector3[] baseScales;

        public int EggCount => unlockedEggs;
        public int MaxEggs => (eggObjects != null && eggObjects.Count > 0) ? eggObjects.Count : 4;

        private void Awake()
        {
            InitializeNest();
            UpdateEggVisuals(false);
        }

        private void OnEnable()
        {
            InitializeNest();
            UpdateEggVisuals(false);
        }

        private void OnValidate()
        {
            // Permite cambiar el slider de unlockedEggs en el Inspector y ver el cambio en tiempo real
            InitializeNest();
            UpdateEggVisuals(false);
        }

        public void InitializeNest()
        {
            CacheEggReferences();
            CacheBaseScales();
            EnsureSpawnParticles();
        }

        private void CacheEggReferences()
        {
            if (eggObjects == null) eggObjects = new List<GameObject>();

            // Si está vacía o tiene nulos, buscamos automáticamente los hijos con "egg" o "huevo"
            bool needsSearch = eggObjects.Count == 0;
            if (!needsSearch)
            {
                for (int i = 0; i < eggObjects.Count; i++)
                {
                    if (eggObjects[i] == null) { needsSearch = true; break; }
                }
            }

            if (needsSearch)
            {
                eggObjects.Clear();
                var renderers = GetComponentsInChildren<MeshRenderer>(true);
                foreach (var r in renderers)
                {
                    string n = r.gameObject.name.ToLower();
                    if (n.Contains("egg") || n.Contains("huevo"))
                    {
                        eggObjects.Add(r.gameObject);
                    }
                }

                // Ordenar alfabéticamente (Egg, Egg.001, Egg.002, Egg.003)
                eggObjects.Sort((a, b) => string.Compare(a.name, b.name, System.StringComparison.Ordinal));
            }
        }

        private void CacheBaseScales()
        {
            if (eggObjects == null || eggObjects.Count == 0) return;

            if (baseScales == null || baseScales.Length != eggObjects.Count)
            {
                baseScales = new Vector3[eggObjects.Count];
                for (int i = 0; i < eggObjects.Count; i++)
                {
                    if (eggObjects[i] != null)
                    {
                        Vector3 s = eggObjects[i].transform.localScale;
                        baseScales[i] = (s.sqrMagnitude > 0.0001f) ? s : Vector3.one;
                    }
                }
            }
        }

        private void EnsureSpawnParticles()
        {
            if (eggSpawnParticles != null) return;

            Transform pT = transform.Find("EggSpawnParticles");
            if (pT != null)
            {
                eggSpawnParticles = pT.GetComponent<ParticleSystem>();
                return;
            }

            // Crear emisor sutil de destellos dorados
            GameObject pGo = new GameObject("EggSpawnParticles");
            pGo.transform.SetParent(transform, false);
            pGo.transform.localPosition = new Vector3(0f, 0.25f, 0f);

            eggSpawnParticles = pGo.AddComponent<ParticleSystem>();
            var main = eggSpawnParticles.main;
            main.loop = false;
            main.playOnAwake = false;
            main.startLifetime = 1.2f;
            main.startSpeed = 2.5f;
            main.startSize = 0.25f;
            main.startColor = new Color(1.0f, 0.90f, 0.35f, 1.0f);
            main.maxParticles = 80;

            var emission = eggSpawnParticles.emission;
            emission.rateOverTime = 0;
            emission.SetBursts(new ParticleSystem.Burst[] { new ParticleSystem.Burst(0f, 40) });

            var shape = eggSpawnParticles.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.6f;

            var colorOverLife = eggSpawnParticles.colorOverLifetime;
            colorOverLife.enabled = true;
            Gradient grad = new Gradient();
            grad.SetKeys(
                new GradientColorKey[] { new GradientColorKey(new Color(1f, 0.95f, 0.4f), 0f), new GradientColorKey(new Color(0.3f, 0.9f, 1f), 1f) },
                new GradientAlphaKey[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) }
            );
            colorOverLife.color = grad;

            var renderer = eggSpawnParticles.GetComponent<ParticleSystemRenderer>();
            if (renderer != null)
            {
                renderer.renderMode = ParticleSystemRenderMode.Billboard;
                renderer.sharedMaterial = UrpMaterialUtil.CreateTransparentParticle(Color.white);
            }
        }

        /// <summary>Cambia cuántos huevos hay. Si se añade uno con <paramref name="animate"/>, aparece con rebote y destellos.</summary>
        public void SetEggs(int count, bool animate = false)
        {
            count = Mathf.Clamp(count, 0, MaxEggs);
            bool added = count > unlockedEggs;
            unlockedEggs = count;
            UpdateEggVisuals(animate && added);

            if (animate && added && eggSpawnParticles != null && Application.isPlaying)
            {
                eggSpawnParticles.transform.position = eggObjects[count - 1].transform.position;
                eggSpawnParticles.Play();
            }
        }

        /// <summary>
        /// Actualiza la visibilidad de los huevos según el número desbloqueado.
        /// </summary>
        private void UpdateEggVisuals(bool animateLast)
        {
            CacheEggReferences();
            CacheBaseScales();

            int count = eggObjects.Count;
            for (int i = 0; i < count; i++)
            {
                if (eggObjects[i] == null) continue;

                bool shouldBeActive = i < unlockedEggs;

                if (shouldBeActive)
                {
                    eggObjects[i].SetActive(true);

                    if (animateLast && i == unlockedEggs - 1 && Application.isPlaying)
                    {
                        StartCoroutine(AnimateEggPopIn(eggObjects[i], baseScales[i]));
                    }
                    else
                    {
                        eggObjects[i].transform.localScale = (baseScales != null && i < baseScales.Length) ? baseScales[i] : Vector3.one;
                    }
                }
                else
                {
                    eggObjects[i].SetActive(false);
                }
            }
        }

        /// <summary>
        /// Animación de aparición con rebote suave (overshoot) para el nuevo huevo.
        /// </summary>
        private IEnumerator AnimateEggPopIn(GameObject egg, Vector3 targetScale)
        {
            if (egg == null) yield break;

            egg.transform.localScale = Vector3.zero;
            float duration = 0.65f;
            float elapsed = 0f;

            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / duration);

                // Curva elástica / rebote: overshoot de 1.25x antes de reposar
                float scaleFactor;
                if (t < 0.65f)
                {
                    scaleFactor = Mathf.Lerp(0f, 1.25f, Mathf.Sin(t / 0.65f * Mathf.PI * 0.5f));
                }
                else
                {
                    float subT = (t - 0.65f) / 0.35f;
                    scaleFactor = Mathf.Lerp(1.25f, 1.0f, Mathf.Sin(subT * Mathf.PI * 0.5f));
                }

                if (egg != null)
                {
                    egg.transform.localScale = targetScale * scaleFactor;
                }
                yield return null;
            }

            if (egg != null)
            {
                egg.transform.localScale = targetScale;
            }
        }
    }
}
