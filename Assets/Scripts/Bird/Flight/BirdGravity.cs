using System;
using UnityEngine;

/// <summary>Gravedad que siente el pájaro. Después de tocar el suelo es menor durante unos segundos, para que pueda despegar.</summary>
[Serializable]
public sealed class BirdGravity
{
    [Tooltip("Multiplica toda la gravedad que siente el pájaro (1 = 9.81 m/s²). 0.5 = la mitad: cae y frena menos al subir.")]
    [SerializeField] private float gravityMultiplier = 0.5f;
    [Tooltip("Duración (s) de gravedad reducida tras tocar el suelo.")]
    [SerializeField] private float groundAssistDuration = 8f;
    [Tooltip("Gravedad reducida durante la asistencia de despegue (m/s²), antes de multiplicarla.")]
    [SerializeField] private float groundAssistGravity = 5f;

    /// <summary>Segundos que quedan de gravedad reducida.</summary>
    public float AssistTimeLeft { get; private set; }
    /// <summary>Gravedad reducida (m/s²), antes de multiplicarla.</summary>
    public float AssistGravity => groundAssistGravity;
    public float Current => (AssistTimeLeft > 0f ? groundAssistGravity : Physics.gravity.magnitude) * gravityMultiplier;

    public void Reset() => AssistTimeLeft = 0f;

    public void Tick(bool touchingGround, float deltaTime)
    {
        if (touchingGround) AssistTimeLeft = groundAssistDuration;
        else if (AssistTimeLeft > 0f) AssistTimeLeft -= deltaTime;
    }
}
