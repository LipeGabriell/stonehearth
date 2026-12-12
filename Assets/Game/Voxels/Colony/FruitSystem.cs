using System.Collections.Generic;
using Hearth.Voxels;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>
    /// Fruit grows back on the fruit trees round the village. Each morning, every picked fruit cell
    /// of a fruit tree still standing within reach of the banner bears again with an even chance,
    /// so a picked tree fills up over a day or two. The trees are found again from the world
    /// generator (they keep no state of their own) and the fruit are blocks, so the world's own save
    /// keeps what was picked and what grew back.
    /// </summary>
    public partial class FruitSystem : SystemBase
    {
        const int Reach = 64;
        int _lastDay = -1;
        readonly List<int3> _cells = new List<int3>();

        protected override void OnCreate()
        {
            RequireForUpdate<ColonyBanner>();
            RequireForUpdate<WorldTime>();
        }

        protected override void OnUpdate()
        {
            WorldTime time = SystemAPI.GetSingleton<WorldTime>();
            if (time.Hour < WorldTime.NightEnds) return; // the morning
            int day = time.Day;
            if (_lastDay < 0) { _lastDay = day; return; }
            if (day == _lastDay) return;
            _lastDay = day;
            Regrow(SystemAPI.GetSingleton<ColonyBanner>().Cell, day);
        }

        /// <summary>Let the picked fruit round a spot grow back, each with an even chance.</summary>
        public int Regrow(int3 around, int day)
        {
            EntityManager em = EntityManager;
            VoxelReader reader = VoxelReader.Create(em);
            TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(em);
            int2 c0 = (int2)math.floor((float2)(around.xz - Reach) / Flora.Grid);
            int2 c1 = (int2)math.floor((float2)(around.xz + Reach) / Flora.Grid);
            int grown = 0;
            foreach (TreeSite t in TreeScanJob.Scan(ctx, c0, c1))
            {
                if (!t.BearsFruit || !reader.IsLoaded(t.Base) || reader.Block(t.Base) != BlockIds.Log) continue;
                Flora.FruitCells(t, _cells);
                foreach (int3 c in _cells)
                {
                    if (!reader.IsLoaded(c) || reader.Block(c) != BlockIds.Air) continue;
                    if ((math.hash(new int4(c, day)) & 1) != 0) continue;
                    VoxelWorldBootstrap.RequestEdit(em, c, BlockIds.Fruit);
                    grown++;
                }
            }
            return grown;
        }
    }
}
