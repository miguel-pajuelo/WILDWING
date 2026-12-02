using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using UnityEngine;
using Debug = UnityEngine.Debug;

/// <summary>
/// Arranca vision/run_control.py al darle a Play y lo cierra al parar, para no tener que lanzarlo a mano.
/// La configuración está en Resources/WildwingFX/VisionLaunchConfig. La salida de Python aparece en la Console
/// con el prefijo [Visión]. Python recibe el PID de Unity y se cierra solo si Unity desaparece (libera la cámara).
/// UdpBirdInputSource lo crea automáticamente.
/// </summary>
public class VisionProcessLauncher : MonoBehaviour
{
    public enum LaunchState { Disabled, Starting, Running, Failed, Stopped }

    public static VisionProcessLauncher Instance { get; private set; }

    public LaunchState State { get; private set; } = LaunchState.Disabled;

    /// <summary>Última línea de error de Python (para mostrarla en el HUD).</summary>
    public string LastError { get; private set; }

    private Process process;
    private readonly ConcurrentQueue<(bool isError, string line)> output = new ConcurrentQueue<(bool, string)>();

    public static void EnsureExists()
    {
        if (Instance != null) return;
        VisionLaunchConfig config = Resources.Load<VisionLaunchConfig>("WildwingFX/VisionLaunchConfig");
        if (config == null) config = ScriptableObject.CreateInstance<VisionLaunchConfig>();
        if (!config.launchOnPlay) return;

        GameObject go = new GameObject("[VISION]");
        VisionProcessLauncher launcher = go.AddComponent<VisionProcessLauncher>();
        launcher.Launch(config);

        // Con la clave activada el juego se bloquea SIEMPRE, también si Python no ha podido arrancar:
        // sin superar la seguridad no se puede jugar.
        bool requireSecurity = !config.skipSecurity;
        bool waitForPlayer = config.waitForPlayer && launcher.State != LaunchState.Failed;
        if (requireSecurity || waitForPlayer)
        {
            VisionStartGate gate = go.AddComponent<VisionStartGate>();
            gate.Configure(requireSecurity, waitForPlayer, config.requiredDetectionTime, config.allowKeyboardSkip);
        }
    }

    private void Awake()
    {
        Instance = this;
    }

    private void Launch(VisionLaunchConfig config)
    {
        string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        string script = Path.IsPathRooted(config.scriptPath)
            ? config.scriptPath
            : Path.GetFullPath(Path.Combine(projectRoot, config.scriptPath));
        if (!File.Exists(script))
        {
            Fail($"No se encuentra {script} (VisionLaunchConfig.scriptPath).");
            return;
        }

        string python = ResolvePython(config);
        // --stdin-commands: las teclas del panel de seguridad (R, B) se mandan por la entrada estándar
        string args = $"\"{script}\" --parent-pid {Process.GetCurrentProcess().Id} --camera {config.cameraIndex} --stdin-commands";
        if (config.skipSecurity) args += " --skip-security";
        if (!config.showOpenCvWindow) args += " --no-window";
        if (!string.IsNullOrWhiteSpace(config.extraArguments)) args += " " + config.extraArguments.Trim();

        var startInfo = new ProcessStartInfo(python, args)
        {
            WorkingDirectory = Path.GetDirectoryName(script),
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = System.Text.Encoding.UTF8,
            StandardErrorEncoding = System.Text.Encoding.UTF8,
        };
        startInfo.EnvironmentVariables["PYTHONUNBUFFERED"] = "1";
        startInfo.EnvironmentVariables["PYTHONIOENCODING"] = "utf-8";

        try
        {
            process = new Process { StartInfo = startInfo, EnableRaisingEvents = true };
            process.OutputDataReceived += (_, e) => { if (e.Data != null) output.Enqueue((false, e.Data)); };
            process.ErrorDataReceived += (_, e) => { if (e.Data != null) output.Enqueue((true, e.Data)); };
            process.Start();
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
        }
        catch (Exception e)
        {
            Fail($"No se pudo arrancar Python ({python}): {e.Message}. Revisa VisionLaunchConfig.pythonExecutable.");
            process = null;
            return;
        }

        State = LaunchState.Starting;
        Debug.Log($"[Visión] Arrancando cámara: {python} {args}");
    }

