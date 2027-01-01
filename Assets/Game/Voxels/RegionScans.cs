using System;
using System.Collections.Generic;
using Unity.Mathematics;

namespace Hearth.Voxels
{
    /// <summary>
    /// What grows in the generated world, region by region: each is looked for once, in the background, and kept. Who
    /// draws or lists it asks every time for the regions it wants and goes on without the ones still coming.
    /// </summary>
    public sealed class RegionScans<T> : IDisposable where T : class
    {
        /// <summary>A region being looked for.</summary>
        public interface IScan
        {
            bool Done { get; }
            T Take();
            void Drop();
        }

        /// <summary>At most this many at once, a worker thread each: the frame's own jobs keep the others.</summary>
        const int MostAtOnce = 3;

        readonly Func<TerrainContext, int2, bool, IScan> _begin;
        readonly Dictionary<int2, T> _known = new Dictionary<int2, T>();
        readonly Dictionary<int2, IScan> _running = new Dictionary<int2, IScan>();
        readonly HashSet<int2> _asked = new HashSet<int2>();
        readonly List<int2> _queue = new List<int2>(), _done = new List<int2>();
        float2 _seed = new float2(float.NaN, float.NaN);

        /// <summary>begin: starts looking for a region (true: in the background).</summary>
        public RegionScans(Func<TerrainContext, int2, bool, IScan> begin) => _begin = begin;

        /// <summary>The region, if it is known; else it is asked for, the last asked first.</summary>
        public bool TryGet(in TerrainContext ctx, int2 region, out T found)
        {
            Follow(ctx);
            if (_known.TryGetValue(region, out found)) return true;
            if (_running.TryGetValue(region, out IScan scan))
            {
                if (!scan.Done) return false;
                found = Keep(region, scan);
                return true;
            }
            if (_asked.Add(region)) _queue.Add(region);
            return false;
        }

        /// <summary>The region, waited for if need be.</summary>
        public T Now(in TerrainContext ctx, int2 region)
        {
            Follow(ctx);
            if (_known.TryGetValue(region, out T found)) return found;
            return Keep(region, _running.TryGetValue(region, out IScan scan) ? scan : _begin(ctx, region, false));
        }

        /// <summary>Takes in what was found and starts on what was asked for (once a frame or so, by who asks).</summary>
        public void Advance(in TerrainContext ctx)
        {
            Follow(ctx);
            _done.Clear();
            foreach (KeyValuePair<int2, IScan> pair in _running) if (pair.Value.Done) _done.Add(pair.Key);
            foreach (int2 region in _done) Keep(region, _running[region]);
            while (_running.Count < MostAtOnce && _queue.Count > 0)
            {
                int2 next = _queue[_queue.Count - 1];
                _queue.RemoveAt(_queue.Count - 1);
                _asked.Remove(next);
                if (!_known.ContainsKey(next) && !_running.ContainsKey(next)) _running[next] = _begin(ctx, next, true);
            }
        }

        T Keep(int2 region, IScan scan)
        {
            _running.Remove(region);
            return _known[region] = scan.Take();
        }

        /// <summary>Another world: nothing of the old one is kept.</summary>
        void Follow(in TerrainContext ctx)
        {
            if (ctx.SeedOffset.Equals(_seed)) return;
            Dispose();
            _seed = ctx.SeedOffset;
        }

        public void Dispose()
        {
            foreach (IScan scan in _running.Values) scan.Drop();
            _running.Clear();
            _known.Clear();
            _asked.Clear();
            _queue.Clear();
        }
    }

    /// <summary>The trees, bushes and cave mushrooms the world was generated with in a region (standing or not by now).</summary>
    public sealed class Grove
    {
        /// <summary>Blocks on a side of a region.</summary>
        public const int Side = 8 * Flora.Grid;

        public List<TreeSite> Trees;
        public List<int3> Bushes, Mushrooms;

        public static int2 RegionOf(float2 at) => (int2)math.floor(at / Side);

        sealed class Scan : RegionScans<Grove>.IScan
        {
            public TreeScan Trees;
            public SpotScan Bushes, Mushrooms;

            public bool Done => Trees.Handle.IsCompleted && Bushes.Handle.IsCompleted && Mushrooms.Handle.IsCompleted;

            public Grove Take()
            {
                // (A trunk or a bush stands inside its own grid cell, so these are all the region's and only its.)
                return new Grove { Trees = Trees.Take(), Bushes = Bushes.Take(), Mushrooms = Mushrooms.Take() };
            }

            public void Drop()
            {
                Trees.Dispose();
                Bushes.Dispose();
                Mushrooms.Dispose();
            }
        }

        public static RegionScans<Grove> Scans() => new RegionScans<Grove>((ctx, region, background) =>
        {
            int2 min = region * Side, max = min + Side - 1;
            int2 first = region * (Side / Flora.Grid), last = first + Side / Flora.Grid - 1;
            var scan = new Scan
            {
                Trees = TreeScan.Begin(ctx, first, last, background: background),
                Bushes = BushScanJob.Begin(ctx, first, last, background),
                Mushrooms = MushroomScanJob.Begin(ctx, min, max, background),
            };
            Unity.Jobs.JobHandle.ScheduleBatchedJobs();
            return scan;
        });
    }
}
