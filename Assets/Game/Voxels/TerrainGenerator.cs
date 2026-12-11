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

        public bool HasCave => CaveHeight > 0;
        public bool HasWater => WaterTop > Surface;

        /// <summary>Highest voxel that is not air: the water surface if any, else the ground.</summary>
        public int TopHeight => math.max(Surface, WaterTop);

        /// <summary>Lowest ground a villager can stand on in this column: the cave floor if
        /// there is a cave, otherwise the surface.</summary>
        public int LowestFloor => HasCave ? math.min(Surface, CaveFloor) : Surface;
    }

    /// <summary>Terrain features that sit on a cliff line and change how two levels meet.</summary>
    public enum FeatureKind : byte
    {
        /// <summary>A notch cut into the plateau: the whole area drops to the lower level, with a
        /// flat floor and cliffs around, as if a hole had been opened in the mountain.</summary>
        Valley = 1,
        /// <summary>The same cut but only in the bottom layers: the rock above stays as a roof. A
        /// tunnel runs into the mountain at the lower level and ends in a chamber.</summary>
        CaveMouth = 2,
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

        public float2 Across => new float2(-Uphill.y, Uphill.x);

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
    /// - Features, placed sparsely (at most one per <see cref="FeatureCellSize"/> cell) and only
    ///   on real cliff walls: valleys (a notch with straight walls where the area drops to the
    ///   lower level, flat floor) and cave mouths (the same cut only in the bottom layers, with a roof,
    ///   leading through a tunnel to a chamber; the future cave network connects there).
    /// - Colour: ground is painted by biome (temperate, desert, cold), from large temperature and
    ///   humidity fields, with temperature dropping with altitude. The highest levels show bare
    ///   rock. Cliff faces show horizontal rock bands; flat ground has darker patches.
    /// TerrainPreview / the Hearth > Terrain menu exports a relief map for judging a seed.
    /// Lakes, flowing water and the cave network come later; bump <see cref="CurrentVersion"/> whenever output for
    /// an existing seed changes.
    /// </summary>
    public static class TerrainGenerator
    {
        public const int CurrentVersion = 13;

        /// <summary>
        /// Average height of one terrace step, so of a typical cliff: 12.5 voxels, five times a
        /// 2.5-voxel villager. Levels sit at floor(k * 12.5), so steps alternate 12 and 13 voxels.
        /// </summary>
        public const float TerraceStep = 12.5f;

        /// <summary>Side of the grid cell that holds at most one feature: features are at least
        /// ~40% of this apart. Prototype value.</summary>
        public const int FeatureCellSize = 192;

        /// <summary>Chance that a cell has a feature (it also needs a cliff line nearby).</summary>
        public const float FeatureChance = 0.45f;

        /// <summary>Share of valleys among features; the rest are cave mouths.</summary>
        public const float ValleyShare = 0.6f;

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
            return (int)math.floor(ctx.Map.HeightAt(sample + EdgeWarp(sample, ctx.SeedOffset)) / TerraceStep);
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

        /// <summary>Terrace level index of the column containing a point, after the majority filter.</summary>
        static int TerraceIndexAt(float2 p, in TerrainContext ctx) =>
            MajorityTerraceIndex((int2)math.floor(p / WallGrain), ctx);

        /// <summary>Depth of a river bed below its banks, and of the water surface below the banks.</summary>
        public const int RiverBedDepth = 3;
        public const int RiverWaterDepth = 1;

        /// <summary>Where a river passes through a map cell: its centre, nudged by smooth noise
        /// so that consecutive cells make the river meander instead of running in straight
        /// 45/90-degree lines. Shared by both segments that meet there, so the channel is unbroken.</summary>
        public static float2 RiverPoint(int2 cell, float2 seedOffset)
        {
            float2 q = (float2)cell * 0.23f + seedOffset * 2.3f;
            return WorldMap.CellCentre(cell) + new float2(noise.snoise(q), noise.snoise(q + 47.3f)) * 3.2f;
        }

        /// <summary>
        /// If the column lies in a river channel, the level of the river's banks there. The channel
        /// follows the map's drainage from cell to downstream cell (through RiverPoint); its level
        /// comes from the eroded height along that segment, so it only ever steps down
        /// (waterfalls at cliffs) and never sits below the shore.
        /// </summary>
        public static bool RiverLevel(float2 p, in TerrainContext ctx, out int level)
        {
            ref readonly WorldMap map = ref ctx.Map;
            level = int.MaxValue;
            float2 centre = p + 0.5f;
            int2 cell = WorldMap.CellOf(centre);
            for (int dz = -2; dz <= 2; dz++)
            for (int dx = -2; dx <= 2; dx++)
            {
                int2 c = cell + new int2(dx, dz);
                if (!map.InBounds(c)) continue;
                int i = map.Index(c);
                if (!map.IsRiver(i)) continue;
                int r = map.Downstream[i];
                float2 a = RiverPoint(c, ctx.SeedOffset);
                float2 b = RiverPoint(map.CellOfIndex(r), ctx.SeedOffset);
                float2 ab = b - a;
                float t = math.saturate(math.dot(centre - a, ab) / math.lengthsq(ab));
                if (math.distance(centre, a + ab * t) >= map.RiverHalfWidth(i))
                    continue;
                float h = math.max(math.lerp(map.Height[i], map.Height[r], t), WorldMap.SeaLevel);
                level = math.min(level, TerraceLevel((int)math.floor(h / TerraceStep)));
            }
            return level != int.MaxValue;
        }

        /// <summary>Ground height, any cave opening under it, and the water standing on it.</summary>
        static void Shape(float2 p, in TerrainContext ctx, out int surface, out int caveFloor, out int caveHeight, out int waterTop)
        {
            float2 seedOffset = ctx.SeedOffset;
            // Snapped to terrace levels: flat plateaus, vertical cliffs between them, decided on
            // the WallGrain grid and cleaned by the majority filter.
            surface = TerraceLevel(MajorityTerraceIndex((int2)math.floor(p / WallGrain), ctx));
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
                        int height = (int)math.floor(top);
                        if (height > caveHeight)
                        {
                            caveFloor = site.LowerLevel;
                            caveHeight = height;
                        }
                        break;
                    }
                }
            }

            if (surface < WorldMap.SeaLevel)
            {
                // Below the shore: sea floor, flooded up to the sea surface.
                waterTop = WorldMap.SeaWaterTop;
            }
            else if (RiverLevel(p, ctx, out int riverLevel))
            {
                // A channel cut into the terrace floor, water one voxel below the banks.
                int banks = math.min(surface, riverLevel);
                surface = banks - RiverBedDepth;
                waterTop = banks - RiverWaterDepth;
            }

            if (caveHeight > 0)
            {
                // Keep a roof: never open the cave closer than MinCaveRoof to the surface. Where
                // the ground is already at or below the cave floor (outside the cliff), or under
                // water, there is nothing to carve.
                caveHeight = math.min(caveHeight, surface - MinCaveRoof - caveFloor);
                if (caveHeight <= 0 || waterTop > surface)
                    caveHeight = 0;
            }
        }

        static uint SeedHash(float2 seedOffset) => math.hash(math.asuint(seedOffset));

        /// <summary>
        /// The feature of one grid cell, if it has one. Deterministic per seed and cell. Starts
        /// from the best of a few random points by closeness to a cliff line, then walks across
        /// the wall to anchor the feature exactly where the real terrace steps up one level, so
        /// the floor of a valley or cave meets the ground outside. A cell with no such wall
        /// nearby gets none. Expensive: generation reads sites from a FeatureSiteGrid.
        /// </summary>
        public static bool TryGetFeatureSite(int2 cell, in TerrainContext ctx, out FeatureSite site)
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
                float level = ctx.Map.HeightAt(candidate) / TerraceStep;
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

            if (TerraceLevel(lowIndex) < WorldMap.SeaLevel)
                return false; // the foot of this wall is under the sea

            site.Exists = true;
            site.Anchor = math.floor(best + uphill * wall) + 0.5f - uphill * 0.5f;
            site.Uphill = uphill;
            site.LowerLevel = TerraceLevel(lowIndex);
            site.UpperLevel = TerraceLevel(lowIndex + 1);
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

        /// <summary>One column. Without a feature-site table in the context, sites are computed on
        /// the spot: fine for a few columns, slow in bulk.</summary>
        public static TerrainColumn Column(int x, int z, in TerrainContext ctx)
        {
            float2 seedOffset = ctx.SeedOffset;
            float2 p = new float2(x, z);
            Shape(p, ctx, out int surface, out int caveFloor, out int caveHeight, out int waterTop);

            // Climate fields vary over hundreds of voxels; a little fine noise breaks up the
            // borders so biomes meet along a ragged edge instead of a smooth curve.
            float jitter = noise.snoise(p * 0.06f + seedOffset * 3.1f) * 0.025f;
            float temperature = noise.snoise(p * 0.0011f + seedOffset * 0.37f + 7.1f) * 0.5f + 0.5f
                                - math.max(0, surface) * 0.004f + jitter;
            float humidity = noise.snoise(p * 0.0011f + seedOffset * 0.53f + 53.9f) * 0.5f + 0.5f + jitter;

            Biome biome = temperature < 0.24f ? Biome.Cold
                : humidity < 0.38f && temperature > 0.45f ? Biome.Desert
                : Biome.Temperate;

            return new TerrainColumn
            {
                Surface = surface,
                Biome = biome,
                Rocky = surface >= RockyFromHeight,
                Patch = noise.snoise(p * 0.025f + seedOffset * 1.7f + 211.4f) > 0.35f,
                CaveFloor = caveFloor,
                CaveHeight = caveHeight,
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

        /// <summary>
        /// Bare rock at height y. The pattern is measured inside the cliff step, so every wall in
        /// a region looks the same: light rock at the bottom of the step and just under the
        /// topsoil, dark rock in the middle.
        /// </summary>
        static ushort Rock(int y, in TerrainColumn column)
        {
            bool sandstone = column.Biome == Biome.Desert && y >= SandstoneBottom;
            int k = StepIndex(y);
            int floor = TerraceLevel(k);
            int stepHeight = TerraceLevel(k + 1) - floor;
            int rel = y - floor - 1; // 0 = first voxel above the lower level
            int soil = column.Rocky ? 0 : SoilDepth + 1;
            bool dark = rel >= EdgeBand && rel < stepHeight - soil - EdgeBand;
            if (sandstone)
                return dark ? BlockIds.SandstoneDark : BlockIds.Sandstone;
            return dark ? BlockIds.StoneDark : BlockIds.Stone;
        }

        public static ushort TopBlock(in TerrainColumn column)
        {
            if (column.HasWater)
                return BlockIds.Sand; // river and sea beds
            if (column.Rocky)
                return column.Biome == Biome.Cold ? BlockIds.Snow : Rock(column.Surface, column);
            switch (column.Biome)
            {
                case Biome.Desert: return column.Patch ? BlockIds.SandDark : BlockIds.Sand;
                // Snow only on high ground (see Rocky above), so cold lowlands do not look speckled.
                case Biome.Cold: return BlockIds.ColdGrass;
                default: return column.Patch ? BlockIds.GrassDark : BlockIds.Grass;
            }
        }

        public static ushort BlockAt(int y, in TerrainColumn column, int minY)
        {
            if (y == minY) return BlockIds.Bedrock;
            if (y > column.Surface) return BlockIds.Air; // water, if any, lives in the water layer
            if (column.HasCave && y > column.CaveFloor && y <= column.CaveFloor + column.CaveHeight)
                return BlockIds.Air;
            if (y == column.Surface) return TopBlock(column);
            if (!column.Rocky && y >= column.Surface - SoilDepth)
                return column.Biome == Biome.Desert ? BlockIds.Sand : BlockIds.Dirt;
            return Rock(y, column);
        }

        /// <summary>Generated water in one voxel: full from just above the ground up to the column's water top.</summary>
        public static byte WaterAt(int y, in TerrainColumn column) =>
            y > column.Surface && y <= column.WaterTop ? Water.Max : (byte)0;

        /// <summary>Fill one subchunk's cells and water (both the subchunk volume long). Returns
        /// whether it holds any water.</summary>
        public static bool Fill(NativeArray<VoxelCell> cells, NativeArray<WaterCell> water, int3 subchunk, in VoxelWorldConfig config, in TerrainContext ctx)
        {
            int3 size = config.SubchunkSize;
            int3 origin = VoxelMath.SubchunkOrigin(subchunk, size);
            bool anyWater = false;
            var columns = new NativeArray<TerrainColumn>(size.x * size.z, Allocator.Temp);
            int lowest = int.MaxValue, highest = int.MinValue;
            for (int z = 0; z < size.z; z++)
            for (int x = 0; x < size.x; x++)
            {
                TerrainColumn c = Column(origin.x + x, origin.z + z, ctx);
                columns[x + z * size.x] = c;
                lowest = math.min(lowest, c.Surface);
                highest = math.max(highest, c.Surface);
            }

            var trees = new NativeList<TreeSite>(16, Allocator.Temp);
            var bushes = new NativeList<int3>(8, Allocator.Temp);
            // Flora only matters where this subchunk spans the ground and the air above it.
            if (origin.y + size.y > lowest && origin.y <= highest + Flora.MaxHeight)
                Flora.Collect(origin.xz, origin.xz + size.xz - 1, ctx, trees, bushes);
            for (int t = trees.Length - 1; t >= 0; t--)
            {
                // Keep only trees that reach into this subchunk's height range.
                if (trees[t].Base.y > origin.y + size.y - 1 || trees[t].Top < origin.y) trees.RemoveAtSwapBack(t);
            }

            for (int z = 0; z < size.z; z++)
            for (int x = 0; x < size.x; x++)
            {
                TerrainColumn column = columns[x + z * size.x];
                for (int y = 0; y < size.y; y++)
                {
                    int i = VoxelMath.LocalIndex(new int3(x, y, z), size);
                    var v = new int3(origin.x + x, origin.y + y, origin.z + z);
                    ushort block = BlockAt(v.y, column, config.MinY);
                    if (block == BlockIds.Air && v.y > column.Surface && !column.HasWater)
                    {
                        for (int t = 0; t < trees.Length && block == BlockIds.Air; t++)
                            block = Flora.TreeBlock(trees[t], v);
                        for (int b = 0; b < bushes.Length && block == BlockIds.Air; b++)
                            if (bushes[b].Equals(v)) block = BlockIds.BerryBush;
                    }
                    cells[i] = new VoxelCell(block);
                    byte amount = block == BlockIds.Air ? WaterAt(v.y, column) : (byte)0;
                    water[i] = new WaterCell { Amount = amount };
                    anyWater |= amount > 0;
                }
            }
            trees.Dispose();
            bushes.Dispose();
            columns.Dispose();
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

        public VoxelWorldConfig Config;
        [ReadOnly] public TerrainContext Context;

        public void Execute(int i)
        {
            int3 coord = Coords[i];
            NativeArray<VoxelCell> cells = Cells[Entities[i]].AsNativeArray();
            var water = new NativeArray<WaterCell>(cells.Length, Allocator.Temp);
            bool anyWater = TerrainGenerator.Fill(cells, water, coord, Config, Context);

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
