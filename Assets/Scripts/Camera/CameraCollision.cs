using System;
using UnityEngine;

/// <summary>
/// Evita que el terreno, los árboles o las rocas tapen al pájaro: lanza una esfera desde él hacia la cámara y, si
/// choca, la acerca al instante. Cuando el obstáculo desaparece, la cámara se aleja poco a poco.
/// </summary>
[Serializable]
public sealed class CameraCollision
{
    [Tooltip("Acerca la cámara al pájaro si hay algo entre ambos.")]
    [SerializeField] private bool avoidObstacles = true;
    [Tooltip("Capas que bloquean la cámara.")]
    [SerializeField] private LayerMask obstacleLayers = ~0;
    [Tooltip("Radio de la esfera de comprobación (m): margen para que el plano cercano no corte la geometría.")]
    [SerializeField] private float radius = 0.25f;
    [Tooltip("Distancia mínima al pájaro aunque haya obstáculos (m).")]
    [SerializeField] private float minDistance = 0.6f;
    [Tooltip("Tiempo (s) para volver a la distancia normal cuando desaparece el obstáculo.")]
    [SerializeField] private float recoverTime = 0.3f;

    private readonly RaycastHit[] hits = new RaycastHit[16];
    private float distanceFactor = 1f; // 1 = sin obstáculo; menos de 1 = acercada
    private float factorVelocity;

    /// <summary>Posición libre de obstáculos entre el punto de enfoque y la posición deseada.</summary>
    public Vector3 Resolve(Vector3 focus, Vector3 desiredPosition, Transform bird)
    {
        Vector3 offset = desiredPosition - focus;
        float fullDistance = offset.magnitude;
        if (!avoidObstacles || fullDistance < 0.001f)
        {
            distanceFactor = 1f;
            return desiredPosition;
        }

        float freeDistance = FreeDistance(focus, offset / fullDistance, fullDistance, bird);
        float targetFactor = Mathf.Clamp01(Mathf.Max(minDistance, freeDistance) / fullDistance);
        if (targetFactor < distanceFactor)
        {
            distanceFactor = targetFactor;
            factorVelocity = 0f;
        }
        else
        {
            distanceFactor = Mathf.SmoothDamp(distanceFactor, targetFactor, ref factorVelocity, recoverTime);
        }

        return focus + offset * distanceFactor;
    }

    public void Reset()
    {
        distanceFactor = 1f;
        factorVelocity = 0f;
    }

    private float FreeDistance(Vector3 origin, Vector3 direction, float maxDistance, Transform bird)
    {
        int count = Physics.SphereCastNonAlloc(origin, radius, direction, hits, maxDistance,
                                               obstacleLayers, QueryTriggerInteraction.Ignore);
        float free = maxDistance;
        for (int i = 0; i < count; i++)
        {
            if (hits[i].distance <= 0f) continue;                       // ya solapado al empezar
            if (hits[i].collider.transform.IsChildOf(bird)) continue;   // el propio pájaro
            free = Mathf.Min(free, hits[i].distance);
        }
        return free;
    }
}
