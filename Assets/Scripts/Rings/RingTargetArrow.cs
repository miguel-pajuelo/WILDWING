using System.Collections.Generic;
using UnityEngine;
using Wildwing.Rings;

namespace Wildwing.Rings
{
    /// <summary>
    /// Flecha 3D de navegación hacia el siguiente aro de la ruta.
    /// Es idéntica en estética a la guía de vuelo pero un poco más pequeña y de color naranja vibrante.
    /// Solo se activa y se muestra cuando una ruta de vuelo ha sido iniciada y está en curso.
    /// </summary>
    [DefaultExecutionOrder(-45)]
    public class RingTargetArrow : MonoBehaviour
    {
        [Header("Objetivo")]
        [Tooltip("Controlador del pájaro. Si no se asigna, se busca automáticamente.")]
        [SerializeField] private BirdController bird;

        [Header("Colocación respecto al pájaro")]
        [Tooltip("Distancia (m) por delante del pájaro.")]
        [SerializeField] private float distanceAhead = 2.1f;
        [Tooltip("Altura (m) por encima del pájaro.")]
        [SerializeField] private float heightAbove = 0.55f;
        [Tooltip("Desplazamiento lateral (m) a la derecha para no tapar la flecha blanca de rumbo.")]
        [SerializeField] private float rightOffset = 0.35f;

        [Header("Aspecto")]
        [Tooltip("Color naranja vibrante para el siguiente aro.")]
        [SerializeField] private Color arrowColor = new Color(1.0f, 0.55f, 0.05f, 0.95f);
        [Tooltip("Longitud total de la flecha (m). Más pequeña que la guía blanca (0.45m).")]
        [SerializeField] private float arrowLength = 0.32f;
        [Range(0.2f, 0.8f)] [SerializeField] private float headLengthRatio = 0.45f;
        [Range(0.05f, 0.4f)] [SerializeField] private float headRadiusRatio = 0.2f;
        [Range(0.02f, 0.3f)] [SerializeField] private float shaftRadiusRatio = 0.08f;
        [Range(0f, 1f)] [SerializeField] private float shadowBrightness = 0.55f;

        [Header("Suavizado de Rotación")]
        [Tooltip("Velocidad de giro hacia el aro objetivo.")]
        [SerializeField] private float rotationSpeed = 12.0f;

        private Transform visualContainer;
        private Material arrowMaterial;
        private Texture2D shadingTexture;
        private Mesh arrowMesh;

        private Transform currentTarget;
        private bool isRouteActive = false;

        public static RingTargetArrow Instance { get; private set; }

        private void Awake()
        {
            if (Instance == null) Instance = this;

            if (bird == null) bird = FindAnyObjectByType<BirdController>();

            CreateVisualsIfNeeded();
            SetVisible(false);
        }

        public void SetTarget(Transform target, bool routeActive)
        {
            currentTarget = target;
            isRouteActive = routeActive && target != null;
            SetVisible(isRouteActive);
        }

        public void SetRouteActive(bool active)
        {
            isRouteActive = active && currentTarget != null;
            SetVisible(isRouteActive);
        }

        private void SetVisible(bool visible)
        {
            if (visualContainer != null && visualContainer.gameObject.activeSelf != visible)
            {
                visualContainer.gameObject.SetActive(visible);
            }
        }

        private void LateUpdate()
        {
            if (bird == null) bird = FindAnyObjectByType<BirdController>();
            if (bird == null) return;

            if (!isRouteActive || currentTarget == null)
            {
                SetVisible(false);
                return;
            }

            SetVisible(true);

            // Calcular posición anclada al pájaro (adelante, arriba y ligeramente a la derecha)
            Vector3 birdFwd = bird.transform.forward;
            Vector3 birdUp = Vector3.up;
            Vector3 birdRight = bird.transform.right;

            Vector3 targetPos = bird.transform.position + birdFwd * distanceAhead + birdUp * heightAbove + birdRight * rightOffset;
            transform.position = targetPos;

            // Orientación: apuntar exactamente hacia el siguiente aro
            Vector3 toTarget = (currentTarget.position - targetPos).normalized;
            if (toTarget.sqrMagnitude > 0.001f)
            {
                Quaternion desiredRot = Quaternion.LookRotation(toTarget, Vector3.up);
                transform.rotation = Quaternion.Slerp(transform.rotation, desiredRot, Time.deltaTime * rotationSpeed);
            }
        }

