using System;
using System.Collections.Generic;
using UnityEngine;

namespace Wildwing.Environment.Vegetation
{
    public enum VegetationKind
    {
        Broadleaf = 0, // roble, plátano: bosque bajo y praderas
        Conifer = 1,   // pino: bosque alto y montaña
        Shrub = 2,     // arbusto
        Grass = 3      // mata de hierba
    }

    [Serializable]
    public class VegetationPrototype
    {
        public GameObject prefab;
        public VegetationKind kind;
        [Tooltip("Probabilidad relativa frente a otros prototipos del mismo tipo.")]
        [Min(0f)] public float weight = 1f;
    }

    /// <summary>
    /// Configuración del bosque/pradera/montaña generado en tiempo de ejecución por VegetationSystem.
    /// Vive en Resources/WildwingFX/VegetationConfig. Se puede editar en el inspector (también durante Play,
    /// pulsando F4 para regenerar).
    /// </summary>
    [CreateAssetMenu(fileName = "VegetationConfig", menuName = "Wildwing/Vegetation Config")]
    public class VegetationConfig : ScriptableObject
    {
        [Header("General")]
        [Tooltip("Generar la vegetación al darle a Play.")]
        public bool enabledAtRuntime = true;
        [Tooltip("Escenas en las que se genera (vacío = todas las que tengan terreno).")]
        public string[] sceneNames = { "Wildwing" };
        [Tooltip("Semilla: el mismo valor genera siempre el mismo bosque.")]
        public int seed = 1234;

        [Header("Prototipos")]
        public List<VegetationPrototype> prototypes = new List<VegetationPrototype>();

        [Header("Máscara de biomas (color del terreno)")]
        [Tooltip("Textura pintada sobre el terreno (verde = vegetación, rosado = roca, azul/blanco = río).")]
        public Texture2D biomeMask;
        [Tooltip("Resolución a la que se lee la máscara.")]
        public int maskResolution = 512;
        [Tooltip("r - g a partir del cual empieza a considerarse roca.")]
        public float rockColorStart = -0.03f;
        [Tooltip("r - g a partir del cual es roca del todo.")]
        public float rockColorFull = 0.025f;
        [Tooltip("b - r a partir del cual se considera agua/cauce de río.")]
        public float waterColorThreshold = 0.012f;

        [Header("Muestreo y tamaño")]
        [Tooltip("Separación (m) de la rejilla de muestreo. Más bajo = más denso y más lento de generar.")]
        public float sampleSpacing = 6f;
        public Vector2 broadleafHeight = new Vector2(11f, 19f);
        public Vector2 coniferHeight = new Vector2(14f, 25f);
        public Vector2 shrubHeight = new Vector2(1.2f, 2.4f);
        public Vector2 grassHeight = new Vector2(0.5f, 1f);
        [Tooltip("Cuánto se hunde la base en el suelo (m) para que no flote en pendientes.")]
        public float sinkIntoGround = 0.25f;

        [Header("Agua")]
        [Tooltip("Nivel del agua (m).")]
        public float fallbackWaterLevel = 125f;
        [Tooltip("Metros por encima del agua sin vegetación (orilla).")]
        public float shoreMargin = 2.5f;

        [Header("Montaña")]
        [Tooltip("Altitud relativa (0 = agua, 1 = cumbre más alta) a partir de la cual empieza la montaña.")]
        [Range(0f, 1f)] public float treeLine = 0.78f;
        [Tooltip("Altitud relativa a partir de la cual no crece nada (cumbres peladas).")]
        [Range(0f, 1f)] public float bareLine = 0.93f;
        [Tooltip("Pendiente (grados) a partir de la cual es terreno de montaña.")]
        public float mountainSlope = 32f;
        [Tooltip("Pendiente (grados) a partir de la cual no crece nada.")]
        public float bareSlope = 48f;
        [Range(0f, 1f)] public float mountainTreeDensity = 0.05f;
        [Range(0f, 1f)] public float mountainShrubDensity = 0.03f;

        [Header("Bosque")]
        [Range(0f, 1f)] public float forestTreeDensity = 0.42f;
        [Range(0f, 1f)] public float forestShrubDensity = 0.06f;
        [Tooltip("Altitud relativa donde empiezan a aparecer pinos en el bosque.")]
        [Range(0f, 1f)] public float coniferStart = 0.2f;
        [Tooltip("Altitud relativa a partir de la cual el bosque es casi todo pinos.")]
        [Range(0f, 1f)] public float coniferFull = 0.6f;

        [Header("Pradera")]
        [Tooltip("Tamaño (m) de las manchas de pradera.")]
        public float meadowNoiseScale = 380f;
        [Tooltip("Valor del ruido (0..1) a partir del cual hay pradera. Más bajo = más pradera.")]
        [Range(0f, 1f)] public float meadowThreshold = 0.56f;
        [Tooltip("Anchura (en unidades de ruido) del borde difuso entre bosque y pradera.")]
        public float forestEdgeWidth = 0.08f;
        public float meadowMaxSlope = 20f;
        [Range(0f, 1f)] public float meadowMaxAltitude = 0.6f;
        [Range(0f, 1f)] public float meadowTreeDensity = 0.012f;
        [Range(0f, 1f)] public float meadowShrubDensity = 0.035f;
        [Tooltip("Matas de hierba que se intentan colocar por punto de muestreo de pradera.")]
        public int meadowGrassPerSample = 3;
        [Range(0f, 1f)] public float meadowGrassDensity = 0.7f;

        [Header("Bosque de ribera (junto a los ríos)")]
        [Tooltip("Metros desde la orilla del río en los que la vegetación es más densa.")]
        public float riparianWidth = 30f;
        [Tooltip("Densidad de árboles pegados a la orilla (va bajando hasta el final de la franja).")]
        [Range(0f, 1f)] public float riparianTreeDensity = 0.7f;
        [Range(0f, 1f)] public float riparianShrubDensity = 0.35f;

        [Header("Rendimiento")]
        [Tooltip("Tamaño (m) de las celdas para el culling.")]
        public float cellSize = 100f;
        [Tooltip("Hasta esta distancia los árboles se dibujan con su malla real.")]
        public float treeNearDistance = 150f;
        [Tooltip("Distancias (m) a las que la malla del árbol baja a detalle medio (X) y bajo (Y). Más bajo = más FPS volando a ras de los árboles.")]
        public Vector2 treeLodDistances = new Vector2(30f, 70f);
        [Tooltip("Lo mismo para los arbustos, que son mucho más pequeños en pantalla.")]
        public Vector2 shrubLodDistances = new Vector2(12f, 40f);
        [Tooltip("Hasta esta distancia se dibujan las siluetas simplificadas (low-poly) de los árboles.")]
        public float treeFarDistance = 1500f;
        public float shrubDistance = 180f;
        public float grassDistance = 110f;
        [Tooltip("Los árboles cercanos proyectan sombra (limitado además por la distancia de sombras de URP).")]
        public bool treeShadows = true;
        [Tooltip("Multiplicador del color de los árboles lejanos (impostores 2D) para que casen con la malla real.")]
        [Range(0.3f, 1.5f)] public float farColorMultiplier = 1f;
        [Tooltip("Resolución (px) de las imágenes 2D de copa y silueta de los árboles lejanos.")]
        public int impostorResolution = 128;
    }
}
