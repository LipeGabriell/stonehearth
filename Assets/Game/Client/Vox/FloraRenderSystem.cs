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
    /// mesh no longer shows): each tree by its kind, size and variant (Flora), turned by a quarter
    /// turn picked from its position, gone once felled (a bush once foraged). Batched by model, near
    /// the camera.
    /// </summary>
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    public partial class FloraRenderSystem : SystemBase
    {
        const int Region = 32;
        const float Reach = 96f;
        const float TreeScale = 10f;    // trees: one voxel per block, as Stonehearth's
        const float BushScale = 2f;     // bushes: a fifth of a block per voxel

        struct Site
        {
            public TreeSite Tree;
            public bool IsBush;
            public int3 Bush;
        }

        readonly Dictionary<int2, List<Site>> _regions = new Dictionary<int2, List<Site>>();
        readonly Dictionary<string, List<Matrix4x4>> _batches = new Dictionary<string, List<Matrix4x4>>();
        float2 _seed = new float2(float.NaN, float.NaN);

        /// <summary>Test trees to show beside the world's own (capture tests comparing new tree
        /// art): model path and the block its pivot voxel stands in, drawn one model voxel per
        /// block, as Stonehearth builds its trees.</summary>
        public static readonly List<KeyValuePair<string, int3>> Showcase = new List<KeyValuePair<string, int3>>();

        protected override void OnCreate() => RequireForUpdate<VoxelWorldConfig>();

        static readonly string[] SizeNames = { "small", "medium", "large", "ancient" };

        static string ModelOf(in TreeSite t)
        {
            if (t.Kind == TreeKind.Pine)
                return $"flora/pine_{SizeNames[math.min((int)t.Size, 2)]}_{t.Variant % 3}";
            return $"flora/oak_{SizeNames[(int)t.Size]}_{t.Variant % 3}";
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
            _regions[region] = sites;
            return sites;
        }

        protected override void OnUpdate()
        {
            if (!VoxArt.Ready) return;
            Camera cam = Camera.main;
            if (cam == null) return;
            Vector3 focus = cam.TryGetComponent(out CameraRig rig) ? rig.Focus : cam.transform.position;
            EntityManager em = EntityManager;
            TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(em);
            if (!ctx.SeedOffset.Equals(_seed)) { _regions.Clear(); _seed = ctx.SeedOffset; } // a new world
            VoxelReader reader = VoxelReader.Create(em);
            foreach (List<Matrix4x4> list in _batches.Values) list.Clear();

            int2 r0 = (int2)math.floor(new float2(focus.x - Reach, focus.z - Reach) / Region);
            int2 r1 = (int2)math.floor(new float2(focus.x + Reach, focus.z + Reach) / Region);
            for (int rz = r0.y; rz <= r1.y; rz++)
            for (int rx = r0.x; rx <= r1.x; rx++)
                foreach (Site s in RegionSites(new int2(rx, rz), ctx))
                {
                    if (s.IsBush)
                    {
                        if (!reader.IsLoaded(s.Bush) || reader.Block(s.Bush) != BlockIds.BerryBush) continue;
                        if (ViewSlice.HidesThingAt(s.Bush.y)) continue;
                        uint hb = math.hash(s.Bush);
                        Add($"flora/bush_{hb % 2}", Matrix4x4.TRS(new Vector3(s.Bush.x + 0.5f, s.Bush.y + 0.1f, s.Bush.z + 0.5f),
                            Quaternion.Euler(0f, (hb >> 4) % 4 * 90f, 0f), Vector3.one * BushScale));
                        continue;
                    }
                    TreeSite t = s.Tree;
                    // Felled (its foot log gone) or not loaded: nothing to draw.
                    if (!reader.IsLoaded(t.Base) || reader.Block(t.Base) != BlockIds.Log) continue;
                    if (ViewSlice.HidesThingAt(t.Base.y)) continue;
                    float half = t.Trunk * 0.5f;
                    var middle = new Vector3(t.Base.x + half, t.Base.y, t.Base.z + half);
                    if ((middle - focus).sqrMagnitude > Reach * Reach) continue;
                    Add(ModelOf(t), TreeMatrix(t));
                }

            foreach (KeyValuePair<string, int3> show in Showcase)
                Add(show.Key, Matrix4x4.TRS(new Vector3(show.Value.x + 0.5f, show.Value.y + 0.5f, show.Value.z + 0.5f), Quaternion.identity, Vector3.one * 10f));

            foreach (var pair in _batches)
                if (pair.Value.Count > 0) VoxArt.DrawInstanced(VoxArt.Mesh(pair.Key), pair.Value);
        }

        /// <summary>Where a tree's model goes: one model voxel per block, its pivot voxel the trunk's
        /// corner block, turned about the trunk's middle as Flora turns its blocks (a turn takes x
        /// to -z).</summary>
        public static Matrix4x4 TreeMatrix(in TreeSite t)
        {
            float half = t.Trunk * 0.5f;
            var middle = new Vector3(t.Base.x + half, t.Base.y + 0.5f, t.Base.z + half);
            float c = (t.Trunk - 1) * 0.5f;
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
