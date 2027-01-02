using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;
using Wildwing.Core;
using Random = UnityEngine.Random;

namespace Wildwing.Starlings
{
    /// <summary>
    /// Los pájaros de una bandada: los mueve con boids y los dibuja todos juntos (no son GameObjects).
    /// Hay un solo grupo, que se reutiliza para la bandada que esté más cerca del jugador.
    /// </summary>
    public sealed class Murmuration : IDisposable
    {
        private const int BatchSize = 32;
        private const int GroundSlices = 16; // en cada fotograma se mira el suelo de uno de cada dieciséis
        private const float ThinkInterval = 1f / 45f; // cada cuánto miran a sus vecinos; moverse, se mueven en cada fotograma
        private const int MaxThreats = 8;
        private const int CloudCount = 6;

        private readonly TerrainProbe terrain;
        private readonly Mesh mesh;
        private readonly Vector3 size;

        private NativeArray<float3> positions;
        private NativeArray<float3> velocities;
        private NativeArray<float3> steering;
        private NativeParallelMultiHashMap<int3, int> grid;
        private NativeArray<float> ground;
        private NativeArray<Matrix4x4> matrices;
        private NativeArray<float4> threats;
        private NativeArray<Cloud> clouds;
        private JobHandle job;
        private int groundSlice;
        private float timeToThink;

        public Murmuration(int birds, Vector3 size, TerrainProbe terrain)
        {
            this.terrain = terrain;
            this.size = size;
            mesh = StarlingMesh.Build();
            positions = new NativeArray<float3>(birds, Allocator.Persistent);
            velocities = new NativeArray<float3>(birds, Allocator.Persistent);
            steering = new NativeArray<float3>(birds, Allocator.Persistent);
            grid = new NativeParallelMultiHashMap<int3, int>(birds, Allocator.Persistent);
            ground = new NativeArray<float>(birds, Allocator.Persistent);
            matrices = new NativeArray<Matrix4x4>(birds, Allocator.Persistent);
            threats = new NativeArray<float4>(MaxThreats, Allocator.Persistent);
            clouds = new NativeArray<Cloud>(CloudCount, Allocator.Persistent);
        }

        public void Dispose()
        {
            job.Complete();
            positions.Dispose();
            velocities.Dispose();
            steering.Dispose();
            grid.Dispose();
            ground.Dispose();
            matrices.Dispose();
            threats.Dispose();
            clouds.Dispose();
            UnityEngine.Object.Destroy(mesh);
        }

        /// <summary>Centro de uno de los grupos: ahí siempre hay pájaros (en el centro de la bandada puede haber un hueco).</summary>
        public Vector3 Heart => clouds[CloudCount / 2].Center;

        /// <summary>Coloca a los pájaros en otra bandada.</summary>
        public void MoveTo(StarlingFlock flock)
        {
            job.Complete();
            ShapeClouds(flock);
            for (int i = 0; i < positions.Length; i++)
            {
                Cloud cloud = clouds[i % CloudCount];
                Vector3 position = cloud.Center + (float3)Random.insideUnitSphere * cloud.Radii;
                ground[i] = terrain.HeightAt(position);
                positions[i] = position;
                velocities[i] = flock.Velocity + Random.insideUnitSphere * 5f;
            }
        }

        /// <summary>Empieza a calcular un paso en segundo plano. Hay que llamar a Finish antes de usar el resultado.</summary>
        public void Begin(StarlingFlock flock, IReadOnlyList<Vector4> dangers, in BoidRules rules, float birdSize, float deltaTime)
        {
            job.Complete();
            JobHandle thought = default;
            timeToThink -= deltaTime;
            if (timeToThink <= 0f)
            {
                timeToThink = ThinkInterval;
                thought = Think(flock, dangers, rules);
            }

            var move = new MoveJob
            {
                Positions = positions, Velocities = velocities, Steering = steering, Ground = ground, Matrices = matrices,
                MinSpeed = 14f, MaxSpeed = Mathf.Max(38f, flock.Velocity.magnitude * 1.35f), Impulse = flock.GuestImpulse, Size = birdSize, DeltaTime = deltaTime,
            };
            job = move.Schedule(positions.Length, BatchSize * 4, thought);
            JobHandle.ScheduleBatchedJobs();
        }

