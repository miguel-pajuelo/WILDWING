using UnityEngine;

/// <summary>
/// Cómo arranca Unity el programa de visión (vision/run_control.py) al darle a Play.
/// Vive en Resources/WildwingFX/VisionLaunchConfig (si no existe se usan estos valores por defecto).
/// </summary>
[CreateAssetMenu(fileName = "VisionLaunchConfig", menuName = "Wildwing/Vision Launch Config")]
public class VisionLaunchConfig : ScriptableObject
{
    [Tooltip("Arrancar la cámara (run_control.py) automáticamente al darle a Play.")]
    public bool launchOnPlay = true;

    [Tooltip("Python con mediapipe instalado. Vacío = buscar el entorno conda 'voi-lab' y, si no, 'python' del PATH.")]
    public string pythonExecutable = "";

    [Tooltip("Nombre del entorno conda que se busca si pythonExecutable está vacío.")]
    public string condaEnvironment = "voi-lab";

    [Tooltip("Ruta de run_control.py. Relativa a la carpeta del proyecto (la que contiene Assets) o absoluta.")]
    public string scriptPath = "vision/run_control.py";

    [Tooltip("Saltar la clave gestual de 4 cuadrantes (solo para pruebas). Desactivado: al darle a Play sale el " +
             "panel de seguridad y no se puede jugar hasta introducir la clave correcta.")]
    public bool skipSecurity = false;

    [Tooltip("Abrir también la ventana de OpenCV (además del recuadro dentro del juego).")]
    public bool showOpenCvWindow = false;

    [Tooltip("Índice de la cámara (0 = la integrada normalmente).")]
    public int cameraIndex = 0;

    [Tooltip("Argumentos extra para run_control.py (p. ej. --model 1).")]
    public string extraArguments = "";

    [Header("Inicio de la partida")]
    [Tooltip("El juego queda en pausa (pájaro quieto) hasta que la cámara detecta al jugador.")]
    public bool waitForPlayer = true;

    [Tooltip("Segundos seguidos detectando al jugador antes de empezar.")]
    public float requiredDetectionTime = 0.4f;

    [Tooltip("Permitir empezar con el teclado pulsando Enter mientras se espera.")]
    public bool allowKeyboardSkip = true;
}
