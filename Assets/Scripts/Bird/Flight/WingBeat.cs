using System;
using UnityEngine;

/// <summary>
/// Los aletazos: uno por pulsación. Si se pulsa a mitad de uno, el actual se termina más rápido y después empieza el siguiente.
/// No se aletea en picado, con las alas plegadas.
/// </summary>
[Serializable]
public sealed class WingBeat
{
    /// <summary>Parte del aletazo en la que las alas baten hacia abajo y empujan. Empieza en cuanto se pulsa.</summary>
    private const float DownstrokeEnd = 0.45f;

    [Tooltip("Duración (s) de un aletazo completo. La animación se adapta a este tiempo. Más alto = aleteo más lento y pausado.")]
    [SerializeField] private float flapDuration = 1.1f;
    [Tooltip("Si pulsas a mitad de un aletazo, el actual se termina así de rápido (x veces) y luego empieza el siguiente.")]
    [SerializeField] private float flapHurryMultiplier = 2.5f;
    [Tooltip("Pulsaciones que se pueden guardar mientras se termina el aletazo actual.")]
    [SerializeField] private int maxQueuedFlaps = 2;

    private int queued;
    private float timeSincePress = float.MaxValue;

    /// <summary>Empieza un aletazo. Parámetro: true si va encadenado, justo al acabar el anterior.</summary>
    public event Action<bool> Started;

    public bool IsActive { get; private set; }
    /// <summary>Progreso (0..1) del aletazo actual.</summary>
    public float Progress { get; private set; }
    /// <summary>Duración de un aletazo (s).</summary>
    public float Duration => flapDuration;
    /// <summary>Velocidad del aletazo actual: más rápido si hay otro esperando.</summary>
    public float Rate => queued > 0 ? flapHurryMultiplier : 1f;

    /// <summary>Fuerza del golpe de ala en este momento (0..1): una curva senoidal, máxima a mitad de la batida.</summary>
    public float Power => IsActive && Progress <= DownstrokeEnd ? Mathf.Sin(Progress / DownstrokeEnd * Mathf.PI) : 0f;

    /// <summary>¿Lleva ya esos segundos sin pulsar y sin aletazos pendientes?</summary>
    public bool HasStoppedFor(float seconds) => queued == 0 && timeSincePress >= seconds;

    public void Reset()
    {
        IsActive = false;
        Progress = 0f;
        queued = 0;
        timeSincePress = float.MaxValue;
    }

    public void Tick(bool pressed, bool folded, float deltaTime)
    {
        if (folded)
        {
            queued = 0;
            IsActive = false;
            return;
        }

        timeSincePress = pressed ? 0f : timeSincePress + deltaTime;
        if (pressed)
        {
            if (!IsActive) Start(chained: false);
            else queued = Mathf.Min(queued + 1, Mathf.Max(1, maxQueuedFlaps));
        }
        if (!IsActive) return;

        Progress += deltaTime / Mathf.Max(0.05f, flapDuration) * Rate;
        if (Progress < 1f) return;

        IsActive = false;
        if (queued == 0) return;
        queued--;
        Start(chained: true);
    }

    private void Start(bool chained)
    {
        IsActive = true;
        Progress = 0f;
        Started?.Invoke(chained);
    }
}
