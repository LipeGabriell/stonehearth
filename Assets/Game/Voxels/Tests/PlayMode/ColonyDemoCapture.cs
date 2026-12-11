using System;
using System.Collections;
using System.IO;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.TestTools;

namespace Hearth.Voxels.Tests
{
    /// <summary>
    /// Review captures of construction and machines on generated terrain: a cottage mid-build with
    /// its scaffolding, the finished cottage, and a water wheel driving a sawmill and a mill.
    /// Saved to HEARTH_CAPTURE_DIR (or the temporary cache folder). Explicit: run it on purpose.
    /// </summary>
    [Explicit("Review captures of construction and machines.")]
    public class ColonyDemoCapture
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
        public IEnumerator CottageAndWaterMill()
        {
            var world = Unity.Entities.World.DefaultGameObjectInjectionWorld;
            EntityManager em = world.EntityManager;
            var config = VoxelWorldBootstrap.DefaultConfig(Seed);
            VoxelWorldBootstrap.CreateWorld(em, config);
            TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(em);

            // A flat, dry patch near the middle, big enough for the cottage and the mill beside it.
            int2 middle = config.WorldSizeInColumns * config.SubchunkSize.xz / 2;
            int2 origin = int2.zero;
            int level = 0;
            bool found = false;
            for (int r = 0; r < 240 && !found; r += 6)
            for (int dz = -r; dz <= r && !found; dz += 6)
            for (int dx = -r; dx <= r && !found; dx += 6)
            {
                if (math.max(math.abs(dx), math.abs(dz)) != r) continue;
                int2 o = middle + new int2(dx, dz);
                found = IsFlat(o - new int2(6, 8), o + new int2(34, 10), ctx, out level);
                if (found) origin = o;
            }
            Assert.IsTrue(found, "a flat patch near the middle");

            int2 column = origin / config.SubchunkSize.xz;
            VoxelWorldBootstrap.RequestLoadAroundSurface(em, config, column - 2, column + 3);
            Colony.SetStock(em, new ColonyStock { Plank = 600, Stone = 400, Log = 40, Grain = 40 });
            Colony.SetClock(em, new ColonyClock { FixedDeltaTime = 0.1f, TimeScale = 3f });
            using (var settingsQuery = em.CreateEntityQuery(typeof(WaterSettings)))
            {
                var settings = settingsQuery.GetSingleton<WaterSettings>();
                settings.FixedStepsPerUpdate = 2;
                settingsQuery.SetSingleton(settings);
            }
            for (int frame = 0; frame < 4; frame++)
                yield return null;

            int3 ground = new int3(origin.x, level + 1, origin.y);
            PlanCheck check = ConstructionApi.SubmitRoom(em, RoomSpec.Cottage(ground - new int3(4, 0, 3)), out Entity site, builders: 4);
            Assert.IsTrue(check.Ok, check.ToString());

            int3 mill = ground + new int3(22, 0, 2); // far enough that its pond stays away from the house
            Place(em, PartKind.WaterWheel, mill + new int3(0, 2, 0), 0);
            for (int x = 1; x <= 4; x++) Place(em, PartKind.Shaft, mill + new int3(x, 2, 0), 0);
            Place(em, PartKind.Gearbox, mill + new int3(5, 2, 0), 0);
            Place(em, PartKind.VerticalShaft, mill + new int3(5, 1, 0), 0);
            Place(em, PartKind.Gearbox, mill + new int3(5, 0, 0), 0);
            Place(em, PartKind.Shaft, mill + new int3(6, 0, 0), 0);
            Place(em, PartKind.Sawmill, mill + new int3(8, 0, 0), 0);
            Place(em, PartKind.Shaft, mill + new int3(5, 0, -1), 6);
            Place(em, PartKind.Shaft, mill + new int3(5, 0, -2), 6);
            Place(em, PartKind.Millstone, mill + new int3(5, 0, -4), 6);
            using (var waterQuery = em.CreateEntityQuery(typeof(WaterState)))
                waterQuery.GetSingleton<WaterState>().Springs.Add(new WaterSpring { Voxel = mill + new int3(0, 5, 0), RatePerStep = 8 });

            SetUpCameraAndLight();
            var houseFocus = new Vector3(ground.x + 0.5f, ground.y + 4f, ground.z + 0.5f);
            bool capturedScaffold = false;
            for (int frame = 0; frame < 4000; frame++)
            {
                yield return null;
                ConstructionSite state = em.GetComponentData<ConstructionSite>(site);
                if (!capturedScaffold && state.Stage == BuildStage.Roof && em.GetBuffer<ScaffoldTower>(site).Length >= 2
                    && state.Remaining < state.Total / 3)
                {
                    Aim(houseFocus, new Vector3(-16f, 11f, -19f));
                    yield return Capture("colony-cottage-building.png");
                    capturedScaffold = true;
                }
                if (state.Status == SiteStatus.Complete) break;
                Assert.AreNotEqual(SiteStatus.Blocked, state.Status, state.Describe());
            }
            ConstructionSite final = em.GetComponentData<ConstructionSite>(site);
            Debug.Log($"[ColonyDemoCapture] cottage at {ground}: {final.Describe()}; stock {Colony.Stock(em)}");
            Assert.AreEqual(SiteStatus.Complete, final.Status);
            Aim(houseFocus, new Vector3(-15f, 10f, -18f));
            yield return Capture("colony-cottage.png");

            var millFocus = new Vector3(mill.x + 4f, mill.y + 1.5f, mill.z - 1f);
            Aim(millFocus, new Vector3(-9f, 10f, -15f));
            using (var machines = em.CreateEntityQuery(typeof(Machine), typeof(MechanicalPart)))
            using (var states = machines.ToComponentDataArray<Machine>(Allocator.Temp))
            using (var parts = machines.ToComponentDataArray<MechanicalPart>(Allocator.Temp))
            {
                for (int i = 0; i < states.Length; i++)
                    Debug.Log($"[ColonyDemoCapture] {PartCatalog.Name(parts[i].Kind)}: {states[i].Status}, {states[i].RatePerMinute:0.0}/min, made {states[i].Produced}, network {parts[i].Network}");
            }
            using (var stateQuery = em.CreateEntityQuery(typeof(MechanicsState)))
            {
                NativeList<NetworkInfo> networks = stateQuery.GetSingleton<MechanicsState>().Networks;
                for (int n = 0; n < networks.Length; n++)
                    Debug.Log($"[ColonyDemoCapture] network {n}: {networks[n].Parts} parts, supply {networks[n].Supply:0.00}, demand {networks[n].Demand:0.00}");
            }
            yield return Capture("colony-watermill.png");
        }

