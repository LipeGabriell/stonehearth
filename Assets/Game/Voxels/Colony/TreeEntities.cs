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
    /// looks: the trees of each region of the world are looked for once, in the background (Groves),
    /// and get their entities as their ground loads, the trees the village grew are added as they grow, and a tree whose
    /// foot log is gone (felled) loses its entity.
    /// </summary>
    public partial class TreeEntitySystem : SystemBase
    {
        /// <summary>How many regions (Grove.Side) round each place looked at are kept.</summary>
        const int Reach = 3;

        /// <summary>What the world was generated with, region by region: the drawing of the trees reads it too.</summary>
        public RegionScans<Grove> Groves { get; } = Grove.Scans();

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

        protected override void OnCreate() => RequireForUpdate<VoxelWorldConfig>();

        protected override void OnStopRunning() => Groves.Dispose();
        protected override void OnDestroy() => Groves.Dispose();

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
                using (var old = Lookup.Of<StandingTree>(em))
                    em.DestroyEntity(old);
                s_byBase.Clear();
                _done.Clear();
                _seed = ctx.SeedOffset;
            }
            VoxelReader reader = VoxelReader.Create(em);

            // Felled trees: their foot log is gone.
            using (var q = Lookup.Of<StandingTree>(em))
            using (var trees = q.ToEntityArray(Allocator.Temp))
                foreach (Entity e in trees)
                {
                    int3 b = em.GetComponentData<StandingTree>(e).Site.Base;
                    if (!reader.IsLoaded(b) || reader.Block(b) == BlockIds.Log) continue;
                    s_byBase.Remove(b);
                    em.DestroyEntity(e);
                }

            using (var bq = Lookup.Of<ColonyBanner>(em))
                if (!bq.IsEmpty) LookAround(em, ctx, ref reader, bq.GetSingleton<ColonyBanner>().Cell);
            if (Focus.HasValue) LookAround(em, ctx, ref reader, Focus.Value);
            Groves.Advance(ctx);

            // The trees the village grew, once grown.
            using (var pq = Lookup.Of<PlantedTree>(em))
                if (!pq.IsEmpty)
                    foreach (PlantedTree p in em.GetBuffer<PlantedTree>(pq.GetSingletonEntity(), true))
                        if (p.Stage >= 0 && reader.IsLoaded(p.Tree.Base) && reader.Block(p.Tree.Base) == BlockIds.Log)
                            Add(em, p.Tree);
        }

        /// <summary>The regions round a place: the trees standing in each become entities, once all its ground is loaded.</summary>
        void LookAround(EntityManager em, in TerrainContext ctx, ref VoxelReader reader, int3 at)
        {
            int2 centre = Grove.RegionOf(at.xz);
            for (int z = -Reach; z <= Reach; z++)
            for (int x = -Reach; x <= Reach; x++)
            {
                int2 region = centre + new int2(x, z);
                if (_done.Contains(region) || !Groves.TryGet(ctx, region, out Grove grove)) continue;
                bool loaded = true;
                foreach (TreeSite t in grove.Trees)
                {
                    if (!reader.IsLoaded(t.Base)) { loaded = false; continue; }
                    if (reader.Block(t.Base) == BlockIds.Log) Add(em, t);
                }
                if (loaded) _done.Add(region);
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
