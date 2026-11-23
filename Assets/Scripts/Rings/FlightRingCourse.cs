using System;
using System.Collections.Generic;
using UnityEngine;

namespace Wildwing.Rings
{
    public enum CourseState
    {
        Idle,        // Esperando a que el pájaro cruce el aro verde de inicio
        InProgress,  // Ruta activa volando aro tras aro
        Completed,   // Ruta completada con éxito
        TimedOut     // Se agotó el tiempo límite
    }

    /// <summary>
    /// Controlador padre de la ruta de aros de vuelo.
    /// Gestiona la secuencia de aros, el tiempo total configurable, la flecha naranja de rumbo,
    /// la lógica automática de estados (Verde -> Naranja -> Gris -> Dorado) y el HUD.
    /// </summary>
    [ExecuteInEditMode]
    [SelectionBase]
    public class FlightRingCourse : MonoBehaviour
    {
        [Header("Datos de la Ruta")]
        [Tooltip("Nombre descriptivo de la ruta o circuito.")]
        public string courseName = "Ruta de Vuelo";

        [Header("Configuración de Tiempo (Padre)")]
        [Tooltip("Tiempo total permitido en segundos para completar la ruta. Si es 0, no hay límite y funciona como cronómetro.")]
        [Range(0f, 600f)]
        public float totalTime = 60.0f;

        [Tooltip("Si es true, penaliza o finaliza la ruta al llegar el tiempo a 0.")]
        public bool failOnTimeOut = true;

        [Header("Aros de la Ruta")]
        [Tooltip("Lista ordenada de aros que componen el circuito.")]
        public List<FlightRing> rings = new List<FlightRing>();

        [Header("Flecha Guía Naranja")]
        [Tooltip("Referencia opcional a la flecha naranja. Si está vacía, se crea/busca automáticamente.")]
        public RingTargetArrow targetArrow;

        [Header("HUD y Visualización")]
        [Tooltip("Mostrar información de la carrera (tiempo y aro actual) en pantalla.")]
        public bool showHUD = true;

        [Tooltip("Si está activo, antes de iniciar la ruta con el aro verde no se ven los demás aros.")]
        public bool hideFutureRingsBeforeStart = true;

        // Estado en tiempo de ejecución
        private CourseState state = CourseState.Idle;
        private int currentRingIndex = 0;
        private float elapsedTime = 0f;
        private float remainingTime = 0f;
        private string statusBanner = "";
        private float bannerTimer = 0f;

        public CourseState State => state;
        public bool IsCourseActive => state == CourseState.InProgress;
        public int CurrentRingIndex => currentRingIndex;
        public float RemainingTime => remainingTime;
        public float ElapsedTime => elapsedTime;
        public int TotalRingsCount => rings.Count;

        private void OnEnable()
        {
            RebuildCourseFromChildren();
        }

        private void Start()
        {
            RebuildCourseFromChildren();
            ResetCourse();
            EnsureTargetArrow();
        }

        /// <summary>
        /// Escanea los objetos hijos y sincroniza automáticamente la lista de aros y sus roles.
        /// </summary>
        public void RebuildCourseFromChildren()
        {
            var childRings = GetComponentsInChildren<FlightRing>(true);
            rings.Clear();
            for (int i = 0; i < childRings.Length; i++)
            {
                if (childRings[i].transform.parent == transform || childRings[i].transform.IsChildOf(transform))
                {
                    rings.Add(childRings[i]);
                    childRings[i].SetCourse(this);
                }
            }

            ApplyRolesToRings();
        }

        /// <summary>
        /// Aplica la lógica automática a todos los aros según su posición:
        /// Aro 0 = Verde (Inicio)
        /// Aro 1 = Naranja (Siguiente)
        /// Aros 2..N-2 = Gris (Futuros)
        /// Aro N-1 = Dorado (Meta)
        /// </summary>
        public void ApplyRolesToRings()
        {
            int count = rings.Count;
            if (count == 0) return;

            for (int i = 0; i < count; i++)
            {
                if (rings[i] == null) continue;

                if (state == CourseState.InProgress)
                {
                    // En carrera, todos los aros se vuelven visibles
                    rings[i].SetVisible(true);

                    if (i < currentRingIndex)
                    {
                        rings[i].SetRole(RingRole.Completed);
                    }
                    else if (i == currentRingIndex)
                    {
                        // Si es el último, es Dorado Meta activo; si no, Naranja Siguiente
                        rings[i].SetRole(i == count - 1 ? RingRole.Finish : RingRole.Next);
                    }
                    else if (i == count - 1)
                    {
                        rings[i].SetRole(RingRole.Finish);
                    }
                    else
                    {
                        rings[i].SetRole(RingRole.Future);
                    }
                }
                else
                {
                    // Estado Idle / Esperando: solo el aro verde es visible si hideFutureRingsBeforeStart está activo
                    if (i == 0)
                    {
                        rings[i].SetRole(RingRole.Start); // Verde
                        rings[i].SetVisible(true);
                    }
                    else
                    {
                        bool hide = hideFutureRingsBeforeStart && Application.isPlaying;
                        rings[i].SetVisible(!hide);

                        if (i == 1 && count > 1)
                        {
                            rings[i].SetRole(RingRole.Next); // Naranja
                        }
                        else if (i == count - 1)
                        {
                            rings[i].SetRole(RingRole.Finish); // Dorado
                        }
                        else
                        {
                            rings[i].SetRole(RingRole.Future); // Gris
                        }
                    }
                }
            }
        }

