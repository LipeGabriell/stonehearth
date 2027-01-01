using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;

namespace Hearth.Voxels
{
    public enum Biome : byte
    {
        Temperate = 0,
        Desert = 1,
        Cold = 2,
    }

    /// <summary>Everything the generator decides once per voxel column.</summary>
    public struct TerrainColumn
    {
        public int Surface;
        public Biome Biome;
        /// <summary>High ground where bare rock shows instead of soil, like a mountain top.</summary>
        public bool Rocky;
        /// <summary>Its soil is clay (a river bank or the shore).</summary>
        public bool Clay;
        /// <summary>Darker ground patch, so large flat areas are not a single colour.</summary>
        public bool Patch;
        /// <summary>Floor of a cave under the surface: the solid voxel a villager stands on.</summary>
        public int CaveFloor;
        /// <summary>Open height above <see cref="CaveFloor"/> (air from CaveFloor+1 to
        /// CaveFloor+CaveHeight); 0 when the column has no cave.</summary>
        public int CaveHeight;

        /// <summary>Top of the water standing on this column (sea or river): water fills
        /// Surface+1..WaterTop. At or below Surface when the column is dry.</summary>
        public int WaterTop;
        /// <summary>Generator 17: its levels come in half steps above MountainBase (see TerrainGenerator.LevelHeight).</summary>
        public bool Fine;
        /// <summary>Generator 17: high on a mountain, snow on top.</summary>
        public bool SnowCap;
        /// <summary>Generator 17: how close to a river it is, 255 at the water's edge down to 0 at
        /// the edge of the riverside strip (TerrainGenerator.RiparianWidth): lusher, wooded, reedy.</summary>
        public byte Riparian;
        /// <summary>Generator 17: a river bank of sand and gravel.</summary>
        public bool Beach;
        /// <summary>Generator 17: a rock stands here (in a river, or a boulder on its shore).</summary>
        public bool Boulder;
        /// <summary>How many voxels of that rock stand above the ground (the river bed) under it.</summary>
        public byte RockHeight;

        /// <summary>Water standing in the cave: CaveFloor+1..CaveWaterTop (none at or below the floor).</summary>
        public int CaveWaterTop;
        /// <summary>What the cave span is (Karst): 0 none or a feature's, 1 a cavern, 2 a tunnel,
        /// 3 a skylight's floor (open to the sky).</summary>
        public byte CaveKind;

        /// <summary>H4-1: o vão da camada profunda (DeepKarst), à parte do de cima: chão, altura
        /// livre, água do lago, o que é (1 salão, 2 túnel ou fenda) e o salão (-1: nenhum).</summary>
        public int DeepFloor;
        public int DeepHeight;
        public int DeepWaterTop;
        public byte DeepKind;
        public int DeepHall;

        /// <summary>H4-6: o vulcão nesta coluna (VolcanoShape: 0 fora, 1 o anel de cinza, 2 o cone, 3 a
        /// cratera) e de onde para cima o chão é basalto.</summary>
        public byte Volcano;
        public int ConeFrom;
        /// <summary>H4-5: chão de musgo (dentro da floresta ancestral).</summary>
        public bool Mossy;
        /// <summary>H4-4: o pântano nesta coluna (SwampGround: lama, poça ou ilhota), a turfa sob a lama, e a mancha.</summary>
        public byte Swamp;
        public byte Peat;
        public bool Blight;
        /// <summary>H4-7: o surto passou por aqui: as árvores ficaram sem folhas (madeira morta).</summary>
        public bool Bare;
        /// <summary>Uma estrada ou trilha do mundo novo.</summary>
        public bool Road;

        public bool HasDeep => DeepHeight > 0;
        public bool HasDeepWater => HasDeep && DeepWaterTop > DeepFloor;
        public bool InDeep(int y) => y > DeepFloor && y <= DeepFloor + DeepHeight;

        public bool HasCave => CaveHeight > 0;
        public bool HasCaveWater => HasCave && CaveWaterTop > CaveFloor;
        public bool HasWater => WaterTop > Surface;

        /// <summary>Highest voxel that is not air: the water surface if any, else the ground.</summary>
        public int TopHeight => math.max(Surface, WaterTop);

        /// <summary>Lowest ground a villager can stand on in this column: the cave floor if
        /// there is a cave, otherwise the surface.</summary>
        public int LowestFloor => math.min(HasCave ? math.min(Surface, CaveFloor) : Surface, HasDeep ? DeepFloor : int.MaxValue);
    }

    /// <summary>Terrain features that sit on a cliff line and change how two levels meet.</summary>
    public enum FeatureKind : byte
    {
        /// <summary>A notch cut into the plateau: the whole area drops to the lower level, with a
        /// flat floor and cliffs around, as if a hole had been opened in the mountain.</summary>
        Valley = 1,
        /// <summary>The same cut but only in the bottom layers: the rock above stays as a roof. A
        /// tunnel runs into the mountain at the lower level and ends in a chamber, from which
        /// passages branch off into the rock, some ending in more chambers.</summary>
        CaveMouth = 2,
        /// <summary>A cave system under the ground with no mouth of its own: a big hall and
        /// passages around it, found by digging or where a passage runs out at the foot of a
        /// cliff.</summary>
        Cavern = 3,
    }

    /// <summary>One passage of a cave network: a meandering tunnel on a flat floor from A to B,
    /// optionally ending in a round chamber.</summary>
    public struct CavePassage
    {
        public float2 A, B;
        public float HalfWidth;
        public float Height;
        /// <summary>Radius of the chamber at B; 0 for none (the passage ends in a rounded cap).</summary>
        public float EndRadius;
        public float EndHeight;
        /// <summary>Noise offset, so passages meander differently.</summary>
        public float Wiggle;

        /// <summary>How far the passage swings sideways: none at its ends, so passages always meet
        /// their chambers and each other exactly.</summary>
        public const float Meander = 3f;

        /// <summary>Open height above the floor at a column centre c; 0 outside the passage.</summary>
        public float TopAt(float2 c)
        {
            float reach = HalfWidth + Meander + EndRadius + 1f;
            if (math.any(c < math.min(A, B) - reach) || math.any(c > math.max(A, B) + reach))
                return 0f;
            float top = 0f;
            float2 ab = B - A;
            float length = math.length(ab);
            float2 dir = ab / length;
            float along = math.dot(c - A, dir);
            if (along >= 0f && along <= length)
            {
                float t = along / length;
                float meander = noise.snoise(new float2(along * 0.05f, Wiggle)) * Meander * math.sin(math.PI * t);
                float side = (math.dot(c - A, new float2(-dir.y, dir.x)) - meander) / HalfWidth;
                if (math.abs(side) < 1f) top = Height * math.sqrt(1f - side * side);
            }
            // The end: a chamber, or a cap as wide as the passage.
            float radius = EndRadius > 0f ? EndRadius : HalfWidth;
            float height = EndRadius > 0f ? EndHeight : Height;
            float r = math.distance(c, B) / radius;
            if (r < 1f) top = math.max(top, height * math.sqrt(1f - r * r));
            return top;
        }
    }

    /// <summary>One feature, anchored on a real cliff wall and oriented across it.</summary>
    public struct FeatureSite
    {
        /// <summary>False for a cell without a feature.</summary>
        public bool Exists;
        /// <summary>Point on the wall the feature crosses: the boundary between the last column
        /// of the lower level and the first column of the plateau.</summary>
        public float2 Anchor;
        /// <summary>Axis-aligned unit vector pointing uphill, perpendicular to the wall.</summary>
        public float2 Uphill;
        public FeatureKind Kind;
        /// <summary>Height of the level below the cliff, and of the plateau above it.</summary>
        public int LowerLevel;
        public int UpperLevel;
        /// <summary>Valley: how deep the notch cuts into the plateau. Cave: tunnel length.</summary>
        public float Length;
        /// <summary>Valley: half width of its mouth. Cave: half the tunnel width.</summary>
        public float HalfWidth;
        /// <summary>Valley only: half width of the narrower inner part.</summary>
        public float InnerHalfWidth;
        /// <summary>Cave only: tunnel clearance, chamber radius and chamber clearance, in voxels.</summary>
        public float TunnelHeight;
        public float ChamberRadius;
        public float ChamberHeight;
        /// <summary>Per-site noise offset, so tunnels meander differently.</summary>
        public float Wiggle;
        /// <summary>Cave mouth and cavern: the passages branching off the chamber, all on the same
        /// floor (<see cref="LowerLevel"/>).</summary>
        public FixedList512Bytes<CavePassage> Passages;

        public float2 Across => new float2(-Uphill.y, Uphill.x);

        /// <summary>Centre of the main chamber, in world x, z: where the passages start.</summary>
        public float2 ChamberCentre => Kind == FeatureKind.Cavern ? Anchor : Anchor + Uphill * Length + Across * TunnelOffset(Length);

        /// <summary>Cave only: sideways offset of the tunnel axis at distance u from the anchor.</summary>
        public float TunnelOffset(float u) => noise.snoise(new float2(u * 0.05f, Wiggle)) * 4f;
    }

    /// <summary>
    /// Deterministic terrain. Every voxel depends only on the seed, the generator version and its
    /// own world coordinates, never on which subchunks were generated before, so borders always
    /// match whatever order subchunks load in.
    ///
    /// Version 12, in the Stonehearth spirit:
    /// - Macro shape: a WorldMap computed once per world (sea on one coast, drainage, stream-power
    ///   and hillslope erosion) gives the height the terraces are cut from, so valleys follow
    ///   where water runs. Rivers are channels along the map's drainage, stepping down at
    ///   cliffs as waterfalls, ending in the sea. Water is a static block for now.
    /// - Shape: wide flat terraces separated by hard cliffs averaging 12.5 voxels (five 2.5-voxel
    ///   villagers); climbing between levels always needs stairs. No natural slopes or ramps:
    ///   smooth one-voxel slopes, stepped slopes, ramps and landslides were all tried and rejected.
    /// - Cliff walls are smooth: each wall runs along an axis, straight for at least WallRun
    ///   cells of WallGrain voxels before it may fold, cleaned by a 3x3 majority filter, plus big
    ///   bays and spurs from EdgeWarp. Every wall shows the same rock pattern: light at the bottom and under the
    ///   topsoil, dark in the middle.
    /// - Features, placed sparsely (at most one per <see cref="FeatureCellSize"/> cell): on real
    ///   cliff walls, valleys (a notch with straight walls where the area drops to the lower
    ///   level, flat floor) and cave mouths (the same cut only in the bottom layers, with a roof,
    ///   leading through a tunnel to a chamber, from which passages branch into the rock); in
    ///   cells without one, sometimes a cavern deep below (a hall and passages, no mouth).
    /// - Geology: ore veins in the rock, kind by depth (<see cref="Geology"/>).
    /// - Colour: ground is painted by biome (temperate, desert, cold), from large temperature and
    ///   humidity fields, with temperature dropping with altitude. The highest levels show bare
    ///   rock. Cliff faces show horizontal rock bands; flat ground has darker patches.
    ///
    /// Version 16: rivers follow the terraces. Streams are born up in the hills (a smaller
    /// drainage makes a river), and each runs at the level of the ground it crosses, never back
    /// up: it steps down exactly where the ground does, so its waterfalls pour off the cliff edges.
    /// Banks at its level either side keep it from spilling, and a strip of valley floor beyond
    /// them keeps it out of slots between walls.
    /// TerrainPreview / the Hearth > Terrain menu exports a relief map for judging a seed.
    /// Lakes stand on flat ground away from the rivers (WorldMap.Lakes, LakeShape). Bump
    /// <see cref="CurrentVersion"/> whenever output for an existing seed changes.
    /// </summary>
    /// <summary>How the land is shaped. Terraces: flat levels and cliffs (Stonehearth). Natural:
    /// the relief's own outline, wide flats, risers climbed in steps of two and cliffs only where
    /// it is steep; Highlands ("Platôs amplos", the game's default on the menu, F-021 of 22/12):
    /// the same with wider plateaus. Rivers, lakes, woods and animals are the same.</summary>
    public static class TerrainStyles
    {
        public const byte Terraces = 0, Natural = 1, Highlands = 2;
        /// <summary>A geração nova (Geo): o mundo feito por erosão, gravado bloco a bloco.</summary>
        public const byte Geo = 3;
        public static bool UsesNaturalLevels(byte style) => style == Natural || style == Highlands || style == Geo;
        public static string Name(byte style) => style switch
        {
            Natural => "Natural",
            Highlands => "Platôs amplos",
            Geo => "Vales e rios",
            _ => "Patamares",
        };
    }

