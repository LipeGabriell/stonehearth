using System.Collections.Generic;
using Hearth.Voxels;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace Hearth.Client
{
    /// <summary>
    /// Draws the grass tufts, flowers and sprouts (GroundCover) near the camera: found once per
    /// 32 x 32 region (in parallel), drawn while the ground under each is still grass with nothing
    /// on it, a little off its block's middle, turned a quarter turn picked from its place and
    /// leaning with the wind. Batched by model. A fifth of a block per voxel, like the bushes.
    /// </summary>
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    public partial class GroundCoverRenderSystem : SystemBase
    {
        const int Region = 32;
        const float Reach = 56f;
        const float Scale = 2f;

        static readonly string[] Flowers = { "yellow", "white", "pink", "blue", "purple" };
        readonly Dictionary<int2, List<GroundPlant>> _regions = new Dictionary<int2, List<GroundPlant>>();
        readonly Dictionary<string, List<Matrix4x4>> _batches = new Dictionary<string, List<Matrix4x4>>();
        float2 _seed = new float2(float.NaN, float.NaN);

        protected override void OnCreate() => RequireForUpdate<VoxelWorldConfig>();

        static string ModelOf(in GroundPlant p)
        {
            string model = p.Kind switch
            {
                GroundCover.Flower => "flora/flower_" + Flowers[p.Variant % Flowers.Length],
                GroundCover.Sprout => "flora/sprout_" + p.Variant % GroundCover.Sprouts,
                GroundCover.Reed => "flora/reed_" + p.Variant % GroundCover.Reeds,
                GroundCover.Fern => "flora/fern_" + p.Variant % GroundCover.Ferns,
                GroundCover.LilyPad => "flora/lilypad_" + p.Variant % GroundCover.LilyPads,
                _ => "flora/tuft_" + p.Variant % GroundCover.Tufts,
            };
            // A riverside plant whose model is not in yet is drawn as a tuft of grass.
            return p.Kind >= GroundCover.Reed && !VoxArt.Has(model) ? "flora/tuft_" + p.Variant % GroundCover.Tufts : model;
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
            {
                var region = new int2(rx, rz);
                if (!_regions.TryGetValue(region, out List<GroundPlant> plants))
                    _regions[region] = plants = GroundCoverScanJob.Scan(ctx, region * Region, region * Region + Region - 1);
                foreach (GroundPlant p in plants)
                {
                    var at = new Vector3(p.Cell.x + 0.5f, p.Cell.y, p.Cell.z + 0.5f);
                    if ((at - focus).sqrMagnitude > Reach * Reach) continue;
                    if (ViewSlice.HidesThingAt(p.Cell.y)) continue;
                    if (!GroundCover.Standing(ref reader, p)) continue;
                    uint h = math.hash(p.Cell);
                    // Off the block's middle a little, so they do not line up with the grid.
                    at += new Vector3(((h >> 4) % 5 - 2) * 0.1f, 0.1f, ((h >> 8) % 5 - 2) * 0.1f);
                    // Leaning with the wind (from its foot), turned a quarter turn of its own.
                    // Lily pads float (a slow bob on the water); everything else leans with the wind.
                    Quaternion lean = p.Kind == GroundCover.LilyPad ? Quaternion.identity : Wind.Lean(at);
                    if (p.Kind == GroundCover.LilyPad) at.y += Mathf.Sin(Wind.Time * 1.1f + h % 7) * 0.03f - 0.08f;
                    Add(ModelOf(p), Matrix4x4.TRS(at, lean * Quaternion.Euler(0f, h % 4 * 90f, 0f), Vector3.one * Scale));
                }
            }
            foreach (var pair in _batches)
                if (pair.Value.Count > 0) VoxArt.DrawInstanced(VoxArt.Mesh(pair.Key), pair.Value);
        }

        void Add(string model, Matrix4x4 m)
        {
            if (!_batches.TryGetValue(model, out List<Matrix4x4> list)) _batches[model] = list = new List<Matrix4x4>();
            list.Add(m);
        }
    }
}
