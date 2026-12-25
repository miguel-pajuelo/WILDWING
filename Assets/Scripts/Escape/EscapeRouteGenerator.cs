using System.Collections.Generic;
using UnityEngine;
using Wildwing.Core;
using Wildwing.Falcon;
using Random = System.Random;

namespace Wildwing.Escape
{
    /// <summary>
    /// Genera rutas de huida distintas en cada robo:
    /// 1. Traza curvas al azar entre dos puntos, con la longitud pedida.
    /// 2. Las adapta al relieve (altura mínima, pendientes y curvas que el pájaro puede volar) y descarta el resto.
    /// 3. De las primeras que cumplen, se queda con la que más sube y baja.
    /// 4. Simula la persecución (EscapeRouteValidator) y ajusta el impulso hasta que el perseguidor se queda atrás por poco; si no hay forma, traza otra.
    /// </summary>
    public sealed class EscapeRouteGenerator
    {
        private const float PlayerTurnRate = 90f; // grados/s, el giro de BirdController

        private readonly TerrainProbe terrain;
        private readonly EscapeRouteSettings settings;
        private readonly EscapeRouteValidator validator;

        public EscapeRouteGenerator(TerrainProbe terrain, EscapeRouteSettings settings)
        {
            this.terrain = terrain;
            this.settings = settings;
            validator = new EscapeRouteValidator(settings);
        }

        /// <param name="targetLength">Longitud aproximada; nunca menor que la línea recta.</param>
        /// <param name="heading">Hacia dónde vuela el jugador al empezar.</param>
        /// <param name="falconStart">Dónde está el halcón cuando empieza la huida.</param>
        public EscapeRoute Generate(Vector3 start, Vector3 heading, Vector3 goal, float targetLength, float ringSpacing,
                                    in FalconFlightSettings falcon, Vector3 falconStart, float reactionDelay, Random random)
        {
            const int maxAttempts = 6;
            EscapeRoute safest = null;
            float margin = Range(random, settings.chaseMargin.x, settings.chaseMargin.y);
            for (int attempt = 0; attempt < maxAttempts; attempt++)
            {
                EscapeRoute route = DrawRoute(start, goal, targetLength, ringSpacing, random);
                route.TurnAroundTime = Vector3.Angle(heading, route.DirectionAt(0f)) / PlayerTurnRate;
                validator.MakeWinnable(route, falcon, falconStart, reactionDelay, margin);
                if (safest == null || route.SimulatedGap > safest.SimulatedGap) safest = route;
                if (route.SimulatedGap >= margin) break; // si no se puede ganar, se descarta y se traza otra
            }
            return safest;
        }

        private EscapeRoute DrawRoute(Vector3 start, Vector3 goal, float targetLength, float ringSpacing, Random random)
        {
            EscapeRoute best = null;
            int finalists = random.Next(1, settings.finalists + 1); // a veces vale la primera: no siempre toca la más espectacular
            float bestScore = float.NegativeInfinity;

            // Si el relieve no deja ninguna ruta válida, se relajan los límites en vez de quedarse sin ruta.
            for (int pass = 0; pass < 3 && best == null; pass++)
            {
                int valid = 0;
                for (int i = 0; i < settings.candidates && valid < finalists; i++)
                {
                    List<Vector3> line = BuildGroundLine(start, goal, targetLength, random);
                    if (!FitsMap(line) || TightestRadius(line) < settings.minTurnRadius * (1f - 0.3f * pass)) continue;

                    valid++;
                    ApplyHeights(line, start.y, goal.y, random);
                    float score = Drama(line);
                    if (score <= bestScore) continue;

                    bestScore = score;
                    best = new EscapeRoute(line, settings.firstRingDistance, ringSpacing, settings.lastRingGap);
                    ShuffleRings(best, random);
                }
            }

            if (best == null)
            {
                List<Vector3> straight = Resample(new[] { start, Vector3.Lerp(start, goal, 0.5f), goal });
                ApplyHeights(straight, start.y, goal.y, random);
                best = new EscapeRoute(straight, settings.firstRingDistance, ringSpacing, settings.lastRingGap);
            }

            return best;
        }

