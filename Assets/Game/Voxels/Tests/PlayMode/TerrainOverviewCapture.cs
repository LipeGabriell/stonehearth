using System;
using System.Collections;
using System.IO;
using NUnit.Framework;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.TestTools;

namespace Hearth.Voxels.Tests
{
    /// <summary>
    /// Loads and renders a large area (100x100 subchunk columns by default) for reviewing terrain
    /// generation, and saves an overview and a closer view as PNGs to HEARTH_CAPTURE_DIR (or the
    /// temporary cache folder). Only the subchunk layers that contain the surface are loaded.
    /// Explicit: run it on purpose, it is heavy.
    /// </summary>
    [Explicit("Heavy: renders a 100x100 subchunk area for terrain review.")]
    public class TerrainOverviewCapture
    {
        const ulong Seed = 12345;
        const int Columns = 100;

        GameObject _camera;
        GameObject _light;
        RenderTexture _target;
        UniversalRenderPipelineAsset _urp;
        float _previousShadowDistance;

        [TearDown]
        public void TearDown()
        {
            if (_camera != null) UnityEngine.Object.Destroy(_camera);
            if (_light != null) UnityEngine.Object.Destroy(_light);
            if (_target != null) _target.Release();
            if (_urp != null) _urp.shadowDistance = _previousShadowDistance;
        }

        [UnityTest]
        public IEnumerator CaptureLargeArea()
        {
            var world = Unity.Entities.World.DefaultGameObjectInjectionWorld;
            EntityManager em = world.EntityManager;
            var config = VoxelWorldBootstrap.DefaultConfig(Seed);
            config.WorldSizeInColumns = new int2(Columns, Columns);
            VoxelWorldBootstrap.CreateWorld(em, config);

            int3 size = config.SubchunkSize;
            var area = new int2(Columns) * size.xz;
            int requested = VoxelWorldBootstrap.RequestLoadAroundSurface(em, config, int2.zero, new int2(Columns - 1), layersBelow: 0);
            Debug.Log($"[TerrainOverviewCapture] Requested {requested} subchunks.");

            var render = world.GetExistingSystemManaged<SubchunkRenderSystem>();
            render.MaxMeshesPerUpdate = requested;

            _urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (_urp != null)
            {
                _previousShadowDistance = _urp.shadowDistance;
                _urp.shadowDistance = 600f;
            }

            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.55f, 0.58f, 0.65f);
            _light = new GameObject("Overview Sun");
            var light = _light.AddComponent<Light>();
            light.type = LightType.Directional;
            light.shadows = LightShadows.Soft;
            light.intensity = 1.25f;
            _light.transform.rotation = Quaternion.Euler(42f, -30f, 0f);

