using System.Collections.Generic;
using Hearth.Voxels;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>What the islands say about a walk before any search.</summary>
    public enum Reach : byte
    {
        /// <summary>Not known yet (ground not labelled, or just changed): search as usual.</summary>
        Unknown,
        /// <summary>The start and a goal are on the same island: a way may well exist.</summary>
        Maybe,
        /// <summary>No goal is on the start's island: there is no way, no search needed.</summary>
        No,
    }

    /// <summary>
    /// Islands: the walkable ground split into pieces nobody can walk between (Stonehearth's
    /// terraces with cliffs higher than a villager climbs). Every place a villager stands gets the
    /// number of its island, so "can they get there?" is two numbers compared before any search
    /// (RimWorld's regions, Dwarf Fortress's connectivity map, Factorio's chunk components).
    ///
    /// The ground is labelled a subchunk column (16 x 16 columns) at a time: the standing cells in
    /// it are found by one pass down each column, flood-filled into regions with the walking
    /// rules (NavCore, in Burst), and the regions joined into islands across columns. Edits are
    /// noticed through each subchunk's edit count and only the columns touched are done again.
    ///
    /// The islands are made generous on purpose, so their "no" is always right: placed objects
    /// are ignored (they only ever block), and each cell is joined to every cell it can step to
    /// and every cell that could step to it. A "maybe" is just a search, as before.
    /// </summary>
    public static class NavIslands
    {
        const int MaxLocalRegions = 4096;

        static bool s_made;
        static ulong s_world; // the World the data belongs to (tests make many)
        static NativeHashMap<int3, int> s_cellRegion;           // standing cell -> region (column * 4096 + local)
        static NativeParallelMultiHashMap<int2, int3> s_columnCells; // column -> its cells
        static NativeParallelMultiHashMap<int2, int3x2> s_columnLinks; // column -> steps out of it
        static NativeHashMap<int, int> s_island;                // region -> island
        static NativeParallelHashSet<int2> s_edges;             // pairs of regions a step joins
        static NativeList<int> s_regionList;                    // every region, for the labels
        static readonly Dictionary<int2, int> s_regionCount = new Dictionary<int2, int>();
        static readonly List<int2> s_linked = new List<int2>();
        static readonly Dictionary<int2, long> s_signature = new Dictionary<int2, long>();
        static readonly Queue<int2> s_dirty = new Queue<int2>();
        static readonly HashSet<int2> s_queued = new HashSet<int2>();
        static readonly List<int2> s_columns = new List<int2>();
        static int s_scan, s_columnsAge, s_touchAge;
        static bool s_relabel;

        // scratch for the flood
        static NativeList<int3> s_cells, s_linkFrom, s_linkTo;
        static NativeList<int> s_region, s_queue;
        static NativeHashMap<int3, int> s_index;
        static NativeList<NavStep> s_steps;

        /// <summary>Benchmarks: walks turned down by the islands, columns labelled.</summary>
        public static int Refused, Rebuilt;
        /// <summary>Benchmarks: time spent keeping the islands (Stopwatch ticks, summed).</summary>
        public static long Ticks;

        static void Make()
        {
            if (s_made) return;
            s_made = true;
            s_cellRegion = new NativeHashMap<int3, int>(65536, Allocator.Persistent);
            s_columnCells = new NativeParallelMultiHashMap<int2, int3>(65536, Allocator.Persistent);
            s_columnLinks = new NativeParallelMultiHashMap<int2, int3x2>(16384, Allocator.Persistent);
            s_island = new NativeHashMap<int, int>(4096, Allocator.Persistent);
            s_edges = new NativeParallelHashSet<int2>(8192, Allocator.Persistent);
            s_regionList = new NativeList<int>(4096, Allocator.Persistent);
            s_cells = new NativeList<int3>(1024, Allocator.Persistent);
            s_linkFrom = new NativeList<int3>(256, Allocator.Persistent);
            s_linkTo = new NativeList<int3>(256, Allocator.Persistent);
            s_region = new NativeList<int>(1024, Allocator.Persistent);
            s_queue = new NativeList<int>(1024, Allocator.Persistent);
            s_index = new NativeHashMap<int3, int>(1024, Allocator.Persistent);
            s_steps = new NativeList<NavStep>(64, Allocator.Persistent);
            System.AppDomain.CurrentDomain.DomainUnload += (_, _) => Free();
            UnityEngine.Application.quitting += Free;
        }

        static void Free()
        {
            if (!s_made) return;
            s_made = false;
            s_cellRegion.Dispose(); s_columnCells.Dispose(); s_columnLinks.Dispose(); s_island.Dispose();
            s_edges.Dispose(); s_regionList.Dispose();
            s_cells.Dispose(); s_linkFrom.Dispose(); s_linkTo.Dispose(); s_region.Dispose(); s_queue.Dispose();
            s_index.Dispose(); s_steps.Dispose();
        }

        /// <summary>Forget everything (a new world, a loaded game).</summary>
        static void Reset(ulong world)
        {
            s_world = world;
            s_cellRegion.Clear(); s_columnCells.Clear(); s_columnLinks.Clear(); s_island.Clear();
            s_edges.Clear(); s_regionList.Clear(); s_regionCount.Clear(); s_linked.Clear();
            s_signature.Clear(); s_dirty.Clear(); s_queued.Clear(); s_columns.Clear();
            s_scan = 0; s_columnsAge = 0; s_relabel = false;
        }

        /// <summary>
        /// Once a frame: notice columns whose ground changed (a slice of them each frame), label
        /// again the changed ones (within a budget of milliseconds) and, if any was, the islands.
        /// </summary>
        public static void Update(EntityManager em, double budgetMs = 1.5)
        {
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            try { UpdateNow(em, budgetMs); }
            finally { Ticks += System.Diagnostics.Stopwatch.GetTimestamp() - t0; }
        }

        static void UpdateNow(EntityManager em, double budgetMs)
        {
            Make();
            if (em.WorldUnmanaged.SequenceNumber != s_world) Reset(em.WorldUnmanaged.SequenceNumber);
            using var stateQuery = Lookup.Of<VoxelWorldState>(em);
            using var configQuery = Lookup.Of<VoxelWorldConfig>(em);
            if (stateQuery.IsEmpty || configQuery.IsEmpty) return;
            VoxelWorldState state = stateQuery.GetSingleton<VoxelWorldState>();
            VoxelWorldConfig config = configQuery.GetSingleton<VoxelWorldConfig>();

            // The columns with ground loaded, looked up again now and then.
            if (s_columns.Count == 0 || ++s_columnsAge > 60)
            {
                s_columnsAge = 0;
                var seen = new HashSet<int2>();
                using (var keys = state.LoadedSubchunks.GetKeyArray(Allocator.Temp))
                    foreach (int3 sub in keys) seen.Add(sub.xz);
                s_columns.Clear();
                s_columns.AddRange(seen);
                foreach (int2 fresh in s_columns)
                    if (!s_signature.ContainsKey(fresh) && s_queued.Add(fresh)) s_dirty.Enqueue(fresh);
                foreach (int2 known in new List<int2>(s_signature.Keys))
                    if (!seen.Contains(known)) Drop(known);
            }

            // O que foi editado chega pelo aviso de quem editou, de oito em oito quadros.
            if (++s_touchAge >= 8 && state.GroundChanged.IsCreated && !state.GroundChanged.IsEmpty)
            {
                s_touchAge = 0;
                using (var touched = state.GroundChanged.ToNativeArray(Allocator.Temp))
                    foreach (int2 column in touched)
                        if (s_signature.ContainsKey(column) && s_queued.Add(column)) s_dirty.Enqueue(column);
                state.GroundChanged.Clear();
            }

            // E uma volta devagar por todas, para o terreno que entra ou sai da memória.
            int slice = math.min(s_columns.Count, 4);
            for (int i = 0; i < slice; i++)
            {
                s_scan = (s_scan + 1) % math.max(1, s_columns.Count);
                int2 column = s_columns[s_scan];
                long signature = Signature(em, state, config, column);
                if (s_signature.TryGetValue(column, out long known) && known == signature) continue;
                if (s_queued.Add(column)) s_dirty.Enqueue(column);
            }

            var watch = System.Diagnostics.Stopwatch.StartNew();
            VoxelReader reader = default;
            bool haveReader = false;
            while (s_dirty.Count > 0 && watch.Elapsed.TotalMilliseconds < budgetMs)
            {
                int2 column = s_dirty.Dequeue();
                s_queued.Remove(column);
                if (!haveReader) { reader = VoxelReader.Create(em); haveReader = true; }
                Label(ref reader, em, state, config, column);
                s_linked.Add(column);
                s_relabel = true;
            }
            if (s_relabel && s_dirty.Count == 0)
            {
                s_relabel = false;
                // The edges of every column labelled since the last time (now that all are in).
                foreach (int2 column in s_linked)
                    NavCore.LinkColumn(ref s_cellRegion, ref s_columnLinks, column, ref s_edges);
                s_linked.Clear();
                s_regionList.Clear();
                foreach (var pair in s_regionCount)
                {
                    int baseId = RegionBase(pair.Key);
                    for (int r = 0; r < pair.Value; r++) s_regionList.Add(baseId + r);
                }
                NavCore.LabelIslands(ref s_regionList, ref s_edges, ref s_island);
                Turn++;
            }
            s_unsettled = s_relabel || s_dirty.Count > 0 ? s_unsettled + 1 : 0;
        }

        /// <summary>The ground of a column as edit counts: it changes whenever anything there is built or dug.</summary>
        static long Signature(EntityManager em, in VoxelWorldState state, in VoxelWorldConfig config, int2 column)
        {
            long sum = 0;
            int lo = config.MinY / config.SubchunkSize.y - 1, hi = config.MaxY / config.SubchunkSize.y + 1;
            for (int sy = lo; sy <= hi; sy++)
            {
                if (!state.LoadedSubchunks.TryGetValue(new int3(column.x, sy, column.y), out Entity e)) continue;
                sum = sum * 1000003L + 1 + (em.HasComponent<SubchunkVersion>(e) ? (long)em.GetComponentData<SubchunkVersion>(e).EditVersion : 0L);
                sum += sy * 7919L;
            }
            return sum;
        }

        static void Drop(int2 column)
        {
            if (s_columnCells.TryGetFirstValue(column, out int3 cell, out var it))
                do s_cellRegion.Remove(cell); while (s_columnCells.TryGetNextValue(out cell, ref it));
            s_columnCells.Remove(column);
            s_columnLinks.Remove(column);
            s_signature.Remove(column);
            s_regionCount.Remove(column);
            s_linked.Add(column); // its old edges go
            s_relabel = true;
        }

        static void Label(ref VoxelReader reader, EntityManager em, in VoxelWorldState state, in VoxelWorldConfig config, int2 column)
        {
            // The loaded height of the column.
            int lo = int.MaxValue, hi = int.MinValue;
            int sLo = config.MinY / config.SubchunkSize.y - 1, sHi = config.MaxY / config.SubchunkSize.y + 1;
            for (int sy = sLo; sy <= sHi; sy++)
                if (state.LoadedSubchunks.ContainsKey(new int3(column.x, sy, column.y)))
                {
                    lo = math.min(lo, sy * config.SubchunkSize.y);
                    hi = math.max(hi, (sy + 1) * config.SubchunkSize.y - 1);
                }
            Drop(column);
            s_signature[column] = Signature(em, state, config, column);
            if (lo > hi) return;
            NavCore.FloodColumn(ref reader, column, config.SubchunkSize.xz, lo + 1, hi, ref s_cells, ref s_region, ref s_linkFrom, ref s_linkTo,
                ref s_index, ref s_steps, ref s_queue, out int regions);
            Rebuilt++;
            s_regionCount[column] = math.min(regions, MaxLocalRegions);
            int baseId = RegionBase(column);
            for (int i = 0; i < s_cells.Length; i++)
            {
                int local = math.min(s_region[i], MaxLocalRegions - 1);
                s_cellRegion[s_cells[i]] = baseId + local;
                s_columnCells.Add(column, s_cells[i]);
            }
            for (int i = 0; i < s_linkFrom.Length; i++)
                s_columnLinks.Add(column, new int3x2(s_linkFrom[i], s_linkTo[i]));
        }

        static int RegionBase(int2 column) => ((column.x & 1023) | ((column.y & 1023) << 10)) * MaxLocalRegions;

        /// <summary>
        /// Before a search: is any goal on the start's island? No only when every cell involved is
        /// labelled, nothing is waiting to be labelled again, and no goal shares the island.
        /// </summary>
        public static Reach Ask(EntityManager em, int3 start, List<int3> goals)
        {
            if (!s_made || em.WorldUnmanaged.SequenceNumber != s_world || s_dirty.Count > 0 || s_relabel) return Reach.Unknown;
            if (!IslandOf(start, out int home)) return Reach.Unknown;
            bool allKnown = true;
            foreach (int3 g in goals)
            {
                if (!IslandOf(g, out int island)) { allKnown = false; continue; }
                if (island == home) return Reach.Maybe;
            }
            if (!allKnown) return Reach.Unknown;
            Refused++;
            return Reach.No;
        }

        /// <summary>
        /// O chão em volta mudou há instantes e as ilhas ainda estão sendo refeitas: quem puder esperar uns quadros
        /// terá a resposta pronta, em vez de varrer o mundo atrás de um caminho que talvez não exista.
        /// </summary>
        public static bool Settling(EntityManager em, int3 start, List<int3> goals)
        {
            if (!s_made || em.WorldUnmanaged.SequenceNumber != s_world || s_signature.Count == 0) return false;
            if (s_dirty.Count > 0 || s_relabel) return s_unsettled < LongestSettling;
            using var query = Lookup.Of<VoxelWorldState>(em);
            using var configQuery = Lookup.Of<VoxelWorldConfig>(em);
            if (query.IsEmpty || configQuery.IsEmpty) return false;
            NativeParallelHashSet<int2> changed = query.GetSingleton<VoxelWorldState>().GroundChanged;
            if (!changed.IsCreated || changed.IsEmpty) return false;
            int3 size = configQuery.GetSingleton<VoxelWorldConfig>().SubchunkSize;
            if (!s_cellRegion.ContainsKey(start) && changed.Contains(VoxelMath.WorldToSubchunk(start, size).xz)) return true;
            foreach (int3 g in goals)
                if (!s_cellRegion.ContainsKey(g) && changed.Contains(VoxelMath.WorldToSubchunk(g, size).xz)) return true;
            return false;
        }

        /// <summary>Muda a cada vez que as ilhas são numeradas de novo.</summary>
        public static int Turn;

        /// <summary>Há quantos quadros seguidos as ilhas estão sendo refeitas; passado o limite, procura-se assim mesmo.</summary>
        static int s_unsettled;
        const int LongestSettling = 20;

        static bool IslandOf(int3 cell, out int island)
        {
            island = 0;
            if (!s_cellRegion.TryGetValue(cell, out int region)) return false;
            return s_island.TryGetValue(region, out island);
        }

        /// <summary>Tests: label everything loaded now, however long it takes.</summary>
        public static void LabelAll(EntityManager em)
        {
            Update(em, double.MaxValue);
            for (int i = 0; i < 64 && (s_dirty.Count > 0 || s_relabel); i++) Update(em, double.MaxValue);
            // Make sure every loaded column was looked at once.
            int columns = s_columns.Count;
            for (int i = 0; i * 96 < columns + 96; i++) Update(em, double.MaxValue);
        }

        /// <summary>Tests and the debug view: the island of a standing cell (-1 if not labelled).</summary>
        public static int IslandAt(int3 cell) => s_made && IslandOf(cell, out int island) ? island : -1;
    }
}
