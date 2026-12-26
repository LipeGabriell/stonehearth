using Unity.Collections;
using Unity.Mathematics;

namespace Hearth.Voxels
{
    /// <summary>
    /// Ore in the rock, Stonehearth style: chunky veins of one flat colour, made of 2x2x2 blocks
    /// on an even grid. Space is cut into cells of <see cref="Cell"/> voxels; a cell holds at most
    /// one vein, a short walk of blocks that may spill a little into the cells around it. The kind
    /// of ore depends on depth under the ground (coal in the cliffs, copper just below, iron
    /// deeper, gold deep down)
    /// and how many veins there are on the region's richness, which is what the region ratings
    /// show before settling. Ore only ever replaces rock: never soil, sand, air or bedrock.
    /// Deterministic per seed, like the rest of the terrain.
    /// </summary>
    public static class Geology
    {
        /// <summary>Side of a vein cell, in voxels.</summary>
        public const int Cell = 8;
        /// <summary>Ore comes in cubes of this side, aligned to it.</summary>
        public const int Grain = 2;
        /// <summary>How far a vein can reach out of its own cell.</summary>
        const int Spill = 6;
        const int MaxBlocks = 8;

        public static bool IsHostRock(ushort block) =>
            block == BlockIds.Stone || block == BlockIds.StoneDark || block == BlockIds.Sandstone || block == BlockIds.SandstoneDark;

        /// <summary>Rarer ore wins where two veins meet.</summary>
        static int Rank(ushort ore) => ore == 0 ? 0 : ore - BlockIds.Coal + 1;

        /// <summary>How rich in ore a region is, 0..1, fixed by the seed: the value its rating shows.</summary>
        public static float Lode(int2 region, in TerrainContext ctx)
        {
            uint h = math.hash(new uint4(math.asuint(ctx.SeedOffset), (uint)region.x, (uint)region.y) ^ 0x0E5D0E5Du);
            return (h >> 8) * (1f / (1 << 24));
        }

        /// <summary>Ore richness around a point, 0.25 (poor) to 1.75 (rich): the regions' lodes,
        /// blended between their centres so veins thin out gradually rather than at a border.</summary>
        public static float Richness(float2 p, in TerrainContext ctx)
        {
            float2 g = p / Regions.Size - 0.5f;
            int2 r = (int2)math.floor(g);
            float2 f = g - r;
            float lode = math.lerp(
                math.lerp(Lode(r, ctx), Lode(r + new int2(1, 0), ctx), f.x),
                math.lerp(Lode(r + new int2(0, 1), ctx), Lode(r + new int2(1, 1), ctx), f.x), f.y);
            return 0.25f + 1.5f * lode;
        }

        /// <summary>0 below a, rising to 1 at b, 1 until c, falling to 0 at d.</summary>
        static float Band(float y, float a, float b, float c, float d) =>
            math.saturate((y - a) / (b - a)) * math.saturate((d - y) / (d - c));

        /// <summary>Chance that a vein cell holds each ore, before richness, by its depth under
        /// the ground (negative: up in a mountain or cliff above the smoothed ground). Coal shows
        /// in the cliffs, copper a little below the ground, iron some twenty blocks down, gold
        /// fifty. Prototype values.</summary>
        static float4 Chances(float depth) => new float4(
            0.34f * Band(depth, -30f, -15f, 12f, 28f),   // coal
            0.22f * Band(depth, -12f, 2f, 30f, 45f),     // copper
            0.22f * Band(depth, 8f, 22f, 60f, 80f),      // iron
            0.08f * Band(depth, 30f, 50f, 200f, 260f));  // gold

        /// <summary>Tin (with copper, a little deeper) and silver (deep, between iron and gold).</summary>
        static float2 RareChances(float depth) => new float2(
            0.14f * Band(depth, -6f, 6f, 32f, 46f),      // tin
            0.07f * Band(depth, 22f, 36f, 80f, 110f));   // silver

