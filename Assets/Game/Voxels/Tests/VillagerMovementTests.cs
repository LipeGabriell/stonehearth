using System;
using System.Collections.Generic;
using System.Diagnostics;
using Hearth.Village;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using NUnit.Framework;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Voxels.Tests
{
    public class VillagerMovementTests
    {
        const int Floor = -124;
        const int Samples = 13;
        const int Warmups = 3;

        [Test]
        public void EstablishedPath_AdvancesTheSameAloneAndInABatch()
        {
            const int frames = 15;
            using var world = new World("VillagerMovementTests");
            VillagerSystem villagers = PrepareHall(world);
            EntityManager em = world.EntityManager;
            Entity single = SpawnWalker(em, 20, 24);
            var expected = new (VillagerBody Body, PathState Path)[frames];
            int length = 0;
            do
            {
                villagers.Update();
                expected[length++] = (em.GetComponentData<VillagerBody>(single), em.GetComponentData<PathState>(single));
            }
            while (length < frames && expected[length - 1].Path.Active);
            Assert.That(expected[length - 1].Path.Active, Is.False, "the reference walk reaches its destination");
            em.DestroyEntity(single);

            var group = new Entity[16];
            for (int i = 0; i < group.Length; i++) group[i] = SpawnWalker(em, 20, 24);
            for (int frame = 0; frame < length; frame++)
            {
                villagers.Update();
                foreach (Entity entity in group)
                {
                    VillagerBody body = em.GetComponentData<VillagerBody>(entity);
                    PathState path = em.GetComponentData<PathState>(entity);
                    Assert.That(math.distance(body.Position, expected[frame].Body.Position), Is.LessThan(1e-5f));
                    Assert.That(body.Walk, Is.EqualTo(expected[frame].Body.Walk).Within(1e-5f));
                    Assert.That(path.Next, Is.EqualTo(expected[frame].Path.Next));
                    Assert.That(path.Active, Is.EqualTo(expected[frame].Path.Active));
                }
            }
        }

        /// <summary>Uma parede erguida na frente de quem já está andando (sozinho, e com gente bastante para o
        /// passo em paralelo): ninguém atravessa nem para dentro dela; dão a volta e chegam.</summary>
        [TestCase(1), TestCase(16)]
        public void AWallBuiltAcrossTheWay_IsWalkedAround_NotThrough(int count)
        {
            using var world = new World("ParedeNoCaminho");
            VillagerSystem villagers = PrepareHall(world);
            EntityManager em = world.EntityManager;
            var walkers = new Entity[count];
            for (int i = 0; i < count; i++)
            {
                walkers[i] = SpawnWalker(em, 22 + i % 4, 44);
                // Uma ordem de ir até lá, para o destino valer depois da volta.
                em.SetComponentData(walkers[i], new VillagerTask { Kind = TaskKind.MoveOrder, Target = new int3(44, Floor, 22 + i % 4), Timer = 60f });
            }
            for (int i = 0; i < 4; i++) villagers.Update();
            // A parede sobe em x 30, com a passagem mais adiante (z 40 em diante).
            for (int z = 17; z < 40; z++)
            for (int y = Floor; y < Floor + CharacterScale.BodyCells + 2; y++)
                VoxelWorldBootstrap.RequestEdit(em, new int3(30, y, z), BlockIds.Stone);
            world.Unmanaged.GetExistingUnmanagedSystem<VoxelEditSystem>().Update(world.Unmanaged);
            foreach (Entity w in walkers) Assert.Less(em.GetComponentData<VillagerBody>(w).Position.x, 30f, "a parede sobe à frente de todos");

            var arrived = new HashSet<Entity>();
            for (int frame = 0; frame < 200 && arrived.Count < count; frame++)
            {
                villagers.Update();
                VoxelReader reader = VoxelReader.Create(em);
                foreach (Entity w in walkers)
                {
                    int3 feet = em.GetComponentData<VillagerBody>(w).Feet;
                    Assert.IsFalse(NavCore.WalledUp(ref reader, feet), $"quadro {frame}: dentro da parede em {feet}");
                    if (feet.x == 44) arrived.Add(w);
                }
            }
            Assert.AreEqual(count, arrived.Count, "todos chegaram, pela passagem");
        }

        [TestCase(1), TestCase(16), TestCase(64), TestCase(128)]
        [Explicit("Measures full VillagerSystem updates on a fixed walking workload.")]
        public void EstablishedWalkers_MedianUpdate(int count)
        {
            WithSynchronousBurst(() =>
            {
                const int frames = 8;
                const int target = 44;
                using var world = new World("EstablishedWalkersBench");
                VillagerSystem villagers = PrepareHall(world);
                EntityManager em = world.EntityManager;

                Entity reference = SpawnWalker(em, 20, target);
                for (int frame = 0; frame < frames; frame++) villagers.Update();
                VillagerBody expectedBody = em.GetComponentData<VillagerBody>(reference);
                PathState expectedPath = em.GetComponentData<PathState>(reference);
                Assert.That(expectedPath.Active, Is.True, "the reference is still walking after the last measured update");
                Assert.That(expectedPath.Next, Is.GreaterThan(0), "the reference walked whole steps");
                em.DestroyEntity(reference);

                var group = new Entity[count];
                var startBodies = new VillagerBody[count];
                var startNeeds = new VillagerNeeds[count];
                for (int i = 0; i < count; i++)
                {
                    group[i] = SpawnWalker(em, 18 + i % 16, target);
                    startBodies[i] = em.GetComponentData<VillagerBody>(group[i]);
                    startNeeds[i] = em.GetComponentData<VillagerNeeds>(group[i]);
                }

                var samples = new long[Samples];
                for (int sample = -Warmups; sample < samples.Length; sample++)
                {
                    for (int i = 0; i < count; i++)
                    {
                        em.SetComponentData(group[i], startBodies[i]);
                        em.SetComponentData(group[i], startNeeds[i]);
                        em.SetComponentData(group[i], new PathState { Active = true });
                    }
                    long start = Stopwatch.GetTimestamp();
                    for (int frame = 0; frame < frames; frame++) villagers.Update();
                    long ticks = Stopwatch.GetTimestamp() - start;
                    if (sample >= 0) samples[sample] = ticks;
                }

                for (int i = 0; i < count; i++)
                {
                    VillagerBody body = em.GetComponentData<VillagerBody>(group[i]);
                    PathState path = em.GetComponentData<PathState>(group[i]);
                    float3 expectedPosition = expectedBody.Position;
                    expectedPosition.z = startBodies[i].Position.z;
                    Assert.That(math.distance(body.Position, expectedPosition), Is.LessThan(1e-5f));
                    Assert.That(body.Heading, Is.EqualTo(expectedBody.Heading).Within(1e-5f));
                    Assert.That(body.Walk, Is.EqualTo(expectedBody.Walk).Within(1e-5f));
                    Assert.That(path.Next, Is.EqualTo(expectedPath.Next));
                    Assert.That(path.Active, Is.EqualTo(expectedPath.Active));
                }

                double median = MedianMicroseconds(samples) / frames;
                TestContext.WriteLine($"[Walkers] {count} villagers, {frames} updates/sample, {Samples} samples, " +
                    $"{expectedPath.Next} completed steps per villager: median {median:F2} µs/update ({median / count:F2} µs/villager/update).");
            });
        }

        [TestCase(1), TestCase(16), TestCase(64), TestCase(128)]
        [Explicit("Measures reachable A* requests with the same budget and results in both implementations.")]
        public void ReachableRoutes_NavFindPathVsNavBatch_Median(int count)
        {
            WithSynchronousBurst(() =>
            {
                using var world = new World("ReachableRoutesBench");
                VillagerSystem villagers = PrepareHall(world, addWall: true);
                VoxelReader reader = VoxelReader.Create(world.EntityManager);
                VoxelReader.JobView view = reader.ForJobs(villagers.GetBufferLookup<VoxelCell>(true));
                var requests = new NavBatchRequest[count];
                var destinations = new int3[count];
                var serialGoals = new int3[count][];
                for (int i = 0; i < count; i++)
                {
                    destinations[i] = new int3(45 - i / 7 % 7, Floor, 45 - i % 7);
                    serialGoals[i] = new[] { destinations[i] };
                    requests[i] = new NavBatchRequest
                    {
                        Start = new int3(18 + i % 7, Floor, 18 + i / 7 % 7),
                        GoalOffset = i, GoalCount = 1, MaxExpansions = Nav.MaxExpansions
                    };
                }
                using var batchRequests = new NativeArray<NavBatchRequest>(requests, Allocator.TempJob);
                using var batchGoals = new NativeArray<int3>(destinations, Allocator.TempJob);
                using var batchPaths = new NativeArray<int3>(count * NavBatch.DefaultMaxPathLength, Allocator.TempJob);
                using var batchResults = new NativeArray<NavBatchResult>(count, Allocator.TempJob);
                var path = new List<int3>(NavBatch.DefaultMaxPathLength);
                void RouteBatch() => NavBatch.Schedule(view, batchRequests, batchGoals, batchPaths, batchResults).Complete();

                RouteBatch();
                int totalSteps = 0, totalExpansions = 0;
                for (int i = 0; i < count; i++)
                {
                    int before = Nav.Expansions;
                    Assert.That(Nav.FindPath(ref reader, requests[i].Start, serialGoals[i], path), Is.True, $"request {i}");
                    NavBatchResult actual = batchResults[i];
                    Assert.That(actual.Found, Is.EqualTo(1), $"request {i}");
                    Assert.That(actual.Capped, Is.Zero, $"request {i}");
                    Assert.That(actual.UsedExpansions, Is.EqualTo(Nav.Expansions - before), $"request {i}");
                    Assert.That(actual.PathLength, Is.EqualTo(path.Count), $"request {i}");
                    Assert.That(path[path.Count - 1], Is.EqualTo(destinations[i]), $"request {i}");
                    for (int step = 0; step < path.Count; step++)
                        Assert.That(batchPaths[actual.PathOffset + step], Is.EqualTo(path[step]), $"request {i}, step {step}");
                    totalSteps += path.Count;
                    totalExpansions += actual.UsedExpansions;
                }

                void RouteSerial()
                {
                    for (int i = 0; i < count; i++) Nav.FindPath(ref reader, requests[i].Start, serialGoals[i], path);
                }

                var serialTimes = new long[Samples];
                var batchTimes = new long[Samples];
                for (int sample = -Warmups; sample < Samples; sample++)
                {
                    long serialTicks, batchTicks;
                    if (sample % 2 == 0)
                    {
                        serialTicks = Timed(RouteSerial);
                        batchTicks = Timed(RouteBatch);
                    }
                    else
                    {
                        batchTicks = Timed(RouteBatch);
                        serialTicks = Timed(RouteSerial);
                    }
                    if (sample < 0) continue;
                    serialTimes[sample] = serialTicks;
                    batchTimes[sample] = batchTicks;
                }

                double serial = MedianMicroseconds(serialTimes);
                double batch = MedianMicroseconds(batchTimes);
                TestContext.WriteLine($"[Routes] {count} routes, {totalSteps} path steps, {totalExpansions} expanded nodes, " +
                    $"{Samples} samples: median Nav.FindPath {serial:F2} µs, NavBatch {batch:F2} µs ({serial / batch:F2}× serial/batch).");
            });
        }

        static VillagerSystem PrepareHall(World world, bool addWall = false)
        {
            EntityManager em = world.EntityManager;
            world.CreateSystem<BlockRegistrySystem>();
            SystemHandle streaming = world.CreateSystem<SubchunkStreamingSystem>();
            SystemHandle edit = world.CreateSystem<VoxelEditSystem>();
            world.CreateSystemManaged<MechanicsSystem>();
            var villagers = world.CreateSystemManaged<VillagerSystem>();
            var config = VoxelWorldBootstrap.DefaultConfig(5);
            config.WorldSizeInColumns = new int2(4, 4);
            VoxelWorldBootstrap.CreateWorld(em, config);
            Colony.SetClock(em, new ColonyClock { FixedDeltaTime = 0.25f, TimeScale = 1 });
            for (int x = 1; x <= 2; x++)
            for (int z = 1; z <= 2; z++)
                VoxelWorldBootstrap.RequestLoad(em, new int3(x, -8, z));
            // Streaming budgets requests per update. Run enough updates for all four chunks.
            for (int i = 0; i < 4; i++) streaming.Update(world.Unmanaged);

            for (int x = 17; x <= 46; x++)
            for (int z = 17; z <= 46; z++)
            {
                ushort floor = x % 4 is 1 or 2 ? BlockIds.Road : BlockIds.Stone;
                VoxelWorldBootstrap.RequestEdit(em, new int3(x, Floor - 1, z), floor);
                bool wall = addWall && x == 32 && (z < 28 || z > 31);
                for (int y = Floor; y < Floor + CharacterScale.BodyCells + 2; y++)
                    VoxelWorldBootstrap.RequestEdit(em, new int3(x, y, z), wall ? BlockIds.Stone : BlockIds.Air);
            }
            edit.Update(world.Unmanaged);
            return villagers;
        }

        static Entity SpawnWalker(EntityManager em, int z, int destination)
        {
            Entity walker = ColonySetup.SpawnVillager(em, "Teste", new int3(20, Floor, z), Profession.Worker, 7);
            DynamicBuffer<PathStep> steps = em.GetBuffer<PathStep>(walker);
            for (int x = 21; x <= destination; x++)
                steps.Add(new PathStep { Cell = new int3(x, Floor, z) });
            em.SetComponentData(walker, new PathState { Active = true });
            return walker;
        }

        static void WithSynchronousBurst(Action benchmark)
        {
            Assert.That(BurstCompiler.Options.EnableBurstCompilation, Is.True, "enable Burst to run this benchmark");
            bool previous = BurstCompiler.Options.EnableBurstCompileSynchronously;
            try
            {
                BurstCompiler.Options.EnableBurstCompileSynchronously = true;
                benchmark();
            }
            finally
            {
                BurstCompiler.Options.EnableBurstCompileSynchronously = previous;
            }
        }

        static long Timed(Action work)
        {
            long start = Stopwatch.GetTimestamp();
            work();
            return Stopwatch.GetTimestamp() - start;
        }

        static double MedianMicroseconds(long[] samples)
        {
            Array.Sort(samples);
            return samples[samples.Length / 2] * 1_000_000.0 / Stopwatch.Frequency;
        }
    }
}
