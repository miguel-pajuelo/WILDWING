using System;
using UnityEngine;

namespace Wildwing.Escape
{
    /// <summary>Límites que debe cumplir cualquier ruta para que el pájaro del jugador pueda seguirla.</summary>
    [Serializable]
    public class EscapeRouteSettings
    {
        [Header("Trazado")]
        [Tooltip("Trazados que se prueban como mucho en cada intento.")] [Range(4, 80)] public int candidates = 40;
        [Tooltip("Rutas válidas entre las que se elige la más espectacular. Pocas = más variedad; muchas = más desnivel.")] [Range(1, 20)] public int finalists = 3;
        [Tooltip("Radio mínimo de las curvas (m). A 100 m/s el jugador puede girar con 64 m.")] public float minTurnRadius = 120f;
        [Tooltip("Pendiente máxima de bajada (grados). El picado del jugador es de 45.")] public float maxDescentAngle = 33f;
        [Tooltip("Pendiente máxima de subida (grados).")] public float maxClimbAngle = 13f;
        [Tooltip("Altura sobre el terreno en los tramos rasantes y en los altos (m).")] public Vector2 clearance = new Vector2(30f, 75f);
        [Tooltip("Distancia mínima al borde del mapa (m).")] public float mapMargin = 130f;

        [Header("Aros")]
        [Tooltip("Metros hasta el primer aro.")] public float firstRingDistance = 120f;
        [Tooltip("Cuánto se mueve cada aro de su sitio al azar (0.25 = un cuarto de la separación).")] [Range(0f, 0.4f)] public float ringJitter = 0.25f;
        [Tooltip("Metros entre el último aro y el nido.")] public float lastRingGap = 90f;
        [Tooltip("Velocidad del impulso: mínima y máxima (m/s).")] public Vector2 boostSpeed = new Vector2(80f, 106f);
        [Tooltip("Segundos que dura el impulso de cada aro.")] public float boostDuration = 1.7f;

        [Header("Ajuste contra el perseguidor")]
        [Tooltip("Lo cerca que puede llegar el perseguidor simulado (m). Cada ruta usa un valor al azar entre estos dos: unas veces va pegado y otras hay algo de aire.")] public Vector2 chaseMargin = new Vector2(7f, 24f);
        [Tooltip("Variación al azar de la longitud de la ruta: mínima y máxima.")] public Vector2 lengthVariation = new Vector2(0.85f, 1.2f);
    }
}
