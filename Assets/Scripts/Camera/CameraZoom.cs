using System;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>Distancia de la cámara al pájaro, que se ajusta con la rueda del ratón.</summary>
[Serializable]
public sealed class CameraZoom
{
    [Tooltip("Distancia inicial al pájaro, en línea recta (metros).")]
    [SerializeField] private float startDistance = 6f;
    [Tooltip("Permite cambiar la distancia con la rueda del ratón.")]
    [SerializeField] private bool enableScroll = true;
    [SerializeField] private float minDistance = 1.8f;
    [SerializeField] private float maxDistance = 8f;
    [Tooltip("Metros que se acerca o se aleja con cada paso de la rueda.")]
    [SerializeField] private float step = 0.5f;

    private float? chosenDistance; // null = el jugador no ha tocado la rueda

    public float Distance => chosenDistance ?? startDistance;

    public void Update()
    {
        if (!enableScroll || Mouse.current == null) return;

        float scroll = Mouse.current.scroll.ReadValue().y;
        if (Mathf.Abs(scroll) > 0.05f)
            chosenDistance = Mathf.Clamp(Distance - Mathf.Sign(scroll) * step, minDistance, maxDistance);
    }

    public void Reset() => chosenDistance = null;
}
