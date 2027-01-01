using System.Collections.Generic;
using Hearth.Voxels;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace Hearth.Client
{
    /// <summary>
    /// Draws the trees and berry bushes as voxel-art models over their blocks (which the terrain
    /// mesh no longer shows): each tree by its kind, size and variant (Flora), turned by its quarter
    /// turn, gone once felled (a bush once foraged), and the fruit still on the fruit trees. Batched
    /// by model, near the camera.
    /// </summary>
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    public partial class FloraRenderSystem : SystemBase
    {
        const int Region = 32;
        const float Reach = 96f;
        const float TreeScale = 5f;     // trees: half a block per voxel (their models' detail)
        const float BushScale = 2f;     // bushes: a fifth of a block per voxel

        struct Site
        {
            public TreeSite Tree;
            public bool IsBush;
            public int3 Bush;
            public bool IsMushroom;
        }

        readonly Dictionary<int2, List<Site>> _regions = new Dictionary<int2, List<Site>>();
        readonly Dictionary<string, List<Matrix4x4>> _batches = new Dictionary<string, List<Matrix4x4>>();
        float2 _seed = new float2(float.NaN, float.NaN);

        /// <summary>Trees to show beside the world's own (capture tests comparing tree art): drawn
        /// as the world's are, with all their fruit, whatever the blocks round them.</summary>
        public static readonly List<TreeSite> Showcase = new List<TreeSite>();

        protected override void OnCreate() => RequireForUpdate<VoxelWorldConfig>();

        static readonly string[] SizeNames = { "small", "medium", "large", "ancient" };

        static string ModelOf(in TreeSite t)
        {
            string kind = t.Kind switch { TreeKind.Pine => "pine", TreeKind.Birch => "birch", TreeKind.Apple => "apple", TreeKind.Orange => "orange", TreeKind.Cactus => "cactus", _ => "oak" };
            int size = t.Kind == TreeKind.Oak ? (int)t.Size : math.min((int)t.Size, 2);
            return $"flora/{kind}_{SizeNames[size]}_{t.Variant % TreeShapes.Variants}";
        }

        readonly List<int3> _fruit = new List<int3>();
        static readonly Color BareWood = new Color(0.36f, 0.31f, 0.29f);

        /// <summary>The fruit still hanging on a fruit tree (picked ones are gone from the world).</summary>
        void AddFruit(in TreeSite t, ref VoxelReader reader, Vector3 sway, bool all = false)
        {
            string model = t.Kind == TreeKind.Orange ? "flora/orange_fruit" : "flora/apple_fruit";
            Flora.FruitCells(t, _fruit);
            foreach (int3 c in _fruit)
            {
                // Each stage its own model: the blossom, the small green fruit, the ripe one.
                ushort block = all ? BlockIds.Fruit : reader.Block(c);
                string stage = block == BlockIds.Fruit ? model
                    : block == BlockIds.FruitGreen ? model + "_1"
                    : block == BlockIds.FruitFlower ? model + "_0"
                    : null;
                if (stage == null) continue;
                uint h = math.hash(c);
                // Big enough to see from afar; swaying with the crown it hangs from.
                Add(stage, Matrix4x4.TRS(new Vector3(c.x + 0.5f, c.y + 0.3f, c.z + 0.5f) + sway, Quaternion.Euler(0f, h % 360, 0f), Vector3.one * StageScale(block, h)));
            }
        }

        /// <summary>Green fruit hangs small and swells as it ripens (each its own size, from the cell);
        /// the ripe fruit is full size.</summary>
        static float StageScale(ushort block, uint h) =>
            block == BlockIds.FruitGreen ? 0.8f + (h >> 9 & 0xFF) / 255f * 0.4f
            : block == BlockIds.FruitFlower ? 1.3f
            : 1.5f;

        /// <summary>A tree's two halves: the wood still, the crown (and its fruit) slid by the wind.</summary>
        void AddTree(in TreeSite t, ref VoxelReader reader, bool allFruit)
        {
            string model = ModelOf(t);
            Matrix4x4 m = TreeMatrix(t);
            Vector3 middle = new Vector3(t.Base.x + t.Trunk * 0.5f, t.Base.y, t.Base.z + t.Trunk * 0.5f);
            Vector3 sway = Wind.CrownOffset(middle, 3f + (int)t.Size * 2.5f);
            Add(model + "_wood", m);
            Add(model + "_crown", Matrix4x4.Translate(sway) * m);
            if (Highlight.Tree.HasValue && Highlight.Tree.Value.Equals(t.Base))
            {
                Highlight.Add(VoxArt.Mesh(model + "_wood"), m);
                Highlight.Add(VoxArt.Mesh(model + "_crown"), Matrix4x4.Translate(sway) * m);
            }
            if (t.BearsFruit) AddFruit(t, ref reader, sway, allFruit);
        }

        List<Site> RegionSites(int2 region, in TerrainContext ctx)
        {
            if (_regions.TryGetValue(region, out List<Site> sites)) return sites;
            sites = new List<Site>();
            int2 min = region * Region, max = min + Region - 1;
            int2 c0 = (int2)math.floor((float2)min / Flora.Grid), c1 = (int2)math.floor((float2)max / Flora.Grid);
            // A tree's trunk sits within a cell of its grid cell's corner; take the region's own.
            foreach (TreeSite t in TreeScanJob.Scan(ctx, c0 - 1, c1 + 1))
                if (t.Base.x >= min.x && t.Base.x <= max.x && t.Base.z >= min.y && t.Base.z <= max.y)
                    sites.Add(new Site { Tree = t });
            foreach (int3 b in BushScanJob.Scan(ctx, c0 - 1, c1 + 1))
                if (b.x >= min.x && b.x <= max.x && b.z >= min.y && b.z <= max.y)
                    sites.Add(new Site { IsBush = true, Bush = b });
            // Cave mushrooms: only the few columns that may have them are looked at.
            for (int z = min.y; z <= max.y; z++)
            for (int x = min.x; x <= max.x; x++)
            {
                if (!TerrainGenerator.MushroomColumn(x, z, ctx.SeedOffset)) continue;
                TerrainColumn column = TerrainGenerator.Column(x, z, ctx);
                if (TerrainGenerator.TryMushroom(x, z, column, ctx.SeedOffset, out int3 at))
                    sites.Add(new Site { IsBush = true, IsMushroom = true, Bush = at });
            }
            _regions[region] = sites;
            return sites;
        }

        protected override void OnUpdate()
        {
            if (!VoxArt.Ready) return;
            var game = GameBootstrap.Instance;
            bool arrival = game != null && game.PresentingFoundation;
            Camera cam = Camera.main;
            if (cam == null) return;
            Vector3 focus = cam.TryGetComponent(out CameraRig rig) ? rig.Focus : cam.transform.position;
            EntityManager em = EntityManager;
            TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(em);
            if (!ctx.SeedOffset.Equals(_seed)) { _regions.Clear(); _seed = ctx.SeedOffset; } // a new world
            VoxelReader reader = VoxelReader.Create(em);
            NativeParallelHashSet<int3> explored = SystemAPI.HasSingleton<VoxelWorldState>() ? SystemAPI.GetSingleton<VoxelWorldState>().Explored : default;
            foreach (List<Matrix4x4> list in _batches.Values) list.Clear();

            int2 r0 = (int2)math.floor(new float2(focus.x - Reach, focus.z - Reach) / Region);
            int2 r1 = (int2)math.floor(new float2(focus.x + Reach, focus.z + Reach) / Region);
            for (int rz = r0.y; rz <= r1.y; rz++)
            for (int rx = r0.x; rx <= r1.x; rx++)
                foreach (Site s in RegionSites(new int2(rx, rz), ctx))
                {
                    if (s.IsMushroom)
                    {
                        // Like the ore: nothing gives a cave away before someone has been there.
                        if (!reader.IsLoaded(s.Bush) || reader.Block(s.Bush) != BlockIds.Mushroom) continue;
                        if (ViewSlice.HidesThingAt(s.Bush.y) || !explored.IsCreated || !explored.Contains(Exploration.RegionOf(s.Bush))) continue;
                        uint hm = math.hash(s.Bush);
                        Matrix4x4 clump = Matrix4x4.TRS(new Vector3(s.Bush.x + 0.5f, s.Bush.y, s.Bush.z + 0.5f),
                            Quaternion.Euler(0f, (hm >> 4) % 4 * 90f, 0f), Vector3.one * BushScale);
                        Add($"flora/mushroom_{hm % 2}", clump);
                        if (Highlight.Bush.HasValue && Highlight.Bush.Value.Equals(s.Bush)) Highlight.Add(VoxArt.Mesh($"flora/mushroom_{hm % 2}"), clump);
                        continue;
                    }
                    if (s.IsBush)
                    {
                        if (!reader.IsLoaded(s.Bush) || reader.Block(s.Bush) != BlockIds.BerryBush) continue;
                        if (ViewSlice.HidesThingAt(s.Bush.y)) continue;
                        uint hb = math.hash(s.Bush);
                        var bushAt = new Vector3(s.Bush.x + 0.5f, s.Bush.y + 0.1f, s.Bush.z + 0.5f);
                        // A bush, stiffer than the grass, leans half as far with the wind.
                        Quaternion bushLean = Quaternion.SlerpUnclamped(Quaternion.identity, Wind.Lean(bushAt), 0.5f);
                        Matrix4x4 bushMatrix = Matrix4x4.TRS(bushAt, bushLean * Quaternion.Euler(0f, (hb >> 4) % 4 * 90f, 0f), Vector3.one * BushScale);
                        Add($"flora/bush_{hb % 2}", bushMatrix);
                        if (Highlight.Bush.HasValue && Highlight.Bush.Value.Equals(s.Bush)) Highlight.Add(VoxArt.Mesh($"flora/bush_{hb % 2}"), bushMatrix);
                        continue;
                    }
                    TreeSite t = s.Tree;
                    // Felled (its foot log gone) or not loaded: nothing to draw.
                    if (!reader.IsLoaded(t.Base) || reader.Block(t.Base) != BlockIds.Log) continue;
                    if (ViewSlice.HidesThingAt(t.Base.y)) continue;
                    float half = t.Trunk * 0.5f;
                    var middle = new Vector3(t.Base.x + half, t.Base.y, t.Base.z + half);
                    if ((middle - focus).sqrMagnitude > Reach * Reach) continue;
                    // Abrir a vista do cortejo sem alterar as árvores da simulação.
                    if (arrival)
                    {
                        var delta = middle - new Vector3(game.Banner.x, game.Banner.y, game.Banner.z);
                        float depth = Vector3.Dot(delta, -cam.transform.forward);
                        if (depth > -4f && depth < 25f && Mathf.Abs(Vector3.Dot(delta, cam.transform.right)) < 12f &&
                            Mathf.Abs(delta.y) < 16f) continue;
                    }
                    // H4-4: na mancha a árvore perde as folhas: provisório, o tronco nu em cubos (sem o modelo).
                    if (ctx.Map.Swamp.Exists && Swamp.Blighted(ctx.Map.Swamp, new float2(middle.x, middle.z)))
                    {
                        float height = math.max(3f, (t.Top - t.Base.y) * 0.6f);
                        CubeFx.Add(Matrix4x4.TRS(middle + new Vector3(0f, height * 0.5f, 0f), Quaternion.identity, new Vector3(t.Trunk * 0.8f, height, t.Trunk * 0.8f)), BareWood, false);
                        CubeFx.Add(Matrix4x4.TRS(middle + new Vector3(0.6f, height * 0.75f, 0f), Quaternion.Euler(0f, 0f, -35f), new Vector3(0.3f, height * 0.4f, 0.3f)), BareWood, false);
                        continue;
                    }
                    AddTree(t, ref reader, false);
                }

            foreach (TreeSite show in Showcase)
                AddTree(show, ref reader, true);

            // The trees the village planted: saplings as a little model, grown ones as the world's own.
            using (var colonyQuery = em.CreateEntityQuery(typeof(Hearth.Village.PlantedTree)))
                if (!colonyQuery.IsEmpty)
                    foreach (Hearth.Village.PlantedTree p in em.GetBuffer<Hearth.Village.PlantedTree>(colonyQuery.GetSingletonEntity(), true))
                    {
                        if (ViewSlice.HidesThingAt(p.Tree.Base.y)) continue;
                        var at = new Vector3(p.Tree.Base.x + 0.5f, p.Tree.Base.y, p.Tree.Base.z + 0.5f);
                        if ((at - focus).sqrMagnitude > Reach * Reach) continue;
                        if (p.Stage < 0) Add("flora/sapling", Matrix4x4.TRS(at, Quaternion.identity, Vector3.one * BushScale));
                        else if (reader.IsLoaded(p.Tree.Base) && reader.Block(p.Tree.Base) == BlockIds.Log) AddTree(p.Tree, ref reader, false);
                    }

            foreach (var pair in _batches)
                if (pair.Value.Count > 0) VoxArt.DrawInstanced(VoxArt.Mesh(pair.Key), pair.Value);
        }

        /// <summary>Where a tree's models go: one model voxel per block, their pivot the block under
        /// the trunk's corner, turned about the trunk's middle as Flora turns its blocks (a turn takes
        /// x to -z).</summary>
        public static Matrix4x4 TreeMatrix(in TreeSite t)
        {
            float half = t.Trunk * 0.5f;
            // The model's voxels are half a block: its trunk spans voxels 0 .. 2w-1 (its middle a
            // quarter block in from each voxel's centre) and its voxel row 0 fills the foot block's
            // lower half.
            var middle = new Vector3(t.Base.x + half, t.Base.y - 0.25f, t.Base.z + half);
            float c = (t.Trunk * 2 - 1) * 0.25f;
            return Matrix4x4.TRS(middle, Quaternion.Euler(0f, t.Turn * 90f, 0f), Vector3.one)
                * Matrix4x4.TRS(new Vector3(-c, 0f, -c), Quaternion.identity, Vector3.one * TreeScale);
        }

        void Add(string model, Matrix4x4 m)
        {
            if (!_batches.TryGetValue(model, out List<Matrix4x4> list)) _batches[model] = list = new List<Matrix4x4>();
            list.Add(m);
        }
    }
}