        /// <summary>La parte cara: cada pájaro busca a sus vecinos y decide hacia dónde acelerar.</summary>
        private JobHandle Think(StarlingFlock flock, IReadOnlyList<Vector4> dangers, in BoidRules rules)
        {
            for (int i = groundSlice; i < positions.Length; i += GroundSlices) ground[i] = terrain.HeightAt(positions[i]);
            groundSlice = (groundSlice + 1) % GroundSlices;
            for (int i = 0; i < MaxThreats; i++) threats[i] = i < dangers.Count ? (float4)dangers[i] : float4.zero;

            ShapeClouds(flock);
            BoidRules currentRules = rules;
            if (flock.IsMatchingGuest)
            {
                currentRules.follow *= 3f;
                currentRules.maxAcceleration *= 2f;
            }

            grid.Clear();
            var sort = new GridJob { Positions = positions, Grid = grid.AsParallelWriter(), CellSize = rules.neighbourRadius };
            var steer = new SteerJob
            {
                Positions = positions, Velocities = velocities, Grid = grid, Ground = ground, Threats = threats,
                Steering = steering, Rules = currentRules, Clouds = clouds,
            };
            return steer.Schedule(positions.Length, BatchSize, sort.Schedule(positions.Length, BatchSize * 4));
        }

        public void Finish() => job.Complete();

        public void Draw(Material material, Vector3 center)
        {
            var parameters = new RenderParams(material)
            {
                worldBounds = new Bounds(center, Vector3.one * 600f),
                shadowCastingMode = ShadowCastingMode.Off,
                receiveShadows = false,
            };
            const int maxPerDraw = 1000;
            for (int start = 0; start < matrices.Length; start += maxPerDraw)
                Graphics.RenderMeshInstanced(parameters, mesh, 0, matrices, Mathf.Min(maxPerDraw, matrices.Length - start), start);
        }

        /// <summary>Hasta dónde llega en esa dirección el pájaro que está más lejos.</summary>
        public float ReachTowards(Vector3 direction)
        {
            float3 axis = direction;
            float reach = float.MinValue;
            for (int i = 0; i < positions.Length; i++) reach = math.max(reach, math.dot(positions[i], axis));
            return reach;
        }

        /// <summary>Cuántos pájaros hay alrededor de un punto.</summary>
        public int CountNear(Vector3 point, float radius)
        {
            float3 center = point;
            int count = 0;
            for (int i = 0; i < positions.Length; i++)
                if (math.distancesq(positions[i], center) < radius * radius) count++;
            return count;
        }

        /// <summary>
        /// Todas las nubes recorren la misma curva, cada una un poco más tarde que la anterior: de ahí las cintas y los nudos.
        /// Cuando arropan al jugador se juntan a su alrededor.
        /// </summary>
        private void ShapeClouds(StarlingFlock flock)
        {
            const float delay = 0.7f;
            var escortRadii = new Vector3(32f, 21f, 34f);
            float spread = flock.IsEscorting ? 0.12f : flock.IsMatchingGuest ? 0.3f : 1f;
            for (int i = 0; i < CloudCount; i++)
            {
                float time = Time.time - i * delay;
                float thickness = 0.55f + 0.15f * Mathf.Sin(time * 0.6f + i);
                clouds[i] = new Cloud
                {
                    Center = flock.Position + PathAt(time) * spread,
                    Velocity = flock.Velocity + (PathAt(time + 0.1f) - PathAt(time)) * (10f * spread),
                    Radii = flock.IsMatchingGuest ? escortRadii : size * thickness,
                };
            }
        }

        /// <summary>Curva que no se repite, alrededor del centro de la bandada.</summary>
        private Vector3 PathAt(float time) => Vector3.Scale(size, new Vector3(
            Mathf.Sin(time * 0.43f) + 0.4f * Mathf.Sin(time * 0.91f + 1f),
            Mathf.Sin(time * 0.57f + 2f),
            Mathf.Cos(time * 0.37f) + 0.4f * Mathf.Cos(time * 0.83f)));
    }
}