        public void ResetCourse()
        {
            state = CourseState.Idle;
            currentRingIndex = 0;
            elapsedTime = 0f;
            remainingTime = totalTime;
            statusBanner = "¡Pasa por el aro VERDE para iniciar la ruta!";
            bannerTimer = 4.0f;

            ApplyRolesToRings();

            if (targetArrow != null)
            {
                targetArrow.SetTarget(null, false);
            }
        }

        public void StartCourse()
        {
            state = CourseState.InProgress;
            currentRingIndex = 1;
            elapsedTime = 0f;
            remainingTime = totalTime;

            ShowBanner("¡Ruta iniciada! Sigue los aros", 3.0f);
            FlightRingAudio.PlayStartChime();

            // Hacer visibles todos los aros de la ruta
            for (int i = 0; i < rings.Count; i++)
            {
                if (rings[i] != null) rings[i].SetVisible(true);
            }
            FlightRingAudio.PlayStartChime();

            ApplyRolesToRings();
            UpdateTargetArrow();
        }

        public void OnRingCrossed(FlightRing ring)
        {
            int ringIndex = rings.IndexOf(ring);
            if (ringIndex == -1) return;

            // 1. Si no hemos empezado, solo el aro verde (índice 0) inicia la ruta
            if (state == CourseState.Idle)
            {
                if (ringIndex == 0)
                {
                    StartCourse();
                }
                return;
            }

            // 2. Si la ruta está activa, verificamos que sea el aro objetivo actual
            if (state == CourseState.InProgress)
            {
                if (ringIndex == currentRingIndex)
                {
                    // Aro cruzado con éxito
                    currentRingIndex++;

                    if (currentRingIndex >= rings.Count)
                    {
                        CompleteCourse();
                    }
                    else
                    {
                        // Siguiente aro
                        float pitch = 1.0f + (float)currentRingIndex / Mathf.Max(1, rings.Count) * 0.4f;
                        FlightRingAudio.PlayRingPass(pitch);
                        ShowBanner($"¡Aro {currentRingIndex}/{rings.Count} cruzado!", 1.8f);

                        ApplyRolesToRings();
                        UpdateTargetArrow();
                    }
                }
            }
        }

        public void CompleteCourse()
        {
            state = CourseState.Completed;
            FlightRingAudio.PlayFinishFanfare();

            ApplyRolesToRings();

            if (targetArrow != null)
            {
                targetArrow.SetTarget(null, false);
            }

            // Notificar al nido para desbloquear el siguiente huevo
            string eggMsg = "";
            var nest = Wildwing.Environment.BirdNest.Instance;
            if (nest == null) nest = FindAnyObjectByType<Wildwing.Environment.BirdNest>();
            if (nest != null)
            {
                eggMsg = nest.OnCourseCompleted(courseName);
            }

            if (!string.IsNullOrEmpty(eggMsg))
            {
                ShowBanner($"¡RUTA COMPLETADA!\nTiempo: {elapsedTime:F1}s\n{eggMsg}", 8.0f);
            }
            else
            {
                ShowBanner($"¡RUTA COMPLETADA!\nTiempo: {elapsedTime:F1}s", 6.0f);
            }
        }

        public void FailTimeout()
        {
            state = CourseState.TimedOut;
            ShowBanner("¡TIEMPO AGOTADO!\nVuelve al inicio para reintentar.", 4.5f);
            FlightRingAudio.PlayTimeoutWarning();

            if (targetArrow != null)
            {
                targetArrow.SetTarget(null, false);
            }

            // Reiniciar tras breve pausa
            Invoke(nameof(ResetCourse), 4.5f);
        }

        private void Update()
        {
            if (!Application.isPlaying) return;

            // Gestión de tiempos
            if (state == CourseState.InProgress)
            {
                elapsedTime += Time.deltaTime;

                if (totalTime > 0f)
                {
                    remainingTime -= Time.deltaTime;
                    if (remainingTime <= 0f)
                    {
                        remainingTime = 0f;
                        if (failOnTimeOut)
                        {
                            FailTimeout();
                        }
                    }
                }
            }

            if (bannerTimer > 0f)
            {
                bannerTimer -= Time.deltaTime;
            }
        }