    public static class TerrainGenerator
    {
        /// <summary>21: the world plan (BASE-4) for the three sizes of 1 536 to 3 072 blocks; test
        /// worlds (any other width) come out as under 20. 23: a floresta ancestral (H4-5). 24: o maciço gelado (H4-3), o vulcão (H4-6) e a floresta juntos. 25: o pântano corrompido (H4-4).</summary>
        public const int CurrentVersion = 27; // garantias (22/12): deserto e frio postos pela planta, conta de tudo o que cada objetivo pede, conserto no lugar do "menos pior"

        /// <summary>Only the current generator: worlds saved by an older one are not kept (the
        /// game is not out yet; a world is made again).</summary>
        public static bool Supports(int version) => version == CurrentVersion;

        /// <summary>Where half steps begin (terrace level 2): below it, the wide 12.5-voxel levels
        /// of the lowlands, good to build on.</summary>
        public const int MountainBase = 25;

        /// <summary>Height of a level up a mountain: half a terrace step.</summary>
        public const float MountainStep = TerraceStep / 2f;

        /// <summary>Height of level k, with half steps above MountainBase when `fine`: 0, 12, 25,
        /// 31, 37, 43, 50, 56, ... (the lowland levels 37, 50, ... are still levels).</summary>
        public static int LevelHeight(int k, bool fine) =>
            !fine || k <= 2 ? TerraceLevel(k) : MountainBase + (int)math.floor((k - 2) * MountainStep);

        /// <summary>The level a smooth height falls in (its band), with half steps above
        /// MountainBase when `fine`: the continuous counterpart of LevelHeight.</summary>
        public static float LevelOf(float h, bool fine) =>
            !fine || h < MountainBase ? h / TerraceStep : 2f + (h - MountainBase) / MountainStep;

        /// <summary>Height of a map's level k (half steps if the map has mountains).</summary>
        public static int LevelHeight(int k, in WorldMap map) => TerrainStyles.UsesNaturalLevels(map.Style) ? k : LevelHeight(k, true);

        /// <summary>True if a surface height lies exactly on a level.</summary>
        public static bool IsLevel(int height, bool fine) => LevelHeight(StepIndex(height + 1, fine), fine) == height;

        /// <summary>Ground from which it is bare rock, and from which it is snow, on a mountain
        /// (generator 17): green foothills, grey slopes, white peaks.</summary>
        public const int MountainRockFrom = 56;
        public const int SnowCapFrom = 81;

        /// <summary>
        /// Generator 17's mountain ranges, added to the smooth height before erosion. They rise
        /// inland, away from the coast (`inland`: 0 at the shore, 1 at the far edge of the world),
        /// so a world climbs from its beaches to its peaks; a low-frequency field breaks them into
        /// massifs. Each is broad ridges (a ridged noise) with peaks along them, wide enough that
        /// their half-step ledges are a couple of wall grains each.
        /// </summary>
        public static float MountainHeight(float2 p, float2 seedOffset, float inland)
        {
            float range = noise.snoise(p * 0.0021f + seedOffset * 0.71f + 3.3f);
            float mask = math.saturate(math.smoothstep(-0.45f, 0.35f, range) * math.smoothstep(0.3f, 0.8f, inland) * 1.3f);
            if (mask <= 0f) return 0f;
            float2 warp = new float2(noise.snoise(p * 0.004f + seedOffset * 2.7f + 9.1f), noise.snoise(p * 0.004f + seedOffset * 3.1f + 2.9f)) * 30f;
            float2 q = p + warp;
            float ridge = 1f - math.abs(noise.snoise(q * 0.0034f + seedOffset * 1.37f + 11.1f));
            ridge = math.pow(math.saturate(ridge), 1.4f);
            float peaks = 0.65f + 0.35f * noise.snoise(q * 0.009f + seedOffset * 0.91f + 5.5f);
            return mask * ridge * peaks * 85f;
        }

        /// <summary>
        /// Average height of one terrace step, so of a typical cliff: 12.5 voxels, five times a
        /// 2.5-voxel villager. Levels sit at floor(k * 12.5), so steps alternate 12 and 13 voxels.
        /// </summary>
        public const float TerraceStep = 12.5f;

        /// <summary>Side of the grid cell that holds at most one feature: features are at least
        /// ~40% of this apart. Prototype value.</summary>
        public const int FeatureCellSize = 192;

        /// <summary>Chance that a cell has a feature on a wall (it also needs a cliff line nearby).</summary>
        public const float FeatureChance = 0.5f;

        /// <summary>Share of valleys among wall features; the rest are cave mouths.</summary>
        public const float ValleyShare = 0.45f;

        /// <summary>Least rock left above a cave, so its roof never becomes a paper-thin shell.</summary>
        public const int MinCaveRoof = 3;

        /// <summary>How far outside its cell a feature can reach; cells farther away are skipped.</summary>
        public const int FeatureReach = 128;

        /// <summary>How far from its candidate point a feature looks for the real wall.</summary>
        const int WallSearch = 48;

        /// <summary>Surface height from which ground is bare rock (terrace level 3).</summary>
        public const int RockyFromHeight = 37;

        /// <summary>Thickness of the light rock bands at the bottom and top of every cliff step;
        /// the middle of the step is dark.</summary>
        public const int EdgeBand = 3;

        const int SoilDepth = 3;

        /// <summary>Below this height a desert's sandstone gives way to ordinary stone.</summary>
        const int SandstoneBottom = -40;

        /// <summary>Per-seed noise offset. Kept small so float precision stays good far from the origin.</summary>
        public static float2 SeedOffset(ulong seed)
        {
            uint lo = (uint)seed;
            uint hi = (uint)(seed >> 32);
            uint a = math.hash(new uint2(lo, hi));
            uint b = math.hash(new uint3(lo, hi, 0x9E3779B9u));
            return new float2(a % 4096u, b % 4096u) * 0.25f;
        }

        /// <summary>Height of terrace level k: floor(k * 12.5), so ..., -13, 0, 12, 25, 37, 50, ...</summary>
        public static int TerraceLevel(int k) => (int)math.floor(k * TerraceStep);

        /// <summary>True if a surface height lies exactly on a terrace level.</summary>
        public static bool IsTerraceLevel(int height) => TerraceLevel((int)math.round(height / TerraceStep)) == height;

        /// <summary>
        /// The continuous height field everything is shaped from: broad features only, so terraces
        /// come out as wide plateaus rather than many small mesas. Spans several 12.5-voxel levels.
        /// </summary>
        public static float SmoothHeight(float2 p, float2 seedOffset)
        {
            // Warp the domain so cliff outlines wander instead of tracing clean noise contours.
            float2 warp = new float2(
                noise.snoise(p * 0.006f + seedOffset * 1.3f),
                noise.snoise(p * 0.006f + seedOffset * 1.9f + 31.7f)) * 22f;
            float2 q = p + warp;
            return 12f
                + noise.snoise(q * 0.0028f + seedOffset) * 42f
                + noise.snoise(q * 0.0075f + seedOffset * 2.1f) * 8f;
        }

        /// <summary>
        /// Broad horizontal displacement applied only where terrace levels are cut, so cliff
        /// outlines get large bays and spurs. Low frequency on purpose: big inlets, no small
        /// notches. Being a displacement (not added height), it never scatters islands over flat
        /// ground.
        /// </summary>
        public static float2 EdgeWarp(float2 p, float2 seedOffset)
        {
            return new float2(
                noise.snoise(p * 0.02f + seedOffset * 5.1f),
                noise.snoise(p * 0.02f + seedOffset * 5.3f + 17.3f)) * 10f;
        }

        /// <summary>
        /// Terraces are decided on a grid of this many voxels, so cliff walls run in long,
        /// straight, axis-aligned stretches instead of zig-zagging voxel by voxel.
        /// </summary>
        public const int WallGrain = 8;

        /// <summary>
        /// How many WallGrain cells a wall runs straight before it may fold: 6 x 8 = 48 voxels.
        /// </summary>
        public const int WallRun = 6;

        /// <summary>
        /// Terrace level index of one WallGrain cell. Each wall picks the axis it runs closest
        /// to (from the slope of the height field): along that axis the level is sampled once per
        /// WallRun cells, so the wall stays straight for that whole run and only folds between
        /// runs. Across the wall the sampling stays fine, so the wall still sits where the
        /// terrain puts it.
        /// </summary>
        static int RawTerraceIndex(int2 cell, in TerrainContext ctx)
        {
            float2 centre = ((float2)cell + 0.5f) * WallGrain;
            // The axis is chosen once per WallRun x WallRun block, so all cells of a block agree
            // and walls near 45 degrees do not flip between axes cell by cell.
            float2 block = (math.floor((float2)cell / WallRun) * WallRun + WallRun * 0.5f) * WallGrain;
            const float h = 12f;
            float2 slope = new float2(
                ctx.Map.HeightAt(block + new float2(h, 0)) - ctx.Map.HeightAt(block - new float2(h, 0)),
                ctx.Map.HeightAt(block + new float2(0, h)) - ctx.Map.HeightAt(block - new float2(0, h)));

            float2 sample = centre;
            if (math.abs(slope.y) >= math.abs(slope.x))
                sample.x = (math.floor(cell.x / (float)WallRun) * WallRun + WallRun * 0.5f) * WallGrain; // wall runs along x
            else
                sample.y = (math.floor(cell.y / (float)WallRun) * WallRun + WallRun * 0.5f) * WallGrain; // wall runs along z
            return (int)math.floor(LevelOf(ctx.Map.HeightAt(sample + EdgeWarp(sample, ctx.SeedOffset)), true));
        }

        /// <summary>
        /// Terrace level index of a cell after a 3x3 majority filter: the cell takes the level
        /// most common in its 3x3 neighbourhood (keeping its own on ties). One-cell folds along a
        /// wall, pillars and pits disappear; large bays and spurs stay.
        /// </summary>
        static int MajorityTerraceIndex(int2 cell, in TerrainContext ctx)
        {
            var values = new FixedList64Bytes<int>();
            for (int dz = -1; dz <= 1; dz++)
            for (int dx = -1; dx <= 1; dx++)
                values.Add(RawTerraceIndex(cell + new int2(dx, dz), ctx));

            int own = values[4];
            int best = own;
            int bestCount = 0;
            for (int i = 0; i < values.Length; i++)
            {
                int count = 0;
                for (int j = 0; j < values.Length; j++)
                    if (values[j] == values[i]) count++;
                if (count > bestCount || (count == bestCount && values[i] == own))
                {
                    best = values[i];
                    bestCount = count;
                }
            }
            return best;
        }

        /// <summary>Ground height (river and sea beds included). Without a feature-site table in
        /// the context, sites are computed on the spot: fine for a few columns, slow in bulk.</summary>
        public static int SurfaceHeight(int x, int z, in TerrainContext ctx)
        {
            Shape(new float2(x, z), ctx, out int surface, out _, out _, out _);
            return surface;
        }

        /// <summary>Terrace level index of the column containing a point, after the majority filter
        /// (in the natural relief, the ground's height there).</summary>
        internal static int TerraceIndexAt(float2 p, in TerrainContext ctx) =>
            TerrainStyles.UsesNaturalLevels(ctx.Map.Style) ? NaturalLevel(p, ctx) : MajorityTerraceIndex((int2)math.floor(p / WallGrain), ctx);

        /// <summary>A WallGrain cell's level (the natural relief: the height at its middle).</summary>
        static int CellLevel(int2 cell, in TerrainContext ctx) =>
            TerrainStyles.UsesNaturalLevels(ctx.Map.Style) ? NaturalLevel(((float2)cell + 0.5f) * WallGrain, ctx) : MajorityTerraceIndex(cell, ctx);