            _camera = new GameObject("Overview Camera");
            var cam = _camera.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.62f, 0.78f, 0.92f);
            cam.farClipPlane = 6000f;
            cam.nearClipPlane = 1f;
            cam.fieldOfView = 50f;
            _target = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32);
            cam.targetTexture = _target;

            for (int frame = 0; frame < 30 && render.MeshCount < requested; frame++)
                yield return null;
            Assert.AreEqual(requested, render.MeshCount, "every requested subchunk was meshed");

            var center = new Vector3(area.x * 0.5f, 8f, area.y * 0.5f);
            _camera.transform.position = center + new Vector3(-1050f, 1100f, -1050f);
            _camera.transform.LookAt(center);
            yield return Capture("terrain-overview-100x100.png");

            var near = new Vector3(area.x * 0.5f, 8f, area.y * 0.5f);
            _camera.transform.position = near + new Vector3(-190f, 150f, -190f);
            _camera.transform.LookAt(near);
            yield return Capture("terrain-closer.png");

            // One close look at the valley and cave mouth nearest the middle of the area.
            TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(em);
            float2 middle = (float2)area * 0.5f;
            foreach (FeatureKind kind in new[] { FeatureKind.Valley, FeatureKind.CaveMouth })
            {
                FeatureSite nearest = default;
                float nearestDistance = float.MaxValue;
                int cells = area.x / TerrainGenerator.FeatureCellSize;
                for (int cx = 1; cx < cells - 1; cx++)
                for (int cz = 1; cz < cells - 1; cz++)
                {
                    if (!TerrainGenerator.TryGetFeatureSite(new int2(cx, cz), ctx, out FeatureSite site) || site.Kind != kind)
                        continue;
                    float d = math.distance(site.Anchor, middle);
                    if (d < nearestDistance)
                    {
                        nearestDistance = d;
                        nearest = site;
                    }
                }
                Assert.Less(nearestDistance, float.MaxValue, $"the area has a {kind}");

                // Look uphill at the feature from the low side, a little to one side; for a cave,
                // from close to the ground so the mouth shows.
                var anchor = new Vector3(nearest.Anchor.x, nearest.LowerLevel, nearest.Anchor.y);
                var uphill = new Vector3(nearest.Uphill.x, 0f, nearest.Uphill.y);
                var side = new Vector3(-nearest.Uphill.y, 0f, nearest.Uphill.x);
                bool cave = kind == FeatureKind.CaveMouth;
                Vector3 focus = anchor + uphill * (cave ? 4f : nearest.Length * 0.4f) + Vector3.up * (cave ? 4f : 4f);
                _camera.transform.position = focus - uphill * (cave ? 30f : 75f) + side * (cave ? 10f : 30f) + Vector3.up * (cave ? 10f : 45f);
                _camera.transform.LookAt(focus);
                Debug.Log($"[TerrainOverviewCapture] {kind} at {nearest.Anchor}, levels {nearest.LowerLevel}->{nearest.UpperLevel}");
                yield return Capture($"terrain-{kind.ToString().ToLowerInvariant()}.png");
            }

            // A waterfall: the river cell nearest the middle whose downstream cell is a level lower.
            WorldMap map = ctx.Map;
            int fall = -1, mouth = -1;
            float fallDistance = float.MaxValue, mouthDistance = float.MaxValue;
            for (int i = 0; i < map.Height.Length; i++)
            {
                if (!map.IsRiver(i)) continue;
                int r = map.Downstream[i];
                float d = math.distance(WorldMap.CellCentre(map.CellOfIndex(i)), middle);
                bool steps = math.floor(map.Height[i] / TerrainGenerator.TerraceStep) > math.floor(math.max(map.Height[r], WorldMap.SeaLevel) / TerrainGenerator.TerraceStep);
                if (steps && !map.IsSea(r) && d < fallDistance) { fallDistance = d; fall = i; }
                if (map.IsSea(r) && d < mouthDistance) { mouthDistance = d; mouth = i; }
            }
            Assert.GreaterOrEqual(fall, 0, "the area has a waterfall");
            Assert.GreaterOrEqual(mouth, 0, "a river reaches the sea");
            foreach ((int cell, string name, float distance, float height) in new[] { (fall, "waterfall", 45f, 30f), (mouth, "river-mouth", 90f, 70f) })
            {
                float2 a = TerrainGenerator.RiverPoint(map.CellOfIndex(cell), ctx.SeedOffset);
                float2 b = TerrainGenerator.RiverPoint(map.CellOfIndex(map.Downstream[cell]), ctx.SeedOffset);
                float2 mid = (a + b) * 0.5f;
                int top = TerrainGenerator.Column((int)mid.x, (int)mid.y, ctx).TopHeight;
                var focus = new Vector3(mid.x, top, mid.y);
                float2 flow = math.normalizesafe(b - a);
                // Look upstream at it, from downstream and a little to the side.
                var from = new Vector3(flow.x, 0f, flow.y) * distance + new Vector3(-flow.y, 0f, flow.x) * distance * 0.4f;
                _camera.transform.position = focus + from + Vector3.up * height;
                _camera.transform.LookAt(focus);
                Debug.Log($"[TerrainOverviewCapture] {name} at {mid}");
                yield return Capture($"terrain-{name}.png");
            }
        }

        IEnumerator Capture(string fileName)
        {
            for (int frame = 0; frame < 3; frame++)
                yield return null;

            var previous = RenderTexture.active;
            RenderTexture.active = _target;
            var image = new Texture2D(_target.width, _target.height, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, _target.width, _target.height), 0, 0);
            image.Apply();
            RenderTexture.active = previous;

            string dir = Environment.GetEnvironmentVariable("HEARTH_CAPTURE_DIR");
            if (string.IsNullOrEmpty(dir))
                dir = Application.temporaryCachePath;
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, fileName);
            File.WriteAllBytes(path, image.EncodeToPNG());
            UnityEngine.Object.Destroy(image);
            Debug.Log($"[TerrainOverviewCapture] Saved {path}");
        }
    }
}
