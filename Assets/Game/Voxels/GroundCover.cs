using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace Hearth.Voxels
{
    /// <summary>A plant on the grass, decoration only: the air cell it stands in and what it is.</summary>
    public struct GroundPlant
    {
        public int3 Cell;
        public byte Kind;
        public byte Variant;
    }

    /// <summary>
    /// Grass tufts, flowers and sprouts scattered over the generated grass, deterministically per
    /// column (seeded): tufts everywhere grass grows, flowers in patches of meadow (none in the
    /// cold), sprouts here and there. They are not blocks: the renderer draws each one while the
    /// ground under it is still grass with nothing standing on it.
    /// </summary>
    public static class GroundCover
    {
        public const byte Tuft = 0, Flower = 1, Sprout = 2;
        public const int Tufts = 3, Flowers = 5, Sprouts = 2;

        public static bool TryPlant(int2 column, in TerrainContext ctx, out GroundPlant plant)
        {
            plant = default;
            uint h = math.hash(new int4(column, (int)(ctx.SeedOffset.x * 977f), (int)(ctx.SeedOffset.y * 613f) ^ 0x6C0E));
            float r = (h & 0xFFFFFF) / (float)0x1000000;
            float2 fp = column;
            float meadow = noise.snoise(fp * 0.045f + ctx.SeedOffset * 3.1f + 17.3f);
            byte kind;
            if (r < 0.06f) kind = Tuft;
            else if (r < 0.06f + (meadow > 0.35f ? 0.05f : 0.004f)) kind = Flower;
            else if (r < 0.075f + (meadow > 0.35f ? 0.05f : 0.004f)) kind = Sprout;
            else return false;

            TerrainColumn c = TerrainGenerator.Column(column.x, column.y, ctx);
            if (c.HasWater || c.Rocky || c.Biome == Biome.Desert || c.HasCave) return false;
            if (c.Biome == Biome.Cold && kind != Tuft) kind = Tuft;
            // A patch of flowers is mostly one colour (one per 12 x 12 columns), a few others in it.
            uint v = h >> 24;
            uint patch = math.hash(new int3((int2)math.floor(fp / 12f), (int)(ctx.SeedOffset.x * 31f)));
            byte variant = kind == Flower
                ? (byte)((v % 4 == 0 ? v : patch) % Flowers)
                : (byte)(v % (kind == Tuft ? Tufts : Sprouts));
            plant = new GroundPlant { Cell = new int3(column.x, c.Surface + 1, column.y), Kind = kind, Variant = variant };
            return true;
        }

        /// <summary>Is a plant's ground still grass with nothing on it (not built on, dug or tilled)?</summary>
        public static bool Standing(ref VoxelReader reader, int3 cell)
        {
            if (!reader.IsLoaded(cell)) return false;
            ushort ground = reader.Block(cell - new int3(0, 1, 0));
            return (ground == BlockIds.Grass || ground == BlockIds.GrassDark || ground == BlockIds.ColdGrass)
                && reader.Block(cell) == BlockIds.Air;
        }
    }

    /// <summary>The ground plants of a rectangle of columns, in parallel under Burst.</summary>
    [BurstCompile]
    public struct GroundCoverScanJob : IJobParallelFor
    {
        public int Width;
        public int2 Min;
        [ReadOnly] public TerrainContext Context;
        [WriteOnly] public NativeArray<GroundPlant> Plants;
        [WriteOnly] public NativeArray<bool> Found;

        public void Execute(int i)
        {
            Found[i] = GroundCover.TryPlant(Min + new int2(i % Width, i / Width), Context, out GroundPlant plant);
            Plants[i] = plant;
        }

        /// <summary>Plants in the columns from min to max (inclusive).</summary>
        public static System.Collections.Generic.List<GroundPlant> Scan(in TerrainContext ctx, int2 min, int2 max)
        {
            int2 size = max - min + 1;
            int count = size.x * size.y;
            var plants = new NativeArray<GroundPlant>(count, Allocator.TempJob);
            var found = new NativeArray<bool>(count, Allocator.TempJob);
            TerrainContext withSites = ctx.WithSites(min, max, Allocator.TempJob);
            new GroundCoverScanJob { Width = size.x, Min = min, Context = withSites, Plants = plants, Found = found }
                .Schedule(count, 64).Complete();
            withSites.Sites.Dispose();
            var list = new System.Collections.Generic.List<GroundPlant>();
            for (int i = 0; i < count; i++)
                if (found[i]) list.Add(plants[i]);
            plants.Dispose();
            found.Dispose();
            return list;
        }
    }
}
