using System;
using System.Collections;
using System.IO;
using NUnit.Framework;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.TestTools;

namespace Hearth.Voxels.Tests
{
    /// <summary>
    /// Runs the real systems in the default ECS world, renders the terrain to a texture and checks
    /// that something was drawn. The frame is saved as a PNG (to HEARTH_CAPTURE_DIR, or the
    /// temporary cache folder) so the look can be reviewed.
    /// </summary>
    public class TerrainRenderPlayModeTests
    {
        GameObject _camera;
        GameObject _light;
        RenderTexture _target;

        [TearDown]
        public void TearDown()
        {
            if (_camera != null) UnityEngine.Object.Destroy(_camera);
            if (_light != null) UnityEngine.Object.Destroy(_light);
            if (_target != null) _target.Release();
        }

        [UnityTest]
        public IEnumerator Terrain_IsMeshedAndDrawn()
        {
            var world = Unity.Entities.World.DefaultGameObjectInjectionWorld;
            Assert.IsNotNull(world, "default ECS world");
            EntityManager em = world.EntityManager;

            const ulong seed = 12345;
            var config = VoxelWorldBootstrap.DefaultConfig(seed);
            VoxelWorldBootstrap.CreateWorld(em, config);
            var center = new int2(16, 16);
            int requested = VoxelWorldBootstrap.RequestLoadAroundSurface(em, config, center - 4, center + 4);

            // Dig a stepped pit at the centre, so edits show up in the capture.
            int2 c = center * 16 + 8;
            TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(em);
            for (int dx = -6; dx <= 6; dx++)
            for (int dz = -6; dz <= 6; dz++)
            {
                int depth = 8 - math.max(math.abs(dx), math.abs(dz));
                int top = TerrainGenerator.SurfaceHeight(c.x + dx, c.y + dz, ctx);
                for (int d = 0; d < depth; d++)
                    VoxelWorldBootstrap.RequestEdit(em, new int3(c.x + dx, top - d, c.y + dz), BlockIds.Air);
            }

            int surface = TerrainGenerator.SurfaceHeight(c.x, c.y, ctx);
            var target = new Vector3(c.x, surface, c.y);

            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.55f, 0.58f, 0.65f);

            _light = new GameObject("Test Sun");
            var light = _light.AddComponent<Light>();
            light.type = LightType.Directional;
            light.shadows = LightShadows.Soft;
            light.intensity = 1.2f;
            _light.transform.rotation = Quaternion.Euler(50f, -35f, 0f);

            var background = new Color(0.62f, 0.78f, 0.92f);
            _camera = new GameObject("Test Camera");
            var cam = _camera.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = background;
            cam.farClipPlane = 1000f;
            _target = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32);
            cam.targetTexture = _target;
            _camera.transform.position = target + new Vector3(-72f, 62f, -72f);
            _camera.transform.LookAt(target);

            var render = world.GetExistingSystemManaged<SubchunkRenderSystem>();
            Assert.IsNotNull(render, "SubchunkRenderSystem in the default world");
            for (int frame = 0; frame < 120 && render.MeshCount < requested; frame++)
                yield return null;
            Assert.AreEqual(requested, render.MeshCount, "every loaded subchunk has a mesh");
            for (int frame = 0; frame < 5; frame++)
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
            string path = Path.Combine(dir, "terrain-capture.png");
            File.WriteAllBytes(path, image.EncodeToPNG());
            Debug.Log($"[TerrainRenderPlayModeTests] Capture saved to {path}");

            Color32[] pixels = image.GetPixels32();
            Color32 bg = background;
            int drawn = 0;
            foreach (Color32 p in pixels)
                if (math.abs(p.r - bg.r) + math.abs(p.g - bg.g) + math.abs(p.b - bg.b) > 24)
                    drawn++;
            UnityEngine.Object.Destroy(image);
            Assert.Greater(drawn / (float)pixels.Length, 0.3f, "terrain should cover a good part of the frame");
        }
    }
}
