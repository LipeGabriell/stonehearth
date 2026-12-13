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
    /// water. One Burst job does it all: scans those subchunks, keeps the top of each falling column
    /// and follows each fall down to where it lands, across subchunks.
    /// </summary>
    public static class WaterFalls
    {
        /// <summary>A falling column: the voxel it pours from, and the height of the surface it lands
        /// on (the ground, or the water it pours into).</summary>
        public struct Fall
        {
            public int3 Top;
            public float Landing;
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
            /// <summary>The lowest open voxel reached, and the surface there.</summary>
            public int Y;
            public float Landing;
            /// <summary>It reached the bottom of its subchunk: it may fall on into the one below.</summary>
            public bool Open;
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

            public void Execute()
            {
                var all = new NativeHashMap<int3, Found>(64, Allocator.Temp);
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
                    Scan(water.AsNativeArray(), cells.AsNativeArray(), VoxelMath.SubchunkOrigin(sub, Size), ref all, ref tops);
                }
                Stats[0] = scanned;

                // Nearest first. A fall that reached the bottom of its subchunk goes on down through
                // the ones below: followed through their own scans, and voxel by voxel only where
                // those found nothing (a gap in the stream, a subchunk with no water yet).
                var list = new NativeList<Found>(math.max(1, tops.Count), Allocator.Temp);
                foreach (var pair in tops) list.Add(pair.Value);
                list.Sort(new ByDistance { From = Near });
                for (int i = 0; i < list.Length && Falls.Length < Most; i++)
                {
                    Found at = list[i];
                    Found on = at;
                    while (on.Open && all.TryGetValue(new int3(on.Top.x, on.Y - 1, on.Top.z), out Found next))
                        on = next;
                    float landing = on.Landing;
                    if (on.Open)
                    {
                        int y = on.Y;
                        while (y > at.Top.y - 64)
                        {
                            Read(new int3(at.Top.x, y - 1, at.Top.z), out ushort block, out byte below);
                            if (block != BlockIds.Air || below >= Hearth.Voxels.Water.Max) break;
                            y--;
                        }
                        Read(new int3(at.Top.x, y, at.Top.z), out _, out byte here);
                        landing = y + here / (float)Hearth.Voxels.Water.Max;
                    }
                    if (at.Top.y + 0.5f - landing < WaterFalls.ShortestFall) continue;
                    Falls.Add(new WaterFalls.Fall { Top = at.Top, Landing = landing });
                }
                list.Dispose();
                all.Dispose();
                tops.Dispose();
            }

            void Scan(NativeArray<WaterCell> water, NativeArray<VoxelCell> cells, int3 origin,
                ref NativeHashMap<int3, Found> all, ref NativeHashMap<int2, Found> tops)
            {
                int layer = Size.x * Size.z;
                int max = Hearth.Voxels.Water.Max;
                // From the second layer up: each cell looks at the one below (a fall starting in the
                // bottom layer shows up lower down its column, or is too short to matter).
                for (int i = layer; i < water.Length; i++)
                {
                    if (water[i].Amount == 0) continue;
                    int below = i - layer;
                    if (water[below].Amount >= max || cells[below].Block != BlockIds.Air) continue;
                    // Only the top of a fall: not under more falling water.
                    int above = i + layer;
                    if (above < water.Length && water[above].Amount != 0) continue;
                    // Down to where it lands, as far as this subchunk goes.
                    int land = below;
                    while (land >= layer && cells[land - layer].Block == BlockIds.Air && water[land - layer].Amount < max)
                        land -= layer;
                    int y = origin.y + land / layer;
                    var at = new Found
                    {
                        Top = origin + VoxelMath.LocalFromIndex(i, Size),
                        Y = y,
                        Landing = y + water[land].Amount / (float)max,
                        Open = land < layer,
                    };
                    all[at.Top] = at;
                    if (!tops.TryGetValue(at.Top.xz, out Found known) || at.Top.y > known.Top.y) tops[at.Top.xz] = at;
                }
            }

            /// <summary>The block and water in a loaded voxel (unloaded: stone, so falls stop there).</summary>
            void Read(int3 voxel, out ushort block, out byte water)
            {
                block = BlockIds.Stone;
                water = 0;
                int3 sub = VoxelMath.WorldToSubchunk(voxel, Size);
                if (!Loaded.TryGetValue(sub, out Entity e) || !Cells.TryGetBuffer(e, out DynamicBuffer<VoxelCell> cells)) return;
                int index = VoxelMath.LocalIndex(voxel - sub * Size, Size);
                if (index >= cells.Length) return;
                block = cells[index].Block;
                if (Water.TryGetBuffer(e, out DynamicBuffer<WaterCell> w) && index < w.Length) water = w[index].Amount;
            }
        }

        struct ByDistance : IComparer<Found>
        {
            public int3 From;
            public int Compare(Found a, Found b) => math.distancesq(a.Top, From).CompareTo(math.distancesq(b.Top, From));
        }
    }
}
