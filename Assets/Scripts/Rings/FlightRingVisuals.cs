using UnityEngine;

namespace Wildwing.Rings
{
    /// <summary>
    /// Aspecto de un aro según su papel en la ruta: color, pulso, disco interior y partículas que entran por él.
    /// Los grises no tienen pulso ni partículas.
    /// </summary>
    [ExecuteAlways]
    [DefaultExecutionOrder(-1)] // antes que FlightRing: el cruce se mide con el tamaño del pulso ya puesto
    [RequireComponent(typeof(FlightRing), typeof(MeshFilter), typeof(MeshRenderer))]
    public class FlightRingVisuals : MonoBehaviour
    {
        private const float PulseAmount = 0.035f;
        private const float PulseFrequency = 4.5f;
        private const float InnerSpin = 35f; // grados/s

        [Header("Tamaño (m)")]
        [Range(2f, 25f)] [SerializeField] private float ringRadius = 10f;
        [Tooltip("Grosor del tubo.")]
        [Range(0.2f, 2f)] [SerializeField] private float tubeRadius = 0.6f;

        [Header("Partes")]
        [Tooltip("Disco translúcido del interior.")]
        [SerializeField] private MeshRenderer innerField;
        [Tooltip("Partículas que avanzan hacia el aro e indican el sentido.")]
        [SerializeField] private ParticleSystem directionParticles;

        [Header("Materiales")]
        [SerializeField] private Material materialStartGreen;
        [SerializeField] private Material materialNextOrange;
        [SerializeField] private Material materialFutureGray;
        [SerializeField] private Material materialFinishGold;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        private FlightRing ring;
        private MeshRenderer torus;
        private MaterialPropertyBlock properties;

        private void OnEnable()
        {
            ring = GetComponent<FlightRing>();
            torus = GetComponent<MeshRenderer>();
            properties = new MaterialPropertyBlock();
            GetComponent<MeshFilter>().sharedMesh = FlightRingMeshBuilder.GetTorus(ringRadius, tubeRadius);
            innerField.GetComponent<MeshFilter>().sharedMesh = FlightRingMeshBuilder.GetDisc(ringRadius - tubeRadius * 0.5f);

            ring.Changed += Refresh;
            Refresh();
        }

        private void OnDisable() => ring.Changed -= Refresh;

        private void Update()
        {
            if (!Application.isPlaying || !ring.IsVisible) return;

            transform.localScale = Vector3.one * (ring.IsLit ? 1f + Mathf.Sin(Time.time * PulseFrequency) * PulseAmount : 1f);
            innerField.transform.Rotate(Vector3.forward, InnerSpin * Time.deltaTime, Space.Self);
        }

        private void Refresh()
        {
            torus.enabled = innerField.enabled = ring.IsVisible;

            (Material material, Color color, Color emission) = StyleOf(ring.Role);
            torus.sharedMaterial = material;
            SetColor(color);
            properties.SetColor(EmissionColorId, emission);
            torus.SetPropertyBlock(properties);

            properties.Clear();
            SetColor(new Color(color.r, color.g, color.b, ring.Role == RingRole.Future ? 0.04f : 0.22f));
            innerField.SetPropertyBlock(properties);

            ParticleSystem.MainModule main = directionParticles.main;
            main.startColor = color;
            if (!ring.IsLit) directionParticles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            else if (!directionParticles.isPlaying) directionParticles.Play();
        }

        /// <summary>Material, color y emisión HDR de cada papel.</summary>
        private (Material, Color, Color) StyleOf(RingRole role) => role switch
        {
            RingRole.Start => (materialStartGreen, new Color(0.12f, 1f, 0.35f, 1f), new Color(0.25f, 2.5f, 0.5f, 1f)),
            RingRole.Next => (materialNextOrange, new Color(1f, 0.52f, 0.05f, 1f), new Color(2.8f, 1.2f, 0.12f, 1f)),
            RingRole.Finish => (materialFinishGold, new Color(1f, 0.84f, 0.15f, 1f), new Color(3f, 2.4f, 0.4f, 1f)),
            // Gris pálido y apagado, con un toque mínimo de emisión para que se distinga a lo lejos con la niebla.
            _ => (materialFutureGray, new Color(0.80f, 0.81f, 0.83f, 0.6f), new Color(0.16f, 0.16f, 0.17f, 1f)),
        };

        private void SetColor(Color color)
        {
            properties.SetColor(BaseColorId, color);
            properties.SetColor(ColorId, color);
        }
    }
}