        /// <summary>The vein of one cell, if it has one: its ore and the corners of its blocks.</summary>
        static bool Vein(int3 cell, in TerrainContext ctx, out ushort ore, ref FixedList128Bytes<int3> blocks)
        {
            ore = 0;
            blocks.Clear();
            uint h = math.hash(new uint4((uint)cell.x, (uint)cell.y, (uint)cell.z, math.hash(math.asuint(ctx.SeedOffset)) ^ 0x0BE5A1Du));
            var random = Random.CreateFromIndex(h);
            int3 corner = cell * Cell;
            float2 centre = new float2(corner.x, corner.z) + Cell * 0.5f;
            // Depth under the world map's smoothed ground: the terraces are cut from it, so it
            // follows the land without the cost of the real surface.
            float depth = ctx.Map.HeightAt(centre) - (corner.y + Cell * 0.5f);
            float richness = 0.60f * Richness(centre, ctx);
            float4 chances = Chances(depth) * richness;
            float2 rare = RareChances(depth) * richness;
            // H4-3: no maciço gelado, a prata está à flor da terra (de 8 blocos, não de 36).
            if (FrozenMassif.Inside(centre, ctx.Map))
                rare.y = math.max(rare.y, 0.07f * richness * Band(depth, MassifRules.ShallowSilver - 4f, MassifRules.ShallowSilver, 80f, 110f));
            float total = math.csum(chances) + math.csum(rare);
            if (total > 0.95f) { chances *= 0.95f / total; rare *= 0.95f / total; }
            float u = random.NextFloat();
            int kind = -1;
            for (int i = 0; i < 6 && kind < 0; i++)
            {
                float c = i < 4 ? chances[i] : rare[i - 4];
                if (u < c) kind = i;
                else u -= c;
            }
            if (kind < 0) return false;
            ore = kind < 4 ? (ushort)(BlockIds.Coal + kind) : kind == 4 ? BlockIds.Tin : BlockIds.Silver;

            int count = kind switch
            {
                0 => random.NextInt(2, 5),  // coal: long, flat seams
                3 => random.NextInt(1, 3),  // gold: a nugget or two
                5 => random.NextInt(1, 4),  // silver: a small pocket
                _ => random.NextInt(2, 4),
            };
            int3 lo = corner - Spill, hi = corner + Cell - Grain + Spill;
            int3 at = corner + random.NextInt3(0, Cell / Grain) * Grain;
            int along = random.NextBool() ? 0 : 2; // a seam's main direction: x or z
            blocks.Add(at);
            for (int i = 1; i < count && blocks.Length < MaxBlocks; i++)
            {
                int axis;
                float pick = random.NextFloat();
                if (kind == 0) axis = pick < 0.7f ? along : pick < 0.92f ? 2 - along : 1;
                else axis = pick < 0.35f ? 0 : pick < 0.7f ? 2 : 1;
                int3 step = int3.zero;
                step[axis] = random.NextBool() ? Grain : -Grain;
                int3 next = math.clamp(at + step, lo, hi);
                if (next.Equals(at)) continue;
                at = next;
                blocks.Add(at);
            }
            return true;
        }

        /// <summary>
        /// The ore within reach in a square of the world: the veins of every other cell column, from
        /// a little above the highest ground down to Reach below it, counted in ore blocks per kind
        /// (x coal, y copper, z iron, w gold). Deterministic; what the region's ore rating measures.
        /// </summary>
        public static int4 Sample(int2 origin, int size, in TerrainContext ctx)
        {
            var counts = new int4();
            var blocks = new FixedList128Bytes<int3>();
            int first = VoxelMath.FloorDiv(new int3(origin.x, 0, origin.y), new int3(Cell)).x;
            int firstZ = VoxelMath.FloorDiv(new int3(origin.x, 0, origin.y), new int3(Cell)).z;
            int cells = size / Cell;
            for (int cz = 0; cz < cells; cz += 2)
            for (int cx = 0; cx < cells; cx += 2)
            {
                int2 column = new int2((first + cx) * Cell + Cell / 2, (firstZ + cz) * Cell + Cell / 2);
                int top = (int)math.floor(ctx.Map.HeightAt(new float2(column))) + Cell;
                int bottomCell = VoxelMath.FloorDiv(new int3(0, top - Reach, 0), new int3(Cell)).y;
                int topCell = VoxelMath.FloorDiv(new int3(0, top, 0), new int3(Cell)).y;
                for (int cy = bottomCell; cy <= topCell; cy++)
                {
                    if (!Vein(new int3(first + cx, cy, firstZ + cz), ctx, out ushort ore, ref blocks)) continue;
                    int n = blocks.Length;
                    if (ore == BlockIds.Coal) counts.x += n;
                    else if (ore == BlockIds.Copper || ore == BlockIds.Tin) counts.y += n;   // copper and tin come together
                    else if (ore == BlockIds.Iron) counts.z += n;
                    else counts.w += n;                                                    // gold and silver
                }
            }
            return counts;
        }

