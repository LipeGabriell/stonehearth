using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace Hearth.Voxels
{
    /// <summary>Computes surface heights for a rectangle of columns in parallel.</summary>
    [BurstCompile]
    public struct SurfaceHeightJob : IJobParallelFor
    {
        public int Width;
        public int2 Origin;
        [ReadOnly] public TerrainContext Context;
        [WriteOnly] public NativeArray<int> Heights;

        public void Execute(int i)
        {
            int x = i % Width;
            int z = i / Width;
            Heights[i] = TerrainGenerator.SurfaceHeight(Origin.x + x, Origin.y + z, Context);
        }
    }

    /// <summary>Computes, per column, the top height (water surface or ground), the block on top
    /// (water included) and the lowest floor (a cave or river bed under it, if any).</summary>
    [BurstCompile]
    public struct TerrainColumnJob : IJobParallelFor
    {
        public int Width;
        public int2 Origin;
        [ReadOnly] public TerrainContext Context;
        [WriteOnly] public NativeArray<int> Heights;
        [WriteOnly] public NativeArray<ushort> TopBlocks;
        [WriteOnly] public NativeArray<int> LowestFloors;

        public void Execute(int i)
        {
            TerrainColumn column = TerrainGenerator.Column(Origin.x + i % Width, Origin.y + i / Width, Context);
            Heights[i] = column.TopHeight;
            TopBlocks[i] = column.HasWater ? BlockIds.Water : TerrainGenerator.TopBlock(column);
            LowestFloors[i] = column.LowestFloor;
        }
    }

    /// <summary>Computes full columns on a strided grid: column (i, j) is at Origin + (i, j) * Step.</summary>
    [BurstCompile]
    public struct ColumnGridJob : IJobParallelFor
    {
        public int Width;
        public int2 Origin;
        public int Step;
        [ReadOnly] public TerrainContext Context;
        [WriteOnly] public NativeArray<TerrainColumn> Columns;

        public void Execute(int i)
        {
            int2 p = Origin + new int2(i % Width, i / Width) * Step;
            Columns[i] = TerrainGenerator.Column(p.x, p.y, Context);
        }
    }

    /// <summary>
    /// Top-down shaded relief map of the generated surface, one pixel per voxel column, for judging
    /// how a seed's terrain is laid out without loading it. Each pixel takes the colour of the
    /// block on top, so biomes, bare rock, rivers and the sea show; columns over a cave are drawn
    /// dark purple.
    /// Cliff edges (a rise of 2 or more,
    /// needing stairs) are drawn dark; natural one-voxel steps lighter. A grid line every
    /// <paramref name="gridEverySubchunks"/> subchunks gives scale. North (+z) is up.
    /// </summary>
    public static class TerrainPreview
    {
        public struct Stats
        {
            /// <summary>Share of columns exactly on a terrace level.</summary>
            public float OnTerraceLevel;
            /// <summary>Share of neighbouring column pairs at the same height.</summary>
            public float Flat;
            /// <summary>Share of neighbouring pairs a villager climbs on foot (1 to CharacterScale.MaxClimb).</summary>
            public float WalkableSteps;
            /// <summary>Share of neighbouring pairs exactly one voxel apart (should stay rare).</summary>
            public float OneVoxelSteps;
            /// <summary>Share of neighbouring pairs taller than a villager climbs: cliffs that need stairs.</summary>
            public float Cliffs;
            /// <summary>Mean rise across cliffs, including partial ones where terraces blend into slopes.</summary>
            public float MeanCliffHeight;
            /// <summary>Mean rise across cliffs whose top and bottom both sit on terrace levels:
            /// the designed cliff, 12.5 voxels between adjacent levels.</summary>
            public float MeanTerraceCliffHeight;
            public int MinHeight;
            public int MaxHeight;

            public override string ToString() =>
                $"on terrace level {OnTerraceLevel:P1}, flat {Flat:P1}, walkable steps {WalkableSteps:P2} (1-voxel {OneVoxelSteps:P2}), " +
                $"cliffs needing stairs {Cliffs:P2}, mean cliff {MeanCliffHeight:F1} (terrace-to-terrace {MeanTerraceCliffHeight:F1}), height {MinHeight}..{MaxHeight}";
        }

        public static Stats Measure(NativeArray<int> heights, int2 size, bool fine = false)
        {
            int onLevel = 0, pairs = 0, flat = 0, walkable = 0, oneVoxel = 0, cliffs = 0, terraceCliffs = 0;
            long cliffRise = 0, terraceCliffRise = 0;
            int minH = int.MaxValue, maxH = int.MinValue;
            for (int z = 0; z < size.y; z++)
            for (int x = 0; x < size.x; x++)
            {
                int c = heights[x + z * size.x];
                minH = math.min(minH, c);
                maxH = math.max(maxH, c);
                if (TerrainGenerator.IsLevel(c, fine)) onLevel++;
                if (x + 1 < size.x) Count(c, heights[x + 1 + z * size.x]);
                if (z + 1 < size.y) Count(c, heights[x + (z + 1) * size.x]);
            }

            void Count(int a, int b)
            {
                int rise = math.abs(a - b);
                pairs++;
                if (rise == 0) flat++;
                else if (rise <= CharacterScale.MaxClimb)
                {
                    walkable++;
                    if (rise == 1) oneVoxel++;
                }
                else
                {
                    cliffs++;
                    cliffRise += rise;
                    if (TerrainGenerator.IsLevel(a, fine) && TerrainGenerator.IsLevel(b, fine))
                    {
                        terraceCliffs++;
                        terraceCliffRise += rise;
                    }
                }
            }

            return new Stats
            {
                OnTerraceLevel = onLevel / (float)(size.x * size.y),
                Flat = flat / (float)pairs,
                WalkableSteps = walkable / (float)pairs,
                OneVoxelSteps = oneVoxel / (float)pairs,
                Cliffs = cliffs / (float)pairs,
                MeanCliffHeight = cliffs > 0 ? cliffRise / (float)cliffs : 0f,
                MeanTerraceCliffHeight = terraceCliffs > 0 ? terraceCliffRise / (float)terraceCliffs : 0f,
                MinHeight = minH,
                MaxHeight = maxH,
            };
        }

        /// <summary>Columns at Origin + (i, j) * step for i, j below count, computed in a Burst job.</summary>
        public static NativeArray<TerrainColumn> ComputeColumns(in TerrainContext ctx, int2 origin, int2 count, int step, Allocator allocator)
        {
            var columns = new NativeArray<TerrainColumn>(count.x * count.y, allocator);
            TerrainContext withSites = ctx.WithSites(origin, origin + (count - 1) * step, Allocator.TempJob);
            new ColumnGridJob
            {
                Width = count.x,
                Origin = origin,
                Step = step,
                Context = withSites,
                Columns = columns,
            }.Schedule(columns.Length, 64).Complete();
            withSites.Sites.Dispose();
            return columns;
        }

        /// <summary>Ground heights (river and sea beds) of a rectangle of columns.</summary>
        public static NativeArray<int> ComputeHeights(in TerrainContext ctx, int2 origin, int2 size, Allocator allocator)
        {
            var heights = new NativeArray<int>(size.x * size.y, allocator);
            TerrainContext withSites = ctx.WithSites(origin, origin + size - 1, Allocator.TempJob);
            new SurfaceHeightJob
            {
                Width = size.x,
                Origin = origin,
                Context = withSites,
                Heights = heights,
            }.Schedule(heights.Length, 256).Complete();
            withSites.Sites.Dispose();
            return heights;
        }

        /// <summary>Relief map of a whole world of the given size (its world map is built here).</summary>
        public static Texture2D RenderReliefMap(ulong seed, int2 sizeInVoxels, int subchunkWidth = 16, int gridEverySubchunks = 10)
        {
            using var map = WorldMap.Create(seed, sizeInVoxels, Allocator.TempJob);
            return RenderReliefMap(TerrainContext.For(seed, map), sizeInVoxels, subchunkWidth, gridEverySubchunks);
        }

        public static Texture2D RenderReliefMap(in TerrainContext ctx, int2 sizeInVoxels, int subchunkWidth = 16, int gridEverySubchunks = 10)
        {
            int w = sizeInVoxels.x;
            int h = sizeInVoxels.y;
            using var heights = new NativeArray<int>(w * h, Allocator.TempJob);
            using var topBlocks = new NativeArray<ushort>(w * h, Allocator.TempJob);
            using var lowestFloors = new NativeArray<int>(w * h, Allocator.TempJob);
            TerrainContext withSites = ctx.WithSites(int2.zero, sizeInVoxels - 1, Allocator.TempJob);
            new TerrainColumnJob
            {
                Width = w,
                Origin = int2.zero,
                Context = withSites,
                Heights = heights,
                TopBlocks = topBlocks,
                LowestFloors = lowestFloors,
            }.Schedule(heights.Length, 256).Complete();
            withSites.Sites.Dispose();

            int minH = int.MaxValue, maxH = int.MinValue;
            for (int i = 0; i < heights.Length; i++)
            {
                minH = math.min(minH, heights[i]);
                maxH = math.max(maxH, heights[i]);
            }

            int H(int x, int z) => heights[math.clamp(x, 0, w - 1) + math.clamp(z, 0, h - 1) * w];

            BlobAssetReference<BlockDefinitionsBlob> blocks = BlockCatalog.CreateDefault(Allocator.Persistent);
            var topColors = new float3[blocks.Value.Blocks.Length];
            for (int b = 0; b < topColors.Length; b++)
            {
                Color32 c = blocks.Value.Blocks[b].Top;
                topColors[b] = new float3(c.r, c.g, c.b) / 255f;
            }
            blocks.Dispose();

            float3 sun = math.normalize(new float3(-1f, 1.6f, 1f));
            int grid = subchunkWidth * gridEverySubchunks;

            var pixels = new Color32[w * h];
            for (int z = 0; z < h; z++)
            for (int x = 0; x < w; x++)
            {
                int c = H(x, z);
                float t = maxH > minH ? (c - minH) / (float)(maxH - minH) : 0f;
                float3 color = topColors[topBlocks[x + z * w]] * (0.8f + 0.35f * t);

                float3 normal = math.normalize(new float3(H(x - 1, z) - H(x + 1, z), 2f, H(x, z - 1) - H(x, z + 1)));
                color *= 0.6f + 0.55f * math.max(0f, math.dot(normal, sun));

                int rise = math.max(
                    math.max(math.abs(H(x + 1, z) - c), math.abs(H(x - 1, z) - c)),
                    math.max(math.abs(H(x, z + 1) - c), math.abs(H(x, z - 1) - c)));
                if (rise > CharacterScale.MaxClimb) color *= 0.35f;  // cliff: needs stairs
                else if (rise > 0) color *= 0.8f;                    // step a villager climbs on foot

                if (lowestFloors[x + z * w] < c && topBlocks[x + z * w] != BlockIds.Water)
                    color = math.lerp(color * 0.45f, new float3(0.25f, 0.15f, 0.35f), 0.35f); // cave underneath

                if (grid > 0 && (x % grid == 0 || z % grid == 0))
                    color = math.lerp(color, new float3(1f), 0.35f);

                color = math.saturate(color);
                pixels[x + z * w] = new Color32((byte)(color.x * 255f), (byte)(color.y * 255f), (byte)(color.z * 255f), 255);
            }

            var texture = new Texture2D(w, h, TextureFormat.RGBA32, false) { name = "Relief map" };
            texture.SetPixels32(pixels);
            texture.Apply(false, false);
            return texture;
        }
    }
}

