using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>Os números do gelo de lago que se refaz (H4-3, borda "gelo cortado de um lago").</summary>
    public static class LakeIceRules
    {
        /// <summary>Dias de inverno até o gelo cortado se refazer (só o inverno conta).</summary>
        public const float RegrowDays = 5f;
        /// <summary>Até quantos blocos de gelo abaixo se procura a água do lago.</summary>
        public const int DepthLook = 4;
        /// <summary>De quanto em quanto tempo de jogo o sistema olha (uma hora).</summary>
        public const double EveryHours = 1.0;
    }

    /// <summary>Um bloco de gelo de lago cortado: quantas horas de inverno já passaram desde o corte.</summary>
    public struct CutLakeIce : IBufferElementData
    {
        public int3 Cell;
        public float WinterHours;
    }

    /// <summary>
    /// O gelo cortado de um lago do bioma Frio volta a se fechar depois de 5 dias de inverno (a água
    /// aparece por baixo enquanto isso). Só o gelo que cobre água: os paredões não voltam.
    /// </summary>
    public static class LakeIce
    {
        /// <summary>Chamado ao cortar um bloco: guarda a célula se era gelo de lago do bioma Frio.</summary>
        public static void NoteCut(EntityManager em, ref VoxelReader w, int3 cell, ushort before)
        {
            if (before != BlockIds.Ice || !OverWater(ref w, cell)) return;
            using (var q = em.CreateEntityQuery(typeof(VoxelWorldConfig), typeof(WorldMapData)))
            {
                if (q.IsEmpty) return;
                if (TerrainGenerator.Column(cell.x, cell.z, VoxelWorldBootstrap.TerrainContextOf(em)).Biome != Biome.Cold) return;
            }
            DynamicBuffer<CutLakeIce> cuts = Buffer(em);
            foreach (CutLakeIce c in cuts) if (c.Cell.Equals(cell)) return;
            cuts.Add(new CutLakeIce { Cell = cell });
        }

        /// <summary>Gelo de lago: descendo pelo gelo, a primeira célula que não é gelo tem água.</summary>
        public static bool OverWater(ref VoxelReader w, int3 cell)
        {
            for (int d = 1; d <= LakeIceRules.DepthLook; d++)
            {
                int3 at = cell - new int3(0, d, 0);
                ushort b = w.Block(at);
                if (b == BlockIds.Ice) continue;
                return b == BlockIds.Water || w.Water(at) != 0;
            }
            return false;
        }

        public static DynamicBuffer<CutLakeIce> Buffer(EntityManager em)
        {
            Entity colony = Colony.Ensure(em);
            return em.HasBuffer<CutLakeIce>(colony) ? em.GetBuffer<CutLakeIce>(colony) : em.AddBuffer<CutLakeIce>(colony);
        }

        /// <summary>
        /// Uma passada: no inverno, soma as horas; com 5 dias, o gelo volta onde há só ar ou água (e o
        /// chão está carregado; senão espera). Onde puseram outra coisa, esquece.
        /// </summary>
        public static void Tick(EntityManager em, ref VoxelReader w, bool winter, float hours)
        {
            Entity colony = Colony.Ensure(em);
            if (!em.HasBuffer<CutLakeIce>(colony)) return;
            DynamicBuffer<CutLakeIce> cuts = em.GetBuffer<CutLakeIce>(colony);
            if (cuts.Length == 0) return;
            var back = new List<int3>();
            for (int i = cuts.Length - 1; i >= 0; i--)
            {
                CutLakeIce c = cuts[i];
                if (winter) c.WinterHours += hours;
                if (!w.IsLoaded(c.Cell)) { cuts[i] = c; continue; }
                ushort b = w.Block(c.Cell);
                if (b == BlockIds.Ice || (b != BlockIds.Air && b != BlockIds.Water)) { cuts.RemoveAt(i); continue; }
                if (c.WinterHours >= LakeIceRules.RegrowDays * 24f && !w.HasObject(c.Cell))
                {
                    back.Add(c.Cell);
                    cuts.RemoveAt(i);
                    continue;
                }
                cuts[i] = c;
            }
            foreach (int3 cell in back) VoxelWorldBootstrap.RequestEdit(em, cell, BlockIds.Ice);
        }
    }

    /// <summary>Uma vez por hora de jogo: o gelo de lago cortado se refaz no inverno.</summary>
    [UpdateInGroup(typeof(VoxelWorldSystemGroup))]
    [UpdateBefore(typeof(VoxelEditSystem))]
    public partial class LakeIceSystem : SystemBase
    {
        double _last = double.NaN;

        protected override void OnCreate()
        {
            RequireForUpdate<WorldTime>();
            RequireForUpdate<VoxelWorldState>();
        }

        protected override void OnUpdate()
        {
            EntityManager em = EntityManager;
            Entity colony = Colony.Ensure(em);
            if (!em.HasBuffer<CutLakeIce>(colony)) return;
            WorldTime time = em.GetComponentData<WorldTime>(colony);
            double hour = WorldTime.DayLength / 24.0;
            if (double.IsNaN(_last) || time.Seconds < _last) _last = time.Seconds;
            if (time.Seconds - _last < LakeIceRules.EveryHours * hour) return;
            float hours = (float)((time.Seconds - _last) / hour);
            _last = time.Seconds;
            VoxelReader w = VoxelReader.Create(em);
            LakeIce.Tick(em, ref w, time.Season == Season.Winter, hours);
        }
    }
}
