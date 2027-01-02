using System;
using UnityEngine;

/// <summary>
/// Vista desde detrás del pájaro, siempre encuadrándolo. Calcula la posición a partir del rumbo, la altura y la
/// distancia, y la corrige si algo se interpone.
/// </summary>
[Serializable]
public sealed class ThirdPersonView
{
    [Tooltip("Punto al que mira, relativo al pájaro (en metros). Con Y ≈ 0.35 el pájaro queda centrado.")]
    [SerializeField] private Vector3 lookOffset = new Vector3(0f, 0.35f, 0f);

    [SerializeField] private CameraZoom zoom = new CameraZoom();
    [SerializeField] private CameraHeading heading = new CameraHeading();
    [SerializeField] private CameraElevation elevation = new CameraElevation();
    [SerializeField] private CameraCollision collision = new CameraCollision();

    public void UpdateZoom() => zoom.Update();

    /// <summary>Acompaña suavemente el rumbo y el cabeceo del pájaro. Se llama una vez por fotograma.</summary>
    public void Follow(BirdController bird)
    {
        heading.Follow(bird.transform);
        elevation.Follow(bird);
    }

    public void SnapTo(BirdController bird)
    {
        heading.SnapTo(bird.transform);
        elevation.Reset();
    }

    /// <summary>Como <see cref="SnapTo"/>, pero además olvida el zoom y los obstáculos.</summary>
    public void Recenter(BirdController bird)
    {
        SnapTo(bird);
        zoom.Reset();
        collision.Reset();
    }

    /// <param name="fallbackForward">Hacia dónde mirar si la cámara queda encima del punto de enfoque.</param>
    public Pose PoseBehind(Transform bird, Vector3 fallbackForward)
    {
        // La distancia es en línea recta: lo que sube la cámara se descuenta de lo que se aleja.
        float back = Mathf.Sqrt(Mathf.Max(zoom.Distance * zoom.Distance - elevation.Height * elevation.Height, 0.25f));
        Vector3 desiredPosition = bird.position + heading.Rotation * new Vector3(0f, elevation.Height, -back);

        Vector3 focus = bird.position + lookOffset + Vector3.up * elevation.LookUp;
        Vector3 position = collision.Resolve(focus, desiredPosition, bird);

        Vector3 lookDirection = focus - position;
        if (lookDirection.sqrMagnitude < 0.001f) lookDirection = fallbackForward;
        return new Pose(position, Quaternion.LookRotation(lookDirection, Vector3.up));
    }
}