        private void CreateVisualsIfNeeded()
        {
            if (visualContainer != null) return;

            GameObject container = new GameObject("VisualArrow");
            container.transform.SetParent(transform, false);
            visualContainer = container.transform;

            shadingTexture = BuildShadingRamp(shadowBrightness);
            arrowMaterial = UrpMaterialUtil.CreateTransparentUnlit(arrowColor, shadingTexture);

            arrowMesh = BuildArrowMesh(headLengthRatio, headRadiusRatio, Mathf.Min(shaftRadiusRatio, headRadiusRatio * 0.9f));

            GameObject part = new GameObject("Arrow3D_Orange");
            part.transform.SetParent(visualContainer, false);
            part.transform.localScale = Vector3.one * arrowLength;

            part.AddComponent<MeshFilter>().sharedMesh = arrowMesh;
            MeshRenderer r = part.AddComponent<MeshRenderer>();
            r.sharedMaterial = arrowMaterial;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
        }

        private static Texture2D BuildShadingRamp(float dark)
        {
            const int width = 64;
            Texture2D tex = new Texture2D(width, 1, TextureFormat.RGBA32, false)
            {
                name = "RingArrowShadingRamp",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            Color32[] px = new Color32[width];
            for (int i = 0; i < width; i++)
            {
                byte g = (byte)Mathf.RoundToInt(Mathf.Lerp(dark, 1f, i / (width - 1f)) * 255f);
                px[i] = new Color32(g, g, g, 255);
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return tex;
        }

        private static Mesh BuildArrowMesh(float headLength, float headRadius, float shaftRadius)
        {
            const int segments = 24;
            const float tail = -0.5f, tip = 0.5f;
            float headBase = tip - headLength;
            Vector3 light = new Vector3(-0.35f, 0.85f, 0.4f).normalized;
            float backShade = Shade(Vector3.back, light) * 0.85f;

            var v = new List<Vector3>();
            var uv = new List<Vector2>();
            var t = new List<int>();

            void AddTri(Vector3 a, Vector3 b, Vector3 c, float sa, float sb, float sc)
            {
                int s = v.Count;
                v.Add(a); v.Add(b); v.Add(c);
                uv.Add(new Vector2(sa, 0.5f)); uv.Add(new Vector2(sb, 0.5f)); uv.Add(new Vector2(sc, 0.5f));
                t.Add(s); t.Add(s + 1); t.Add(s + 2);
            }

            Vector3 CirclePoint(float angle, float radius, float z) => new Vector3(Mathf.Cos(angle) * radius, Mathf.Sin(angle) * radius, z);

            float slope = headRadius / headLength;
            for (int i = 0; i < segments; i++)
            {
                float a0 = i * Mathf.PI * 2f / segments, a1 = (i + 1) * Mathf.PI * 2f / segments, am = (a0 + a1) * 0.5f;

                AddTri(CirclePoint(a0, headRadius, headBase), CirclePoint(a1, headRadius, headBase), new Vector3(0f, 0f, tip),
                       Shade(ConeNormal(a0, slope), light), Shade(ConeNormal(a1, slope), light), Shade(ConeNormal(am, slope), light));

                AddTri(CirclePoint(a0, shaftRadius, headBase), CirclePoint(a1, headRadius, headBase), CirclePoint(a0, headRadius, headBase),
                       backShade, backShade, backShade);
                AddTri(CirclePoint(a0, shaftRadius, headBase), CirclePoint(a1, shaftRadius, headBase), CirclePoint(a1, headRadius, headBase),
                       backShade, backShade, backShade);

                float s0 = Shade(ConeNormal(a0, 0f), light), s1 = Shade(ConeNormal(a1, 0f), light);
                AddTri(CirclePoint(a0, shaftRadius, tail), CirclePoint(a1, shaftRadius, tail), CirclePoint(a1, shaftRadius, headBase), s0, s1, s1);
                AddTri(CirclePoint(a0, shaftRadius, tail), CirclePoint(a1, shaftRadius, headBase), CirclePoint(a0, shaftRadius, headBase), s0, s1, s0);

                AddTri(new Vector3(0f, 0f, tail), CirclePoint(a1, shaftRadius, tail), CirclePoint(a0, shaftRadius, tail),
                       backShade, backShade, backShade);
            }

            Mesh mesh = new Mesh { name = "RingTargetArrow3D" };
            mesh.SetVertices(v);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(t, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Vector3 ConeNormal(float angle, float slope) =>
            new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), slope).normalized;

        private static float Shade(Vector3 normal, Vector3 light)
        {
            float d = Vector3.Dot(normal, light);
            return Mathf.Clamp01(d * 0.5f + 0.5f);
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (arrowMaterial != null) Destroy(arrowMaterial);
            if (arrowMesh != null) Destroy(arrowMesh);
        }
    }
}
