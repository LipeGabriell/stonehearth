using System.Collections.Generic;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;

namespace Hearth.Voxels
{
    /// <summary>
    /// Where water is falling: water over an open voxel that is not full of water (it pours down from
    /// there, a waterfall or a trickle off a ledge). Found for the looks only (the client draws the
    /// falling water and the foam where it lands), near a place, in the subchunks that hold any
    /// water. Still water standing at a drop (a generated river at a cliff) counts too: it is drawn
    /// pouring over. One Burst job does it all: scans those subchunks, keeps the top of each falling
    /// column and follows each fall down to where it lands, across subchunks.
    /// </summary>
    public static class WaterFalls
    {
        /// <summary>A falling column: the voxel it pours from, and the height of the surface it lands
        /// on (the ground, or the water it pours into).</summary>
        public struct Fall
        {
            public int3 Top;
            public float Landing;
            // Horizontal run over an intermediate shelf, before the next drop.
            public int Run;
            /// <summary>Toward the still water it pours from, over a ledge; zero for water already falling.</summary>
            public int2 Lip;
            /// <summary>The height of the water it pours from (its surface): the falling body starts
            /// level with it, so the river runs on into the fall.</summary>
            public float Surface;
        }

        /// <summary>Subchunk layers looked at above and below the place.</summary>
        public const int Layers = 3;

        /// <summary>Falls shorter than this (water settling a step down in a pool) are left out.</summary>
        public const float ShortestFall = 1f;

        /// <summary>Tests: subchunks scanned in the last look.</summary>
        public static int Subchunks;

        /// <summary>The falling columns within `radius` subchunk columns of a place, at most `most`,
        /// nearest first.</summary>
        public static void Find(EntityManager em, int3 near, int radius, int most, NativeList<Fall> falls)
        {
            falls.Clear();
            em.World.GetOrCreateSystemManaged<WaterFallsSystem>().Find(near, radius, most, falls);
        }
    }

    /// <summary>Runs the falls search (WaterFalls.Find) for whoever asks; never updates on its own.
    /// It is here for the buffer lookups the job reads the subchunks through.</summary>
    [DisableAutoCreation]
    public partial class WaterFallsSystem : SystemBase
    {
        BufferLookup<WaterCell> _water;
        BufferLookup<VoxelCell> _cells;
        EntityQuery _state, _config;
        /// <summary>The job's own list (callers may hand in Temp lists, which a job cannot take).</summary>
        NativeList<WaterFalls.Fall> _found;

        protected override void OnCreate()
        {
            _water = GetBufferLookup<WaterCell>(true);
            _cells = GetBufferLookup<VoxelCell>(true);
            _state = GetEntityQuery(typeof(VoxelWorldState));
            _config = GetEntityQuery(typeof(VoxelWorldConfig));
            _found = new NativeList<WaterFalls.Fall>(64, Allocator.Persistent);
            Enabled = false;
        }

        protected override void OnDestroy()
        {
            if (_found.IsCreated) _found.Dispose();
        }

        protected override void OnUpdate() { }

        public void Find(int3 near, int radius, int most, NativeList<WaterFalls.Fall> falls)
        {
            if (_state.IsEmpty || _config.IsEmpty) return;
            EntityManager.CompleteDependencyBeforeRO<WaterCell>();
            EntityManager.CompleteDependencyBeforeRO<VoxelCell>();
            _water.Update(this);
            _cells.Update(this);
            VoxelWorldConfig config = _config.GetSingleton<VoxelWorldConfig>();
            int3 size = config.SubchunkSize;
            int3 home = VoxelMath.WorldToSubchunk(near, size);
            var stats = new NativeArray<int>(1, Allocator.TempJob);
            _found.Clear();
            new FindJob
            {
                Loaded = _state.GetSingleton<VoxelWorldState>().LoadedSubchunks,
                Water = _water,
                Cells = _cells,
                Size = size,
                Near = near,
                Home = home,
                Radius = radius,
                Lo = math.max(home.y - WaterFalls.Layers, (int)math.floor(config.MinY / (float)size.y)),
                Hi = math.min(home.y + WaterFalls.Layers, (int)math.ceil(config.MaxY / (float)size.y)),
                Most = most,
                Falls = _found,
                Stats = stats,
            }.Run();
            falls.AddRange(_found.AsArray());
            WaterFalls.Subchunks = stats[0];
            stats.Dispose();
        }