        /// <summary>
        /// The natural relief's ground height at a point. The smooth (eroded) height, sampled
        /// through a broad warp so outlines run in bays and spurs, falls into the same level bands
        /// as the terraces, but each band is mostly flat (its tread: more so on the plains, chosen
        /// by a slow "flatness" field, and on the floodplains by the rivers) and climbs to the next
        /// in a riser of two-voxel steps a villager walks up. Where the land is steep the riser is
        /// narrow and its steps pile into a cliff.
        /// </summary>
        public static int NaturalLevel(float2 p, in TerrainContext ctx)
        {
            if (ctx.Map.Blocks.Made) return ctx.Map.Blocks.Ground[ctx.Map.Blocks.Index((int2)math.floor(p))];
            float2 s = ctx.SeedOffset;
            float2 warp = new float2(noise.snoise(p * 0.011f + s * 3.7f), noise.snoise(p * 0.011f + s * 3.9f + 41.3f)) * 18f
                        + new float2(noise.snoise(p * 0.045f + s * 2.1f + 7.7f), noise.snoise(p * 0.045f + s * 2.3f + 63.1f)) * 3f;
            bool wide = ctx.Map.Style == TerrainStyles.Highlands;
            float2 q = p + warp * (wide ? .55f : 1f);
            float h = ctx.Map.HeightAt(q);
            if (h < WorldMap.SeaLevel) return (int)math.floor(h);
            // Keep the coast unchanged. Inland, broader elevation bands leave room for houses.
            float band = wide && h >= 0 ? h / 18f : LevelOf(h, true);
            int k = (int)math.floor(band);
            float f = band - k;
            float plains = math.saturate(noise.snoise(p * 0.004f + s * 1.3f + 11.1f) * 0.6f + 0.5f);
            float flat = math.lerp(NaturalFlatLeast, NaturalFlatMost, plains);
            flat = math.max(flat, NaturalFlatMost * ctx.Map.RiparianAt(p));
            int lo = wide && k >= 0 ? k * 18 : LevelHeight(k, true);
            if (f < flat) return lo;
            float g = (f - flat) / (1f - flat);
            int hi = wide && k >= 0 ? lo + 18 : LevelHeight(k + 1, true);
            // How wide the riser is here: the band's slope over a map cell either way. Steps a
            // villager could not stand on (narrower than NaturalTread each) would make a cliff
            // speckled with one-voxel ledges, their grass tops and the soil following them; there the
            // riser is one clean wall instead, soil on top and the rock's bands below.
            const float e = WorldMap.CellSize * 0.5f;
            float2 dh = new float2(ctx.Map.HeightAt(q + new float2(e, 0f)) - ctx.Map.HeightAt(q - new float2(e, 0f)),
                                   ctx.Map.HeightAt(q + new float2(0f, e)) - ctx.Map.HeightAt(q - new float2(0f, e))) / (2f * e);
            float bandsPerVoxel = math.length(dh) / (wide && h >= 0 ? 18f : h < MountainBase ? TerraceStep : MountainStep);
            float riser = (1f - flat) / math.max(bandsPerVoxel, 1e-5f);
            int steps = math.max(1, (hi - lo) / NaturalStep);
            if (riser < steps * NaturalTread) return g < 0.5f ? lo : hi;
            return lo + (int)math.floor(g * (hi - lo) / NaturalStep) * NaturalStep;
        }

        /// <summary>The share of each level band that is flat in the natural relief, from the
        /// steepest country to the plains, and the height of a riser's steps.</summary>
        const float NaturalFlatLeast = 0.8f, NaturalFlatMost = 0.96f;
        const int NaturalStep = 2;
        /// <summary>The narrowest tread a riser's step may have, in voxels; steeper, the riser is a wall.</summary>
        const float NaturalTread = 3f;

        /// <summary>Depth of a river bed below its banks, and of the water surface below the banks.</summary>
        public const int RiverBedDepth = 3;
        public const int RiverWaterDepth = 1;

        /// <summary>From generator 16 the bed is only two below the banks (water a voxel deep): a
        /// villager steps down into a river and up out of it, so rivers, now many, are fords
        /// rather than walls across the land.</summary>
        public const int FordBedDepth = 2;

        /// <summary>Where a river passes through a map cell: its centre, nudged by smooth noise
        /// so that consecutive cells make the river meander instead of running in straight
        /// 45/90-degree lines. Shared by both segments that meet there, so the channel is unbroken.</summary>
        public static float2 RiverPoint(int2 cell, float2 seedOffset)
        {
            float2 q = (float2)cell * 0.23f + seedOffset * 2.3f;
            return WorldMap.CellCentre(cell) + new float2(noise.snoise(q), noise.snoise(q + 47.3f)) * 3.2f;
        }

        /// <summary>How far from a river's edge the banks are clay.</summary>
        public const float ClayBank = 4f;

        // ---------------------------------------------------------------- lakes

        /// <summary>The world is cut in squares this wide; each may hold a lake.</summary>
        public const int LakeGrid = 112;
        /// <summary>Chance a square tries for a lake (it gets one only where one fits).</summary>
        public const float LakeChance = 0.3f;
        public const float LakeMinRadius = 5f, LakeMaxRadius = 15f;
        /// <summary>Spots a square tries before it gives up on a lake.</summary>
        public const int LakeTries = 10;
        /// <summary>How much the shore wanders in and out, as a share of the radius.</summary>
        const float LakeWobble = 0.22f, LakeRipple = 0.06f;

        /// <summary>Farthest a lake's water reaches from its centre.</summary>
        public static float LakeWater(float radius) => radius * (1f + LakeWobble + LakeRipple);

        /// <summary>Farthest its shore and riverside woods reach (the cells marked as its).</summary>
        public static float LakeReach(float radius) => LakeWater(radius) + RiparianWidth;

        /// <summary>How far a point is outside the lake's water (below 0: in it, that far from the
        /// shore). A circle whose radius wanders with a slow noise and a little quick one.</summary>
        public static float LakeEdge(float2 c, in Lake lake, float2 seedOffset)
        {
            float wobble = noise.snoise(c * 0.05f + seedOffset * 2.3f + 31.7f) * LakeWobble
                         + noise.snoise(c * 0.13f + seedOffset * 1.7f + 5.1f) * LakeRipple;
            return math.distance(c, lake.Centre) - lake.Radius * (1f + wobble);
        }

        /// <summary>
        /// Can a lake lie here? Every WallGrain cell its water and a rim around it may cover must
        /// be on the level at its centre or higher (a cliff going up is a shore; going down, the
        /// water would spill), its middle and nearly all of it on that level, above the shore
        /// level, inside the world, with no river, sea or riverbank near.
        /// </summary>
        public static bool LakeFits(float2 centre, float radius, in TerrainContext ctx, out int level) =>
            LakeFit(centre, radius, ctx, out level) == 0;

        /// <summary>LakeFits, saying why not: 0 it fits, 1 too near the world's edge, 2 at the
        /// shore, 3 sea or river near, 4 lower ground it would spill onto, 5 a hill in the middle,
        /// 6 not flat enough.</summary>
        public static int LakeFit(float2 centre, float radius, in TerrainContext ctx, out int level)
        {
            ref readonly WorldMap map = ref ctx.Map;
            level = 0;
            float water = LakeWater(radius) + 2f;
            float2 world = map.Size * WorldMap.CellSize;
            if (math.any(centre - water < 24f) || math.any(centre + water > world - 24f)) return 1;
            int k = TerraceIndexAt(centre, ctx);
            level = LevelHeight(k, map);
            if (level <= WorldMap.SeaLevel) return 2;
            int2 lo = WorldMap.CellOf(centre - water - 4f), hi = WorldMap.CellOf(centre + water + 4f);
            for (int z = lo.y; z <= hi.y; z++)
            for (int x = lo.x; x <= hi.x; x++)
            {
                var cell = new int2(x, z);
                if (!map.InBounds(cell)) return 1;
                // Cells whose middle lies within the water and a little round it.
                if (math.distance((new float2(cell) + 0.5f) * WorldMap.CellSize, centre) > water + 4f + WorldMap.CellSize * 0.71f) continue;
                int i = map.Index(cell);
                if (map.IsSea(i) || map.IsRiver(i)) return 3;
                if (map.RiverNear.Length > 0 && map.RiverNear[i] < LakeRiverGap) return 3;
            }
            int2 g0 = (int2)math.floor((centre - water) / WallGrain), g1 = (int2)math.floor((centre + water) / WallGrain);
            int on = 0, all = 0;
            for (int gz = g0.y; gz <= g1.y; gz++)
            for (int gx = g0.x; gx <= g1.x; gx++)
            {
                float2 middle = (new float2(gx, gz) + 0.5f) * WallGrain;
                float d = math.distance(middle, centre);
                if (d > water + WallGrain * 0.71f) continue;
                int t = CellLevel(new int2(gx, gz), ctx);
                if (t < k) return 4;                           // lower ground: the water would run off
                if (t > k && d < radius * 0.35f) return 5;     // a hill in the very middle
                all++;
                if (t == k) on++;
            }
            return on >= all * LakeFlat ? 0 : 6;
        }

        /// <summary>
        /// Can a river open into a lake here, at its own level (index k)? As for a lake on its own,
        /// no ground of the water's reach is lower (the river leaves at the lake's level and drops
        /// only past it) and most of it is on that level; the river is the lake's way in and out,
        /// so rivers near are fine, the sea is not.
        /// </summary>
        public static bool RiverLakeFits(float2 centre, float radius, int k, in TerrainContext ctx, out int level)
        {
            ref readonly WorldMap map = ref ctx.Map;
            level = LevelHeight(k, map);
            float water = LakeWater(radius) + 2f;
            float2 world = map.Size * WorldMap.CellSize;
            if (level <= WorldMap.SeaLevel || math.any(centre - water < 24f) || math.any(centre + water > world - 24f)) return false;
            int2 lo = WorldMap.CellOf(centre - water - 4f), hi = WorldMap.CellOf(centre + water + 4f);
            for (int z = lo.y; z <= hi.y; z++)
            for (int x = lo.x; x <= hi.x; x++)
            {
                var cell = new int2(x, z);
                if (!map.InBounds(cell) || map.IsSea(map.Index(cell))) return false;
            }
            int2 g0 = (int2)math.floor((centre - water) / WallGrain), g1 = (int2)math.floor((centre + water) / WallGrain);
            int on = 0, all = 0;
            for (int gz = g0.y; gz <= g1.y; gz++)
            for (int gx = g0.x; gx <= g1.x; gx++)
            {
                float2 middle = (new float2(gx, gz) + 0.5f) * WallGrain;
                if (math.distance(middle, centre) > water + WallGrain * 0.71f) continue;
                int t = CellLevel(new int2(gx, gz), ctx);
                if (t < k) return false;
                all++;
                if (t == k) on++;
            }
            return on >= all * RiverLakeFlat;
        }

        /// <summary>Chance a level, flat stretch of river (a map cell's) opens into a lake, and the
        /// share of its reach that must be on the river's level.</summary>
        public const float RiverLakeChance = 0.06f;
        const float RiverLakeFlat = 0.55f;

        /// <summary>Least distance from a lake's water to a river's channel, and the share of
        /// its ground that must be on its level (the rest higher: walls and islands).</summary>
        const int LakeRiverGap = 6;
        const float LakeFlat = 0.6f;

        /// <summary>
        /// The lake around a column, if its cell has one and the column is on the lake's level:
        /// in the water, the bed a voxel down at the shore (wading depth, reeds) and two further
        /// in, the water a voxel below the ground; on the shore, sand here and there, clay under
        /// the grass near it and the riverside woods and plants further out (shore distance).
        /// </summary>
        static void LakeShape(float2 p, in TerrainContext ctx, ref int surface, ref int waterTop, ref bool bank, ref float shore, ref bool beach)
        {
            ref readonly WorldMap map = ref ctx.Map;
            if (map.Lakes.Length == 0) return;
            float2 centre = p + 0.5f;
            int2 cell = WorldMap.CellOf(centre);
            if (!map.InBounds(cell)) return;
            int id = map.LakeAt[map.Index(cell)];
            if (id < 0) return;
            Lake lake = map.Lakes[id];
            if (surface != lake.Level) return; // a cliff the lake meets
            float e = LakeEdge(centre, lake, ctx.SeedOffset);
            if (e < 0f)
            {
                int depth = -e < 2.5f ? 1 : 2;
                waterTop = lake.Level - RiverWaterDepth;
                surface = waterTop - depth;
                shore = 0f;
                return;
            }
            shore = math.min(shore, e);
            if (e < ClayBank) bank = true;
            beach = e < 2.5f && noise.snoise(p * 0.11f + ctx.SeedOffset * 4.3f + 17.3f) > 0.1f;
        }

