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
        const int Region = Grove.Side;
        /// <summary>Regions this near what the camera looks at are waited for; the others come in from the background.</summary>
        const float AtOnce = 48f;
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

        /// <summary>What grows in a region, the subchunks it stands in, and its cave mushrooms and bare trees.</summary>
        sealed class Stand
        {
            public readonly List<Site> Sites = new List<Site>();
            public int3[] Subchunks;
            public readonly List<int3> Mushrooms = new List<int3>();
            /// <summary>H4-4: na mancha a árvore perde as folhas: o meio dela, a altura e a grossura do tronco.</summary>
            public readonly List<(Vector3 Middle, float Height, float Trunk)> Bare = new List<(Vector3, float, float)>();
        }

        readonly Dictionary<int2, Stand> _regions = new Dictionary<int2, Stand>();
        RegionScans<Grove> _groves;
        SwaySet _plants;
        ComponentLookup<SubchunkVersion> _versions;
        float2 _seed = new float2(float.NaN, float.NaN);

        /// <summary>Trees to show beside the world's own (capture tests comparing tree art): drawn
        /// as the world's are, with all their fruit, whatever the blocks round them.</summary>
        public static readonly List<TreeSite> Showcase = new List<TreeSite>();

        protected override void OnCreate()
        {
            RequireForUpdate<VoxelWorldConfig>();
            RequireForUpdate<VoxelWorldState>();
            _versions = GetComponentLookup<SubchunkVersion>(true);
            _plants = new SwaySet(plants: true);
            _groves = World.GetOrCreateSystemManaged<Hearth.Village.TreeEntitySystem>().Groves;
        }

        /// <summary>Nothing is being looked for when the world goes: the map it reads goes with it.</summary>
        protected override void OnStopRunning() => _groves.Dispose();

        protected override void OnDestroy() => _plants.Dispose();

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
        void AddFruit(SwaySet.Patch patch, in TreeSite t, ref VoxelReader reader, float3 middle, float crown, bool all)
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
                patch.Add(VoxArt.Mesh(stage), new Swaying
                {
                    Base = float4x4.TRS(0f, quaternion.RotateY(math.radians(h % 360)), StageScale(block, h)),
                    Foot = new float3(c.x + 0.5f, c.y + 0.3f, c.z + 0.5f), Place = middle, Crown = crown, Near = 1,
                });
            }
        }

        /// <summary>Green fruit hangs small and swells as it ripens (each its own size, from the cell);
        /// the ripe fruit is full size.</summary>
        static float StageScale(ushort block, uint h) =>
            block == BlockIds.FruitGreen ? 0.8f + (h >> 9 & 0xFF) / 255f * 0.4f
            : block == BlockIds.FruitFlower ? 1.3f
            : 1.5f;

        static Vector3 MiddleOf(in TreeSite t) => new Vector3(t.Base.x + t.Trunk * 0.5f, t.Base.y, t.Base.z + t.Trunk * 0.5f);
        static float CrownOf(in TreeSite t) => 3f + (int)t.Size * 2.5f;

        /// <summary>A tree's two halves: the wood still, the crown (and its fruit) slid by the wind.</summary>
        void AddTree(SwaySet.Patch patch, in TreeSite t, ref VoxelReader reader, bool allFruit)
        {
            string model = ModelOf(t);
            float3 middle = MiddleOf(t);
            var wood = new Swaying { Base = TreeMatrix(t), Place = middle, Near = 1 };
            Swaying crown = wood;
            crown.Crown = CrownOf(t);
            patch.Add(VoxArt.Mesh(model + "_wood"), wood);
            patch.Add(VoxArt.Mesh(model + "_crown"), crown);
            if (t.BearsFruit) AddFruit(patch, t, ref reader, middle, crown.Crown, allFruit);
        }

        /// <summary>A bush, stiffer than the grass, leans half as far with the wind; a clump of mushrooms stands still.</summary>
        static Swaying LowPlant(int3 cell, bool mushroom)
        {
            float3 at = new float3(cell.x + 0.5f, cell.y + (mushroom ? 0f : 0.1f), cell.z + 0.5f);
            return new Swaying
            {
                Base = float4x4.TRS(0f, quaternion.RotateY(math.radians((math.hash(cell) >> 4) % 4 * 90f)), BushScale),
                Foot = at, Place = at, Bend = mushroom ? 0f : 0.5f,
            };
        }

        static Mesh LowModel(int3 cell, bool mushroom)
        {
            bool second = math.hash(cell) % 2 == 1;
            return VoxArt.Mesh(mushroom ? second ? "flora/mushroom_1" : "flora/mushroom_0" : second ? "flora/bush_1" : "flora/bush_0");
        }

        /// <summary>What grows in a region; null while it is still being looked for.</summary>
        Stand StandOf(int2 region, in TerrainContext ctx, int3 size, bool now)
        {
            if (_regions.TryGetValue(region, out Stand grove)) return grove;
            Grove found = null;
            if (now) found = _groves.Now(ctx, region);
            else if (!_groves.TryGet(ctx, region, out found)) return null;
            grove = new Stand();
            foreach (TreeSite t in found.Trees) grove.Sites.Add(new Site { Tree = t });
            foreach (int3 b in found.Bushes) grove.Sites.Add(new Site { IsBush = true, Bush = b });
            foreach (int3 m in found.Mushrooms) grove.Sites.Add(new Site { IsBush = true, IsMushroom = true, Bush = m });
            grove.Mushrooms.AddRange(found.Mushrooms);
            var near = new HashSet<int3>();
            foreach (Site s in grove.Sites)
                if (s.IsBush) near.Add(VoxelMath.WorldToSubchunk(s.Bush, size));
                else NearTree(s.Tree, size, near);
            grove.Subchunks = new int3[near.Count];
            near.CopyTo(grove.Subchunks);
            _regions[region] = grove;
            return grove;
        }

        /// <summary>The subchunks a tree's looks depend on: where its foot log and its fruit are.</summary>
        void NearTree(in TreeSite t, int3 size, HashSet<int3> near)
        {
            near.Add(VoxelMath.WorldToSubchunk(t.Base, size));
            if (!t.BearsFruit) return;
            Flora.FruitCells(t, _fruit);
            foreach (int3 c in _fruit) near.Add(VoxelMath.WorldToSubchunk(c, size));
        }

        /// <summary>O que da mancha do pântano muda as árvores (Swamp.Blighted).</summary>
        static ulong BlightStamp(ulong h, in SwampSite s)
        {
            if (!s.Exists) return h;
            h = DrawStamps.Mix(DrawStamps.Mix(DrawStamps.Mix(DrawStamps.Mix(h, s.Blight), s.SeedBlight), s.SeedAt.x), s.SeedAt.y);
            h = DrawStamps.Mix(DrawStamps.Mix(h, s.Heart.x), s.Heart.y);
            for (int i = 0; i < s.Heals.Length; i++) h = DrawStamps.Mix(h, (int)math.hash(s.Heals[i]));
            for (int i = 0; i < s.Holds.Length; i++) h = DrawStamps.Mix(h, (int)math.hash(s.Holds[i]));
            return h;
        }

        /// <summary>Is some of a region this near a place?</summary>
        internal static bool Near(int2 region, int side, Vector3 focus, float reach)
        {
            float2 at = new float2(focus.x, focus.z), low = region * side;
            return math.distancesq(at, math.clamp(at, low, low + side)) <= reach * reach;
        }

        /// <summary>The planted trees' patch: no region has this place.</summary>
        static readonly long Planted = DrawStamps.Key(new int2(int.MaxValue, 0)), Shown = DrawStamps.Key(new int2(int.MaxValue, 1));
        readonly HashSet<int3> _near = new HashSet<int3>();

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
            VoxelWorldState state = SystemAPI.GetSingleton<VoxelWorldState>();
            int3 size = reader.Config.SubchunkSize;
            _versions.Update(this);
            ulong world = DrawStamps.Mix(DrawStamps.Mix(DrawStamps.Mix(23UL, ViewSlice.Level), _seed.x), _seed.y);
            world = BlightStamp(world, ctx.Map.Swamp);
            // As the village arrives, the trees in the procession's way are left out, by where the camera is.
            if (arrival) world = DrawStamps.Mix(world, UnityEngine.Time.frameCount);
            _plants.Begin();

            int2 r0 = (int2)math.floor(new float2(focus.x - Reach, focus.z - Reach) / Region);
            int2 r1 = (int2)math.floor(new float2(focus.x + Reach, focus.z + Reach) / Region);
            _groves.Advance(ctx);
            // A ring more than is drawn is asked for, to be there by the time the camera is.
            for (int rz = r0.y - 1; rz <= r1.y + 1; rz++)
            for (int rx = r0.x - 1; rx <= r1.x + 1; rx++)
            {
                var region = new int2(rx, rz);
                if (rz < r0.y || rz > r1.y || rx < r0.x || rx > r1.x) { _groves.TryGet(ctx, region, out _); continue; }
                Stand grove = StandOf(region, ctx, size, Near(region, Region, focus, AtOnce));
                if (grove == null) continue;
                ulong stamp = DrawStamps.Blocks(world, grove.Subchunks, state.LoadedSubchunks, ref _versions);
                foreach (int3 m in grove.Mushrooms) stamp = DrawStamps.Mix(stamp, Seen(state, m) ? 1 : 2);
                if (_plants.Changed(DrawStamps.Key(region), stamp, out SwaySet.Patch patch))
                {
                    grove.Bare.Clear();
                    foreach (Site s in grove.Sites)
                    {
                        if (!Stands(s, ref reader, state)) continue;
                        if (s.IsBush) { patch.Add(LowModel(s.Bush, s.IsMushroom), LowPlant(s.Bush, s.IsMushroom)); continue; }
                        TreeSite t = s.Tree;
                        Vector3 middle = MiddleOf(t);
                        if (arrival && InTheWay(middle, game.Banner, cam)) continue;
                        if (ctx.Map.Swamp.Exists && Swamp.Blighted(ctx.Map.Swamp, new float2(middle.x, middle.z)))
                            grove.Bare.Add((middle, math.max(3f, (t.Top - t.Base.y) * 0.6f), t.Trunk * 0.8f));
                        else AddTree(patch, t, ref reader, false);
                    }
                }
                foreach ((Vector3 middle, float height, float trunk) in grove.Bare)
                {
                    // Provisório: o tronco nu em cubos (sem o modelo).
                    if ((middle - focus).sqrMagnitude > Reach * Reach) continue;
                    CubeFx.Add(Matrix4x4.TRS(middle + new Vector3(0f, height * 0.5f, 0f), Quaternion.identity, new Vector3(trunk, height, trunk)), BareWood, false);
                    CubeFx.Add(Matrix4x4.TRS(middle + new Vector3(0.6f, height * 0.75f, 0f), Quaternion.Euler(0f, 0f, -35f), new Vector3(0.3f, height * 0.4f, 0.3f)), BareWood, false);
                }
            }

            if (Showcase.Count > 0 && _plants.Changed(Shown, DrawStamps.Mix(world, UnityEngine.Time.frameCount), out SwaySet.Patch shown))
                foreach (TreeSite show in Showcase) AddTree(shown, show, ref reader, true);

            // The trees the village planted: saplings as a little model, grown ones as the world's own.
            using (var colonyQuery = Lookup.Of<Hearth.Village.PlantedTree>(em))
                if (!colonyQuery.IsEmpty)
                    AddPlanted(em.GetBuffer<Hearth.Village.PlantedTree>(colonyQuery.GetSingletonEntity(), true), world, state, size, ref reader);

            _plants.Show(focus, Reach);
            if (Highlight.Tree.HasValue) HighlightTree(em, Highlight.Tree.Value);
            if (Highlight.Bush.HasValue) HighlightBush(Highlight.Bush.Value, ref reader, state);
        }

        void AddPlanted(DynamicBuffer<Hearth.Village.PlantedTree> planted, ulong stamp, in VoxelWorldState state, int3 size, ref VoxelReader reader)
        {
            if (planted.Length == 0) return;
            foreach (Hearth.Village.PlantedTree p in planted)
            {
                stamp = DrawStamps.Mix(DrawStamps.Mix(stamp, p.Tree.Base), (int)p.Tree.Kind | (int)p.Tree.Size << 8 | p.Tree.Variant << 16 | p.Tree.Turn << 24);
                stamp = DrawStamps.Mix(stamp, p.Stage);
                if (p.Stage < 0) continue;
                _near.Clear();
                NearTree(p.Tree, size, _near);
                foreach (int3 sub in _near)
                    stamp = state.LoadedSubchunks.TryGetValue(sub, out Entity e) && _versions.TryGetComponent(e, out SubchunkVersion v)
                        ? DrawStamps.Mix(DrawStamps.Mix(stamp, e), (ulong)v.EditVersion) : DrawStamps.Mix(stamp, 7);
            }
            if (!_plants.Changed(Planted, stamp, out SwaySet.Patch patch)) return;
            foreach (Hearth.Village.PlantedTree p in planted)
            {
                if (ViewSlice.HidesThingAt(p.Tree.Base.y)) continue;
                var at = new float3(p.Tree.Base.x + 0.5f, p.Tree.Base.y, p.Tree.Base.z + 0.5f);
                if (p.Stage < 0) patch.Add(VoxArt.Mesh("flora/sapling"), new Swaying { Base = float4x4.Scale(BushScale), Foot = at, Place = at, Near = 1 });
                else if (reader.IsLoaded(p.Tree.Base) && reader.Block(p.Tree.Base) == BlockIds.Log) AddTree(patch, p.Tree, ref reader, false);
            }
        }

        /// <summary>Like the ore: nothing gives a cave away before someone has been there.</summary>
        static bool Seen(in VoxelWorldState state, int3 mushroom) => state.Explored.IsCreated && state.Explored.Contains(Exploration.RegionOf(mushroom));

        /// <summary>Still there (its block not felled, foraged or unloaded) and not above the cut.</summary>
        static bool Stands(in Site s, ref VoxelReader reader, in VoxelWorldState state)
        {
            int3 cell = s.IsBush ? s.Bush : s.Tree.Base;
            ushort block = s.IsMushroom ? BlockIds.Mushroom : s.IsBush ? BlockIds.BerryBush : BlockIds.Log;
            if (ViewSlice.HidesThingAt(cell.y) || !reader.IsLoaded(cell) || reader.Block(cell) != block) return false;
            return !s.IsMushroom || Seen(state, cell);
        }

        /// <summary>Abrir a vista do cortejo sem alterar as árvores da simulação.</summary>
        static bool InTheWay(Vector3 middle, int3 banner, Camera cam)
        {
            var delta = middle - new Vector3(banner.x, banner.y, banner.z);
            float depth = Vector3.Dot(delta, -cam.transform.forward);
            return depth > -4f && depth < 25f && Mathf.Abs(Vector3.Dot(delta, cam.transform.right)) < 12f && Mathf.Abs(delta.y) < 16f;
        }

        /// <summary>The outline round the hovered tree, sliding with its crown.</summary>
        void HighlightTree(EntityManager em, int3 at)
        {
            if (ViewSlice.HidesThingAt(at.y)) return;
            TreeSite found = default;
            if (_regions.TryGetValue((int2)math.floor((float2)at.xz / Region), out Stand grove))
                foreach (Site s in grove.Sites)
                    if (!s.IsBush && s.Tree.Base.Equals(at)) found = s.Tree;
            using (var colonyQuery = Lookup.Of<Hearth.Village.PlantedTree>(em))
                if (!colonyQuery.IsEmpty)
                    foreach (Hearth.Village.PlantedTree p in em.GetBuffer<Hearth.Village.PlantedTree>(colonyQuery.GetSingletonEntity(), true))
                        if (p.Stage >= 0 && p.Tree.Base.Equals(at)) found = p.Tree;
            if (!found.Exists) return;
            string model = ModelOf(found);
            Matrix4x4 m = TreeMatrix(found);
            Highlight.Add(VoxArt.Mesh(model + "_wood"), m);
            Highlight.Add(VoxArt.Mesh(model + "_crown"), Matrix4x4.Translate(Wind.CrownOffset(MiddleOf(found), CrownOf(found))) * m);
        }

        void HighlightBush(int3 at, ref VoxelReader reader, in VoxelWorldState state)
        {
            if (!_regions.TryGetValue((int2)math.floor((float2)at.xz / Region), out Stand grove)) return;
            foreach (Site s in grove.Sites)
            {
                if (!s.IsBush || !s.Bush.Equals(at) || !Stands(s, ref reader, state)) continue;
                Swaying plant = LowPlant(at, s.IsMushroom);
                Quaternion lean = s.IsMushroom ? Quaternion.identity : Quaternion.SlerpUnclamped(Quaternion.identity, Wind.Lean(plant.Place), plant.Bend);
                Highlight.Add(LowModel(at, s.IsMushroom), Matrix4x4.TRS(plant.Foot, lean, Vector3.one) * (Matrix4x4)plant.Base);
            }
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
    }
}
