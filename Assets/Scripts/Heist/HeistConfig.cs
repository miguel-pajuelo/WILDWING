using System;
using UnityEngine;
using Wildwing.Falcon;

namespace Wildwing.Heist
{
    /// <summary>
    /// Dificultad de un robo. Hay una por huevo: la partida pasa a la siguiente con cada entrega.
    /// </summary>
    [Serializable]
    public class HeistStage
    {
        [Header("Halcones")]
        public FalconFlightSettings flight;
        [Tooltip("Distancia a la que ve al jugador (m).")] public float sightRange = 200f;
        [Tooltip("Segundos que tarda en reaccionar cuando le roban un huevo: la ventaja de salida.")] public float reactionDelay = 2.4f;
        [Tooltip("Segundos vigilando el nido que dura cada turno de vigilancia pegado al nido.")] public float watchTime = 8f;
        [Tooltip("Segundos sin nadie de turno en cada relevo: la ocasión de entrar.")] public float watchGap = 8f;
        [Tooltip("Segundos remontando después de cada picado.")] public float recoverTime = 4f;
        [Tooltip("Cuántos halcones pueden estar en picado a la vez.")] public int maxAttackers = 1;
        [Tooltip("Segundos mínimos entre un ataque y el siguiente, sea de quien sea.")] public float attackGap = 3.5f;
        [Tooltip("Si te pierde con un huevo, va a cortarte el paso cerca de tu nido.")] public bool ambushes;

        [Header("Huida")]
        [Tooltip("Cuánto más larga es la ruta de aros que la línea recta entre los nidos (1.5 = +50 %).")] public float routeDetour = 1.4f;
        [Tooltip("Distancia entre aros (m).")] public float ringSpacing = 140f;
        [Tooltip("Rozamiento extra del jugador con el huevo (0.2 = +20 %).")] public float eggDrag = 0.2f;
    }

    /// <summary>Reglas y curva de dificultad de la partida.</summary>
    [CreateAssetMenu(fileName = "HeistConfig", menuName = "Wildwing/Configuración del robo de huevos")]
    public class HeistConfig : ScriptableObject
    {
        [Header("Reglas")]
        [Min(1)] public int lives = 3;
        [Tooltip("Tiempo total de la partida (s).")] public float timeLimit = 600f;
        [Tooltip("Distancia al nido del halcón para coger un huevo (m).")] public float stealRadius = 18f;
        [Tooltip("Distancia al nido propio para entregarlo (m).")] public float deliverRadius = 24f;
        [Tooltip("Distancia para recuperar un huevo caído (m).")] public float recoverRadius = 11f;
        [Tooltip("Segundos sin poder recibir otro golpe.")] public float invulnerableTime = 4f;
        [Tooltip("Distancia para quitarle el huevo al halcón que se lo lleva (m).")] public float snatchRadius = 9f;

        [Header("Estorninos")]
        [Tooltip("Velocidad mínima del impulso al meterse en una bandada (m/s).")] public float coverBoostSpeed = 82f;
        [Tooltip("Segundos que dura ese impulso.")] public float coverBoostTime = 2.5f;

        [Header("Etapas (una por huevo)")]
        public HeistStage[] stages = Array.Empty<HeistStage>();

        public int EggCount => stages.Length;

        public HeistStage StageFor(int deliveredEggs) => stages[Mathf.Clamp(deliveredEggs, 0, stages.Length - 1)];
    }
}
