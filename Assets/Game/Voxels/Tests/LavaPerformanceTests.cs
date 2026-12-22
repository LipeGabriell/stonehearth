using NUnit.Framework;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace Hearth.Voxels.Tests
{
    /// <summary>
    /// H4-6 · aceite 20: o custo da lava por quadro com um lago cheio (como o da cratera) e um rio
    /// escorrendo de uma boca aberta, a 60 quadros por segundo de jogo (1 passo de lava por segundo).
    /// Mede a simulação (passo, reações, esfriar); o desenho é do cliente e não roda aqui.
    /// </summary>
    public class LavaPerformanceTests
    {
        [Test]
        public void ALakeAndAFlowingRiver_CostUnderOneMillisecondAFrame()
        {
            using var world = new Unity.Entities.World("LavaCost");
            EntityManager em = world.EntityManager;
            world.CreateSystem<BlockRegistrySystem>();
            SystemHandle streaming = world.CreateSystem<SubchunkStreamingSystem>();
            SystemHandle edit = world.CreateSystem<VoxelEditSystem>();
            SystemHandle water = world.CreateSystem<WaterSimulationSystem>();
            SystemHandle lava = world.CreateSystem<LavaSimulationSystem>();
            var config = VoxelWorldBootstrap.DefaultConfig(5);
            config.WorldSizeInColumns = new int2(4, 4);
            VoxelWorldBootstrap.CreateWorld(em, config);
            var deep = new int3(1, -8, 1);
            VoxelWorldBootstrap.RequestLoad(em, deep);
            VoxelWorldBootstrap.RequestLoad(em, deep + new int3(1, 0, 0));
            void Tick() { streaming.Update(world.Unmanaged); edit.Update(world.Unmanaged); water.Update(world.Unmanaged); lava.Update(world.Unmanaged); }
            Tick();
            const int floor = -124;
            // O lago: 14 × 12 × 4 cheio (672 células); o rio: um corredor de 30 com uma boca aberta no começo.
            for (int x = 17; x <= 30; x++)
            for (int z = 17; z <= 28; z++)
            for (int y = floor; y <= floor + 4; y++)
                VoxelWorldBootstrap.RequestEdit(em, new int3(x, y, z), BlockIds.Air);
            for (int x = 17; x <= 46; x++)
                for (int y = floor; y <= floor + 2; y++)
                    VoxelWorldBootstrap.RequestEdit(em, new int3(x, y, 30), BlockIds.Air);
            Tick();
            for (int x = 17; x <= 30; x++)
            for (int z = 17; z <= 28; z++)
            for (int y = floor; y <= floor + 3; y++)
                Lava.Request(em, new int3(x, y, z), LavaRules.Max);
            Lava.Request(em, new LavaRequest { Kind = LavaRequestKind.AddVent, Voxel = new int3(17, floor, 30), Amount = LavaRules.OpenVentRate, Until = -1 });
            Tick();
            // A boca do fundo do lago, sempre aberta (o lago fica vivo).
            Lava.Request(em, new LavaRequest { Kind = LavaRequestKind.AddVent, Voxel = new int3(23, floor, 22), Amount = LavaRules.CraterVentRate, Until = -1 });

            // Tempo real: 60 quadros por segundo, a lava a 1 passo por segundo.
            const int frames = 60 * 30;
            double total = 0, worst = 0;
            var clock = new System.Diagnostics.Stopwatch();
            double elapsed = 0;
            for (int f = 0; f < frames; f++)
            {
                elapsed += 1.0 / 60.0;
                world.SetTime(new Unity.Core.TimeData(elapsed, 1f / 60f));
                streaming.Update(world.Unmanaged);
                edit.Update(world.Unmanaged);
                water.Update(world.Unmanaged);
                clock.Restart();
                lava.Update(world.Unmanaged);
                double ms = clock.Elapsed.TotalMilliseconds;
                if (f >= 60) { total += ms; worst = math.max(worst, ms); }
            }
            double average = total / (frames - 60);
            Assert.IsTrue(Lava.TryState(em, out LavaState s));
            Debug.Log($"[Lava] {s.Cells.Count} células, {s.Active.Count()} ativas no fim: média {average:0.000} ms por quadro, pior quadro {worst:0.00} ms");
            Assert.Greater(s.Cells.Count, 14 * 12 * 4, "o lago e o rio (que escorreu da boca)");
            Assert.Less(average, 1.0, "a lava não passa de 1 ms por quadro em média");
        }
    }
}
