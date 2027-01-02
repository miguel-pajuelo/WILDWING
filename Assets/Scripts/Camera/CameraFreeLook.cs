using System;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Mirar alrededor con el ratón sin cambiar el rumbo del pájaro. Tras un rato sin moverlo, la vista vuelve sola al frente.
/// </summary>
[Serializable]
public sealed class CameraFreeLook
{
    private const float DegreesPerPixel = 0.1f;         // con sensibilidad 1
    private const float RecenterDegreesPerSecond = 25f; // con velocidad de recentrado 1

    [Tooltip("Permite mirar alrededor con el ratón.")]
    [SerializeField] private bool enabled = true;
    [SerializeField] private float sensitivity = 2f;
    [Tooltip("Mirar solo mientras se mantiene el clic derecho. Si no, el ratón mueve siempre la vista.")]
    [SerializeField] private bool requireRightClick = true;
    [Tooltip("Límite vertical (grados arriba / abajo).")]
    [SerializeField] private Vector2 pitchLimits = new Vector2(-75f, 75f);
    [Tooltip("Límite horizontal (grados izquierda / derecha).")]
    [SerializeField] private Vector2 yawLimits = new Vector2(-140f, 140f);

    [Header("Vuelta al frente")]
    [SerializeField] private bool autoRecenter = true;
    [Tooltip("Segundos sin mover la vista antes de volver al frente.")]
    [SerializeField] private float recenterDelay = 1.2f;
    [SerializeField] private float recenterSpeed = 3f;

    private float yaw;
    private float pitch;
    private float idleTime = float.PositiveInfinity;

    public Quaternion Rotation => Quaternion.Euler(pitch, yaw, 0f);

    public void Update()
    {
        if (!enabled) return;

        if (TryReadMouse(out Vector2 delta))
        {
            yaw = Mathf.Clamp(yaw + delta.x * sensitivity * DegreesPerPixel, yawLimits.x, yawLimits.y);
            pitch = Mathf.Clamp(pitch - delta.y * sensitivity * DegreesPerPixel, pitchLimits.x, pitchLimits.y);
            idleTime = 0f;
            return;
        }

        idleTime += Time.deltaTime;
        if (autoRecenter && idleTime > recenterDelay) TurnToFront();
    }

    public void Reset()
    {
        yaw = pitch = 0f;
        idleTime = float.PositiveInfinity;
    }

    private bool TryReadMouse(out Vector2 delta)
    {
        delta = Vector2.zero;
        Mouse mouse = Mouse.current;
        if (mouse == null || (requireRightClick && !mouse.rightButton.isPressed)) return false;

        delta = mouse.delta.ReadValue();
        return delta.sqrMagnitude > 0.01f;
    }

    private void TurnToFront()
    {
        float step = recenterSpeed * RecenterDegreesPerSecond * Time.deltaTime;
        yaw = Mathf.MoveTowards(yaw, 0f, step);
        pitch = Mathf.MoveTowards(pitch, 0f, step);
    }
}