        struct Found
        {
            public int3 Top;
            public int2 Lip;
            public float Surface;
        }

        [BurstCompile]
        struct FindJob : IJob
        {
            [ReadOnly] public NativeHashMap<int3, Entity> Loaded;
            [ReadOnly] public BufferLookup<WaterCell> Water;
            [ReadOnly] public BufferLookup<VoxelCell> Cells;
            public int3 Size, Near, Home;
            public int Radius, Lo, Hi, Most;
            public NativeList<WaterFalls.Fall> Falls;
            public NativeArray<int> Stats;

            /// <summary>The last subchunk read voxel by voxel, kept: reads come in runs down one column.</summary>
            struct ReadCache
            {
                public int3 Sub;
                public bool Valid, HasWater;
                public NativeArray<VoxelCell> Cells;
                public NativeArray<WaterCell> Water;
            }

            public void Execute()
            {
                var cache = new ReadCache();
                var tops = new NativeHashMap<int2, Found>(64, Allocator.Temp);
                int scanned = 0;
                for (int dz = -Radius; dz <= Radius; dz++)
                for (int dx = -Radius; dx <= Radius; dx++)
                for (int sy = Lo; sy <= Hi; sy++)
                {
                    int3 sub = new int3(Home.x + dx, sy, Home.z + dz);
                    if (!Loaded.TryGetValue(sub, out Entity e) || !Water.TryGetBuffer(e, out DynamicBuffer<WaterCell> water) || water.Length == 0) continue;
                    if (!Cells.TryGetBuffer(e, out DynamicBuffer<VoxelCell> cells) || cells.Length != water.Length) continue;
                    scanned++;
                    Scan(water.AsNativeArray(), cells.AsNativeArray(), VoxelMath.SubchunkOrigin(sub, Size), ref tops, ref cache);
                }
                Stats[0] = scanned;

                // Nearest first; each followed down to where it lands.
                var list = new NativeList<Found>(math.max(1, tops.Count), Allocator.Temp);
                foreach (var pair in tops) list.Add(pair.Value);
                list.Sort(new ByDistance { From = Near });
                int max = Hearth.Voxels.Water.Max;
                for (int i = 0; i < list.Length && Falls.Length < Most; i++)
                {
                    Found at = list[i];
                    // Down to where it lands; landing on a ledge with the drop just beyond it (a
                    // step of a cliff), the water runs on off the ledge and falls again, a few times.
                    for (int chain = 0; chain < 4 && Falls.Length < Most; chain++)
                    {
                        int y = at.Top.y - 1;
                        while (y > at.Top.y - 64)
                        {
                            Read(ref cache, new int3(at.Top.x, y - 1, at.Top.z), out ushort block, out byte below);
                            if (block != BlockIds.Air || below >= max) break;
                            y--;
                        }
                        Read(ref cache, new int3(at.Top.x, y, at.Top.z), out _, out byte here);
                        float landing = y + here / (float)max;
                        if (at.Surface - landing < WaterFalls.ShortestFall) break;
                        Falls.Add(new WaterFalls.Fall { Top = at.Top, Landing = landing, Lip = at.Lip, Surface = at.Surface });
                        if (here > 0 || (at.Lip.x == 0 && at.Lip.y == 0)) break; // into water, or straight down
                        bool onward = false;
                        for (int step = 1; step <= 2 && !onward; step++)
                        {
                            var beyond = new int3(at.Top.x - at.Lip.x * step, y, at.Top.z - at.Lip.y * step);
                            Read(ref cache, beyond, out ushort b0, out byte w0);
                            if (b0 != BlockIds.Air || w0 != 0) break; // the ledge runs into a wall
                            if (!OpenNotFull(ref cache, beyond - new int3(0, 1, 0))) continue; // still ledge
                            var previous = Falls[Falls.Length-1];
                            previous.Run = step;
                            Falls[Falls.Length-1] = previous;
                            at = new Found { Top = beyond, Lip = at.Lip, Surface = y + 0.35f };
                            onward = true;
                        }
                        if (!onward) break;
                    }
                }
                list.Dispose();
                tops.Dispose();
            }

