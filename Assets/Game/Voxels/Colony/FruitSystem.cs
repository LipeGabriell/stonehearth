using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>
    /// Fruit grows on the fruit trees round the village, morning by morning: an empty fruit cell
    /// flowers (with an even chance), a flower sets green fruit the next morning, green fruit
    /// ripens the morning after; ripe fruit is there to pick, and left on the tree it falls in a few
    /// days (a quarter of it each morning) to lie on the ground at the tree's foot, where anyone can
    /// gather it, until it rots away like any food left out (Spoilage). Only near the village: trees
    /// further off keep what they had. The trees are found again from the world generator (they
    /// keep no state of their own) and the fruit are blocks, so the world's own save keeps each
    /// fruit's stage.
    /// </summary>
    public partial class FruitSystem : SystemBase
    {
        const int Reach = 64;
        /// <summary>Chance a ripe fruit falls on a given morning.</summary>
        public const float FallChance = 0.25f;
        /// <summary>Chance an empty fruit spot flowers on a given morning (a picked tree is bare for days).</summary>
        public const float FlowerChance = 0.12f;
        /// <summary>Chance a flower sets, or green fruit ripens, on a given morning (about two days a stage).</summary>
        public const float RipenChance = 0.5f;
        int _lastDay = -1;

        /// <summary>How much fruit a tree has: ripe to pick, and still growing (flowers and green).</summary>
        public static void Count(EntityManager em, in TreeSite t, List<int3> cells, out int ripe, out int growing)
        {
            ripe = growing = 0;
            VoxelReader reader = VoxelReader.Create(em);
            Flora.FruitCells(t, cells);
            foreach (int3 c in cells)
            {
                if (!reader.IsLoaded(c)) continue;
                ushort b = reader.Block(c);
                if (b == BlockIds.Fruit) ripe++;
                else if (b == BlockIds.FruitFlower || b == BlockIds.FruitGreen) growing++;
            }
        }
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

        /// <summary>One morning for the fruit round a spot: flowers, sets, ripens, falls. Returns
        /// how many cells changed.</summary>
        public int Regrow(int3 around, int day)
        {
            EntityManager em = EntityManager;
            VoxelReader reader = VoxelReader.Create(em);
            TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(em);
            int2 c0 = (int2)math.floor((float2)(around.xz - Reach) / Flora.Grid);
            int2 c1 = (int2)math.floor((float2)(around.xz + Reach) / Flora.Grid);
            int changed = 0;
            foreach (TreeSite t in TreeScanJob.Scan(ctx, c0, c1))
            {
                if (!t.BearsFruit || !reader.IsLoaded(t.Base) || reader.Block(t.Base) != BlockIds.Log) continue;
                Flora.FruitCells(t, _cells);
                Item item = t.Kind == TreeKind.Orange ? Item.Orange : Item.Apple;
                foreach (int3 c in _cells)
                {
                    if (!reader.IsLoaded(c)) continue;
                    ushort now = reader.Block(c);
                    ushort next = now;
                    uint h = TerrainGenerator.Mix(math.hash(new int4(c, day)));
                    float roll = (h >> 16 & 0xFFFF) / 65536f;
                    if (now == BlockIds.Air) { if (roll < FlowerChance) next = BlockIds.FruitFlower; }
                    else if (now == BlockIds.FruitFlower) { if (roll < RipenChance) next = BlockIds.FruitGreen; }
                    else if (now == BlockIds.FruitGreen) { if (roll < RipenChance) next = BlockIds.Fruit; }
                    else if (now == BlockIds.Fruit && (h >> 8 & 0xFFFF) / 65536f < FallChance)
                    {
                        next = BlockIds.Air;
                        if (FootOf(t, c, ref reader, out int3 ground)) StockpileOps.Drop(em, item, 1, ground);
                    }
                    if (next == now) continue;
                    VoxelWorldBootstrap.RequestEdit(em, c, next);
                    changed++;
                }
            }
            return changed;
        }

        /// <summary>Where a fruit falling from a cell comes to rest: on the ground beside the trunk,
        /// on the side it hung, the nearest standing spot (never in the air, never in the trunk).</summary>
        static bool FootOf(in TreeSite t, int3 cell, ref VoxelReader reader, out int3 ground)
        {
            int trunk = t.Trunk;
            int2 lo = t.Base.xz - 1, hi = t.Base.xz + trunk;
            int2 side = math.clamp(cell.xz, lo, hi);
            if (math.all(side >= t.Base.xz) && math.all(side < t.Base.xz + trunk)) side.x = cell.x < t.Base.x + trunk * 0.5f ? lo.x : hi.x;
            for (int r = 0; r <= 2; r++)
            for (int dz = -r; dz <= r; dz++)
            for (int dx = -r; dx <= r; dx++)
            {
                if (math.max(math.abs(dx), math.abs(dz)) != r) continue;
                for (int dy = 1; dy >= -2; dy--)
                {
                    var p = new int3(side.x + dx, t.Base.y + dy, side.y + dz);
                    if (reader.IsLoaded(p) && reader.Block(p) == BlockIds.Air && reader.IsSolid(p - new int3(0, 1, 0)))
                    {
                        ground = p;
                        return true;
                    }
                }
            }
            ground = default;
            return false;
        }
    }
}
