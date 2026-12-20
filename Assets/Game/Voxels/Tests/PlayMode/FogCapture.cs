using System;
using System.Collections;
using System.IO;
using Hearth.Client;
using Hearth.Village;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Hearth.Voxels.Tests
{
    /// <summary>
    /// The fog at the edge of what is drawn (BASE-1): the real game, at each of the four view
    /// distances, with the camera at its lowest and highest tilt and zoomed all the way out, a
    /// capture each (to look at: no straight edge of land, no void, the fog on the ground). Also
    /// in between, on a fog day, and turning the camera (the fog does not swim). Explicit: run it
    /// on purpose (group "nevoa").
    /// </summary>
    [Explicit("Review captures of the edge fog.")]
    public class FogCapture
    {
        RenderTexture _scene;
        int _viewDistance;
        bool _clouds;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            _viewDistance = GameSettings.ViewDistance;
            _clouds = GameSettings.Clouds;
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            GameSettings.ViewDistance = _viewDistance;
            GameSettings.Clouds = _clouds;
            GameBootstrap.AutoStartSeed = null;
            if (_scene != null) _scene.Release();
            foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects())
                UnityEngine.Object.Destroy(root);
            yield return null;
            GameBootstrap.ResetWorld();
            yield return null;
        }

        [UnityTest, Timeout(1800000)]
        public IEnumerator EdgeFog_AtEveryViewDistance()
        {
            GameBootstrap.AutoStartSeed = 12345;
            SceneManager.LoadScene("Game");
            for (int i = 0; i < 4000 && !GameBootstrap.Playing; i++) yield return null;
            Assert.IsTrue(GameBootstrap.Playing, "the game started");
            var bootstrap = UnityEngine.Object.FindAnyObjectByType<GameBootstrap>();
            int3 banner = bootstrap.Banner;
            Camera cam = Camera.main;
            _scene = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGB32);
            cam.targetTexture = _scene;
            DevControls.SetHour(10f);
            DevControls.SetWeather(WeatherKind.Clear);
            var rig = cam.GetComponent<CameraRig>();
            rig.JumpTo(new Vector3(banner.x + 2, banner.y, banner.z + 2));

            string[] names = { "perto", "media", "longe", "muito-longe" };
            for (int d = 0; d < 4; d++)
            {
                GameSettings.ViewDistance = d;
                rig.SetView(45f, 40f, rig.MaxDistance);
                // Let the camera's columns load and mesh (a few a frame, in rings).
                yield return new WaitForSecondsRealtime(4f + 3f * d);
                yield return null;
                Vector4 area = EdgeFog.Area;
                float radius = GameSettings.ViewRadius * FogRules.BlocksPerColumn;
                Assert.AreEqual(radius * 0.7f, area.z, 0.01f, "the fog starts at 70% of the drawn radius");
                Assert.AreEqual(radius, area.w, 0.01f, "and closes at the drawn radius");
                Assert.IsFalse(RenderSettings.fog, "on a clear day Unity's fog is off");

                rig.SetView(45f, rig.MinPitch, rig.MaxDistance);
                yield return new WaitForSecondsRealtime(1.5f);
                yield return Capture($"nevoa-{d}-{names[d]}-baixa.png");
                rig.SetView(45f, 30f, rig.MaxDistance);
                yield return new WaitForSecondsRealtime(1.5f);
                yield return Capture($"nevoa-{d}-{names[d]}-meia.png");
                rig.SetView(45f, rig.MaxPitch, rig.MaxDistance);
                yield return new WaitForSecondsRealtime(1.5f);
                yield return Capture($"nevoa-{d}-{names[d]}-alta.png");
            }

            // Without the screen effects (vignette, bloom), seen from above: past the drawn land
            // the picture is the fog's colour itself (the fog floor), not the sky nor the void.
            var post = cam.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            GameSettings.ViewDistance = 1;
            rig.SetView(45f, rig.MaxPitch, rig.MaxDistance);
            yield return new WaitForSecondsRealtime(3f);
            if (post != null) post.renderPostProcessing = false;
            GameSettings.Clouds = false; // a cloud drifting over a corner is not the fog's business
            yield return null;
            yield return Capture("nevoa-sem-efeitos-alta.png");
            Color fog = RenderSettings.fogColor;
            Texture2D shot = ReadScene();
            foreach (Vector2Int corner in new[] { new Vector2Int(4, 4), new Vector2Int(shot.width - 5, 4), new Vector2Int(4, shot.height - 5), new Vector2Int(shot.width - 5, shot.height - 5) })
            {
                Color seen = shot.GetPixel(corner.x, corner.y);
                Debug.Log($"[FogCapture] corner {corner}: {seen} (fog {fog})");
                Assert.AreEqual(fog.r, seen.r, 0.02f, $"fog at {corner}");
                Assert.AreEqual(fog.g, seen.g, 0.02f, $"fog at {corner}");
                Assert.AreEqual(fog.b, seen.b, 0.02f, $"fog at {corner}");
            }
            UnityEngine.Object.Destroy(shot);
            rig.SetView(45f, rig.MinPitch, rig.MaxDistance);
            yield return new WaitForSecondsRealtime(1.5f);
            yield return Capture("nevoa-sem-efeitos-baixa.png");
            if (post != null) post.renderPostProcessing = true;
            GameSettings.Clouds = _clouds;

            // Turning the camera: the fog stays where it was on the ground (its centre is the
            // point looked at, not the eye).
            GameSettings.ViewDistance = 1;
            rig.SetView(45f, 30f, rig.MaxDistance);
            yield return new WaitForSecondsRealtime(3f);
            Vector4 before = EdgeFog.Area;
            yield return Capture("nevoa-girar-a.png");
            rig.SetView(165f, 30f, rig.MaxDistance);
            yield return new WaitForSecondsRealtime(1.5f);
            Vector4 after = EdgeFog.Area;
            Assert.AreEqual(before.x, after.x, 0.01f, "turning does not move the fog");
            Assert.AreEqual(before.y, after.y, 0.01f, "turning does not move the fog");
            yield return Capture("nevoa-girar-b.png");

            // A fog day closes the view in more than a clear one.
            DevControls.SetWeather(WeatherKind.Fog);
            rig.SetView(45f, 30f, 60f);
            yield return new WaitForSecondsRealtime(2f);
            Assert.IsTrue(RenderSettings.fog, "a fog day turns the weather's fog on");
            Assert.AreEqual(FogRules.WeatherEnd, RenderSettings.fogEndDistance, 0.5f, "closed at its distance from the eye");
            yield return Capture("nevoa-dia-de-neblina.png");
            DevControls.SetWeather(WeatherKind.Clear);
            yield return new WaitForSecondsRealtime(1f);
            yield return Capture("nevoa-dia-limpo.png");
        }

        IEnumerator Capture(string fileName)
        {
            for (int frame = 0; frame < 4; frame++)
                yield return null;
            Texture2D scene = ReadScene();
            string dir = Environment.GetEnvironmentVariable("HEARTH_CAPTURE_DIR");
            if (string.IsNullOrEmpty(dir)) dir = Application.temporaryCachePath;
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, fileName);
            File.WriteAllBytes(path, scene.EncodeToPNG());
            UnityEngine.Object.Destroy(scene);
            Debug.Log($"[FogCapture] Saved {path}");
        }

        Texture2D ReadScene()
        {
            var previous = RenderTexture.active;
            RenderTexture.active = _scene;
            var scene = new Texture2D(_scene.width, _scene.height, TextureFormat.RGBA32, false);
            scene.ReadPixels(new Rect(0, 0, _scene.width, _scene.height), 0, 0);
            scene.Apply();
            RenderTexture.active = previous;
            return scene;
        }
    }
}