            /// <summary>Falls start where water is over open space not full of water (it is falling),
            /// and beside still water at a drop: an open voxel next to its surface with open space
            /// under it (water left standing at a ledge, as a generated river at a cliff; it pours
            /// over there, so that is drawn as a fall too, with its lip toward the water).</summary>
            void Scan(NativeArray<WaterCell> water, NativeArray<VoxelCell> cells, int3 origin, ref NativeHashMap<int2, Found> tops, ref ReadCache cache)
            {
                int layer = Size.x * Size.z;
                int max = Hearth.Voxels.Water.Max;
                for (int i = 0; i < water.Length; i++)
                {
                    if (water[i].Amount == 0) continue;
                    int3 local = VoxelMath.LocalFromIndex(i, Size);
                    // Only the surface: nothing more of the water above.
                    if (local.y < Size.y - 1 ? water[i + layer].Amount != 0 : WaterAt(ref cache, origin + local + new int3(0, 1, 0)) != 0) continue;

                    bool falling = local.y > 0
                        ? cells[i - layer].Block == BlockIds.Air && water[i - layer].Amount < max
                        : OpenNotFull(ref cache, origin + local - new int3(0, 1, 0));
                    if (falling)
                    {
                        Keep(ref tops, origin + local, int2.zero, origin.y + local.y + water[i].Amount / (float)max);
                        continue;
                    }
                    for (int k = 0; k < 4; k++)
                    {
                        int2 d = k == 0 ? new int2(1, 0) : k == 1 ? new int2(-1, 0) : k == 2 ? new int2(0, 1) : new int2(0, -1);
                        int3 n = local + new int3(d.x, 0, d.y);
                        bool inside = n.x >= 0 && n.z >= 0 && n.x < Size.x && n.z < Size.z;
                        ushort block;
                        byte w;
                        if (inside)
                        {
                            int ni = VoxelMath.LocalIndex(n, Size);
                            block = cells[ni].Block;
                            w = water[ni].Amount;
                        }
                        else Read(ref cache, origin + n, out block, out w);
                        if (block != BlockIds.Air || w != 0) continue;
                        bool drop = inside && n.y > 0
                            ? cells[VoxelMath.LocalIndex(n, Size) - layer].Block == BlockIds.Air && water[VoxelMath.LocalIndex(n, Size) - layer].Amount < max
                            : OpenNotFull(ref cache, origin + n - new int3(0, 1, 0));
                        if (drop) Keep(ref tops, origin + n, -d, origin.y + local.y + water[i].Amount / (float)max);
                    }
                }
            }

            static void Keep(ref NativeHashMap<int2, Found> tops, int3 top, int2 lip, float surface)
            {
                if (!tops.TryGetValue(top.xz, out Found known) || top.y > known.Top.y)
                    tops[top.xz] = new Found { Top = top, Lip = lip, Surface = surface };
            }

            bool OpenNotFull(ref ReadCache cache, int3 voxel)
            {
                Read(ref cache, voxel, out ushort block, out byte w);
                return block == BlockIds.Air && w < Hearth.Voxels.Water.Max;
            }

            byte WaterAt(ref ReadCache cache, int3 voxel)
            {
                Read(ref cache, voxel, out _, out byte w);
                return w;
            }

            /// <summary>The block and water in a loaded voxel (unloaded: stone, so falls stop there).</summary>
            void Read(ref ReadCache cache, int3 voxel, out ushort block, out byte water)
            {
                block = BlockIds.Stone;
                water = 0;
                int3 sub = VoxelMath.WorldToSubchunk(voxel, Size);
                if (!cache.Valid || math.any(sub != cache.Sub))
                {
                    cache.Sub = sub;
                    cache.Valid = false;
                    cache.HasWater = false;
                    if (Loaded.TryGetValue(sub, out Entity e) && Cells.TryGetBuffer(e, out DynamicBuffer<VoxelCell> c))
                    {
                        cache.Valid = true;
                        cache.Cells = c.AsNativeArray();
                        if (Water.TryGetBuffer(e, out DynamicBuffer<WaterCell> w) && w.Length == c.Length)
                        {
                            cache.HasWater = true;
                            cache.Water = w.AsNativeArray();
                        }
                    }
                }
                if (!cache.Valid) return;
                int index = VoxelMath.LocalIndex(voxel - sub * Size, Size);
                if (index >= cache.Cells.Length) return;
                block = cache.Cells[index].Block;
                if (cache.HasWater) water = cache.Water[index].Amount;
            }
        }

        struct ByDistance : IComparer<Found>
        {
            public int3 From;
            public int Compare(Found a, Found b) => math.distancesq(a.Top, From).CompareTo(math.distancesq(b.Top, From));
        }
    }
}
