using Unity.Mathematics;

namespace Hearth.Voxels
{
    /// <summary>What a player can learn about a stretch of land before settling there.</summary>
    public struct RegionRatings
    {
        public int2 Region;
        /// <summary>The biome of most of its dry land.</summary>
        public Biome Biome;
        /// <summary>Share of the region that is dry land (0 is open sea), 0..1.</summary>
        public float Land;
        /// <summary>Share of the region that is bare rock (mountain tops), 0..1.</summary>
        public float Rock;
        /// <summary>Wild animals, 0 (none in this region) to 5 (plenty here, but not where).</summary>
        public int Fauna;
        /// <summary>Ore in the ground, 0 (none in this region) to 5 (plenty here, but not where).</summary>
        public int Ores;
        /// <summary>Ore blocks of each kind found within reach (coal, copper, iron, gold).</summary>
        public int Coal, Copper, Iron, Gold;
        /// <summary>BASE-4: the place of the world plan its centre lies in (index into
        /// WorldMap.Plan), -1 for none; and that place's kind.</summary>
        public int Place;
        public PlaceKind PlaceKind;
    }

    /// <summary>
    /// The world cut into square regions, each rated for game and ore as the player picks where
    /// to plant the banner. A rating says how much there is in the whole region, not where it
    /// is. Trees are not rated: they can be seen.
    /// </summary>
    public static class Regions
    {
        /// <summary>Side of a region in voxels: 4 × 4 chunks.</summary>
        public const int Size = 64;
        public const int MaxRating = 5;
        const int Sample = 8;

        public static int2 Of(int2 voxel) => VoxelMath.FloorDiv(new int3(voxel.x, 0, voxel.y), new int3(Size)).xz;

        public static int2 Centre(int2 region) => region * Size + Size / 2;

        /// <summary>
        /// Rate a region from the terrain it holds. Ore: the region's lode, the very value that
        /// sets how many veins its rock holds (<see cref="Geology.Richness"/>), a little higher
        /// where bare rock and high cliffs put more of it within reach. Animals do not exist in
        /// the world data yet (the wildlife is client-side scenery), so game mixes what the land
        /// offers (open meadows and woods) with a deterministic value per region drawn from the
        /// world seed; when herds are generated, count them here instead.
        /// </summary>
        public static RegionRatings Rate(int2 region, in TerrainContext ctx, ulong seed)
        {
            int2 origin = region * Size;
            int samples = 0, land = 0, rocky = 0;
            float habitat = 0f;
            int lo = int.MaxValue, hi = int.MinValue;
            var biomes = new int3();
            for (int z = Sample / 2; z < Size; z += Sample)
            for (int x = Sample / 2; x < Size; x += Sample)
            {
                TerrainColumn c = TerrainGenerator.Column(origin.x + x, origin.y + z, ctx);
                samples++;
                if (c.HasWater) continue;
                land++;
                lo = math.min(lo, c.Surface);
                hi = math.max(hi, c.Surface);
                if (c.Rocky) { rocky++; continue; }
                biomes[(int)c.Biome]++;
                habitat += c.Biome switch { Biome.Temperate => 1f, Biome.Cold => 0.6f, _ => 0.15f };
            }

            int trees = 0, cells = 0;
            int2 firstCell = origin / Flora.Grid, lastCell = (origin + Size - 1) / Flora.Grid;
            for (int z = firstCell.y; z <= lastCell.y; z++)
            for (int x = firstCell.x; x <= lastCell.x; x++)
            {
                cells++;
                if (Flora.TryTreeAlone(new int2(x, z), ctx, out _)) trees++; // how wooded: neighbours aside
            }

            int place = PlaceOf(region, ctx.Map);
            var r = new RegionRatings
            {
                Region = region,
                Place = place,
                PlaceKind = place >= 0 ? ctx.Map.Plan[place].Kind : default,
                Land = land / (float)samples,
                Rock = rocky / (float)samples,
                Biome = biomes.y > biomes.x && biomes.y >= biomes.z ? Biome.Desert
                    : biomes.z > biomes.x ? Biome.Cold : Biome.Temperate,
            };
            if (land == 0) return r; // open sea: nothing to hunt or dig

            // Game: grazing land, better with some woods for cover.
            float cover = math.saturate(trees / (float)cells * 3f);
            float game = Hash01(seed, region, 1);
            float fauna = habitat / samples * (0.55f + 0.45f * cover) * (0.35f + game);
            r.Fauna = game < 0.1f ? 0 : math.clamp((int)math.round(fauna * MaxRating), 0, MaxRating);
            // Garantias (22/12): o maciço gelado sempre tem cabra-montês e lebre-das-neves (a pele grossa do
            // casaco), mesmo sendo quase todo de rocha.
            if (OnMassif(region, ctx.Map)) r.Fauna = math.max(r.Fauna, MassifFauna);

            // Ore: what the veins within reach actually hold (a sparse sample of them).
            int4 found = Geology.Sample(origin, Size, ctx);
            r.Coal = found.x; r.Copper = found.y; r.Iron = found.z; r.Gold = found.w;
            int total = math.csum(found);
            float ores = total == 0 ? 0f : r.Land * (1f - math.exp(-total / 14f));
            r.Ores = total == 0 ? 0 : math.clamp((int)math.ceil(ores * MaxRating), 1, MaxRating);
            return r;
        }

        /// <summary>A nota de caça mínima das regiões do maciço gelado.</summary>
        public const int MassifFauna = 2;

        static bool OnMassif(int2 region, in WorldMap map) =>
            WorldPlan.TryFind(map.Plan, PlaceKind.FrozenMassif, out PlanPlace massif) && math.distance(Centre(region), massif.Centre) <= massif.Radius;

        /// <summary>The place of the world plan a region belongs to (its centre inside the place's
        /// radius, the nearest centre if two hold it); -1 for none, as in a world without a plan.</summary>
        public static int PlaceOf(int2 region, in WorldMap map) => WorldPlan.PlaceAt(Centre(region), map.Plan);

        /// <summary>A value in [0, 1) fixed by the world seed, the region and what it is for.</summary>
        static float Hash01(ulong seed, int2 region, uint salt)
        {
            uint h = math.hash(new uint4((uint)seed, (uint)(seed >> 32) ^ salt * 0x9E3779B9u, (uint)region.x, (uint)region.y));
            return (h >> 8) * (1f / (1 << 24));
        }
    }
}