    private static string ResolvePython(VisionLaunchConfig config)
    {
        if (!string.IsNullOrWhiteSpace(config.pythonExecutable)) return config.pythonExecutable;

        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string env = string.IsNullOrWhiteSpace(config.condaEnvironment) ? "voi-lab" : config.condaEnvironment;
        foreach (string conda in new[] { ".conda", "anaconda3", "miniconda3", "Anaconda3", "Miniconda3", ".miniconda" })
        {
            string candidate = Path.Combine(home, conda, "envs", env, "python.exe");
            if (File.Exists(candidate)) return candidate;
        }
        string programData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        foreach (string conda in new[] { "anaconda3", "miniconda3", "Anaconda3", "Miniconda3" })
        {
            string candidate = Path.Combine(programData, conda, "envs", env, "python.exe");
            if (File.Exists(candidate)) return candidate;
        }
        return "python";
    }

    private void Update()
    {
        while (output.TryDequeue(out var item))
            HandleLine(item.isError, item.line);

        if (process != null && State != LaunchState.Stopped && process.HasExited)
        {
            if (State != LaunchState.Failed)
            {
                if (process.ExitCode == 0 && string.IsNullOrEmpty(LastError)) State = LaunchState.Stopped;
                else Fail(string.IsNullOrEmpty(LastError) ? $"run_control.py terminó con código {process.ExitCode}." : LastError);
            }
            process.Dispose();
            process = null;
        }
    }

    /// <summary>
    /// Manda una tecla a run_control.py (una línea por la entrada estándar), p. ej. "R" o "B".
    /// Devuelve false si el programa de visión no está en marcha.
    /// </summary>
    public bool SendCommand(string command)
    {
        if (process == null || process.HasExited) return false;
        try
        {
            process.StandardInput.WriteLine(command);
            process.StandardInput.Flush();
            return true;
        }
        catch (Exception e)
        {
            Debug.LogWarning($"[Visión] No se pudo mandar '{command}' al programa de visión: {e.Message}");
            return false;
        }
    }

    private void HandleLine(bool isError, string line)
    {
        if (string.IsNullOrWhiteSpace(line)) return;

        // Ruido de MediaPipe/TensorFlow por stderr que no son errores.
        if (isError && (line.StartsWith("W0000") || line.StartsWith("I0000") || line.StartsWith("INFO:")
                        || line.StartsWith("WARNING: All log messages")))
            return;

        if (line.Contains("[ERROR") || line.StartsWith("Traceback") || (isError && line.Contains("Error")))
        {
            LastError = line.Trim();
            Debug.LogWarning("[Visión] " + line);
            if (line.Contains("[ERROR")) State = LaunchState.Failed;
            return;
        }

        if (line.Contains("Control activo") || line.Contains("Introduce la clave")) State = LaunchState.Running;
        Debug.Log("[Visión] " + line);
    }

    private void Fail(string message)
    {
        State = LaunchState.Failed;
        LastError = message;
        Debug.LogError("[Visión] " + message);
    }

    private void OnDestroy() => StopProcess();

    private void OnApplicationQuit() => StopProcess();

    private void StopProcess()
    {
        if (Instance == this) Instance = null;
        if (process == null) return;
        try
        {
            if (!process.HasExited)
            {
                process.Kill();
                process.WaitForExit(1000);
                Debug.Log("[Visión] Cámara cerrada.");
            }
        }
        catch (Exception)
        {
            // Ya había terminado.
        }
        process.Dispose();
        process = null;
        State = LaunchState.Stopped;
    }
}
