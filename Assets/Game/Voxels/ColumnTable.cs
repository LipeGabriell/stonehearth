using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace Hearth.Voxels
{
    /// <summary>
    /// The terrain columns under a batch of subchunks, each worked out once: the subchunks stacked over the same ground
    /// (up to sixteen of them) would each work out the same ones. Empty (default): it knows nothing, and who asks works
    /// them out.
    /// </summary>
    public struct ColumnTable : System.IDisposable
    {
        [ReadOnly] NativeHashMap<int2, int> _at;
        [ReadOnly] NativeArray<TerrainColumn> _columns;
        /// <summary>The ground of the row just north of each (ice walls look at it), where the land is high enough.</summary>
        [ReadOnly] NativeArray<int> _north;

        /// <summary>The columns of one column of subchunks (x + z * size.x), and the ground of the row north of them.</summary>
        public bool TryGet(int2 subchunk, int3 size, out NativeArray<TerrainColumn> columns, out NativeArray<int> north)
        {
            columns = default;
            north = default;
            if (!_at.IsCreated || !_at.TryGetValue(subchunk, out int i)) return false;
            columns = _columns.GetSubArray(i * size.x * size.z, size.x * size.z);
            north = _north.GetSubArray(i * size.x, size.x);
            return true;
        }

        [BurstCompile]
        struct ColumnsJob : IJobParallelFor
        {
            public int3 Size;
            [ReadOnly] public TerrainContext Context;
            [ReadOnly] public NativeArray<int2> Subchunks;
            [NativeDisableParallelForRestriction, WriteOnly] public NativeArray<TerrainColumn> Columns;

            /// <summary>One row of one column of subchunks.</summary>
            public void Execute(int i)
            {
                int sub = i / Size.z, z = i % Size.z;
                int2 origin = Subchunks[sub] * Size.xz;
                for (int x = 0; x < Size.x; x++)
                    Columns[sub * Size.x * Size.z + z * Size.x + x] = TerrainGenerator.Column(origin.x + x, origin.y + z, Context);
            }
        }

        [BurstCompile]
        struct NorthJob : IJobParallelFor
        {
            public int3 Size;
            [ReadOnly] public TerrainContext Context;
            [ReadOnly] public NativeArray<int2> Subchunks;
            [ReadOnly] public NativeArray<TerrainColumn> Columns;
            [NativeDisableParallelForRestriction] public NativeArray<int> North;

            public void Execute(int sub)
            {
                int area = Size.x * Size.z;
                bool high = false;
                for (int k = sub * area; k < (sub + 1) * area && !high; k++) high = Columns[k].Surface >= MassifRules.IceWallFrom;
                if (!high) return;
                int2 origin = Subchunks[sub] * Size.xz;
                for (int x = 0; x < Size.x; x++)
                    North[sub * Size.x + x] = TerrainGenerator.Column(origin.x + x, origin.y + Size.z, Context).Surface;
            }
        }

        /// <summary>For the columns of these subchunks, after the context's table of sites is filled.</summary>
        public static ColumnTable For(NativeArray<int3> subchunks, int3 size, in TerrainContext ctx, out JobHandle ready, JobHandle after = default)
        {
            var at = new NativeHashMap<int2, int>(subchunks.Length, Allocator.TempJob);
            var list = new NativeList<int2>(subchunks.Length, Allocator.TempJob);
            for (int i = 0; i < subchunks.Length; i++)
                if (at.TryAdd(subchunks[i].xz, list.Length)) list.Add(subchunks[i].xz);
            var table = new ColumnTable
            {
                _at = at,
                _columns = new NativeArray<TerrainColumn>(list.Length * size.x * size.z, Allocator.TempJob, NativeArrayOptions.UninitializedMemory),
                _north = new NativeArray<int>(list.Length * size.x, Allocator.TempJob),
            };
            JobHandle columns = new ColumnsJob { Size = size, Context = ctx, Subchunks = list.AsArray(), Columns = table._columns }.Schedule(list.Length * size.z, 4, after);
            ready = new NorthJob { Size = size, Context = ctx, Subchunks = list.AsArray(), Columns = table._columns, North = table._north }.Schedule(list.Length, 2, columns);
            list.Dispose(ready);
            return table;
        }

        public void Dispose()
        {
            _at.Dispose();
            _columns.Dispose();
            _north.Dispose();
        }
    }
}
