using System.Collections.Generic;
using UnityEngine;
using Random = System.Random;

namespace Wildwing.Heist
{
    /// <summary>
    /// Sitios del mapa donde pueden estar los nidos. En cada partida elige una montaña para el halcón y un cerro
    /// más bajo y alejado para el jugador, así que cada partida se juega en otra zona. Para añadir un sitio basta
    /// con crear un objeto vacío sobre el terreno y meterlo en la lista.
    /// </summary>
    public class NestSites : MonoBehaviour
    {
        [Tooltip("Cimas donde puede anidar el halcón.")] [SerializeField] private Transform[] falconSites;
        [Tooltip("Cerros donde puede estar el nido del jugador.")] [SerializeField] private Transform[] homeSites;
        [Tooltip("Distancia mínima y máxima entre los dos nidos (m).")] [SerializeField] private Vector2 distance = new Vector2(900f, 1450f);
        [Tooltip("Cuánto más alto tiene que estar el nido del halcón (m). Le da la ventaja del picado.")] [SerializeField] private float minHeightAdvantage = 140f;

        private Transform lastFalconSite;

        public IReadOnlyList<Transform> FalconSites => falconSites;

        /// <summary>Elige al azar la pareja de sitios de una partida. No repite la montaña de la anterior.</summary>
        public (Vector3 falcon, Vector3 home) Pick(Random random)
        {
            var mountains = new List<Transform>();
            foreach (Transform site in falconSites)
                if (site != lastFalconSite && HomesFor(site).Count > 0) mountains.Add(site);

            lastFalconSite = mountains[random.Next(mountains.Count)];
            List<Transform> homes = HomesFor(lastFalconSite);
            return (lastFalconSite.position, homes[random.Next(homes.Count)].position);
        }

        /// <summary>Sitios del jugador que hacen buena pareja con esa montaña: ni cerca, ni lejos, y más bajos.</summary>
        public List<Transform> HomesFor(Transform falconSite)
        {
            var homes = new List<Transform>();
            foreach (Transform home in homeSites)
            {
                Vector3 gap = falconSite.position - home.position;
                float height = gap.y;
                gap.y = 0f;
                if (gap.magnitude >= distance.x && gap.magnitude <= distance.y && height >= minHeightAdvantage) homes.Add(home);
            }
            return homes;
        }

        private void OnDrawGizmos()
        {
            if (falconSites == null || homeSites == null) return;
            foreach (Transform site in falconSites)
            {
                if (site == null) continue;
                Gizmos.color = new Color(1f, 0.4f, 0.2f);
                Gizmos.DrawWireSphere(site.position, 15f);
                Gizmos.color = new Color(1f, 1f, 1f, 0.25f);
                foreach (Transform home in HomesFor(site)) Gizmos.DrawLine(site.position, home.position);
            }

            Gizmos.color = new Color(0.4f, 1f, 0.5f);
            foreach (Transform home in homeSites) Gizmos.DrawWireSphere(home.position, 15f);
        }
    }
}
