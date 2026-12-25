using System.Collections.Generic;
using UnityEngine;

namespace Wildwing.Environment.Vegetation
{
    /// <summary>Claro circular: VegetationSystem no coloca plantas dentro (por ejemplo, alrededor de un nido).</summary>
    public class VegetationClearing : MonoBehaviour
    {
        private static readonly List<VegetationClearing> Active = new List<VegetationClearing>();

        [Tooltip("Radio del claro (m).")]
        [SerializeField, Min(1f)] private float radius = 30f;

        private void OnEnable() => Active.Add(this);
        private void OnDisable() => Active.Remove(this);

        public static bool Contains(float worldX, float worldZ)
        {
            foreach (VegetationClearing clearing in Active)
            {
                Vector3 center = clearing.transform.position;
                float dx = worldX - center.x, dz = worldZ - center.z;
                if (dx * dx + dz * dz < clearing.radius * clearing.radius) return true;
            }
            return false;
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.4f, 1f, 0.4f, 0.6f);
            Gizmos.DrawWireSphere(transform.position, radius);
        }
    }
}
