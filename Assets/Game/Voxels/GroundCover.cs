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
        /// <summary>Generator 17's riverside plants: reeds and cattails at the water's edge and in the
        /// shallows, ferns in the riverside woods, lily pads floating on the water.</summary>
        public const byte Reed = 3, Fern = 4, LilyPad = 5;
        public const int Tufts = 3, Flowers = 5, Sprouts = 2, Reeds = 3, Ferns = 2, LilyPads = 2;

        public static bool TryPlant(int2 column, in TerrainContext ctx, out GroundPlant plant)
        {
            if (TerrainGenerator.Ecosystem(ctx.Map.Version)) return TryPlantByTheRiver(column, ctx, out plant);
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
            if (c.HasWater || c.Rocky || c.Biome == Biome.Desert) return false;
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

        /// <summary>
        /// Generator 17: the ground's plants follow a logic, as an ecosystem would.
        /// - Grass grows in clumps (a fine noise gathers it), thick in damp meadows and by the water,
        ///   thin on dry high ground, little in the shade of the woods (the same field the trees
        ///   grow thick in).
        /// - Ferns live in that shade and on the shaded river banks.
        /// - Flowers bloom in meadow patches out in the open, one colour to a patch with a few
        ///   strays, and more of them close to the water.
        /// - Reeds and cattails line the water's edge and stand in the shallows; lily pads float
        ///   further out. Nothing grows on rocks or on the beaches' sand.
        /// Places come from a mixing hash: the plain vector hash put them in diagonal rows.
        /// </summary>
        static bool TryPlantByTheRiver(int2 column, in TerrainContext ctx, out GroundPlant plant)
        {
            plant = default;
            uint h = TerrainGenerator.Mix(math.hash(new int4(column, (int)(ctx.SeedOffset.x * 977f), (int)(ctx.SeedOffset.y * 613f) ^ 0x6C0E)));
            float r = (h & 0xFFFFFF) / (float)0x1000000;
            if (r >= 0.5f) return false; // most columns hold nothing: skip the ground look-up
            TerrainColumn c = TerrainGenerator.Column(column.x, column.y, ctx);
            if (c.Rocky || c.Boulder || c.Biome == Biome.Desert) return false;
            float wet = c.Riparian / 255f;
            uint v = TerrainGenerator.Mix(h ^ 0x9E3779B9u) >> 8;
            byte kind;
            int y = c.Surface + 1;
            float2 fp = column;
            if (c.HasWater)
            {
                // Only rivers' (not the sea's) shallows: reeds near the bank, pads further out.
                if (c.WaterTop <= WorldMap.SeaWaterTop || c.Riparian == 0) return false;
                if (r < 0.16f && c.WaterTop - c.Surface == TerrainGenerator.RiverWaterDepth) kind = Reed;
                else if (r < 0.2f) { kind = LilyPad; y = c.WaterTop + 1; }
                else return false;
            }
            else if (c.Beach) return false;
            else
            {
                float woods = noise.snoise(fp * 0.012f + ctx.SeedOffset * 2.3f + 91.7f);   // Flora's forest field
                float shade = math.saturate((woods - 0.2f) / 0.4f);
                float meadow = math.saturate((noise.snoise(fp * 0.045f + ctx.SeedOffset * 3.1f + 17.3f) - 0.2f) / 0.5f) * (1f - shade);
                float clump = noise.snoise(fp * 0.21f + ctx.SeedOffset * 5.7f + 3.3f) > 0.05f ? 1.6f : 0.3f;
                float dry = math.saturate((c.Surface - 12f) / 50f) * (1f - wet);
                if (c.Biome == Biome.Cold)
                {
                    if (r < (0.03f + 0.08f * wet) * clump) kind = Tuft; else return false;
                }
                else
                {
                    float reed = wet > 0.82f ? 0.14f : 0f;                                  // right at the bank
                    float fern = 0.07f * shade + (wet > 0.3f && wet < 0.85f ? 0.05f * wet : 0f);
                    float flower = 0.09f * meadow + 0.025f * wet;
                    float tuft = (0.05f + 0.22f * wet + 0.1f * meadow) * clump * (1f - 0.65f * dry) * (1f - 0.6f * shade);
                    if (r < reed) kind = Reed;
                    else if (r < reed + fern) kind = Fern;
                    else if (r < reed + fern + flower) kind = Flower;
                    else if (r < reed + fern + flower + tuft) kind = Tuft;
                    else if (r < reed + fern + flower + tuft + 0.004f) kind = Sprout;
                    else return false;
                }
            }
            uint patch = TerrainGenerator.Mix(math.hash(new int3((int2)math.floor(fp / 14f), (int)(ctx.SeedOffset.x * 31f))));
            byte variant = kind switch
            {
                Flower => (byte)((v % 6 == 0 ? v : patch) % Flowers), // one colour to a patch, a few strays
                Reed => (byte)(v % Reeds),
                Fern => (byte)(v % Ferns),
                LilyPad => (byte)(v % LilyPads),
                Sprout => (byte)(v % Sprouts),
                _ => (byte)(v % Tufts),
            };
            plant = new GroundPlant { Cell = new int3(column.x, y, column.y), Kind = kind, Variant = variant };
            return true;
        }

        /// <summary>Is a plant still where it grew: a land plant's ground still grass with nothing
        /// on it (not built on, dug or tilled); a reed in the shallows still on the river bed under
        /// water; a lily pad still floating on water.</summary>
        public static bool Standing(ref VoxelReader reader, in GroundPlant plant)
        {
            int3 cell = plant.Cell;
            if (plant.Kind == LilyPad)
                return reader.IsLoaded(cell) && reader.Block(cell) == BlockIds.Air && reader.Water(cell - new int3(0, 1, 0)) > 0 && reader.Water(cell) == 0;
            if (plant.Kind == Reed)
            {
                if (!reader.IsLoaded(cell) || reader.Block(cell) != BlockIds.Air) return false;
                ushort under = reader.Block(cell - new int3(0, 1, 0));
                return under == BlockIds.Grass || under == BlockIds.GrassDark || under == BlockIds.Sand || under == BlockIds.SandDark || under == BlockIds.Clay;
            }
            return Standing(ref reader, cell);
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