        /// <summary>Os blocos de minério dos veios de uma coluna de células, do chão até tantos blocos de
        /// fundo, somados por tipo (carvão, cobre, ferro, ouro, estanho, prata): a conta das garantias.</summary>
        public static void CountColumn(int2 cell, int reach, in TerrainContext ctx, NativeArray<int> kinds)
        {
            var blocks = new FixedList128Bytes<int3>();
            float ground = ctx.Map.HeightAt(((float2)cell + 0.5f) * Cell);
            int top = (int)math.floor(ground / Cell), bottom = (int)math.floor((ground - reach) / Cell);
            for (int y = bottom; y <= top; y++)
            {
                if (!Vein(new int3(cell.x, y, cell.y), ctx, out ushort ore, ref blocks)) continue;
                int kind = ore == BlockIds.Tin ? 4 : ore == BlockIds.Silver ? 5 : ore - BlockIds.Coal;
                kinds[kind] += blocks.Length;
            }
        }

        /// <summary>How deep below the ground the ore rating looks (what miners reach in a game).</summary>
        public const int Reach = 48;

        /// <summary>The ore at one voxel if it is rock (0 for none). Checks the veins of the cells
        /// around it: fine for a few voxels; generation stamps whole subchunks instead.</summary>
        public static ushort OreAt(int3 voxel, in TerrainContext ctx)
        {
            int3 cell = VoxelMath.FloorDiv(voxel, new int3(Cell));
            var blocks = new FixedList128Bytes<int3>();
            ushort best = 0;
            for (int dz = -1; dz <= 1; dz++)
            for (int dy = -1; dy <= 1; dy++)
            for (int dx = -1; dx <= 1; dx++)
            {
                if (!Vein(cell + new int3(dx, dy, dz), ctx, out ushort ore, ref blocks) || Rank(ore) <= Rank(best)) continue;
                for (int b = 0; b < blocks.Length; b++)
                {
                    if (math.all(voxel >= blocks[b]) && math.all(voxel < blocks[b] + Grain))
                    {
                        best = ore;
                        break;
                    }
                }
            }
            return best;
        }

        /// <summary>Stamp the ore of every vein reaching into a box (origin, size) into a local array
        /// of that box (x fastest, then y, then z, like a subchunk); 0 where there is none.</summary>
        public static void Stamp(NativeArray<ushort> ore, int3 origin, int3 size, in TerrainContext ctx)
        {
            int3 first = VoxelMath.FloorDiv(origin - Spill - Grain, new int3(Cell));
            int3 last = VoxelMath.FloorDiv(origin + size - 1 + Spill, new int3(Cell));
            var blocks = new FixedList128Bytes<int3>();
            for (int cz = first.z; cz <= last.z; cz++)
            for (int cy = first.y; cy <= last.y; cy++)
            for (int cx = first.x; cx <= last.x; cx++)
            {
                if (!Vein(new int3(cx, cy, cz), ctx, out ushort kind, ref blocks)) continue;
                for (int b = 0; b < blocks.Length; b++)
                {
                    int3 lo = math.max(blocks[b], origin) - origin;
                    int3 hi = math.min(blocks[b] + Grain, origin + size) - origin;
                    for (int z = lo.z; z < hi.z; z++)
                    for (int y = lo.y; y < hi.y; y++)
                    for (int x = lo.x; x < hi.x; x++)
                    {
                        int i = VoxelMath.LocalIndex(new int3(x, y, z), size);
                        if (Rank(kind) > Rank(ore[i])) ore[i] = kind;
                    }
                }
            }
        }
    }
}
