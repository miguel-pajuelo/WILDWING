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

        [Tooltip("Versión del trazado del circuito tutorial con la que se generó esta ruta (0 = ruta hecha a mano). " +
                 "El Editor regenera automáticamente las rutas tutoriales con una versión antigua.")]
        [HideInInspector] public int tutorialLayoutVersion = 0;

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

        [Tooltip("En juego se ven todos los aros pendientes: el objetivo con su color (verde salida / naranja / dorado meta) " +
                 "y los futuros en gris pálido, sin efectos. Los aros ya cruzados desaparecen. " +
                 "Si se desactiva, solo se ve el aro objetivo.")]
        public bool showUpcomingRings = true;

        [Tooltip("Cuántos aros grises se ven por delante del aro objetivo (0 = todos). " +
                 "Evita que los aros del final del circuito se vean de fondo al empezar y confundan.")]
        [Range(0, 30)]
        public int upcomingRingsVisible = 6;

        /// <summary>¿Se muestra (en gris) el aro i, estando el objetivo en targetIndex?</summary>
        private bool IsUpcomingRingShown(int i, int targetIndex)
        {
            if (!showUpcomingRings || i <= targetIndex) return false;
            return upcomingRingsVisible <= 0 || i - targetIndex <= upcomingRingsVisible;
        }

        [Tooltip("Mostrar en el HUD la distancia y el desnivel hasta el aro objetivo.")]
        public bool showNextRingInfo = true;

        [Tooltip("Segundos tras completar la ruta hasta que vuelve a aparecer el aro verde de salida para repetirla (0 = no reaparece).")]
        [Range(0f, 60f)]
        public float restartDelayAfterComplete = 8f;

        [Header("Salida del Pájaro")]
        [Tooltip("Al darle a Play, coloca al pájaro por detrás del aro verde de salida y mirándolo de frente, " +
                 "para que lo vea desde lejos antes de empezar el circuito.")]
        public bool placeBirdBehindStartRing = true;

        [Tooltip("Distancia (m) entre el pájaro y el aro verde al empezar.")]
        [Range(50f, 800f)]
        public float startRunwayDistance = 150f;

        [Tooltip("Altura del pájaro respecto al aro verde al empezar (m). Positivo = más alto que el aro.")]
        [Range(-50f, 100f)]
        public float startHeightOffset = 0f;

        [Tooltip("Altura mínima sobre el terreno del punto de salida (m).")]
        public float startMinClearance = 30f;

        // Estado en tiempo de ejecución
        private CourseState state = CourseState.Idle;
        private int currentRingIndex = 0;
        private float elapsedTime = 0f;
        private float remainingTime = 0f;
        private string statusBanner = "";
        private float bannerTimer = 0f;
        private BirdController cachedBird;

        public CourseState State => state;
        public bool IsCourseActive => state == CourseState.InProgress;
        public int CurrentRingIndex => currentRingIndex;
        public float RemainingTime => remainingTime;
        public float ElapsedTime => elapsedTime;
        public int TotalRingsCount => rings.Count;
        /// <summary>Aros a cruzar tras el verde de salida (el contador del HUD va de 1 a este valor).</summary>
        public int RingsAfterStart => Mathf.Max(0, rings.Count - 1);

        private void OnEnable()
        {
            RebuildCourseFromChildren();
        }

        private void Awake()
        {
            // En Awake (antes de cualquier Start) para que la cámara haga su Snap ya sobre la nueva posición.
            if (!Application.isPlaying || !placeBirdBehindStartRing) return;
            RebuildCourseFromChildren();
            PlaceBirdBehindStartRing();
        }

        /// <summary>
        /// Coloca el pájaro a startRunwayDistance metros por detrás del aro verde, en la línea de entrada
        /// del aro y mirándolo de frente, para que lo vea desde lejos.
        /// </summary>
        public void PlaceBirdBehindStartRing()
        {
            if (rings.Count == 0 || rings[0] == null) return;
            if (cachedBird == null) cachedBird = FindAnyObjectByType<BirdController>();
            if (cachedBird == null) return;

            Transform start = rings[0].transform;

            // Dirección de entrada horizontal del aro (el aro mira hacia donde hay que cruzarlo)
            Vector3 approach = start.forward;
            approach.y = 0f;
            if (approach.sqrMagnitude < 0.001f && rings.Count > 1 && rings[1] != null)
            {
                approach = rings[1].transform.position - start.position;
                approach.y = 0f;
            }
            if (approach.sqrMagnitude < 0.001f) approach = Vector3.forward;
            approach.Normalize();

            Vector3 spawn = start.position - approach * startRunwayDistance + Vector3.up * startHeightOffset;

            // Nunca dentro del terreno
            Terrain terrain = Terrain.activeTerrain;
            if (terrain != null)
            {
                float ground = terrain.SampleHeight(spawn) + terrain.transform.position.y;
                spawn.y = Mathf.Max(spawn.y, ground + startMinClearance);
            }

            float yawDeg = Mathf.Atan2(approach.x, approach.z) * Mathf.Rad2Deg;
            cachedBird.TeleportTo(spawn, yawDeg);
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

            bool playing = Application.isPlaying;

            for (int i = 0; i < count; i++)
            {
                if (rings[i] == null) continue;

                RingRole newRole;
                bool visible;

                if (state == CourseState.InProgress)
                {
                    if (i < currentRingIndex)
                        newRole = RingRole.Completed;
                    else if (i == currentRingIndex)
                        newRole = (i == count - 1) ? RingRole.Finish : RingRole.Next; // objetivo activo (color)
                    else
                        newRole = playing ? RingRole.Future : ((i == count - 1) ? RingRole.Finish : RingRole.Future); // gris pálido

                    // Los aros ya cruzados (incluido el verde de salida) desaparecen siempre.
                    if (!playing) visible = true;
                    else if (i < currentRingIndex) visible = false;
                    else visible = i == currentRingIndex || IsUpcomingRingShown(i, currentRingIndex);
                }
                else
                {
                    if (playing)
                    {
                        // En juego, esperando: solo el aro de salida tiene color; el resto, gris pálido.
                        newRole = (i == 0) ? RingRole.Start : RingRole.Future;
                    }
                    else
                    {
                        // Vista previa en el Editor: Verde -> Naranja -> Gris -> Dorado
                        if (i == 0) newRole = RingRole.Start;
                        else if (i == count - 1) newRole = RingRole.Finish;
                        else if (i == 1) newRole = RingRole.Next;
                        else newRole = RingRole.Future;
                    }

                    if (!playing)
                        visible = true; // en el Editor se ve el circuito completo para poder editarlo
                    else if (state == CourseState.Idle)
                        visible = i == 0 || IsUpcomingRingShown(i, 0);
                    else
                        visible = false; // Completada / Tiempo agotado: no queda ningún aro a la vista
                }

                rings[i].SetVisible(visible);
                rings[i].SetRole(newRole);
            }
        }

        public void ResetCourse()
        {
            CancelInvoke(nameof(ResetCourse));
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
            CancelInvoke(nameof(ResetCourse));
            state = CourseState.InProgress;
            currentRingIndex = 1;
            elapsedTime = 0f;
            remainingTime = totalTime;

            FlightRingAudio.PlayStartChime();

            // Si la ruta solo tiene el aro de salida, se completa directamente.
            if (currentRingIndex >= rings.Count)
            {
                CompleteCourse();
                return;
            }

            // El aro verde se oculta y aparece únicamente el siguiente objetivo.
            ApplyRolesToRings();
            UpdateTargetArrow();
            ShowBanner(BuildTargetBanner("¡Ruta iniciada!"), 4.5f);
        }

        /// <summary>Texto del banner al cambiar de objetivo: cabecera + consejo del aro objetivo (si tiene).</summary>
        private string BuildTargetBanner(string header)
        {
            if (currentRingIndex < 0 || currentRingIndex >= rings.Count || rings[currentRingIndex] == null) return header;
            string hint = rings[currentRingIndex].hint;
            return string.IsNullOrEmpty(hint) ? header : $"{header}\n{hint}";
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

                        ApplyRolesToRings();
                        UpdateTargetArrow();
                        ShowBanner(BuildTargetBanner($"¡Aro {currentRingIndex - 1}/{RingsAfterStart} cruzado!"), 3.5f);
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

            // Tras una pausa reaparece el aro verde de salida para poder repetir la ruta.
            if (restartDelayAfterComplete > 0f)
            {
                Invoke(nameof(ResetCourse), restartDelayAfterComplete);
            }
        }

        public void FailTimeout()
        {
            state = CourseState.TimedOut;
            ApplyRolesToRings(); // ocultar el aro objetivo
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
            if (VisionStartGate.IsSecurityScreenVisible) return;   // no pintar encima del panel de seguridad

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
                string nextInfo = showNextRingInfo ? BuildNextRingInfo() : null;

                float panelW = 260f;
                float panelH = string.IsNullOrEmpty(nextInfo) ? 68f : 92f;
                float panelX = (screenW - panelW) * 0.5f;
                float panelY = 18f;

                GUI.Box(new Rect(panelX, panelY, panelW, panelH), GUIContent.none);

                // Contador de aros (el verde de salida no cuenta)
                GUI.Label(new Rect(panelX, panelY + 6, panelW, 24), $"Aro: {currentRingIndex} / {RingsAfterStart}", boxStyle);

                // Tiempo restante o transcurrido
                string timeStr = (totalTime > 0f) ? $"Tiempo: {remainingTime:F1}s" : $"Tiempo: {elapsedTime:F1}s";
                GUI.Label(new Rect(panelX, panelY + 32, panelW, 30), timeStr, timeStyle);

                if (!string.IsNullOrEmpty(nextInfo))
                {
                    GUIStyle infoStyle = new GUIStyle(GUI.skin.label) { fontSize = 14, alignment = TextAnchor.MiddleCenter };
                    infoStyle.normal.textColor = new Color(1f, 0.75f, 0.35f);
                    GUI.Label(new Rect(panelX, panelY + 64, panelW, 22), nextInfo, infoStyle);
                }
            }

            // Antes de empezar: distancia al aro verde de salida
            if (state == CourseState.Idle && showNextRingInfo)
            {
                string startInfo = BuildNextRingInfo();
                if (!string.IsNullOrEmpty(startInfo))
                {
                    startInfo = startInfo.Replace("Siguiente aro", "Aro de salida");
                    float panelW = 300f;
                    float panelX = (screenW - panelW) * 0.5f;
                    GUI.Box(new Rect(panelX, 18f, panelW, 32f), GUIContent.none);
                    GUIStyle startStyle = new GUIStyle(GUI.skin.label) { fontSize = 15, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
                    startStyle.normal.textColor = new Color(0.35f, 1f, 0.5f);
                    GUI.Label(new Rect(panelX, 18f, panelW, 32f), startInfo, startStyle);
                }
            }

            // Banner informativo
            if (bannerTimer > 0f && !string.IsNullOrEmpty(statusBanner))
            {
                float bannerW = 620f;
                float bannerH = 100f;
                float bannerX = (screenW - bannerW) * 0.5f;
                float bannerY = 122f;

                // Fondo sutil para legibilidad
                GUI.color = new Color(0.05f, 0.08f, 0.12f, 0.70f);
                GUI.DrawTexture(new Rect(bannerX - 10, bannerY - 6, bannerW + 20, bannerH + 12), Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 8f);
                GUI.color = Color.white;

                GUI.Label(new Rect(bannerX, bannerY, bannerW, bannerH), statusBanner, bannerStyle);
            }
        }

        /// <summary>"Siguiente aro: 180 m · sube 40 m" con la distancia y el desnivel hasta el aro objetivo.</summary>
        private string BuildNextRingInfo()
        {
            if (currentRingIndex < 0 || currentRingIndex >= rings.Count || rings[currentRingIndex] == null) return null;
            if (cachedBird == null) cachedBird = FindAnyObjectByType<BirdController>();
            if (cachedBird == null) return null;

            Vector3 delta = rings[currentRingIndex].transform.position - cachedBird.transform.position;
            float dist = delta.magnitude;
            float dy = delta.y;
            string vertical = Mathf.Abs(dy) < 8f ? "misma altura" : (dy > 0f ? $"sube {dy:F0} m" : $"baja {-dy:F0} m");
            return $"Siguiente aro: {dist:F0} m · {vertical}";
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