        /// <summary>How far past its last point a river that reaches the sea runs on: the map's sea
        /// cells and the drawn shoreline do not quite agree, and it must not stop short of the water.</summary>
        public const float RiverMouthReach = 20f;

        /// <summary>Generator 16: the segment a river cell's water runs along, from its RiverPoint to
        /// its downstream cell's, carried on past the shore when that cell is sea.</summary>
        public static void RiverSegment(in WorldMap map, int i, float2 seedOffset, out float2 a, out float2 b)
        {
            int r = map.Downstream[i];
            if (map.RiverAt.IsCreated && map.RiverAt.Length > 0)
            {
                a = map.RiverAt[i];
                b = map.RiverAt[r];
                if (math.all(b == 0f)) b = WorldMap.CellCentre(map.CellOfIndex(r)); // a foz, no mar
            }
            else
            {
                a = RiverPoint(map.CellOfIndex(i), seedOffset);
                b = RiverPoint(map.CellOfIndex(r), seedOffset);
            }
            if (map.IsSea(r))
                b += math.normalizesafe(b - a) * RiverMouthReach;
        }

        /// <summary>A hash that mixes: Unity's math.hash of a vector is a weighted sum of its parts,
        /// so its low bits run in straight lines across the map (plants, trees and rocks placed by it
        /// lined up in diagonal rows). This one avalanches (MurmurHash3's finaliser).</summary>
        public static uint Mix(uint h)
        {
            h ^= h >> 16;
            h *= 0x85EBCA6Bu;
            h ^= h >> 13;
            h *= 0xC2B2AE35u;
            h ^= h >> 16;
            return h;
        }

        /// <summary>Generator 17's valley floor beyond the banks: none. A strip cut out of higher ground
        /// beside the river rounded off around its waterfalls (the strip follows the distance to the
        /// river), out of keeping with the straight cliffs; the river cuts only its bed and banks.</summary>
        public const float WideRiverValley = 0f;

        /// <summary>How far from a channel's edge the riverside strip reaches (its woods, reeds,
        /// ferns, lusher grass), fading out to the edge of it.</summary>
        public const float RiparianWidth = 16f;

        /// <summary>Rocks: one may sit in each cell of this many voxels, if it falls in a river's
        /// water (often) or on its shore (now and then).</summary>
        const int BoulderGrain = 9;

        /// <summary>A rock at this column, if one of the nearby boulder cells holds one and the
        /// column is in its footprint: how high it stands above the ground (or the water) here,
        /// stepped toward its edge so it looks heaped, not a box.</summary>
        static int Boulder(float2 p, in TerrainContext ctx, float density)
        {
            int2 cell = (int2)math.floor(p / BoulderGrain);
            int best = 0;
            for (int dz = -1; dz <= 1; dz++)
            for (int dx = -1; dx <= 1; dx++)
            {
                int2 c = cell + new int2(dx, dz);
                uint h = Mix(math.hash(new int3(c, (int)(ctx.SeedOffset.x * 131f) ^ 0xB01D)));
                if ((h & 0xFFFF) / 65536f >= density) continue;
                float2 centre = (float2)c * BoulderGrain + new float2((h >> 16) & 7, (h >> 19) & 7) + 1f;
                float radius = 1f + ((h >> 22) & 3) * 0.5f;                 // 2 to 5 columns across
                float2 d = math.abs(p + 0.5f - centre);
                float edge = math.max(d.x, d.y) * 0.75f + math.min(d.x, d.y) * 0.4f; // a blunt square
                if (edge >= radius) continue;
                int tall = 1 + (int)((h >> 25) & 1) + (radius > 1.9f ? 1 : 0);
                best = math.max(best, edge < radius * 0.5f ? tall : math.max(1, tall - 1));
            }
            return best;
        }

        /// <summary>Width of the banks either side of a channel, kept at the river's level.</summary>
        public const float RiverBanks = 2f;

        /// <summary>
        /// Generator 16: the river around a column. Each river segment near it (map cell to its
        /// downstream cell, through RiverPoint) gives the river's level at the column's place
        /// along it (WorldMap.RiverLevelIndex: entry level, the cliff's own edge at a drop, exit
        /// level); where segments overlap the lowest wins. Says the level for each zone the column
        /// is in (int.MaxValue if not): the channel, the banks beyond it, the valley floor beyond
        /// those; and whether it is close enough for clay.
        /// </summary>
        static bool RiverShape(float2 p, in TerrainContext ctx, int groundIndex, out int channel, out int banks, out int valley, out bool clay)
            => RiverShape(p, ctx, groundIndex, out channel, out banks, out valley, out clay, out _, out _);

        /// <summary>RiverShape, also saying (generator 17) how far the column is from the nearest
        /// channel's edge, within RiparianWidth (float.MaxValue beyond), and that channel's level:
        /// the strip of riverside life, and the wider valley floor of generator 17.</summary>
        static bool RiverShape(float2 p, in TerrainContext ctx, int groundIndex, out int channel, out int banks, out int valley, out bool clay,
            out float shore, out int shoreLevel)
        {
            ref readonly WorldMap map = ref ctx.Map;
            channel = banks = valley = int.MaxValue;
            clay = false;
            shore = float.MaxValue;
            shoreLevel = int.MaxValue;
            float valleyWidth = WideRiverValley;
            float reach = math.max(math.max(RiverBanks + valleyWidth, ClayBank), RiparianWidth);
            int zoneMin = int.MaxValue; // the lowest level of any river whose banks or valley reach here
            bool any = false;
            float2 centre = p + 0.5f;
            int2 cell = WorldMap.CellOf(centre);
            // Three cells around: a segment reaches about a cell and a half from its own cell, and a
            // river mouth's runs on RiverMouthReach further.
            for (int dz = -3; dz <= 3; dz++)
            for (int dx = -3; dx <= 3; dx++)
            {
                int2 c = cell + new int2(dx, dz);
                if (!map.InBounds(c)) continue;
                int i = map.Index(c);
                if (!map.IsRiver(i)) continue;
                RiverSegment(map, i, ctx.SeedOffset, out float2 a, out float2 b);
                float2 ab = b - a;
                float length2 = math.lengthsq(ab);
                float t = math.saturate(math.dot(centre - a, ab) / length2);
                float distance = math.distance(centre, a + ab * t);
                float half = map.RiverHalfWidth(i);
                if (distance >= half + reach) continue;
                if (distance < half + ClayBank) clay = true;
                int level = LevelHeight(map.RiverLevelIndex(i, t, math.sqrt(length2), groundIndex), map);
                if (distance - half < shore) { shore = math.max(0f, distance - half); shoreLevel = level; }
                if (distance >= half + RiverBanks + valleyWidth) continue;
                zoneMin = math.min(zoneMin, level);
                any = true;
                if (distance < half) channel = math.min(channel, level);
                else if (distance < half + RiverBanks) banks = math.min(banks, level);
                else valley = math.min(valley, level);
            }
            // A column in one segment's channel and another's banks stays channel.
            if (channel != int.MaxValue) { banks = int.MaxValue; valley = int.MaxValue; }
            else if (banks != int.MaxValue) valley = int.MaxValue;
            // A bank or valley floor is never higher than the lowest river reaching it: where a
            // river bends past its drop, the banks go down with it instead of standing as a pillar.
            if (channel != int.MaxValue) channel = math.min(channel, zoneMin); // its bed too: one front to the fall
            if (banks != int.MaxValue) banks = math.min(banks, zoneMin);
            if (valley != int.MaxValue) valley = math.min(valley, zoneMin);
            return any || clay || shore != float.MaxValue;
        }

        /// <summary>Ground height, any cave opening under it, and the water standing on it.</summary>
        static void Shape(float2 p, in TerrainContext ctx, out int surface, out int caveFloor, out int caveHeight, out int waterTop)
            => Shape(p, ctx, out surface, out caveFloor, out caveHeight, out waterTop, out _, out _, out _, out int _, out _, out _);

        static void Shape(float2 p, in TerrainContext ctx, out int surface, out int caveFloor, out int caveHeight, out int waterTop, out bool bank)
            => Shape(p, ctx, out surface, out caveFloor, out caveHeight, out waterTop, out bank, out _, out _, out int _, out _, out _);

