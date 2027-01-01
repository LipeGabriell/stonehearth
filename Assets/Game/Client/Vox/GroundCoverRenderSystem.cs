using System.Collections.Generic;
using Hearth.Voxels;
using Unity.Collections;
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
        /// <summary>The plants of a region, the subchunks their ground is in, and the ones that float.</summary>
        sealed class Plants
        {
            public List<GroundPlant> All;
            public int3[] Subchunks;
            public readonly List<GroundPlant> Floating = new List<GroundPlant>();
        }

        sealed class Scan : RegionScans<Plants>.IScan
        {
            public PlantScan Plants;
            public int3 Size;
            public bool Done => Plants.Handle.IsCompleted;
            public Plants Take() => Sort(Plants.Take(), Size);
            public void Drop() => Plants.Dispose();
        }

        /// <summary>Regions this near what the camera looks at are waited for; the others come in from the background.</summary>
        const float AtOnce = 32f;
        RegionScans<Plants> _regions;
        int3 _size;
        SwaySet _plants;
        ComponentLookup<SubchunkVersion> _versions;
        float2 _seed = new float2(float.NaN, float.NaN);

        protected override void OnCreate()
        {
            RequireForUpdate<VoxelWorldConfig>();
            RequireForUpdate<VoxelWorldState>();
            _versions = GetComponentLookup<SubchunkVersion>(true);
            _plants = new SwaySet(plants: true);
            _regions = new RegionScans<Plants>((ctx, region, background) => new Scan
            {
                Plants = GroundCoverScanJob.Begin(ctx, region * Region, region * Region + Region - 1, background), Size = _size,
            });
        }

        protected override void OnDestroy()
        {
            _plants.Dispose();
            _regions.Dispose();
        }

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
            _seed = ctx.SeedOffset;
            VoxelReader reader = VoxelReader.Create(em);
            NativeHashMap<int3, Entity> loaded = SystemAPI.GetSingleton<VoxelWorldState>().LoadedSubchunks;
            _size = reader.Config.SubchunkSize;
            ulong world = DrawStamps.Mix(DrawStamps.Mix(DrawStamps.Mix(17UL, ViewSlice.Level), _seed.x), _seed.y);
            _versions.Update(this);
            _plants.Begin();

            int2 r0 = (int2)math.floor(new float2(focus.x - Reach, focus.z - Reach) / Region);
            int2 r1 = (int2)math.floor(new float2(focus.x + Reach, focus.z + Reach) / Region);
            _regions.Advance(ctx);
            // A ring more than is drawn is asked for, to be there by the time the camera is.
            for (int rz = r0.y - 1; rz <= r1.y + 1; rz++)
            for (int rx = r0.x - 1; rx <= r1.x + 1; rx++)
            {
                var region = new int2(rx, rz);
                bool now = FloraRenderSystem.Near(region, Region, focus, AtOnce);
                Plants plants = null;
                if (now) plants = _regions.Now(ctx, region);
                else if (!_regions.TryGet(ctx, region, out plants)) continue;
                if (rz < r0.y || rz > r1.y || rx < r0.x || rx > r1.x) continue;
                // A plant is there while its ground is still grass with nothing on it: looked at again
                // only when a block near it changes (or the water, under those that float).
                ulong stamp = DrawStamps.Blocks(world, plants.Subchunks, loaded, ref _versions);
                foreach (GroundPlant p in plants.Floating) stamp = DrawStamps.Mix(stamp, GroundCover.Standing(ref reader, p) ? 1 : 2);
                if (!_plants.Changed(DrawStamps.Key(region), stamp, out SwaySet.Patch patch)) continue;
                foreach (GroundPlant p in plants.All)
                {
                    if (ViewSlice.HidesThingAt(p.Cell.y) || !GroundCover.Standing(ref reader, p)) continue;
                    uint h = math.hash(p.Cell);
                    bool floats = p.Kind == GroundCover.LilyPad;
                    // Off the block's middle a little, so they do not line up with the grid.
                    float3 at = new float3(p.Cell.x + 0.5f, p.Cell.y, p.Cell.z + 0.5f) + new float3(((h >> 4) % 5 - 2f) * 0.1f, floats ? 0.02f : 0.1f, ((h >> 8) % 5 - 2f) * 0.1f);
                    // Leaning with the wind (from its foot), turned a quarter turn of its own.
                    // Lily pads float (a slow bob on the water); everything else leans with the wind.
                    patch.Add(VoxArt.Mesh(ModelOf(p)), new Swaying
                    {
                        Base = float4x4.TRS(0f, quaternion.RotateY(math.radians(h % 4 * 90f)), Scale),
                        Foot = at, Place = at, Near = 1,
                        Bend = floats ? 0f : 1f, Float = floats ? h % 7 + FullTurn : 0f,
                    });
                }
            }
            _plants.Show(focus, Reach);
        }

        /// <summary>A step of a whole turn: the same bob, and never 0 (which is not floating).</summary>
        const float FullTurn = 2f * math.PI;

        /// <summary>
        /// Nine in twenty-five of the plants found are shown, the ones off their block's middle toward +x and +z or not
        /// at all. That is the density the game has always had: the others used to be drawn far outside the world,
        /// by mistake (their offset, below zero, wrapped round).
        /// </summary>
        static bool Shows(uint h) => (h >> 4) % 5 >= 2 && (h >> 8) % 5 >= 2;

        static Plants Sort(List<GroundPlant> found, int3 size)
        {
            var plants = new Plants { All = found };
            plants.All.RemoveAll(p => !Shows(math.hash(p.Cell)));
            var near = new HashSet<int3>();
            foreach (GroundPlant p in plants.All)
            {
                near.Add(VoxelMath.WorldToSubchunk(p.Cell, size));
                near.Add(VoxelMath.WorldToSubchunk(p.Cell - new int3(0, 1, 0), size));
                if (p.Kind == GroundCover.LilyPad) plants.Floating.Add(p);
            }
            plants.Subchunks = new int3[near.Count];
            near.CopyTo(plants.Subchunks);
            return plants;
        }
    }
}