        private void UpdateTargetArrow()
        {
            EnsureTargetArrow();
            if (targetArrow == null) return;

            if (state == CourseState.InProgress && currentRingIndex < rings.Count)
            {
                FlightRing targetRing = rings[currentRingIndex];
                if (targetRing != null)
                {
                    targetArrow.SetTarget(targetRing.transform, true);
                }
            }
            else
            {
                targetArrow.SetTarget(null, false);
            }
        }

        private void EnsureTargetArrow()
        {
            if (targetArrow != null) return;

            targetArrow = FindAnyObjectByType<RingTargetArrow>();
            if (targetArrow == null)
            {
                GameObject arrowObj = new GameObject("RingTargetArrow");
                targetArrow = arrowObj.AddComponent<RingTargetArrow>();
            }
        }

        public void ShowBanner(string message, float duration = 3.0f)
        {
            statusBanner = message;
            bannerTimer = duration;
        }

        private void OnGUI()
        {
            if (!showHUD || !Application.isPlaying) return;

            // Estilos del HUD
            GUIStyle boxStyle = new GUIStyle(GUI.skin.box)
            {
                fontSize = 15,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter
            };

            GUIStyle timeStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 20,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter
            };
            timeStyle.normal.textColor = (totalTime > 0f && remainingTime < 10f) ? new Color(1f, 0.25f, 0.25f) : Color.white;

            GUIStyle bannerStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 20,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                wordWrap = true
            };
            bannerStyle.normal.textColor = (state == CourseState.Completed) ? new Color(1f, 0.88f, 0.25f) :
                                           (state == CourseState.TimedOut) ? new Color(1f, 0.3f, 0.3f) : new Color(0.2f, 0.95f, 0.4f);

            float screenW = Screen.width;

            // Panel Superior Central (solo durante la ruta activa)
            if (state == CourseState.InProgress)
            {
                float panelW = 240f;
                float panelH = 68f;
                float panelX = (screenW - panelW) * 0.5f;
                float panelY = 18f;

                GUI.Box(new Rect(panelX, panelY, panelW, panelH), GUIContent.none);

                // Contador de aros
                GUI.Label(new Rect(panelX, panelY + 6, panelW, 24), $"Aro: {currentRingIndex} / {rings.Count}", boxStyle);

                // Tiempo restante o transcurrido
                string timeStr = (totalTime > 0f) ? $"Tiempo: {remainingTime:F1}s" : $"Tiempo: {elapsedTime:F1}s";
                GUI.Label(new Rect(panelX, panelY + 32, panelW, 30), timeStr, timeStyle);
            }

            // Banner informativo
            if (bannerTimer > 0f && !string.IsNullOrEmpty(statusBanner))
            {
                float bannerW = 620f;
                float bannerH = 80f;
                float bannerX = (screenW - bannerW) * 0.5f;
                float bannerY = 96f;

                // Fondo sutil para legibilidad
                GUI.color = new Color(0.05f, 0.08f, 0.12f, 0.70f);
                GUI.DrawTexture(new Rect(bannerX - 10, bannerY - 6, bannerW + 20, bannerH + 12), Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 8f);
                GUI.color = Color.white;

                GUI.Label(new Rect(bannerX, bannerY, bannerW, bannerH), statusBanner, bannerStyle);
            }
        }

        private void OnDrawGizmos()
        {
            if (rings == null || rings.Count < 2) return;

            // Dibujar la curva spline que une todos los aros en el Editor
            for (int i = 0; i < rings.Count - 1; i++)
            {
                if (rings[i] == null || rings[i + 1] == null) continue;

                Vector3 p0 = (i > 0 && rings[i - 1] != null) ? rings[i - 1].transform.position : rings[i].transform.position;
                Vector3 p1 = rings[i].transform.position;
                Vector3 p2 = rings[i + 1].transform.position;
                Vector3 p3 = (i + 2 < rings.Count && rings[i + 2] != null) ? rings[i + 2].transform.position : p2;

                Gizmos.color = (i == 0) ? Color.green : (i == rings.Count - 2) ? Color.yellow : new Color(1f, 0.6f, 0.1f);

                Vector3 prevPoint = p1;
                const int steps = 12;
                for (int s = 1; s <= steps; s++)
                {
                    float t = (float)s / steps;
                    Vector3 currentPoint = CatmullRom(p0, p1, p2, p3, t);
                    Gizmos.DrawLine(prevPoint, currentPoint);
                    prevPoint = currentPoint;
                }
            }
        }

        private static Vector3 CatmullRom(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float t)
        {
            return 0.5f * (
                (2f * p1) +
                (-p0 + p2) * t +
                (2f * p0 - 5f * p1 + 4f * p2 - p3) * (t * t) +
                (-p0 + 3f * p1 - 3f * p2 + p3) * (t * t * t)
            );
        }
    }
}