        /// <summary>Shape, with generator 17's riverside: how far the column is from a river's
        /// edge (float.MaxValue if out of reach), whether it is a sandy or gravelly beach on a bank,
        /// and how tall a rock stands on it (0: none).</summary>
        static void Shape(float2 p, in TerrainContext ctx, out int surface, out int caveFloor, out int caveHeight, out int waterTop, out bool bank,
            out float shore, out bool beach, out int boulder, out int caveWater, out byte caveKind)
        {
            caveWater = int.MinValue;
            caveKind = 0;
            bank = false;
            shore = float.MaxValue;
            beach = false;
            boulder = 0;
            if (ctx.Map.Blocks.Made)
            {
                Baked(p, ctx, out surface, out waterTop, out bank, out shore, out beach, out boulder);
                caveFloor = 0;
                caveHeight = 0;
                int dry = surface;
                Karst.Carve(p, ctx, ref surface, ref caveFloor, ref caveHeight, ref waterTop, ref caveWater, ref caveKind);
                if (surface != dry) { boulder = 0; beach = false; bank = false; }
                if (caveHeight > 0) caveHeight = math.max(0, math.min(caveHeight, surface - MinCaveRoof - caveFloor));
                return;
            }
            float2 seedOffset = ctx.SeedOffset;
            // Snapped to terrace levels: flat plateaus, vertical cliffs between them, decided on
            // the WallGrain grid and cleaned by the majority filter.
            bool natural = TerrainStyles.UsesNaturalLevels(ctx.Map.Style);
            int terrace = natural ? NaturalLevel(p, ctx) : MajorityTerraceIndex((int2)math.floor(p / WallGrain), ctx);
            surface = LevelHeight(terrace, ctx.Map);
            caveFloor = 0;
            caveHeight = 0;
            waterTop = int.MinValue;

            var cell = (int2)math.floor(p / FeatureCellSize);
            for (int dz = -1; dz <= 1; dz++)
            for (int dx = -1; dx <= 1; dx++)
            {
                int2 c = cell + new int2(dx, dz);
                float2 lo = (float2)c * FeatureCellSize - FeatureReach;
                float2 hi = (float2)(c + 1) * FeatureCellSize + FeatureReach;
                if (math.any(p < lo) || math.any(p > hi))
                    continue;
                if (!ctx.Sites.TryGet(c, ctx, out FeatureSite site))
                    continue;

                // Measured from the column centre: u = 0.5 on the first plateau column, -0.5 on
                // the last column of the lower level, whichever way the wall faces.
                float2 d = p + 0.5f - site.Anchor;
                float u = math.dot(d, site.Uphill);
                float v = math.dot(d, site.Across);
                switch (site.Kind)
                {
                    case FeatureKind.Valley:
                    {
                        // A notch with straight, axis-aligned walls, like the rest of the cliffs:
                        // a wide mouth at the wall, then a narrower inner part. Inside, the ground
                        // drops to the lower level.
                        float halfWidth = u < site.Length * 0.55f ? site.HalfWidth : site.InnerHalfWidth;
                        if (u > 0f && u < site.Length && math.abs(v) < halfWidth)
                            surface = math.min(surface, site.LowerLevel);
                        break;
                    }
                    case FeatureKind.CaveMouth:
                    {
                        // Tunnel along Uphill from just outside the cliff, then a round chamber.
                        float offset = v - site.TunnelOffset(u);
                        float top = 0f;
                        // Starts just outside the wall; carving above open ground does nothing.
                        if (u > -4f && u < site.Length && math.abs(offset) < site.HalfWidth)
                        {
                            float across = offset / site.HalfWidth;
                            top = site.TunnelHeight * math.sqrt(1f - across * across);
                        }
                        float toChamber = math.distance(new float2(u, offset), new float2(site.Length, 0f));
                        if (toChamber < site.ChamberRadius)
                        {
                            float r = toChamber / site.ChamberRadius;
                            top = math.max(top, site.ChamberHeight * math.sqrt(1f - r * r));
                        }
                        top = math.max(top, PassagesTop(site, p + 0.5f));
                        Carve(site.LowerLevel, top, ref caveFloor, ref caveHeight);
                        break;
                    }
                    case FeatureKind.Cavern:
                    {
                        float r = math.distance(p + 0.5f, site.Anchor) / site.ChamberRadius;
                        float top = r < 1f ? site.ChamberHeight * math.sqrt(1f - r * r) : 0f;
                        top = math.max(top, PassagesTop(site, p + 0.5f));
                        Carve(site.LowerLevel, top, ref caveFloor, ref caveHeight);
                        break;
                    }
                }
            }

            if (surface < WorldMap.SeaLevel)
            {
                // Below the shore: sea floor, flooded up to the sea surface.
                waterTop = WorldMap.SeaWaterTop;
            }
            else
            {
                if (RiverShape(p, ctx, terrace, out int channel, out int banks, out int valley, out bank, out shore, out int shoreLevel))
                {
                    if (channel != int.MaxValue)
                    {
                        // The channel: bed and water below the river's level, shallow enough to wade.
                        surface = channel - FordBedDepth;
                        waterTop = channel - RiverWaterDepth;
                        // Rocks in the water, poking out of it.
                        int rock = Boulder(p, ctx, 0.42f);
                        if (rock > 0) { boulder = waterTop + rock - surface; surface = waterTop + rock; }
                    }
                    else if (banks != int.MaxValue)
                    {
                        // Its banks, at its level. Water only cuts: a bank is cut down to the river's
                        // level, and raised only by a low berm (a cliff's worth would stick out of the wall).
                        if (banks <= surface || banks - surface <= CharacterScale.MaxClimb) surface = banks;
                        beach = surface == banks && noise.snoise(p * 0.11f + seedOffset * 4.3f + 61.7f) > -0.15f;
                    }
                    else if (valley != int.MaxValue)
                        surface = math.min(surface, valley);    // a strip of valley floor beside it, cut out of higher ground
                    // Now and then a boulder on the shore, on the river's own level.
                    if (channel == int.MaxValue && shore < RiparianWidth * 0.6f && surface == shoreLevel)
                    {
                        int rock = Boulder(p + 4.5f, ctx, 0.14f);
                        if (rock > 0) { surface += rock; boulder = rock; beach = false; }
                    }
                }
            }
            if (waterTop == int.MinValue)
                LakeShape(p, ctx, ref surface, ref waterTop, ref bank, ref shore, ref beach);

            // The natural relief's underground: caverns, tunnels, skylights, a river's arm.
            if (natural)
                Karst.Carve(p, ctx, ref surface, ref caveFloor, ref caveHeight, ref waterTop, ref caveWater, ref caveKind);

            if (caveHeight > 0)
            {
                // Keep a roof: never open the cave closer than MinCaveRoof to the surface. Where
                // the ground is already at or below the cave floor (outside the cliff, where a
                // passage runs out of the rock), there is nothing to carve. Under a river or the
                // sea the roof keeps the water out.
                caveHeight = math.min(caveHeight, surface - MinCaveRoof - caveFloor);
                if (caveHeight <= 0)
                    caveHeight = 0;
            }
        }

        /// <summary>A forma de uma coluna da geração nova: está gravada (GeoBlocks).</summary>
        static void Baked(float2 p, in TerrainContext ctx, out int surface, out int waterTop, out bool bank, out float shore, out bool beach, out int boulder)
        {
            int i = ctx.Map.Blocks.Index((int2)math.floor(p));
            surface = ctx.Map.Blocks.Ground[i];
            int water = ctx.Map.Blocks.Water[i];
            waterTop = water == Geo.GeoBlocks.Dry ? int.MinValue : water;
            ushort cover = ctx.Map.Blocks.Cover[i];
            bank = (cover & Geo.GeoBlocks.Clay) != 0;
            beach = (cover & Geo.GeoBlocks.Beach) != 0;
            boulder = (cover & Geo.GeoBlocks.Stone) != 0 ? 1 : 0;
            int near = (cover >> Geo.GeoBlocks.BankAt) & 7;
            shore = near == 0 ? float.MaxValue : (7 - near) * RiparianWidth / 7f;
        }

        /// <summary>The highest open space of a site's branching passages over a column centre.</summary>
        static float PassagesTop(in FeatureSite site, float2 c)
        {
            float top = 0f;
            for (int i = 0; i < site.Passages.Length; i++)
                top = math.max(top, site.Passages[i].TopAt(c));
            return top;
        }

        /// <summary>
        /// A column holds one cave. Where two meet (rarely: two networks from different sites),
        /// the one with the higher floor wins, so a cave walked into from outside is never cut
        /// by a deeper one; on the same floor, the taller opening.
        /// </summary>
        static void Carve(int floor, float top, ref int caveFloor, ref int caveHeight)
        {
            int height = (int)math.floor(top);
            if (height <= 0) return;
            if (caveHeight == 0 || floor > caveFloor || (floor == caveFloor && height > caveHeight))
            {
                caveFloor = floor;
                caveHeight = height;
            }
        }

        static uint SeedHash(float2 seedOffset) => math.hash(math.asuint(seedOffset));

        /// <summary>H4-1: o vão profundo de uma coluna visto como o vão de cima (para as regras de
        /// estalactite e cogumelo valerem lá também).</summary>
        public static TerrainColumn DeepAsCave(in TerrainColumn column)
        {
            TerrainColumn deep = column;
            deep.CaveFloor = column.DeepFloor;
            deep.CaveHeight = column.DeepHeight;
            deep.CaveWaterTop = column.DeepWaterTop;
            deep.CaveKind = column.DeepKind;
            return deep;
        }

        /// <summary>Could a clump of cave mushrooms grow in this column (if it has a cave)? About one
        /// column in twenty, so every cave has some.</summary>
        public static bool MushroomColumn(int x, int z, float2 seedOffset) =>
            math.hash(new uint3((uint)x, (uint)z, SeedHash(seedOffset) ^ 0x6D757368u)) % 20u == 0u;

        /// <summary>Loose rocks lie in clusters: each cell of this many voxels may hold one.</summary>
        const int RockGrain = 13;

        /// <summary>
        /// Generator 20: loose rocks lying on untouched ground, how many voxels of rock stand over
        /// this column (0: none). Each cell of the rock grid may hold a cluster (often on rocky
        /// ground, now and then elsewhere): a main rock (a pebble, a stone or a big boulder, round
        /// and lumpy, lower toward its edge) and up to three small stones scattered round it, so
        /// they look strewn, not placed one by one.
        /// </summary>
        public static int LooseRockHeight(int x, int z, in TerrainColumn column, float2 seedOffset)
        {
            if (column.HasWater || column.Beach || column.Boulder || column.Clay || column.Road) return 0;
            float chance = column.Rocky ? 0.55f : column.Biome == Biome.Desert ? 0.3f : 0.16f;
            var p = new float2(x + 0.5f, z + 0.5f);
            int2 cell = (int2)math.floor(p / RockGrain);
            uint seed = SeedHash(seedOffset) ^ 0x5701u;
            uint lump = math.hash(new uint3((uint)x, (uint)z, seed ^ 0x10Fu));
            int best = 0;
            for (int dz = -1; dz <= 1; dz++)
            for (int dx = -1; dx <= 1; dx++)
            {
                int2 c = cell + new int2(dx, dz);
                uint h = math.hash(new uint3((uint)c.x, (uint)c.y, seed));
                if ((h & 0xFFFF) / 65536f >= chance) continue;
                float2 centre = ((float2)c + new float2(((h >> 16) & 0xFF) / 255f, ((h >> 24) & 0xFF) / 255f)) * RockGrain;
                // The main rock: mostly stones, now and then a boulder, sometimes just a pebble.
                uint kind = (h >> 8) % 10u;
                float rx = kind < 3 ? 0.6f : kind < 8 ? 1.3f : 2.4f;
                float rz = rx * (0.7f + 0.6f * ((h >> 12) & 0xF) / 15f);   // a little long one way
                int tall = kind < 3 ? 1 : kind < 8 ? 2 : 3;
                best = math.max(best, RockAt(p, centre, rx, rz, tall, lump));
                // Small stones strewn round it.
                int strewn = (int)((h >> 4) % 4u);
                for (int s = 0; s < strewn; s++)
                {
                    uint hs = math.hash(new uint3(h, (uint)s, seed ^ 0x570u));
                    float angle = (hs & 0xFFFF) / 65536f * 2f * math.PI;
                    float away = rx + 1.5f + ((hs >> 16) & 0xFF) / 255f * 3f;
                    float2 at = centre + new float2(math.cos(angle), math.sin(angle)) * away;
                    best = math.max(best, RockAt(p, at, 0.6f, 0.6f, 1, lump));
                }
            }
            return best;
        }

        /// <summary>How high a lumpy round rock stands at a column: full height in its middle,
        /// lower toward its edge, its outline roughened column by column.</summary>
        static int RockAt(float2 p, float2 centre, float rx, float rz, int tall, uint lump)
        {
            float2 d = (p - centre) / new float2(rx, rz);
            float r = math.length(d) + ((lump & 0xFF) / 255f - 0.5f) * 0.3f;
            if (r >= 1f) return 0;
            return math.max(1, (int)math.ceil(tall * math.sqrt(1f - r * r)));
        }

        /// <summary>Where this column's mushrooms stand, if it has any: on the cave floor, under the ground.</summary>
        /// <summary>
        /// The cave's formations at a voxel of its open span: in a cavern, stalactites hanging from
        /// the roof (one column in nine, one to five long), stalagmites rising from the floor where it
        /// is dry (one in fifteen, up to three), and where the roof is low now and then a whole column
        /// from floor to roof; in a tunnel, short stalactites now and then. Dripstone, or air.
        /// </summary>
        static ushort Speleothem(int3 v, in TerrainColumn column, float2 seedOffset)
        {
            if (column.CaveKind != 1 && column.CaveKind != 2) return BlockIds.Air;
            uint h = math.hash(new uint3((uint)v.x, (uint)v.z, SeedHash(seedOffset) ^ 0xD121u));
            float roll = (h & 0xFFFF) / 65536f;
            int top = column.CaveFloor + column.CaveHeight;
            bool cavern = column.CaveKind == 1;
            // Only where the roof is high enough to see them as hanging and standing, not as walls.
            if (column.CaveHeight < 6) return BlockIds.Air;
            if (cavern && column.CaveHeight <= 10 && roll < 0.006f && !column.HasCaveWater) return BlockIds.Dripstone; // a column
            int hang = cavern ? 1 + (int)((h >> 16) % 4u) : 1;
            if (roll < (cavern ? 0.045f : 0.02f) && v.y > top - hang && v.y > column.CaveFloor + 3) return BlockIds.Dripstone;
            float roll2 = ((h >> 8) & 0xFFFF) / 65536f;
            int rise = 1 + (int)((h >> 24) % 2u);
            if (cavern && roll2 < 0.025f && !column.HasCaveWater && v.y <= column.CaveFloor + rise && v.y < top - 2) return BlockIds.Dripstone;
            return BlockIds.Air;
        }

        public static bool TryMushroom(int x, int z, in TerrainColumn column, float2 seedOffset, out int3 at)
        {
            at = new int3(x, column.CaveFloor + 1, z);
            // Few in the great halls (they would carpet them); the old caverns as they were.
            if (column.CaveKind == 1 && (math.hash(new uint2((uint)x * 7u, (uint)z * 13u)) & 3u) != 0) return false;
            return column.HasCave && column.CaveFloor + 3 < column.Surface && MushroomColumn(x, z, seedOffset);
        }