        /// <summary>Mueve los aros a lo largo de la ruta para que no salgan a intervalos iguales. El primero y el último no cambian.</summary>
        private void ShuffleRings(EscapeRoute route, Random random)
        {
            List<float> rings = route.RingDistances;
            float jitter = (rings[1] - rings[0]) * settings.ringJitter;
            for (int i = 1; i < rings.Count - 1; i++) rings[i] += Range(random, -jitter, jitter);
        }

        // ------------------------------------------------------------------ trazado en planta

        private List<Vector3> BuildGroundLine(Vector3 start, Vector3 goal, float targetLength, Random random)
        {
            Vector3 axis = goal - start;
            axis.y = 0f;
            float distance = axis.magnitude;
            Vector3 forward = axis / Mathf.Max(distance, 1f);
            Vector3 side = new Vector3(forward.z, 0f, -forward.x);

            // Desvío lateral = un arco (primer armónico) más una ese (segundo), con pesos al azar.
            float arc = Range(random, 0.35f, 1f) * (random.NextDouble() < 0.5 ? -1f : 1f);
            float ess = Range(random, -0.55f, 0.55f);
            int middlePoints = random.Next(3, 6);
            var shape = new float[middlePoints];
            for (int i = 0; i < middlePoints; i++)
            {
                float t = (i + 1f) / (middlePoints + 1f);
                shape[i] = arc * Mathf.Sin(Mathf.PI * t) + ess * Mathf.Sin(2f * Mathf.PI * t) + Range(random, -0.12f, 0.12f);
            }

            // La amplitud se busca por bisección para que la curva mida lo pedido.
            float wanted = Mathf.Max(distance * 1.05f, targetLength * Range(random, settings.lengthVariation.x, settings.lengthVariation.y));
            float low = 0f, high = distance * 1.5f;
            List<Vector3> line = null;
            for (int step = 0; step < 9; step++)
            {
                float amplitude = (low + high) * 0.5f;
                var control = new Vector3[middlePoints + 2];
                control[0] = new Vector3(start.x, 0f, start.z);
                control[middlePoints + 1] = new Vector3(goal.x, 0f, goal.z);
                for (int i = 0; i < middlePoints; i++)
                {
                    float t = (i + 1f) / (middlePoints + 1f);
                    control[i + 1] = control[0] + forward * (distance * t) + side * (amplitude * shape[i]);
                }

                line = Resample(control);
                if ((line.Count - 1) * EscapeRoute.SampleStep < wanted) low = amplitude;
                else high = amplitude;
            }
            return line;
        }

        /// <summary>Curva Catmull-Rom por los puntos de control, con muestras a distancia constante.</summary>
        private static List<Vector3> Resample(IReadOnlyList<Vector3> control)
        {
            const int perSegment = 40;
            var line = new List<Vector3> { control[0] };
            Vector3 previous = control[0];
            float pending = EscapeRoute.SampleStep;

            for (int i = 0; i < control.Count - 1; i++)
            {
                Vector3 a = control[Mathf.Max(0, i - 1)], b = control[i], c = control[i + 1];
                Vector3 d = control[Mathf.Min(control.Count - 1, i + 2)];
                for (int k = 1; k <= perSegment; k++)
                {
                    Vector3 point = CatmullRom(a, b, c, d, k / (float)perSegment);
                    float length = Vector3.Distance(previous, point);
                    while (length >= pending && length > 0f)
                    {
                        previous = Vector3.Lerp(previous, point, pending / length);
                        line.Add(previous);
                        length = Vector3.Distance(previous, point);
                        pending = EscapeRoute.SampleStep;
                    }
                    pending -= length;
                    previous = point;
                }
            }

            line[line.Count - 1] = control[control.Count - 1];
            return line;
        }

