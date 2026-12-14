using System.Collections.Generic;
using System.Diagnostics;
using Hearth.Voxels;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace Hearth.Client
{
    /// <summary>
    /// The map shown while a world is made: a top-down picture of the terrain painted chunk by
    /// chunk, spiralling out from the middle, then the search for the village site sweeping over
    /// it, then the chunks around the chosen spot lighting up as they load. One pixel is two
    /// voxels; a chunk (a column of subchunks) is eight pixels.
    /// </summary>
    public class WorldGenMap
    {
        public const int Step = 2;

        public readonly Texture2D Texture;
        public readonly int2 SizeInVoxels;
        public readonly int ChunkWidth;
        /// <summary>Chunks painted so far, out of <see cref="ChunkCount"/>.</summary>
        public int Painted { get; private set; }
        public int ChunkCount => _order.Count;

        readonly int _w, _h, _chunkPixels;
        readonly Color32[] _base;
        readonly Color32[] _shown;
        readonly List<int2> _order = new List<int2>();
        readonly float3[] _topColors;

        // Overlays.
        int2? _scan, _best, _home, _view;
        bool _regions;

        /// <summary>The world preview splits the map in a 3×3 grid of regions (Noroeste … Sudeste).</summary>
        public const int RegionsPerSide = 3;
        int2 _loadMin, _loadMax;
        bool _showLoad;
        bool[] _loaded;

        static readonly Color32 Unknown = new Color32(58, 47, 38, 255);
        static readonly Color32 UnknownGrid = new Color32(70, 57, 46, 255);

        public WorldGenMap(int2 sizeInVoxels, int chunkWidth)
        {
            SizeInVoxels = sizeInVoxels;
            ChunkWidth = chunkWidth;
            _w = sizeInVoxels.x / Step;
            _h = sizeInVoxels.y / Step;
            _chunkPixels = chunkWidth / Step;
            _base = new Color32[_w * _h];
            _shown = new Color32[_w * _h];
            for (int y = 0; y < _h; y++)
            for (int x = 0; x < _w; x++)
                _base[x + y * _w] = x % _chunkPixels == 0 || y % _chunkPixels == 0 ? UnknownGrid : Unknown;

            Texture = new Texture2D(_w, _h, TextureFormat.RGBA32, false)
            {
                name = "World map",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.DontSave,
            };

            BlobAssetReference<BlockDefinitionsBlob> blocks = BlockCatalog.CreateDefault(Allocator.Temp);
            _topColors = new float3[blocks.Value.Blocks.Length];
            for (int b = 0; b < _topColors.Length; b++)
            {
                Color32 c = blocks.Value.Blocks[b].Top;
                _topColors[b] = new float3(c.r, c.g, c.b) / 255f;
            }
            blocks.Dispose();

            // Chunks in order of distance from the middle: the picture grows outwards.
            int2 chunks = sizeInVoxels / chunkWidth;
            float2 middle = (float2)chunks * 0.5f - 0.5f;
            for (int z = 0; z < chunks.y; z++)
            for (int x = 0; x < chunks.x; x++)
                _order.Add(new int2(x, z));
            _order.Sort((a, b) =>
            {
                float da = math.cmax(math.abs((float2)a - middle)) * 1000f + math.atan2(a.y - middle.y, a.x - middle.x);
                float db = math.cmax(math.abs((float2)b - middle)) * 1000f + math.atan2(b.y - middle.y, b.x - middle.x);
                return da.CompareTo(db);
            });
            Present();
        }

        public void Dispose()
        {
            if (Texture != null) Object.Destroy(Texture);
            if (_hasSites) _sited.Sites.Dispose();
            _hasSites = false;
        }

        public bool Done => Painted >= _order.Count;

        TerrainContext _sited;
        bool _hasSites;
        float _started = -1f;

        /// <summary>How long painting the whole map takes at least, so it can be seen growing.</summary>
        public float PaintSeconds = 1.6f;

        /// <summary>
        /// Paint the next batch of chunks (one Burst job for the batch), keeping pace so the whole
        /// map takes about <see cref="PaintSeconds"/>, then show the result.
        /// </summary>
        public void PaintSome(in TerrainContext ctx, float milliseconds)
        {
            if (!_hasSites)
            {
                _sited = ctx.WithSites(int2.zero, SizeInVoxels - 1, Allocator.Persistent);
                _hasSites = true;
                _started = Time.unscaledTime;
            }
            float t = PaintSeconds <= 0f ? 1f : math.saturate((Time.unscaledTime - _started + Time.unscaledDeltaTime) / PaintSeconds);
            int target = math.max(Painted + 1, (int)math.ceil(_order.Count * t));
            var clock = Stopwatch.StartNew();
            while (Painted < target && clock.Elapsed.TotalMilliseconds < milliseconds)
            {
                int batch = math.min(target - Painted, 64);
                PaintBatch(Painted, batch);
                Painted += batch;
            }
            Present();
        }

        void PaintBatch(int first, int count)
        {
            int n = _chunkPixels + 2;
            var chunks = new NativeArray<int2>(count, Allocator.TempJob);
            for (int i = 0; i < count; i++) chunks[i] = _order[first + i];
            var columns = new NativeArray<TerrainColumn>(count * n * n, Allocator.TempJob);
            var trees = new NativeArray<byte>(count * _chunkPixels * _chunkPixels, Allocator.TempJob);
            new MapChunkJob
            {
                Step = Step,
                Pixels = _chunkPixels,
                ChunkWidth = ChunkWidth,
                Chunks = chunks,
                Context = _sited,
                Columns = columns,
                Trees = trees,
            }.Schedule(columns.Length, 64).Complete();

            float3 sun = math.normalize(new float3(-1f, 1.6f, 1f));
            for (int c = 0; c < count; c++)
            {
                int2 chunk = chunks[c];
                int baseIndex = c * n * n;
                int Top(int i, int j) => columns[baseIndex + math.clamp(i, 0, n - 1) + math.clamp(j, 0, n - 1) * n].TopHeight;
                for (int j = 1; j <= _chunkPixels; j++)
                for (int i = 1; i <= _chunkPixels; i++)
                {
                    TerrainColumn col = columns[baseIndex + i + j * n];
                    float3 color;
                    byte tree = trees[c * _chunkPixels * _chunkPixels + (i - 1) + (j - 1) * _chunkPixels];
                    if (tree != 0)
                    {
                        color = _topColors[tree == (byte)TreeKind.Pine ? BlockIds.PineLeaves : BlockIds.OakLeaves] * 0.85f;
                    }
                    else
                    {
                        ushort block = col.HasWater ? BlockIds.Water : TerrainGenerator.TopBlock(col);
                        int h = col.TopHeight;
                        color = _topColors[block] * (0.78f + 0.004f * math.clamp(h - WorldMap.SeaLevel, -10, 60));
                        float3 normal = math.normalize(new float3((Top(i - 1, j) - Top(i + 1, j)) / (float)Step, 2f, (Top(i, j - 1) - Top(i, j + 1)) / (float)Step));
                        color *= 0.62f + 0.5f * math.max(0f, math.dot(normal, sun));
                        int rise = math.max(math.max(math.abs(Top(i + 1, j) - h), math.abs(Top(i - 1, j) - h)),
                                            math.max(math.abs(Top(i, j + 1) - h), math.abs(Top(i, j - 1) - h)));
                        if (rise > CharacterScale.MaxClimb * Step) color *= 0.55f;
                        if (col.HasWater) color = math.lerp(color, new float3(0.45f, 0.62f, 0.78f), 0.25f);
                    }
                    Put(chunk * _chunkPixels + new int2(i - 1, j - 1), color);
                }
            }
            chunks.Dispose();
            columns.Dispose();
            trees.Dispose();
        }

        void Put(int2 pixel, float3 color)
        {
            if (math.any(pixel < 0) || pixel.x >= _w || pixel.y >= _h) return;
            color = math.saturate(color);
            _base[pixel.x + pixel.y * _w] = new Color32((byte)(color.x * 255f), (byte)(color.y * 255f), (byte)(color.z * 255f), 255);
        }

        /// <summary>The spot being looked at by the village search, and the best one so far.</summary>
        public void SetSearch(int2? scanVoxel, int2? bestVoxel)
        {
            _scan = scanVoxel;
            _best = bestVoxel;
            Present();
        }

        /// <summary>The chosen spot and the chunks to load around it; loaded ones light up.</summary>
        public void SetLoading(int2 homeVoxel, int2 minChunk, int2 maxChunk, bool[] loaded)
        {
            _scan = null;
            _best = null;
            _home = homeVoxel;
            _loadMin = minChunk;
            _loadMax = maxChunk;
            _loaded = loaded;
            _showLoad = true;
            Present();
        }

        /// <summary>Where the camera will start (the world preview), or none.</summary>
        public void SetView(int2? voxel)
        {
            _view = voxel;
            Present();
        }

        /// <summary>Show the grid of regions, the one holding the view lit up.</summary>
        public void ShowRegions(bool on)
        {
            _regions = on;
            Present();
        }

        /// <summary>The region (0..2 on each axis) a voxel falls in.</summary>
        public static int2 RegionOf(int2 voxel, int2 sizeInVoxels) => math.clamp(voxel * RegionsPerSide / math.max(sizeInVoxels, 1), 0, RegionsPerSide - 1);

        void Present()
        {
            System.Array.Copy(_base, _shown, _base.Length);
            float t = Time.unscaledTime;
            if (_regions)
            {
                int2 lit = _view.HasValue ? RegionOf(_view.Value, SizeInVoxels) : new int2(-1);
                for (int y = 0; y < _h; y++)
                for (int x = 0; x < _w; x++)
                {
                    int2 region = math.min(new int2(x * RegionsPerSide / _w, y * RegionsPerSide / _h), RegionsPerSide - 1);
                    bool line = (x * RegionsPerSide) % _w < RegionsPerSide || (y * RegionsPerSide) % _h < RegionsPerSide;
                    int i = x + y * _w;
                    if (line && x > 0 && y > 0) _shown[i] = Color32.Lerp(_shown[i], new Color32(40, 32, 26, 255), 0.55f);
                    else if (!region.Equals(lit)) _shown[i] = Color32.Lerp(_shown[i], new Color32(40, 32, 26, 255), 0.22f);
                }
            }
            if (_showLoad)
            {
                int2 size = _loadMax - _loadMin + 1;
                for (int cz = 0; cz < size.y; cz++)
                for (int cx = 0; cx < size.x; cx++)
                {
                    bool done = _loaded != null && _loaded[cx + cz * size.x];
                    int2 chunk = _loadMin + new int2(cx, cz);
                    for (int j = 0; j < _chunkPixels; j++)
                    for (int i = 0; i < _chunkPixels; i++)
                    {
                        int2 p = chunk * _chunkPixels + new int2(i, j);
                        if (math.any(p < 0) || p.x >= _w || p.y >= _h) continue;
                        bool edge = i == 0 || j == 0 || i == _chunkPixels - 1 || j == _chunkPixels - 1;
                        Color32 c = _shown[p.x + p.y * _w];
                        _shown[p.x + p.y * _w] = done
                            ? Color32.Lerp(c, new Color32(255, 244, 214, 255), edge ? 0.35f : 0.12f)
                            : Color32.Lerp(c, new Color32(40, 32, 26, 255), edge ? 0.7f : 0.45f);
                    }
                }
            }
            if (_best.HasValue) Marker(_best.Value / Step, 4, new Color32(211, 139, 106, 255), 2);
            if (_scan.HasValue)
            {
                byte a = (byte)(170 + 80 * math.sin(t * 12f));
                Marker(_scan.Value / Step, 6, new Color32(230, 184, 103, a), 1);
            }
            if (_home.HasValue)
            {
                int pulse = 3 + (int)(math.sin(t * 5f) * 1.5f + 1.5f);
                Marker(_home.Value / Step, pulse, new Color32(211, 139, 106, 255), 2);
                Dot(_home.Value / Step, new Color32(251, 246, 236, 255));
            }
            if (_view.HasValue)
            {
                int pulse = 3 + (int)(math.sin(t * 5f) * 1.5f + 1.5f);
                Marker(_view.Value / Step, pulse, new Color32(251, 246, 236, 255), 2);
                Dot(_view.Value / Step, new Color32(211, 139, 106, 255));
            }
            Texture.SetPixels32(_shown);
            Texture.Apply(false, false);
        }

        /// <summary>A square outline of the given half size.</summary>
        void Marker(int2 centre, int half, Color32 color, int thickness)
        {
            for (int k = 0; k < thickness; k++)
            {
                int r = half + k;
                for (int d = -r; d <= r; d++)
                {
                    Blend(centre + new int2(d, -r), color);
                    Blend(centre + new int2(d, r), color);
                    Blend(centre + new int2(-r, d), color);
                    Blend(centre + new int2(r, d), color);
                }
            }
        }

        void Dot(int2 centre, Color32 color)
        {
            for (int dz = -1; dz <= 1; dz++)
            for (int dx = -1; dx <= 1; dx++)
                Blend(centre + new int2(dx, dz), color);
        }

        void Blend(int2 p, Color32 color)
        {
            if (math.any(p < 0) || p.x >= _w || p.y >= _h) return;
            int i = p.x + p.y * _w;
            _shown[i] = Color32.Lerp(_shown[i], new Color32(color.r, color.g, color.b, 255), color.a / 255f);
        }

        /// <summary>Redraw the overlays (they pulse) without painting more chunks.</summary>
        public void Refresh() => Present();
    }
}
