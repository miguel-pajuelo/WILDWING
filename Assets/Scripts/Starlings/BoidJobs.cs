using System;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace Wildwing.Starlings
{
    /// <summary>Peso de cada regla. Las tres primeras son las del algoritmo boids (Craig Reynolds, 1987).</summary>
    [Serializable]
    public struct BoidRules
    {
        [Header("Reglas de los boids")]
        [Tooltip("Distancia a la que se aparta de otro pájaro (m).")] public float personalSpace;
        [Tooltip("1. Separación: no chocar con los vecinos.")] public float separation;
        [Tooltip("2. Alineación: ir hacia donde van los vecinos.")] public float alignment;
        [Tooltip("3. Cohesión: acercarse al centro de los vecinos.")] public float cohesion;
        [Tooltip("Distancia a la que un pájaro cuenta como vecino (m).")] public float neighbourRadius;

        [Header("La bandada")]
        [Tooltip("Cuánto sigue la velocidad del conjunto.")] public float follow;
        [Tooltip("Fuerza con la que vuelve si se sale de la nube.")] public float stayInCloud;
        [Tooltip("Vueltas que dan alrededor del centro (m/s).")] public float swirl;
        [Tooltip("Fuerza con la que huyen de los halcones y dejan sitio al jugador.")] public float fear;
        [Tooltip("Aceleración máxima (m/s²).")] public float maxAcceleration;

        public static BoidRules Default => new BoidRules
        {
            personalSpace = 2.4f, separation = 24f, alignment = 2.2f, cohesion = 0.9f, neighbourRadius = 6f,
            follow = 1.1f, stayInCloud = 1.1f, swirl = 7f, fear = 95f, maxAcceleration = 60f,
        };
    }

    /// <summary>Un trozo de la bandada: una nube (elipsoide) que se mueve. Juntas forman cintas que se estiran y se doblan.</summary>
    public struct Cloud
    {
        public float3 Center;
        public float3 Velocity;
        public float3 Radii;
    }

    /// <summary>
    /// Reparte los pájaros en una rejilla de celdas del tamaño del radio de vecindad. Así cada uno solo se compara
    /// con los de su celda y las de alrededor, y no con los miles que hay.
    /// </summary>
    [BurstCompile]
    public struct GridJob : IJobParallelFor
    {
        [ReadOnly] public NativeArray<float3> Positions;
        [WriteOnly] public NativeParallelMultiHashMap<int3, int>.ParallelWriter Grid;
        public float CellSize;

        public void Execute(int index) => Grid.Add(CellOf(Positions[index], CellSize), index);

        public static int3 CellOf(float3 position, float cellSize) => (int3)math.floor(position / cellSize);
    }

    /// <summary>
    /// Boids: cada pájaro solo mira a los que tiene cerca y nadie dirige al conjunto; la forma de la bandada sale sola.
    /// El trabajo se reparte entre los núcleos del procesador y se compila con Burst.
    /// </summary>
    [BurstCompile(FloatMode = FloatMode.Fast)]
    public struct SteerJob : IJobParallelFor
    {
        [ReadOnly] public NativeArray<float3> Positions;
        [ReadOnly] public NativeArray<float3> Velocities;
        [ReadOnly] public NativeParallelMultiHashMap<int3, int> Grid;
        [ReadOnly] public NativeArray<float> Ground;
        [ReadOnly] public NativeArray<float4> Threats; // xyz = posición, w = radio del que se apartan
        [WriteOnly] public NativeArray<float3> Steering;
        public BoidRules Rules;
        [ReadOnly] public NativeArray<Cloud> Clouds;

        public void Execute(int index)
        {
            float3 position = Positions[index];
            float3 velocity = Velocities[index];

            var around = new Neighbours();
            int3 cell = GridJob.CellOf(position, Rules.neighbourRadius);
            for (int x = -1; x <= 1; x++)
                for (int y = -1; y <= 1; y++)
                    for (int z = -1; z <= 1; z++)
                        LookAt(cell + new int3(x, y, z), index, position, ref around);

            float3 steer = around.Apart * Rules.separation;
            if (around.Count > 0)
            {
                steer += (around.Heading / around.Count - velocity) * Rules.alignment;
                steer += (around.Middle / around.Count - position) * Rules.cohesion;
            }

            // Su nube: seguirla, dar vueltas dentro y volver si se sale.
            Cloud cloud = Clouds[index % Clouds.Length];
            float3 offset = position - cloud.Center;
            float3 swirl = math.normalizesafe(math.cross(math.up(), offset)) * Rules.swirl;
            steer += (cloud.Velocity + swirl - velocity) * Rules.follow;
            // Cada pájaro se aleja más o menos del centro: denso por dentro y deshilachado por fuera.
            float stray = math.frac(index * 0.618034f);
            float outside = math.length(offset / (cloud.Radii * (0.6f + 1.5f * stray * stray))) - 1f;
            if (outside > 0f) steer -= offset * math.min(outside, 2f) * Rules.stayInCloud;

            for (int i = 0; i < Threats.Length; i++)
            {
                float3 away = position - Threats[i].xyz;
                float distance = math.length(away) + 0.01f;
                if (distance < Threats[i].w) steer += away / distance * (1f - distance / Threats[i].w) * Rules.fear;
            }

            float height = position.y - Ground[index];
            if (height < 10f) steer.y += (10f - height) * 8f;

            float strength = math.length(steer);
            Steering[index] = strength > Rules.maxAcceleration ? steer * (Rules.maxAcceleration / strength) : steer;
        }

        private struct Neighbours
        {
            public float3 Apart;
            public float3 Heading;
            public float3 Middle;
            public int Count;
        }

        private void LookAt(int3 cell, int self, float3 position, ref Neighbours around)
        {
            if (!Grid.TryGetFirstValue(cell, out int other, out NativeParallelMultiHashMapIterator<int3> next)) return;
            do
            {
                float3 away = position - Positions[other];
                float distanceSquared = math.lengthsq(away);
                if (distanceSquared > Rules.neighbourRadius * Rules.neighbourRadius || other == self) continue;

                around.Count++;
                around.Heading += Velocities[other];
                around.Middle += Positions[other];
                float distance = math.sqrt(distanceSquared) + 0.01f;
                if (distance < Rules.personalSpace) around.Apart += away / distance * (1f - distance / Rules.personalSpace);
            }
            while (Grid.TryGetNextValue(out other, ref next));
        }
    }

    /// <summary>Aplica las aceleraciones y prepara la matriz con la que se dibuja cada pájaro.</summary>
    [BurstCompile(FloatMode = FloatMode.Fast)]
    public struct MoveJob : IJobParallelFor
    {
        public NativeArray<float3> Positions;
        public NativeArray<float3> Velocities;
        [ReadOnly] public NativeArray<float3> Steering;
        [ReadOnly] public NativeArray<float> Ground;
        [WriteOnly] public NativeArray<Matrix4x4> Matrices;
        public float3 Impulse; // cambio de velocidad común a todos
        public float MinSpeed;
        public float MaxSpeed;
        public float Size;
        public float DeltaTime;

        public void Execute(int index)
        {
            float3 velocity = Velocities[index] + Steering[index] * DeltaTime + Impulse;
            float speed = math.length(velocity) + 0.001f;
            velocity *= math.clamp(speed, MinSpeed, MaxSpeed) / speed;

            float3 position = Positions[index] + velocity * DeltaTime;
            position.y = math.max(position.y, Ground[index] + 1.5f);
            Velocities[index] = velocity;
            Positions[index] = position;

            // Se inclina hacia donde gira, como un pájaro de verdad.
            float3 up = math.normalize(math.up() + Steering[index] * 0.03f);
            Matrices[index] = float4x4.TRS(position, quaternion.LookRotationSafe(velocity, up), Size);
        }
    }
}
