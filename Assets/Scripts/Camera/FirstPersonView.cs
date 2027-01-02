using System;
using UnityEngine;

/// <summary>Vista de cabina: la cámara va en la cabeza del pájaro y gira con él.</summary>
[Serializable]
public sealed class FirstPersonView
{
    [Tooltip("Posición de la cámara respecto al pájaro (metros).")]
    [SerializeField] private Vector3 headOffset = new Vector3(0f, 0.22f, 0.38f);

    public Pose PoseOn(Transform bird) => new Pose(bird.TransformPoint(headOffset), bird.rotation);
}
