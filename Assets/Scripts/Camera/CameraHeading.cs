using System;
using UnityEngine;

/// <summary>Rumbo desde el que mira la cámara: el del cuerpo del pájaro o, en modo guía, el de su trayectoria.</summary>
[Serializable]
public sealed class CameraHeading
{
    [Tooltip("Velocidad de suavizado al virar (más alto = más reactivo).")]
    [SerializeField] private float smoothing = 6f;
    [Tooltip("Modo guía: colocarse detrás de la trayectoria de vuelo en vez de detrás del cuerpo.")]
    [SerializeField] private bool followGuide = false;
    [Tooltip("Cuánto pesa la trayectoria en modo guía (0 = cuerpo, 1 = trayectoria).")]
    [Range(0f, 1f)] [SerializeField] private float guideWeight = 0.85f;
    [Tooltip("Flecha de dirección de vuelo, que da la trayectoria en modo guía.")]
    [SerializeField] private FlightPathMarker guide;

    private float yaw;

    public Quaternion Rotation => Quaternion.Euler(0f, yaw, 0f);

    public void Follow(Transform bird) =>
        yaw = Mathf.LerpAngle(yaw, TargetYaw(bird), 1f - Mathf.Exp(-smoothing * Time.deltaTime));

    public void SnapTo(Transform bird) => yaw = TargetYaw(bird);

    private float TargetYaw(Transform bird)
    {
        float bodyYaw = bird.eulerAngles.y;
        if (!followGuide || guide == null) return bodyYaw;

        Vector3 flatDirection = Vector3.ProjectOnPlane(guide.FlightDirection, Vector3.up);
        if (flatDirection.sqrMagnitude <= 0.0025f) return bodyYaw; // casi en vertical no hay rumbo fiable
        return Mathf.LerpAngle(bodyYaw, Quaternion.LookRotation(flatDirection).eulerAngles.y, guideWeight);
    }
}
