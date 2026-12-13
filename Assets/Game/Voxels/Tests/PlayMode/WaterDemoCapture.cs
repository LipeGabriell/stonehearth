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
    /// Water review captures: a spring placed on a plateau near a cliff, run until its water has
    /// spread, fallen down the cliff and pooled below; and a river with the translucent water.
    /// Saved to HEARTH_CAPTURE_DIR (or the temporary cache folder). Explicit: run it on purpose.
    /// </summary>
    [Explicit("Review captures of the water simulation.")]
    public class WaterDemoCapture
    {
        const ulong Seed = 12345;
        GameObject _camera, _light;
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
        public IEnumerator SpringOverACliff_AndARiver()
        {
            var world = Unity.Entities.World.DefaultGameObjectInjectionWorld;
            EntityManager em = world.EntityManager;
            var config = VoxelWorldBootstrap.DefaultConfig(Seed);
            VoxelWorldBootstrap.CreateWorld(em, config);
            TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(em);

            // A cliff near the middle: walking +x, the ground drops a whole level.
            int2 middle = config.WorldSizeInColumns * config.SubchunkSize.xz / 2;
            int2 top = int2.zero, foot = int2.zero;
            bool found = false;
            TerrainContext search = ctx.WithSites(middle - 200, middle + 200, Unity.Collections.Allocator.TempJob);
            foreach (int dz in new[] { 0, 40, -40, 80, -80, 120, -120 })
            {
                int z = middle.y + dz;
                int previous = TerrainGenerator.Column(middle.x - 160, z, search).TopHeight;
                for (int x = middle.x - 159; x <= middle.x + 160 && !found; x++)
                {
                    TerrainColumn c = TerrainGenerator.Column(x, z, search);
                    if (!c.HasWater && previous - c.Surface >= 12)
                    {
                        top = new int2(x - 1, z);
                        foot = new int2(x, z);
                        found = true;
                    }
                    previous = c.TopHeight;
                }
                if (found) break;
            }
            search.Sites.Dispose();
            Assert.IsTrue(found, "a cliff near the middle");
            int topHeight = TerrainGenerator.SurfaceHeight(top.x, top.y, ctx);
            int footHeight = TerrainGenerator.SurfaceHeight(foot.x, foot.y, ctx);

            int2 column = top / config.SubchunkSize.xz;
            VoxelWorldBootstrap.RequestLoadAroundSurface(em, config, column - 3, column + 3);

            using (var settingsQuery = em.CreateEntityQuery(typeof(WaterSettings)))
            {
                var settings = settingsQuery.GetSingleton<WaterSettings>();
                settings.FixedStepsPerUpdate = 6;
                settingsQuery.SetSingleton(settings);
            }
            yield return null;
            yield return null;
            using (var stateQuery = em.CreateEntityQuery(typeof(WaterState)))
                stateQuery.GetSingleton<WaterState>().Springs.Add(new WaterSpring
                {
                    Voxel = new int3(top.x - 6, topHeight + 1, top.y),
                    RatePerStep = 16,
                });

            SetUpCameraAndLight();
            for (int frame = 0; frame < 160; frame++)
                yield return null;

            var cliff = new Vector3(foot.x, (topHeight + footHeight) * 0.5f, foot.y);
            _camera.transform.position = cliff + new Vector3(40f, 22f, -34f);
            _camera.transform.LookAt(cliff);
            var fx = _camera.GetComponent<Hearth.Client.WaterFx>();
            fx.ScanNow();
            yield return null;
            yield return null;
            Debug.Log($"[WaterDemoCapture] spring at {top}, cliff {topHeight}->{footHeight}, water {VoxelWorldBootstrap.TotalWater(em)} units, falls drawn {fx.FallsDrawn}");
            yield return Capture("water-spring-cliff.png");

            // Closer, where the water pours over the edge.
            _camera.transform.position = cliff + new Vector3(13f, 6f, -11f);
            _camera.transform.LookAt(cliff + new Vector3(-2f, 0f, 0f));
            fx.ScanNow();
            yield return null;
            yield return null;
            yield return Capture("water-fall-close.png");

            // What looking for the falls costs (twice a second in the game).
            var clock = System.Diagnostics.Stopwatch.StartNew();
            using (var falls = new Unity.Collections.NativeList<WaterFalls.Fall>(64, Unity.Collections.Allocator.Temp))
                for (int i = 0; i < 20; i++)
                    WaterFalls.Find(em, new int3(foot.x, footHeight, foot.y), 3, Hearth.Client.WaterFx.MostFalls, falls);
            Debug.Log($"[WaterDemoCapture] WaterFalls.Find: {clock.Elapsed.TotalMilliseconds / 20:F3} ms a look, {WaterFalls.Subchunks} subchunks with water");
            Debug.Log($"[WaterDemoCapture] drawing {fx.FallsDrawn} falls: {fx.LastDrawMs:F3} ms a frame, {fx.CubesDrawn} cubes");

            // A river: the river cell nearest the cliff, seen from above at an angle.
            WorldMap map = ctx.Map;
            int river = -1;
            float best = float.MaxValue;
            for (int i = 0; i < map.Height.Length; i++)
            {
                if (!map.IsRiver(i)) continue;
                float d = math.distance(WorldMap.CellCentre(map.CellOfIndex(i)), (float2)top);
                if (d < best) { best = d; river = i; }
            }
            Assert.GreaterOrEqual(river, 0);
            float2 rp = TerrainGenerator.RiverPoint(map.CellOfIndex(river), ctx.SeedOffset);
            int2 riverColumn = (int2)rp / config.SubchunkSize.xz;
            VoxelWorldBootstrap.RequestLoadAroundSurface(em, config, riverColumn - 2, riverColumn + 2);
            for (int frame = 0; frame < 20; frame++)
                yield return null;
            int waterTop = TerrainGenerator.Column((int)rp.x, (int)rp.y, ctx).TopHeight;
            var riverFocus = new Vector3(rp.x, waterTop, rp.y);
            _camera.transform.position = riverFocus + new Vector3(-30f, 26f, -30f);
            _camera.transform.LookAt(riverFocus);
            yield return Capture("water-river.png");
        }

        void SetUpCameraAndLight()
        {
            _urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (_urp != null)
            {
                _previousShadowDistance = _urp.shadowDistance;
                _urp.shadowDistance = 200f;
            }
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.55f, 0.58f, 0.65f);
            _light = new GameObject("Sun");
            var light = _light.AddComponent<Light>();
            light.type = LightType.Directional;
            light.shadows = LightShadows.Soft;
            light.intensity = 1.25f;
            _light.transform.rotation = Quaternion.Euler(45f, -30f, 0f);
            _camera = new GameObject("Camera");
            var cam = _camera.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.62f, 0.78f, 0.92f);
            cam.farClipPlane = 2000f;
            _target = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGB32);
            cam.targetTexture = _target;
            _camera.AddComponent<Hearth.Client.WaterFx>().Camera = cam;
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
            if (string.IsNullOrEmpty(dir)) dir = Application.temporaryCachePath;
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, fileName);
            File.WriteAllBytes(path, image.EncodeToPNG());
            UnityEngine.Object.Destroy(image);
            Debug.Log($"[WaterDemoCapture] Saved {path}");
        }
    }
}