        /// <summary>
        /// The feature of one grid cell, if it has one. Deterministic per seed and cell: a valley
        /// or cave mouth on a cliff wall, or else perhaps a cavern deep under the ground.
        /// Expensive: generation reads sites from a FeatureSiteGrid.
        /// </summary>
        public static bool TryGetFeatureSite(int2 cell, in TerrainContext ctx, out FeatureSite site)
        {
            // The natural relief has its own underground (Karst); valleys, cave mouths and caverns
            // here are the terraces'.
            if (TerrainStyles.UsesNaturalLevels(ctx.Map.Style)) { site = default; return false; }
            if (TryWallFeature(cell, ctx, out site))
            {
                if (site.Kind == FeatureKind.CaveMouth)
                {
                    // Its own random stream, so the wall feature itself stays as it was.
                    var random = Unity.Mathematics.Random.CreateFromIndex(math.hash(new uint3((uint)cell.x, (uint)cell.y, SeedHash(ctx.SeedOffset) ^ 0x5A55A6E5u)));
                    AddPassages(ref site, ref random, random.NextInt(2, 4));
                }
                return true;
            }
            return TryCavern(cell, ctx, out site);
        }

        /// <summary>Share of cells without a wall feature that hold a cavern.</summary>
        public const float CavernChance = 0.55f;

        /// <summary>How far from its anchor a cave network reaches, so it stays within
        /// <see cref="FeatureReach"/> of its cell.</summary>
        public const float NetworkReach = FeatureReach - 14f;

        /// <summary>
        /// A cavern: a big hall one to three levels below the ground at a random point of the
        /// cell, with passages around it. Its floor is a terrace level, so where a passage runs
        /// under ground that lies that low it comes out at the foot of a cliff, walkable.
        /// </summary>
        static bool TryCavern(int2 cell, in TerrainContext ctx, out FeatureSite site)
        {
            site = default;
            var random = Unity.Mathematics.Random.CreateFromIndex(math.hash(new uint3((uint)cell.x, (uint)cell.y, SeedHash(ctx.SeedOffset) ^ 0xCA7E2Bu)));
            if (random.NextFloat() >= CavernChance)
                return false;
            float2 centre = math.floor((float2)cell * FeatureCellSize + random.NextFloat2(new float2(0.25f), new float2(0.75f)) * FeatureCellSize) + 0.5f;
            // The level band the ground there is in (the natural relief's height, as a band).
            int level = TerrainStyles.UsesNaturalLevels(ctx.Map.Style) ? StepIndex(NaturalLevel(centre, ctx) + 1, true) : TerraceIndexAt(centre, ctx);
            // One level down: its passages come out at the foot of nearby cliffs. Deeper: found
            // by digging.
            float roll = random.NextFloat();
            int depth = roll < 0.4f ? 1 : roll < 0.75f ? 2 : 3;
            if (LevelHeight(level, true) < WorldMap.SeaLevel)
                return false; // under the sea
            site.Exists = true;
            site.Kind = FeatureKind.Cavern;
            site.Anchor = centre;
            site.Uphill = new float2(1f, 0f);
            site.LowerLevel = LevelHeight(level - depth, true);
            site.UpperLevel = LevelHeight(level, true);
            site.ChamberRadius = random.NextFloat(10f, 14f);
            site.ChamberHeight = random.NextFloat(9f, 12f);
            site.Wiggle = random.NextFloat(0f, 1000f);
            AddPassages(ref site, ref random, random.NextInt(3, 5));
            return true;
        }

        /// <summary>One of eight compass directions, 45 degrees apart, counted from +x towards +z.</summary>
        static float2 Compass(int k)
        {
            k = ((k % 8) + 8) % 8;
            int2 d = k switch { 0 => new int2(1, 0), 1 => new int2(1, 1), 2 => new int2(0, 1), 3 => new int2(-1, 1), 4 => new int2(-1, 0), 5 => new int2(-1, -1), 6 => new int2(0, -1), _ => new int2(1, -1) };
            return math.normalize((float2)d);
        }

        static int CompassIndex(float2 dir)
        {
            float angle = math.atan2(dir.y, dir.x);
            return ((int)math.round(angle / (math.PI / 4f)) + 8) % 8;
        }

        /// <summary>Eighths of a turn between two compass directions (0..4).</summary>
        static int Turns(int a, int b)
        {
            int d = math.abs(a - b) % 8;
            return math.min(d, 8 - d);
        }

        /// <summary>
        /// Passages branching off the main chamber in different directions (never back out
        /// through a cave mouth), each ending in a chamber or a cap, some branching once more.
        /// All on the site's floor, so the whole network is walkable from its chamber.
        /// </summary>
        static void AddPassages(ref FeatureSite site, ref Unity.Mathematics.Random random, int branches)
        {
            float2 hub = site.ChamberCentre;
            bool mouth = site.Kind == FeatureKind.CaveMouth;
            int forward = CompassIndex(site.Uphill);
            var used = new FixedList32Bytes<int>();
            for (int b = 0; b < branches; b++)
            {
                int k = -1;
                for (int attempt = 0; attempt < 12 && k < 0; attempt++)
                {
                    int candidate = random.NextInt(8);
                    if (mouth && Turns(candidate, forward) > 2) continue; // not back towards the mouth
                    bool clash = false;
                    for (int u = 0; u < used.Length; u++) clash |= Turns(candidate, used[u]) < 2;
                    if (!clash) k = candidate;
                }
                if (k < 0) break;
                used.Add(k);
                if (!AddPassage(ref site, ref random, hub, Compass(k), random.NextFloat(24f, 44f), 0.65f, out float2 end))
                    continue;
                if (random.NextFloat() < 0.5f)
                {
                    int turn = random.NextFloat() < 0.6f ? 2 : 1;
                    if (random.NextBool()) turn = -turn;
                    AddPassage(ref site, ref random, end, Compass(k + turn), random.NextFloat(18f, 34f), 0.5f, out _);
                }
            }
        }

        static bool AddPassage(ref FeatureSite site, ref Unity.Mathematics.Random random, float2 from, float2 dir, float length, float chamberChance, out float2 end)
        {
            var passage = new CavePassage
            {
                A = from,
                HalfWidth = random.NextFloat(2.6f, 3.6f),
                Height = random.NextFloat(5f, 7f),
                Wiggle = random.NextFloat(0f, 1000f),
            };
            if (random.NextFloat() < chamberChance)
            {
                passage.EndRadius = random.NextFloat(5f, 8f);
                passage.EndHeight = random.NextFloat(6f, 9f);
            }
            // Shorten it until the far end, chamber included, stays within the network's reach.
            float margin = math.max(passage.EndRadius, passage.HalfWidth) + CavePassage.Meander;
            while (length >= 12f && math.distance(from + dir * length, site.Anchor) + margin > NetworkReach)
                length -= 4f;
            end = from + dir * length;
            if (length < 12f || site.Passages.Length >= site.Passages.Capacity)
                return false;
            passage.B = end;
            site.Passages.Add(passage);
            return true;
        }

        /// <summary>
        /// A valley or cave mouth for one grid cell, if it has one. Starts from the best of a few
        /// random points by closeness to a cliff line, then walks across the wall to anchor the
        /// feature exactly where the real terrace steps up one level, so the floor of a valley or
        /// cave meets the ground outside. A cell with no such wall nearby gets none.
        /// </summary>
        static bool TryWallFeature(int2 cell, in TerrainContext ctx, out FeatureSite site)
        {
            float2 seedOffset = ctx.SeedOffset;
            site = default;
            uint hash = math.hash(new uint3((uint)cell.x, (uint)cell.y, SeedHash(seedOffset)));
            var random = Unity.Mathematics.Random.CreateFromIndex(hash);
            if (random.NextFloat() >= FeatureChance)
                return false;

            float2 origin = (float2)cell * FeatureCellSize;
            float bestDistance = float.MaxValue;
            float2 best = origin;
            for (int i = 0; i < 4; i++)
            {
                float2 candidate = origin + random.NextFloat2(new float2(0.2f), new float2(0.8f)) * FeatureCellSize;
                float level = LevelOf(ctx.Map.HeightAt(candidate), true);
                float distance = math.abs(level - math.round(level)); // 0 = right on a cliff line
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = candidate;
                }
            }
            if (bestDistance > 0.3f)
                return false;

            // Walls run along an axis, so the feature crosses the wall along the other one.
            const float h = 4f;
            float2 gradient = new float2(
                ctx.Map.HeightAt(best + new float2(h, 0)) - ctx.Map.HeightAt(best - new float2(h, 0)),
                ctx.Map.HeightAt(best + new float2(0, h)) - ctx.Map.HeightAt(best - new float2(0, h)));
            if (math.lengthsq(gradient) < 1e-6f)
                return false;
            float2 uphill = math.abs(gradient.y) >= math.abs(gradient.x)
                ? new float2(0f, math.sign(gradient.y))
                : new float2(math.sign(gradient.x), 0f);

            // Walk along that axis looking for the real wall: the nearest place where the
            // terrace goes up exactly one level. Coarse steps first, then voxel by voxel.
            const int coarse = 4;
            int previous = TerraceIndexAt(best - uphill * WallSearch, ctx);
            float wallStart = float.NaN;
            int lowIndex = 0;
            for (int t = -WallSearch + coarse; t <= WallSearch; t += coarse)
            {
                int current = TerraceIndexAt(best + uphill * t, ctx);
                if (current == previous + 1 && (float.IsNaN(wallStart) || math.abs(t) < math.abs(wallStart + coarse)))
                {
                    wallStart = t - coarse;
                    lowIndex = previous;
                }
                previous = current;
            }
            if (float.IsNaN(wallStart))
                return false;

            float wall = wallStart + coarse;
            for (int t = 1; t <= coarse; t++)
            {
                if (TerraceIndexAt(best + uphill * (wallStart + t), ctx) > lowIndex)
                {
                    wall = wallStart + t;
                    break;
                }
            }

            const bool fineSteps = true;
            if (LevelHeight(lowIndex, fineSteps) < WorldMap.SeaLevel)
                return false; // the foot of this wall is under the sea

            site.Exists = true;
            site.Anchor = math.floor(best + uphill * wall) + 0.5f - uphill * 0.5f;
            site.Uphill = uphill;
            site.LowerLevel = LevelHeight(lowIndex, fineSteps);
            site.UpperLevel = LevelHeight(lowIndex + 1, fineSteps);
            site.Wiggle = random.NextFloat(0f, 1000f);

            if (random.NextFloat() < ValleyShare)
            {
                site.Kind = FeatureKind.Valley;
                // Whole voxels, so the notch walls fall exactly on column boundaries.
                site.Length = math.round(random.NextFloat(24f, 40f));
                site.HalfWidth = math.round(random.NextFloat(8f, 14f));
                site.InnerHalfWidth = math.round(site.HalfWidth * random.NextFloat(0.5f, 0.75f));
            }
            else
            {
                site.Kind = FeatureKind.CaveMouth;
                site.Length = random.NextFloat(22f, 40f);
                site.HalfWidth = random.NextFloat(3.5f, 5.5f);
                site.TunnelHeight = random.NextFloat(6f, 8f);
                site.ChamberRadius = random.NextFloat(8f, 12f);
                site.ChamberHeight = random.NextFloat(8f, 11f);
            }
            return true;
        }

        /// <summary>The climate's own fields at a point (0..1), before the plan's push: temperature,
        /// falling with the ground's height, and humidity.</summary>
        public static void Climate(float2 p, float height, float2 seedOffset, out float temperature, out float humidity)
        {
            temperature = noise.snoise(p * 0.0011f + seedOffset * 0.37f + 7.1f) * 0.5f + 0.5f - height * 0.004f;
            humidity = noise.snoise(p * 0.0011f + seedOffset * 0.53f + 53.9f) * 0.5f + 0.5f;
        }

        /// <summary>The climate of a column whose ground is this high: the fields, a little noise (jitter)
        /// and the plan's push (BASE-4: inside the cradle nothing is cold or desert).</summary>
        public static void ClimateAt(float2 p, int surface, float jitter, in TerrainContext ctx, out float temperature, out float humidity, out bool cradle)
        {
            Climate(p, math.max(0, surface), ctx.SeedOffset, out temperature, out humidity);
            temperature += jitter;
            humidity += jitter;
            cradle = false;
            if (ctx.Map.Plan.IsCreated && ctx.Map.Plan.Length > 0)
                PlanPush.PushClimate(p, ctx.Map.Plan, ref temperature, ref humidity, out cradle);
        }

