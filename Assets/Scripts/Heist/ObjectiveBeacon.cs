using UnityEngine;

namespace Wildwing.Heist
{
    /// <summary>Columna de luz que marca un sitio desde lejos: el nido objetivo o un huevo caído.</summary>
    [RequireComponent(typeof(LineRenderer))]
    public class ObjectiveBeacon : MonoBehaviour
    {
        [SerializeField] private float height = 260f;
        [SerializeField] private float width = 7f;

        [Tooltip("Se desvanece al acercarse, para no tapar la vista (m).")]
        [SerializeField] private float fadeDistance = 220f;

        private LineRenderer line;
        private Color color;

        private void Awake()
        {
            line = GetComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.positionCount = 2;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.sharedMaterial = UrpMaterialUtil.CreateTransparentParticle(Color.white);
            Hide();
        }

        public void Show(Vector3 position, Color newColor)
        {
            color = newColor;
            line.enabled = true;
            line.SetPosition(0, position);
            line.SetPosition(1, position + Vector3.up * height);
        }

        public void Hide() => line.enabled = false;

        private void Update()
        {
            if (!line.enabled || Camera.main == null) return;

            float distance = Vector3.Distance(Camera.main.transform.position, line.GetPosition(0));
            float alpha = 0.5f * Mathf.InverseLerp(fadeDistance * 0.3f, fadeDistance, distance);
            line.startColor = new Color(color.r, color.g, color.b, alpha);
            line.endColor = new Color(color.r, color.g, color.b, 0f);
            line.widthMultiplier = width * (1f + 0.15f * Mathf.Sin(Time.time * 3f));
        }
    }
}