        static bool IsFlat(int2 min, int2 max, in TerrainContext ctx, out int level)
        {
            level = TerrainGenerator.Column(min.x, min.y, ctx).Surface;
            for (int z = min.y; z <= max.y; z += 2)
            for (int x = min.x; x <= max.x; x += 2)
            {
                TerrainColumn c = TerrainGenerator.Column(x, z, ctx);
                if (c.HasWater || c.Surface != level) return false;
            }
            return true;
        }

        static void Place(EntityManager em, PartKind kind, int3 anchor, byte orientation)
        {
            PlaceError error = MechanicsApi.TryPlace(em, kind, anchor, orientation, out _);
            Assert.AreEqual(PlaceError.None, error, $"{kind} at {anchor}");
        }

        void Aim(Vector3 focus, Vector3 offset)
        {
            _camera.transform.position = focus + offset;
            _camera.transform.LookAt(focus);
        }

        void SetUpCameraAndLight()
        {
            _urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (_urp != null)
            {
                _previousShadowDistance = _urp.shadowDistance;
                _urp.shadowDistance = 120f;
            }
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.55f, 0.58f, 0.65f);
            _light = new GameObject("Sun");
            var light = _light.AddComponent<Light>();
            light.type = LightType.Directional;
            light.shadows = LightShadows.Soft;
            light.intensity = 1.25f;
            _light.transform.rotation = Quaternion.Euler(50f, -40f, 0f);
            _camera = new GameObject("Camera");
            var cam = _camera.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.62f, 0.78f, 0.92f);
            cam.farClipPlane = 2000f;
            cam.fieldOfView = 50f;
            _target = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGB32);
            cam.targetTexture = _target;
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
            Debug.Log($"[ColonyDemoCapture] Saved {path}");
        }
    }
}