        private static Vector3 CatmullRom(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float t) =>
            0.5f * (2f * b + (c - a) * t + (2f * a - 5f * b + 4f * c - d) * (t * t) + (3f * b - a - 3f * c + d) * (t * t * t));

        private bool FitsMap(List<Vector3> line)
        {
            foreach (Vector3 point in line)
                if (!terrain.IsInside(point, settings.mapMargin)) return false;
            return true;
        }

        private static float TightestRadius(List<Vector3> line)
        {
            const int reach = 3;
            float tightest = float.MaxValue;
            for (int i = reach; i < line.Count - reach; i++)
            {
                float angle = Vector3.Angle(line[i] - line[i - reach], line[i + reach] - line[i]) * Mathf.Deg2Rad;
                if (angle > 1e-3f) tightest = Mathf.Min(tightest, reach * EscapeRoute.SampleStep / angle);
            }
            return tightest;
        }

        // ------------------------------------------------------------------ perfil de alturas

        private void ApplyHeights(List<Vector3> line, float startHeight, float goalHeight, Random random)
        {
            int count = line.Count;
            var heights = new float[count];
            float phase = Range(random, 0f, Mathf.PI * 2f);
            float waves = Range(random, 1.5f, 3f);

            // La altura sobre el suelo oscila: tramos rasantes y tramos altos.
            for (int i = 0; i < count; i++)
            {
                float t = i / (count - 1f);
                float wave = 0.5f + 0.5f * Mathf.Sin(phase + waves * 2f * Mathf.PI * t);
                heights[i] = terrain.HeightAt(line[i]) + Mathf.Lerp(settings.clearance.x, settings.clearance.y, wave);
            }
            heights[0] = Mathf.Max(startHeight, terrain.HeightAt(line[0]) + 12f);
            heights[count - 1] = Mathf.Max(goalHeight, terrain.HeightAt(line[count - 1]) + 12f);

            // Limitar pendientes solo levantando puntos: así nunca se acerca al suelo más de lo pedido.
            float maxDrop = Mathf.Tan(settings.maxDescentAngle * Mathf.Deg2Rad) * EscapeRoute.SampleStep;
            float maxRise = Mathf.Tan(settings.maxClimbAngle * Mathf.Deg2Rad) * EscapeRoute.SampleStep;
            LimitSlopes(heights, maxDrop, maxRise);
            Smooth(heights, 3);

            for (int i = 0; i < count; i++) line[i] = new Vector3(line[i].x, heights[i], line[i].z);
        }

        private static void LimitSlopes(float[] heights, float maxDrop, float maxRise)
        {
            for (int i = 1; i < heights.Length; i++) heights[i] = Mathf.Max(heights[i], heights[i - 1] - maxDrop);
            for (int i = heights.Length - 2; i >= 0; i--) heights[i] = Mathf.Max(heights[i], heights[i + 1] - maxRise);
        }

        private static void Smooth(float[] heights, int passes)
        {
            for (int pass = 0; pass < passes; pass++)
            {
                float previous = heights[0];
                for (int i = 1; i < heights.Length - 1; i++)
                {
                    float current = heights[i];
                    heights[i] = (previous + 2f * current + heights[i + 1]) * 0.25f;
                    previous = current;
                }
            }
        }

        /// <summary>Cuánto sube y baja la ruta: el desnivel acumulado, con las subidas contando más.</summary>
        private static float Drama(List<Vector3> line)
        {
            float total = 0f;
            for (int i = 1; i < line.Count; i++)
            {
                float change = line[i].y - line[i - 1].y;
                total += change > 0f ? change * 2f : -change;
            }
            return total;
        }

        private static float Range(Random random, float min, float max) => min + (max - min) * (float)random.NextDouble();
    }
}
