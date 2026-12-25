using UnityEngine;
using Wildwing.Core;

namespace Wildwing.Heist
{
    /// <summary>Huevo que se le ha caído al jugador: baja y se queda flotando donde lo pueda recoger en vuelo.</summary>
    public class DroppedEgg : MonoBehaviour
    {
        [SerializeField] private float fallSpeed = 25f;
        [Tooltip("Altura a la que se queda, por encima de las copas de los árboles (m).")]
        [SerializeField] private float hoverHeight = 24f;

        private float restHeight;

        public void Drop(Vector3 position, TerrainProbe terrain)
        {
            transform.position = position;
            restHeight = Mathf.Min(position.y, terrain.HeightAt(position) + hoverHeight);
            gameObject.SetActive(true);
        }

        public void Hide() => gameObject.SetActive(false);

        private void Update()
        {
            Vector3 position = transform.position;
            position.y = Mathf.MoveTowards(position.y, restHeight, fallSpeed * Time.deltaTime);
            transform.SetPositionAndRotation(position, Quaternion.Euler(0f, Time.time * 90f, 15f));
        }
    }
}
