using System;
using UnityEngine;

/// <summary>Campo de visión que se abre con la velocidad, para dar sensación de rapidez.</summary>
[Serializable]
public sealed class SpeedFieldOfView
{
    [Tooltip("Campo de visión a velocidad mínima (grados).")]
    [SerializeField] private float baseFov = 65f;
    [Tooltip("Si se desactiva, el campo de visión no cambia.")]
    [SerializeField] private bool widenWithSpeed = true;
    [Tooltip("Campo de visión a velocidad máxima (grados).")]
    [SerializeField] private float maxSpeedFov = 80f;
    [Tooltip("Suavizado (más alto = cambia antes).")]
    [SerializeField] private float smoothing = 3f;

    public float Base => baseFov;

    /// <param name="normalizedSpeed">Velocidad del pájaro, de 0 (mínima) a 1 (máxima).</param>
    public float Next(float current, float normalizedSpeed)
    {
        float target = widenWithSpeed ? Mathf.Lerp(baseFov, maxSpeedFov, normalizedSpeed) : baseFov;
        return Mathf.Lerp(current, target, 1f - Mathf.Exp(-smoothing * Time.deltaTime));
    }
}
