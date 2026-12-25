using UnityEngine;
using Wildwing.Core;

namespace Wildwing.Heist
{
    /// <summary>
    /// Huevo que se le ha caído al jugador: baja y se queda flotando donde lo pueda recoger en vuelo,
    /// hasta que un halcón lo coge y se lo lleva colgando.
    /// </summary>
    public class DroppedEgg : MonoBehaviour
    {
        [SerializeField] private float fallSpeed = 25f;
        [Tooltip("Altura a la que se queda, por encima de las copas de los árboles (m).")]
        [SerializeField] private float hoverHeight = 24f;
        [Tooltip("Tamaño mientras lo lleva un halcón, respecto al que tiene flotando.")]
        [SerializeField] private float carriedScale = 0.45f;
        [Tooltip("Cuánto cuelga por debajo del halcón (m).")]
        [SerializeField] private float hangDistance = 1.9f;

        private float restHeight;
        private Transform carrier;
        private float grip; // 0..1: cuánto falta para tenerlo en las garras

        public bool IsCarried => carrier != null;

        public void Drop(Vector3 position, TerrainProbe terrain)
        {
            carrier = null;
            transform.position = position;
            transform.localScale = Vector3.one;
            restHeight = Mathf.Min(position.y, terrain.HeightAt(position) + hoverHeight);
            gameObject.SetActive(true);
        }

        public void AttachTo(Transform newCarrier)
        {
            carrier = newCarrier;
            grip = 0f;
            transform.localScale = Vector3.one * carriedScale;
        }

        public void Hide() => gameObject.SetActive(false);

        private void LateUpdate()
        {
            if (IsCarried)
            {
                // Sube hasta las garras en un momento, sin saltos.
                grip = Mathf.MoveTowards(grip, 1f, Time.deltaTime / 0.35f);
                Vector3 claws = carrier.position + Vector3.down * hangDistance;
                transform.SetPositionAndRotation(Vector3.Lerp(transform.position, claws, grip), Quaternion.identity);
                return;
            }

            Vector3 position = transform.position;
            position.y = Mathf.MoveTowards(position.y, restHeight, fallSpeed * Time.deltaTime);
            transform.SetPositionAndRotation(position, Quaternion.Euler(0f, Time.time * 90f, 15f));
        }
    }
}
