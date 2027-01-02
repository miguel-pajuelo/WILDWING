using System;
using UnityEngine;

/// <summary>
/// Altura de la cámara y cuánto mira por encima del pájaro. Baja un poco al subir (para ver las montañas de
/// delante) y sube en los picados y al frenar.
/// </summary>
[Serializable]
public sealed class CameraElevation
{
    private const float BrakingOffset = 0.35f;

    [Tooltip("Altura por encima del pájaro (metros).")]
    [SerializeField] private float height = 2f;

    [Header("Al subir")]
    [Tooltip("Cambio de altura al subir a tope (metros).")]
    [SerializeField] private float climbOffset = -0.35f;
    [Tooltip("Cuánto más arriba mira al subir a tope (metros).")]
    [SerializeField] private float climbLookUp = 0.3f;
    [Tooltip("Ángulo de morro hacia arriba (grados) para el efecto máximo.")]
    [SerializeField] private float fullClimbAngle = 50f;

    [Header("En picado")]
    [Tooltip("Cambio de altura en picado a tope (metros).")]
    [SerializeField] private float diveOffset = 0.5f;
    [Tooltip("Ángulo de morro hacia abajo (grados) para el efecto máximo.")]
    [SerializeField] private float fullDiveAngle = 40f;

    [Space]
    [Tooltip("Tiempo (s) que tarda en cambiar de altura.")]
    [SerializeField] private float smoothTime = 0.3f;

    private float heightVelocity;
    private float lookUpVelocity;

    public float Height { get; private set; }
    public float LookUp { get; private set; }

    public void Follow(BirdController bird)
    {
        float bodyPitch = bird.BodyPitch + bird.BrakePitch;
        float climb = Mathf.Clamp01(-bodyPitch / Mathf.Max(1f, fullClimbAngle));
        float dive = Mathf.Clamp01(bodyPitch / Mathf.Max(1f, fullDiveAngle));

        float targetHeight = Mathf.Lerp(height, height + climbOffset, climb);
        targetHeight = Mathf.Lerp(targetHeight, height + diveOffset, dive);
        if (bird.IsBraking) targetHeight = Mathf.Lerp(targetHeight, height + BrakingOffset, bird.CurrentInput.Brake);

        Height = Mathf.SmoothDamp(Height, targetHeight, ref heightVelocity, smoothTime);
        LookUp = Mathf.SmoothDamp(LookUp, climbLookUp * climb, ref lookUpVelocity, smoothTime);
    }

    public void Reset()
    {
        Height = height;
        LookUp = 0f;
        heightVelocity = lookUpVelocity = 0f;
    }
}
