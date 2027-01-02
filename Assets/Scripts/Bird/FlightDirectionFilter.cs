using System;
using UnityEngine;

/// <summary>
/// Dirección de vuelo sin tirones. El rumbo no se suaviza, para que no lleve retraso; el ángulo de subida/bajada pasa por
/// un filtro adaptativo One Euro: absorbe los tirones pequeños de los aletazos y casi no retrasa las maniobras rápidas.
/// </summary>
[Serializable]
public sealed class FlightDirectionFilter
{
    [Tooltip("Frecuencia de corte mínima (Hz) del ángulo de subida/bajada cuando cambia poco. Más bajo = más suave en vuelo estable.")]
    [SerializeField] private float pitchMinCutoff = 1.5f;
    [Tooltip("Cuánto se reduce el suavizado cuando el ángulo cambia rápido. Más alto = menos retraso en maniobras bruscas.")]
    [SerializeField] private float pitchBeta = 0.04f;
    [Tooltip("Frecuencia de corte (Hz) de la estimación de velocidad de cambio del filtro.")]
    [SerializeField] private float pitchDerivativeCutoff = 1f;

    private bool initialized;
    private float yaw;
    private float pitch;
    private float pitchRate;

    /// <summary>Última dirección calculada (normalizada).</summary>
    public Vector3 Direction { get; private set; }

    /// <param name="forward">Hacia dónde mira el cuerpo: de aquí sale el rumbo.</param>
    /// <param name="trajectory">Hacia dónde se mueve de verdad (normalizado): de aquí sale la subida o bajada.</param>
    public void Update(Vector3 forward, Vector3 trajectory, float deltaTime)
    {
        yaw = YawOf(forward, trajectory);
        float rawPitch = Mathf.Atan2(trajectory.y, new Vector2(trajectory.x, trajectory.z).magnitude) * Mathf.Rad2Deg;

        if (!initialized || deltaTime <= 0f)
        {
            pitch = rawPitch;
            pitchRate = 0f;
            initialized = true;
        }
        else
        {
            float rawRate = (rawPitch - pitch) / deltaTime;
            pitchRate = Mathf.Lerp(pitchRate, rawRate, LowPassAlpha(pitchDerivativeCutoff, deltaTime));
            float cutoff = pitchMinCutoff + pitchBeta * Mathf.Abs(pitchRate);
            pitch = Mathf.Lerp(pitch, rawPitch, LowPassAlpha(cutoff, deltaTime));
        }

        Direction = Quaternion.Euler(-pitch, yaw, 0f) * Vector3.forward;
    }

    /// <summary>Rumbo en grados. Si el cuerpo apunta en vertical, el de la trayectoria; y si tampoco lo tiene, el anterior.</summary>
    private float YawOf(Vector3 forward, Vector3 trajectory)
    {
        Vector3 flat = new Vector3(forward.x, 0f, forward.z);
        if (flat.sqrMagnitude < 1e-4f) flat = new Vector3(trajectory.x, 0f, trajectory.z);
        return flat.sqrMagnitude < 1e-4f ? yaw : Mathf.Atan2(flat.x, flat.z) * Mathf.Rad2Deg;
    }

    /// <summary>Factor de mezcla de un filtro paso bajo de primer orden para una frecuencia de corte dada.</summary>
    private static float LowPassAlpha(float cutoffHz, float deltaTime)
    {
        float tau = 1f / (2f * Mathf.PI * Mathf.Max(0.001f, cutoffHz));
        return 1f / (1f + tau / deltaTime);
    }
}
