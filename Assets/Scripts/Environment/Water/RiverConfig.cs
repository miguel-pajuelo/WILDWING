using UnityEngine;

namespace Wildwing.Environment
{
    /// <summary>
    /// Configuración de los ríos generados al darle a Play por RiverSystem.
    /// Vive en Resources/WildwingFX/RiverConfig (si no existe se usan estos valores por defecto).
    /// </summary>
    [CreateAssetMenu(fileName = "RiverConfig", menuName = "Wildwing/River Config")]
    public class RiverConfig : ScriptableObject
    {
        [Header("General")]
        [Tooltip("Generar los ríos al darle a Play.")]
        public bool enabledAtRuntime = true;
        [Tooltip("Escenas en las que se generan (vacío = todas las que tengan terreno).")]
        public string[] sceneNames = { "Wildwing" };
        [Tooltip("Número de ríos (bajan por el fondo de los valles hasta los lagos).")]
        [Range(1, 6)] public int riverCount = 2;
        [Tooltip("Nivel de los lagos si no hay WaterBody en la escena.")]
        public float fallbackWaterLevel = 125f;

        [Header("Búsqueda del trazado (hidrología)")]
        [Tooltip("Celdas por lado de la rejilla de análisis del relieve (512 ≈ 4 m por celda en un terreno de 2 km).")]
        public int gridResolution = 512;
        [Tooltip("Superficie mínima (m²) de un lago para que un río desemboque en él.")]
        public float minLakeArea = 6000f;
        [Tooltip("Cuenca (m²) que tiene que recoger un cauce para que haya río: más bajo = ríos más largos que suben más por el valle.")]
        public float minCatchment = 10000f;
        [Tooltip("Altitud relativa máxima del nacimiento (0 = lago, 1 = cumbre más alta): el río nace al pie de la montaña.")]
        [Range(0f, 1f)] public float maxSourceAltitude = 0.45f;
        [Tooltip("Pendiente máxima (grados) del propio cauce: más empinado ya es montaña y el río nace ahí.")]
        public float maxChannelSlope = 45f;
        [Tooltip("Profundidad máxima (m) que se admite excavar para cruzar una hondonada cerrada.")]
        public float maxCarveDepth = 6f;
        [Tooltip("Longitud (m) admitida para cada río.")]
        public Vector2 riverLength = new Vector2(300f, 1800f);
        [Tooltip("Distancia mínima (m) entre dos ríos.")]
        public float minSeparation = 250f;

        [Header("Forma del río")]
        [Tooltip("Anchura (m) donde el cauce empieza a tener caudal.")]
        public float sourceWidth = 4f;
        [Tooltip("Anchura (m) con una cuenca grande (ver fullWidthCatchment).")]
        public float mouthWidth = 14f;
        [Tooltip("Cuenca (m²) con la que el río alcanza la anchura máxima.")]
        public float fullWidthCatchment = 300000f;
        [Tooltip("Metros desde el nacimiento en los que el río pasa de hilo de agua a su anchura (no aparece de golpe).")]
        public float sourceTaperLength = 60f;
        [Tooltip("Radio (m) del suavizado del trazado: más alto = curvas más amplias.")]
        public float smoothingRadius = 14f;
        [Tooltip("Separación (m) entre secciones de la malla del agua.")]
        public float sampleSpacing = 3f;

        [Header("Cauce y orillas (en una copia del terreno)")]
        [Tooltip("Modela el cauce y las orillas en el terreno (en una copia en memoria: el asset del terreno no se modifica).")]
        public bool carveTerrain = true;
        [Tooltip("Metros que queda la superficie del agua por debajo del terreno de las orillas.")]
        public float surfaceBelowGround = 0.6f;
        [Tooltip("Profundidad (m) del agua en el centro del cauce.")]
        public float bedDepth = 1.5f;
        [Tooltip("Anchura (m) de las orillas que suben suavemente desde el agua (forman el fondo del valle).")]
        public float bankWidth = 14f;
        [Tooltip("Pendiente de la orilla junto al agua (m de subida por m).")]
        public float bankSlope = 0.3f;

        [Header("Vegetación")]
        [Tooltip("Metros sin árboles a cada lado del agua.")]
        public float vegetationClearance = 2.5f;
        [Tooltip("Distancia (m) hasta la que se mide la cercanía al río (para el bosque de ribera).")]
        public float influenceRadius = 40f;

        [Header("Aspecto del agua")]
        [Tooltip("Distancia de espuma de orilla del material del río (el del lago usa más; en un río poco profundo lo volvería blanco).")]
        public float foamDistance = 0.45f;
        [Tooltip("Profundidad (m) a la que el agua del río alcanza el color profundo.")]
        public float depthDistance = 2.2f;
    }
}