namespace Hearth.Voxels
{
    /// <summary>
    /// For the world map shown while generating: the columns of a batch of chunks, sampled every
    /// <see cref="Step"/> voxels with a one-sample border (for shading), plus where trees stand.
    /// Chunk c's samples are at [c * N², (c + 1) * N²) with N = Pixels + 2; its trees at
    /// [c * Pixels², ...) as 0 (none) or the TreeKind.
    /// </summary>
    [BurstCompile]
    public struct MapChunkJob : IJobParallelFor
    {
        public int Step;
        public int Pixels;
        public int ChunkWidth;
        [ReadOnly] public NativeArray<int2> Chunks;
        [ReadOnly] public TerrainContext Context;
        [WriteOnly] public NativeArray<TerrainColumn> Columns;
        [WriteOnly, NativeDisableParallelForRestriction] public NativeArray<byte> Trees;

        public void Execute(int i)
        {
            int n = Pixels + 2;
            int c = i / (n * n);
            int k = i % (n * n);
            int x = k % n, z = k / n;
            int2 voxel = Chunks[c] * ChunkWidth + (new int2(x, z) - 1) * Step;
            Columns[i] = TerrainGenerator.Column(voxel.x, voxel.y, Context);
            if (x < 1 || z < 1 || x > Pixels || z > Pixels) return;
            // A tree whose trunk stands in this sample's Step x Step voxels (their grid cells).
            byte tree = 0;
            for (int corner = 0; corner < 4 && tree == 0; corner++)
            {
                int2 v = voxel + new int2(corner & 1, corner >> 1) * (Step - 1);
                int2 cell = (int2)math.floor((float2)v / Flora.Grid);
                if (Flora.TryTreeAlone(cell, Context, out TreeSite site)
                    && site.Base.x >= voxel.x && site.Base.x < voxel.x + Step && site.Base.z >= voxel.y && site.Base.z < voxel.y + Step)
                    tree = (byte)site.Kind;
            }
            Trees[c * Pixels * Pixels + (x - 1) + (z - 1) * Pixels] = tree;
        }
    }
}
