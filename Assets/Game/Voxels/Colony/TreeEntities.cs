using System.Collections.Generic;
using Hearth.Voxels;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>A standing tree as a thing of the world, as in Stonehearth: it is selected,
    /// outlined, looked at and marked for felling as one, and felled whole (its blocks stay only
    /// for walking round it and for the felling itself).</summary>
    public struct StandingTree : IComponentData
    {
        public TreeSite Site;
    }

    /// <summary>
    /// Keeps a Tree entity for each standing tree near the village and near where the camera
    /// looks: regions of the world are scanned once (TreeScanJob, in parallel under Burst) as
    /// their ground loads, the trees the village grew are added as they grow, and a tree whose
    /// foot log is gone (felled) loses its entity.
    /// </summary>
    public partial class TreeEntitySystem : SystemBase
    {
        /// <summary>Blocks on a side of a scanned region, and how many regions round each place
        /// looked at are kept.</summary>
        const int Region = 40, Reach = 3;

        /// <summary>Where the camera looks (set by the client each frame).</summary>
        public static int3? Focus;

        static readonly Dictionary<int3, Entity> s_byBase = new Dictionary<int3, Entity>();
        readonly HashSet<int2> _done = new HashSet<int2>();
        float2 _seed = new float2(float.NaN);
        double _next;

        /// <summary>The entity of the standing tree whose trunk corner is here, or Null.</summary>
        public static Entity Find(int3 trunkBase) => s_byBase.TryGetValue(trunkBase, out Entity e) ? e : Entity.Null;

        /// <summary>The entity of a standing tree, made now if its region was not scanned yet.</summary>
        public static Entity Of(EntityManager em, in TreeSite site)
        {
            Add(em, site);
            return Find(site.Base);
        }

        /// <summary>The standing tree with this block (log, leaf or fruit) in this voxel; where crowns
        /// overlap, the one whose trunk is nearest.</summary>
        public static bool TryContaining(EntityManager em, int3 voxel, ushort block, out TreeSite tree)
        {
            tree = default;
            float nearest = float.MaxValue;
            foreach (var pair in s_byBase)
            {
                int2 off = voxel.xz - pair.Key.xz;
                if (math.cmax(math.abs(off)) > Flora.CrownRadius || math.lengthsq(off) >= nearest || !em.Exists(pair.Value)) continue;
                TreeSite site = em.GetComponentData<StandingTree>(pair.Value).Site;
                if (Flora.TreeBlock(site, voxel) != block) continue;
                tree = site;
                nearest = math.lengthsq(off);
            }
            return nearest < float.MaxValue;
        }

        int _bannerTurn, _focusTurn;

        protected override void OnCreate() => RequireForUpdate<VoxelWorldConfig>();

        protected override void OnUpdate()
        {
            // Tempo real: com o jogo parado, a câmera ainda anda e as árvores de lá podem ser escolhidas.
            double now = UnityEngine.Time.realtimeSinceStartupAsDouble;
            if (now < _next) return;
            _next = now + 0.5;
            EntityManager em = EntityManager;
            TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(em);
            if (!ctx.SeedOffset.Equals(_seed))
            {
                // A new world: none of the old trees.
                using (var old = em.CreateEntityQuery(typeof(StandingTree)))
                    em.DestroyEntity(old);
                s_byBase.Clear();
                _done.Clear();
                _seed = ctx.SeedOffset;
            }
            VoxelReader reader = VoxelReader.Create(em);

            // Felled trees: their foot log is gone.
            using (var q = em.CreateEntityQuery(typeof(StandingTree)))
            using (var trees = q.ToEntityArray(Allocator.Temp))
                foreach (Entity e in trees)
                {
                    int3 b = em.GetComponentData<StandingTree>(e).Site.Base;
                    if (!reader.IsLoaded(b) || reader.Block(b) == BlockIds.Log) continue;
                    s_byBase.Remove(b);
                    em.DestroyEntity(e);
                }

            using (var bq = em.CreateEntityQuery(typeof(ColonyBanner)))
                if (!bq.IsEmpty) ScanAround(em, ctx, ref reader, bq.GetSingleton<ColonyBanner>().Cell, ref _bannerTurn);
            if (Focus.HasValue) ScanAround(em, ctx, ref reader, Focus.Value, ref _focusTurn);

            // The trees the village grew, once grown.
            using (var pq = em.CreateEntityQuery(typeof(PlantedTree)))
                if (!pq.IsEmpty)
                    foreach (PlantedTree p in em.GetBuffer<PlantedTree>(pq.GetSingletonEntity(), true))
                        if (p.Stage >= 0 && reader.IsLoaded(p.Tree.Base) && reader.Block(p.Tree.Base) == BlockIds.Log)
                            Add(em, p.Tree);
        }

        void ScanAround(EntityManager em, in TerrainContext ctx, ref VoxelReader reader, int3 at, ref int turn)
        {
            int2 centre = (int2)math.floor((float2)at.xz / Region);
            int scans = 0;
            const int Side = Reach * 2 + 1;
            // On from where the last turn stopped: regions whose ground is not loaded stay undone, and
            // starting over each time would never get past them.
            for (int n = 0; n < Side * Side; n++)
            {
                int i = turn;
                turn = (turn + 1) % (Side * Side);
                int2 region = centre + new int2(i % Side - Reach, i / Side - Reach);
                if (_done.Contains(region)) continue;
                int2 min = region * Region, max = min + Region - 1;
                int2 c0 = (int2)math.floor((float2)min / Flora.Grid), c1 = (int2)math.floor((float2)max / Flora.Grid);
                bool loaded = true;
                foreach (TreeSite t in TreeScanJob.Scan(ctx, c0, c1))
                {
                    if (t.Base.x < min.x || t.Base.x > max.x || t.Base.z < min.y || t.Base.z > max.y) continue;
                    if (!reader.IsLoaded(t.Base)) { loaded = false; continue; }
                    if (reader.Block(t.Base) == BlockIds.Log) Add(em, t);
                }
                if (loaded) _done.Add(region);
                if (++scans >= 2) return; // a couple of regions a turn: the scan is quick, but not free
            }
        }

        static void Add(EntityManager em, in TreeSite site)
        {
            if (s_byBase.ContainsKey(site.Base)) return;
            Entity e = em.CreateEntity(typeof(StandingTree));
            em.SetComponentData(e, new StandingTree { Site = site });
            s_byBase[site.Base] = e;
        }

        public static string KindName(TreeKind kind) => kind switch
        {
            TreeKind.Pine => "Pinheiro",
            TreeKind.Birch => "Bétula",
            TreeKind.Apple => "Macieira",
            TreeKind.Orange => "Laranjeira",
            TreeKind.Cactus => "Cacto",
            _ => "Carvalho",
        };

        public static string SizeName(TreeSize size) => size switch
        {
            TreeSize.Medium => "média",
            TreeSize.Large => "grande",
            TreeSize.Ancient => "antiga",
            _ => "pequena",
        };
    }
}