        /// <summary>One column. Without a feature-site table in the context, sites are computed on
        /// the spot: fine for a few columns, slow in bulk.</summary>
        public static TerrainColumn Column(int x, int z, in TerrainContext ctx)
        {
            float2 seedOffset = ctx.SeedOffset;
            float2 p = new float2(x, z);
            Shape(p, ctx, out int surface, out int caveFloor, out int caveHeight, out int waterTop, out bool bank, out float shore, out bool beach, out int boulder,
                out int caveWater, out byte caveKind);
            // H4-6: o cone do vulcão cobre o terreno (depois da erosão; só no lugar dele).
            byte volcano = 0;
            // No mundo novo o cone já está no terreno: nenhuma caverna de cima se abre nele.
            if (ctx.Map.Blocks.Made)
            {
                int here = ctx.Map.Blocks.Index(new int2(x, z));
                Geo.GeoPlace on = Geo.GeoBlocks.PlaceOf(ctx.Map.Blocks.Cover[here]);
                if (on == Geo.GeoPlace.Volcano || on == Geo.GeoPlace.Crater) { surface = ctx.Map.Blocks.Ground[here]; caveHeight = 0; caveKind = 0; }
            }
            if (ctx.Map.Volcano.Has) VolcanoShape.Column(ctx.Map.Volcano, p + 0.5f, ref surface, ref waterTop, ref caveHeight, ref caveKind, out volcano);
            bool baked = ctx.Map.Blocks.Made;
            ushort cover = baked ? ctx.Map.Blocks.Cover[ctx.Map.Blocks.Index(new int2(x, z))] : (ushort)0;
            Geo.GeoPlace place = Geo.GeoBlocks.PlaceOf(cover);
            // O pé do cone e a cinza seguem o terreno; a cratera é a do vulcão.
            if (baked && volcano != VolcanoShape.Crater)
                volcano = place == Geo.GeoPlace.Crater || place == Geo.GeoPlace.Volcano ? VolcanoShape.Cone : place == Geo.GeoPlace.Ash ? VolcanoShape.Ring : (byte)0;
            bool road = baked && ctx.Map.Blocks.IsRoad(ctx.Map.Blocks.Index(new int2(x, z)));
            if (volcano >= VolcanoShape.Cone) { boulder = 0; beach = false; bank = false; }

            // Climate fields vary over hundreds of voxels; a little fine noise breaks up the
            // borders so biomes meet along a ragged edge instead of a smooth curve.
            float jitter = noise.snoise(p * 0.06f + seedOffset * 3.1f) * 0.025f;
            ClimateAt(p, surface, jitter, ctx, out float temperature, out float humidity, out bool cradle);

            Biome biome = cradle ? Biome.Temperate
                : temperature < 0.24f ? Biome.Cold
                : humidity < 0.38f && temperature > 0.45f ? Biome.Desert
                : Biome.Temperate;

            if (baked) biome = Geo.GeoBlocks.BiomeOf(cover);

            // H4-4: o pântano (lama, poças de 1 de fundo, ilhotas) e a mancha em volta do coração.
            byte swamp = 0, peat = 0;
            bool blight = false, bare = false;
            if (ctx.Map.Swamp.Exists)
            {
                if (volcano == 0 && boulder == 0 && !baked)
                    swamp = Swamp.Ground(ctx.Map.Swamp, p, seedOffset, humidity, !ctx.Map.HasPlan, ref surface, ref waterTop, out peat);
                if (swamp != 0) { beach = false; bank = false; }
                blight = Swamp.Blighted(ctx.Map.Swamp, p + 0.5f);
                bare = Swamp.Bare(ctx.Map.Swamp, p + 0.5f); // H4-7: a madeira morta que o surto deixou
            }

            if (baked && place == Geo.GeoPlace.Swamp && waterTop <= surface && boulder == 0 && !road)
                swamp = Swamp.Marsh(ctx.Map.Swamp, p, seedOffset, ref surface, ref waterTop, out peat);

            const bool mountains = true;
            int rockyFrom = MountainRockFrom;
            // H4-1: a camada profunda, só no relevo natural.
            int deepFloor = 0, deepHeight = 0, deepWater = int.MinValue, deepHall = -1;
            byte deepKind = 0;
            if (TerrainStyles.UsesNaturalLevels(ctx.Map.Style))
                DeepKarst.Carve(p, ctx, surface, ref deepFloor, ref deepHeight, ref deepWater, ref deepKind, ref deepHall);
            return new TerrainColumn
            {
                Volcano = volcano,
                ConeFrom = volcano < VolcanoShape.Cone ? int.MaxValue : baked ? surface - 40 : ctx.Map.Volcano.BaseY - 8,
                Mossy = biome == Biome.Temperate && (baked ? place == Geo.GeoPlace.Forest : AncientGrove.Mossy(ctx.Map, p, seedOffset)),
                Swamp = swamp,
                Peat = peat,
                Blight = blight,
                Bare = bare,
                Road = road && swamp == 0 && waterTop <= surface && caveKind != 3,
                DeepFloor = deepFloor,
                DeepHeight = deepHeight,
                DeepWaterTop = deepHeight > 0 ? math.min(deepWater, deepFloor + deepHeight - 1) : int.MinValue,
                DeepKind = deepHeight > 0 ? deepKind : (byte)0,
                DeepHall = deepHeight > 0 ? deepHall : -1,
                Surface = surface,
                Biome = biome,
                Fine = mountains,
                Riparian = shore == float.MaxValue ? (byte)0 : (byte)(255f * math.saturate(1f - shore / RiparianWidth)),
                Beach = beach && surface < rockyFrom,
                Boulder = boulder > 0,
                RockHeight = (byte)boulder,
                SnowCap = mountains && waterTop <= surface && (baked ? biome == Biome.Cold && surface >= Geo.GeoRules.SnowFrom : surface >= SnowCapFrom),
                Rocky = surface >= rockyFrom || (cover & Geo.GeoBlocks.Rock) != 0,
                Patch = noise.snoise(p * 0.025f + seedOffset * 1.7f + 211.4f) > 0.35f,
                // River banks have clay under the grass, in patches.
                Clay = bank && biome != Biome.Desert && surface < rockyFrom && waterTop <= surface && boulder == 0
                       && noise.snoise(p * 0.09f + seedOffset * 2.9f + 91.7f) > -0.3f,
                CaveFloor = caveFloor,
                CaveHeight = caveHeight,
                CaveWaterTop = caveHeight > 0 ? math.min(caveWater, caveFloor + caveHeight - 1) : int.MinValue,
                CaveKind = caveHeight > 0 || caveKind == 3 ? caveKind : (byte)0,
                WaterTop = waterTop,
            };
        }

        /// <summary>
        /// Index k of the terrace step a voxel height belongs to: TerraceLevel(k) &lt; y &lt;=
        /// TerraceLevel(k + 1), so the voxels of a cliff face between two levels share one k.
        /// </summary>
        public static int StepIndex(int y)
        {
            int k = (int)math.ceil(y / TerraceStep) - 1;
            if (TerraceLevel(k + 1) < y) k++;
            else if (TerraceLevel(k) >= y) k--;
            return k;
        }

        /// <summary>StepIndex with half steps above MountainBase when `fine`.</summary>
        public static int StepIndex(int y, bool fine)
        {
            if (!fine || y <= MountainBase) return StepIndex(y);
            int k = 2 + (int)math.ceil((y - MountainBase) / MountainStep) - 1;
            while (LevelHeight(k + 1, true) < y) k++;
            while (LevelHeight(k, true) >= y) k--;
            return k;
        }

        /// <summary>
        /// Bare rock at height y. The pattern is measured inside the cliff step, so every wall in
        /// a region looks the same: light rock at the bottom of the step and just under the
        /// topsoil, dark rock in the middle.
        /// </summary>
        static ushort Rock(int y, in TerrainColumn column)
        {
            bool sandstone = column.Biome == Biome.Desert && y >= SandstoneBottom;
            int k = StepIndex(y, column.Fine);
            int floor = LevelHeight(k, column.Fine);
            int stepHeight = LevelHeight(k + 1, column.Fine) - floor;
            int rel = y - floor - 1; // 0 = first voxel above the lower level
            int soil = column.Rocky ? 0 : SoilDepth + 1;
            bool dark = rel >= EdgeBand && rel < stepHeight - soil - EdgeBand;
            if (sandstone)
                return dark ? BlockIds.SandstoneDark : BlockIds.Sandstone;
            return dark ? BlockIds.StoneDark : BlockIds.Stone;
        }

        public static ushort TopBlock(in TerrainColumn column)
        {
            if (column.Road) return BlockIds.Trail;
            // H4-6: o cone de basalto com faixas de cinza; o anel de terra de cinza em volta.
            if (column.Volcano >= VolcanoShape.Cone) return VolcanoShape.ConeBlock(column.Surface);
            if (column.Volcano == VolcanoShape.Ring && !column.HasWater) return BlockIds.Ash;
            // H4-4: lama, o fundo das poças e as ilhotas do pântano (corrompidos na mancha).
            if (column.Swamp != SwampGround.None) return Swamp.Top(column);
            if (column.Boulder)
                return BlockIds.Stone;
            if (column.HasWater)
                return column.Fine && column.Patch ? BlockIds.SandDark : BlockIds.Sand; // river and sea beds (gravel patches from 17)
            if (column.Beach)
                return column.Patch ? BlockIds.SandDark : BlockIds.Sand;
            if (column.SnowCap)
                return BlockIds.Snow; // a mountain's peak, whatever the climate below
            if (column.Rocky)
                return column.Biome == Biome.Cold ? BlockIds.Snow : Rock(column.Surface, column);
            ushort top;
            switch (column.Biome)
            {
                case Biome.Desert: return column.Patch ? BlockIds.SandDark : BlockIds.Sand;
                // Snow only on high ground (see Rocky above), so cold lowlands do not look speckled.
                case Biome.Cold: top = BlockIds.ColdGrass; break;
                // Lusher by the rivers (generator 17); moss in the ancient forest (H4-5).
                default: top = column.Mossy ? BlockIds.Moss : column.Patch || column.Riparian > 150 ? BlockIds.GrassDark : BlockIds.Grass; break;
            }
            // H4-4: a mancha mata a grama (relva morta).
            return column.Blight ? Swamp.Wither(top) : top;
        }

        public static ushort BlockAt(int y, in TerrainColumn column, int minY)
        {
            if (y == minY) return BlockIds.Bedrock;
            if (y > column.Surface) return BlockIds.Air; // water, if any, lives in the water layer
            if (column.HasCave && y > column.CaveFloor && y <= column.CaveFloor + column.CaveHeight)
                return BlockIds.Air;
            if (column.HasDeep && column.InDeep(y))
                return BlockIds.Air;
            if (y == column.Surface) return TopBlock(column);
            if (column.Volcano >= VolcanoShape.Cone && y >= column.ConeFrom) return VolcanoShape.ConeBlock(y); // H4-6: o corpo do cone
            if (column.Boulder && y > column.Surface - 3) return BlockIds.Stone;
            // H4-4: a turfa sob a lama (1 a 3 de espessura).
            if (column.Swamp != SwampGround.None && column.Swamp != SwampGround.Islet && y >= column.Surface - column.Peat) return BlockIds.Peat;
            if (!column.Rocky && y >= column.Surface - SoilDepth)
                return column.Biome == Biome.Desert ? BlockIds.Sand : column.Clay ? BlockIds.Clay : BlockIds.Dirt;
            return Rock(y, column);
        }

        /// <summary>Generated water in one voxel: full from just above the ground up to the column's water top.</summary>
        public static byte WaterAt(int y, in TerrainColumn column) =>
            y > column.Surface && y <= column.WaterTop ? Water.Max : (byte)0;

        /// <summary>Fill one subchunk's cells and water (both the subchunk volume long). Returns
        /// whether it holds any water.</summary>
        public static bool Fill(NativeArray<VoxelCell> cells, NativeArray<WaterCell> water, int3 subchunk, in VoxelWorldConfig config, in TerrainContext ctx, in TreeTable table = default, in ColumnTable ground = default)
        {
            int3 size = config.SubchunkSize;
            int3 origin = VoxelMath.SubchunkOrigin(subchunk, size);
            bool anyWater = false;
            bool known = ground.TryGet(subchunk.xz, size, out NativeArray<TerrainColumn> columns, out NativeArray<int> northRow);
            if (!known) columns = new NativeArray<TerrainColumn>(size.x * size.z, Allocator.Temp);
            int lowest = int.MaxValue, highest = int.MinValue;
            for (int z = 0; z < size.z; z++)
            for (int x = 0; x < size.x; x++)
            {
                TerrainColumn c = known ? columns[x + z * size.x] : Column(origin.x + x, origin.z + z, ctx);
                if (!known) columns[x + z * size.x] = c;
                lowest = math.min(lowest, c.Surface);
                highest = math.max(highest, c.Surface);
            }

            var trees = new NativeList<TreeSite>(16, Allocator.Temp);
            var bushes = new NativeList<int3>(8, Allocator.Temp);
            // Flora only matters where this subchunk spans the ground and the air above it.
            if (origin.y + size.y > lowest && origin.y <= highest + Flora.MaxHeight)
                Flora.Collect(origin.xz, origin.xz + size.xz - 1, ctx, trees, bushes, table);
            for (int t = trees.Length - 1; t >= 0; t--)
            {
                // Keep only trees that reach into this subchunk's height range.
                if (trees[t].Base.y > origin.y + size.y - 1 || trees[t].Top < origin.y) trees.RemoveAtSwapBack(t);
            }

            // H4-5: as árvores ancestrais que encostam neste pedaço.
            var ancient = new NativeList<int>(4, Allocator.Temp);
            if (ctx.Map.Forest.Exists)
                AncientGrove.Collect(ctx.Map, origin, origin + size - 1, ancient);
            bool forest = ctx.Map.Forest.Exists && ctx.Map.Forest.Shape.Edge(origin.xz + size.xz / 2) <= size.x;
            // H4-4: o pântano perto (salgueiros, coração, raízes, palafita, plantas) e a mancha (folhas que caem).
            SwampSite swampSite = ctx.Map.Swamp;
            float swampReach = SwampRules.EdgeWobble + SwampRules.BlightBeyond + size.x;
            float2 subMid = (float2)(origin.xz + size.xz / 2);
            bool swampNear = swampSite.Exists && (swampSite.Shape.Edge(subMid) <= swampReach
                // H4-7: o coração nascido da semente e a própria semente, fora do pântano.
                || (swampSite.HeartMoved && math.distance(subMid, swampSite.HeartCentre) <= Hearth.Village.WorldEventRules.SeedMax + SwampRules.RootDistance + size.x)
                || (swampSite.SeedBlight > 0f && math.distance(subMid, swampSite.SeedAt) <= swampSite.SeedBlight + size.x));
            var willows = new NativeList<int4>(8, Allocator.Temp);
            if (swampNear && origin.y + size.y > lowest && origin.y <= highest + 16)
                Swamp.CollectWillows(swampSite, ctx, origin.xz, origin.xz + size.xz - 1, willows);

            // Ore veins, wherever this subchunk holds rock.
            var ore = new NativeArray<ushort>(cells.Length, Allocator.Temp);
            if (origin.y <= highest)
                Geology.Stamp(ore, origin, size, ctx);

            // H4-3: os paredões de gelo nas encostas frias voltadas ao norte (+z), da neve eterna
            // para cima: a altura do chão da coluna seguinte ao norte de cada uma.
            bool iceWalls = highest >= MassifRules.IceWallFrom && origin.y + size.y > MassifRules.IceWallFrom && origin.y <= highest;
            if (iceWalls && !known)
            {
                northRow = new NativeArray<int>(size.x, Allocator.Temp);
                for (int x = 0; x < size.x; x++)
                    northRow[x] = Column(origin.x + x, origin.z + size.z, ctx).Surface;
            }

            for (int z = 0; z < size.z; z++)
            for (int x = 0; x < size.x; x++)
            {
                TerrainColumn column = columns[x + z * size.x];
                int rock = LooseRockHeight(origin.x + x, origin.z + z, column, ctx.SeedOffset);
                bool deepProps = ctx.Map.DeepPropColumns.IsCreated && ctx.Map.DeepPropColumns.Contains(new int2(origin.x + x, origin.z + z));
                for (int y = 0; y < size.y; y++)
                {
                    int i = VoxelMath.LocalIndex(new int3(x, y, z), size);
                    var v = new int3(origin.x + x, origin.y + y, origin.z + z);
                    ushort block = BlockAt(v.y, column, config.MinY);
                    if (ore[i] != 0 && Geology.IsHostRock(block))
                        block = ore[i];
                    // H4-3: a rocha à mostra ao norte, no frio e acima da neve eterna, é gelo.
                    if (iceWalls && v.y >= MassifRules.IceWallFrom && column.Biome == Biome.Cold && Geology.IsHostRock(block)
                        && v.y > (z + 1 < size.z ? columns[x + (z + 1) * size.x].Surface : northRow[x]))
                        block = BlockIds.Ice;
                    // H4-3: lagos e rios do bioma Frio acima de 60 cobertos por 2 de gelo.
                    if (block == BlockIds.Air && column.Biome == Biome.Cold && column.HasWater && column.WaterTop > MassifRules.IceAbove
                        && v.y > column.WaterTop - MassifRules.IceThickness && v.y <= column.WaterTop && v.y > column.Surface)
                        block = BlockIds.Ice;
                    if (block == BlockIds.Air && column.HasCave && v.y > column.CaveFloor && v.y <= column.CaveFloor + column.CaveHeight)
                        block = Speleothem(v, column, ctx.SeedOffset);
                    if (block == BlockIds.Air && column.HasCave && v.y == column.CaveFloor + 1 && !column.HasCaveWater
                        && TryMushroom(v.x, v.z, column, ctx.SeedOffset, out _))
                        block = BlockIds.Mushroom;
                    if (block == BlockIds.Air && column.HasDeep && column.InDeep(v.y))
                    {
                        // A camada profunda tem as mesmas estalactites e cogumelos comuns.
                        TerrainColumn deep = DeepAsCave(column);
                        block = Speleothem(v, deep, ctx.SeedOffset);
                        if (block == BlockIds.Air && v.y == deep.CaveFloor + 1 && !deep.HasCaveWater && TryMushroom(v.x, v.z, deep, ctx.SeedOffset, out _))
                            block = BlockIds.Mushroom;
                    }
                    // H4-6: o interior do vulcão (o ninho, os túneis, as poças do chão do ninho).
                    if (column.Volcano >= VolcanoShape.Cone) block = VolcanoShape.Carve(ctx.Map.Volcano, v, block);
                    if (deepProps && ctx.Map.DeepProps.TryGetValue(v, out ushort prop))
                        block = prop;
                    if (block == BlockIds.Air && forest && v.y > column.TopHeight)
                        block = AncientGrove.Generated(ctx.Map, ancient, v, column.Surface, column.Mossy && !column.HasWater, ctx.SeedOffset);
                    // H4-4: o coração, as raízes, a palafita, os salgueiros e as plantas do pântano.
                    if (block == BlockIds.Air && swampNear && v.y > column.TopHeight)
                    {
                        block = Swamp.StructureBlock(swampSite, v);
                        for (int k = 0; k < willows.Length && block == BlockIds.Air; k++)
                            block = Swamp.WillowBlock(willows[k], v, column.Blight);
                        if (block == BlockIds.Air && v.y == column.Surface + 1)
                            block = Swamp.PlantAt(swampSite, column, v.xz, ctx.SeedOffset);
                    }
                    if (block == BlockIds.Air && v.y > column.Surface && !column.HasWater)
                    {
                        for (int t = 0; t < trees.Length && block == BlockIds.Air; t++)
                            block = Flora.TreeBlock(trees[t], v);
                        // H4-4: na mancha as árvores perdem as folhas (fica o tronco nu).
                        if ((column.Blight || column.Bare) && (block == BlockIds.OakLeaves || block == BlockIds.PineLeaves)) block = BlockIds.Air;
                        for (int b = 0; b < bushes.Length && block == BlockIds.Air; b++)
                            if (bushes[b].Equals(v)) block = BlockIds.BerryBush;
                        if (block == BlockIds.Air && v.y <= column.Surface + rock)
                            block = BlockIds.LooseStone;
                    }
                    cells[i] = new VoxelCell(block);
                    byte amount = block == BlockIds.Air ? WaterAt(v.y, column) : (byte)0;
                    if (block == BlockIds.Air && column.HasCaveWater && v.y > column.CaveFloor && v.y <= column.CaveWaterTop)
                        amount = Water.Max;
                    if (block == BlockIds.Air && column.HasDeepWater && v.y > column.DeepFloor && v.y <= column.DeepWaterTop)
                        amount = Water.Max;
                    water[i] = new WaterCell { Amount = amount };
                    anyWater |= amount > 0;
                }
            }
            trees.Dispose();
            bushes.Dispose();
            ancient.Dispose();
            willows.Dispose();
            ore.Dispose();
            if (!known) columns.Dispose();
            return anyWater;
        }
    }

    /// <summary>Generates freshly created subchunks in parallel, then re-applies their stored edits.</summary>
    [BurstCompile]
    public struct GenerateSubchunksJob : IJobParallelFor
    {
        [ReadOnly] public NativeArray<Entity> Entities;
        [ReadOnly] public NativeArray<int3> Coords;

        // Each index writes only its own entity's buffers.
        [NativeDisableParallelForRestriction] public BufferLookup<VoxelCell> Cells;
        [NativeDisableParallelForRestriction] public BufferLookup<WaterCell> WaterCells;

        [ReadOnly] public NativeHashMap<VoxelDeltaKey, ushort> Deltas;
        [ReadOnly] public NativeParallelMultiHashMap<int3, int> DeltaIndex;
        [ReadOnly] public NativeHashMap<VoxelDeltaKey, byte> WaterKept;
        [ReadOnly] public NativeParallelMultiHashMap<int3, int> WaterKeptIndex;

        public VoxelWorldConfig Config;
        [ReadOnly] public TerrainContext Context;
        /// <summary>The trees near these subchunks, already worked out.</summary>
        [ReadOnly] public TreeTable Trees;
        /// <summary>And the columns of ground under them.</summary>
        [ReadOnly] public ColumnTable Ground;

        public void Execute(int i)
        {
            int3 coord = Coords[i];
            NativeArray<VoxelCell> cells = Cells[Entities[i]].AsNativeArray();
            var water = new NativeArray<WaterCell>(cells.Length, Allocator.Temp);
            bool anyWater = TerrainGenerator.Fill(cells, water, coord, Config, Context, Trees, Ground);

            if (DeltaIndex.TryGetFirstValue(coord, out int local, out var it))
            {
                do
                {
                    ushort block = Deltas[new VoxelDeltaKey(coord, local)];
                    cells[local] = new VoxelCell(block);
                    if (block != BlockIds.Air)
                        water[local] = default; // something was built where generated water stood
                } while (DeltaIndex.TryGetNextValue(out local, ref it));
            }

            // The water as it was left (a dam's reservoir, a drained pool), kept or saved.
            if (WaterKeptIndex.IsCreated && WaterKeptIndex.TryGetFirstValue(coord, out int kept, out var kit))
            {
                do
                {
                    byte amount = WaterKept[new VoxelDeltaKey(coord, kept)];
                    water[kept] = new WaterCell { Amount = amount };
                    anyWater |= amount > 0;
                } while (WaterKeptIndex.TryGetNextValue(out kept, ref kit));
            }

            DynamicBuffer<WaterCell> waterBuffer = WaterCells[Entities[i]];
            if (anyWater)
            {
                waterBuffer.ResizeUninitialized(cells.Length);
                waterBuffer.AsNativeArray().CopyFrom(water);
            }
            else
            {
                waterBuffer.Clear();
            }
        }
    }
}
