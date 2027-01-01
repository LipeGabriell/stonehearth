using System.Collections;
using Hearth.Client;
using Hearth.Village;
using Hearth.Voxels.Construction;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Hearth.Voxels.Tests
{
    /// <summary>
    /// The start of a new game: the player flies over the world holding the banner, reads the
    /// region's ratings, and the colony starts where the banner is planted.
    /// </summary>
    public class BannerStartTests
    {
        [UnityTearDown]
        public IEnumerator TearDown()
        {
            GameBootstrap.ChooseBannerSeed = null;
            GameBootstrap.AutoStartSeed = null;
            foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects())
                Object.Destroy(root);
            yield return null;
            GameBootstrap.ResetWorld();
            yield return null;
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator PlantingTheBanner_StartsTheColonyThere()
        {
            GameBootstrap.ChooseBannerSeed = 12345;
            SceneManager.LoadScene("Game");
            float started = Time.realtimeSinceStartup;
            for (int i = 0; i < 4000 && !GameBootstrap.Choosing; i++) yield return null;
            Assert.IsTrue(GameBootstrap.Choosing, "the player is choosing where the banner goes");
            Debug.Log($"[BannerStartTests] free camera after {Time.realtimeSinceStartup - started:F1} s");
            Assert.IsFalse(GameBootstrap.Playing, "no village yet");
            Assert.AreEqual(Tool.Banner, ToolController.Instance.Current, "the banner is in hand");
            Assert.IsTrue(GameUI.Instance.ChoosingBanner);
            for (int i = 0; i < 30; i++) yield return null;
            Assert.IsTrue(GameUI.Instance.ShownRegion.HasValue, "the region card shows ratings");
            RegionRatings shown = GameUI.Instance.ShownRegion.Value;
            Assert.That(shown.Fauna, Is.InRange(0, 5));
            Assert.That(shown.Ores, Is.InRange(0, 5));

            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            using (var q = em.CreateEntityQuery(typeof(Villager)))
                Assert.AreEqual(0, q.CalculateEntityCount(), "nobody arrives before the banner");

            // Some firm ground near the camera, a little off the middle so it is not the automatic spot.
            var rig = Camera.main.GetComponent<CameraRig>();
            var focus = new int2((int)math.floor(rig.Focus.x), (int)math.floor(rig.Focus.z));
            TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(em);
            Assert.IsTrue(WorldPlan.InCradle(focus, ctx.Map.Plan));
            using (var configQuery = em.CreateEntityQuery(typeof(VoxelWorldConfig)))
            {
                var config = configQuery.GetSingleton<VoxelWorldConfig>();
                int2 edge = config.WorldSizeInColumns * config.SubchunkSize.xz - 1;
                foreach (var corner in new[] { int2.zero, edge, new int2(0, edge.y), new int2(edge.x, 0) })
                    Assert.IsTrue(WorldPlan.InCradle(GameBootstrap.StartView(config, ctx, corner), ctx.Map.Plan));
            }
            rig.JumpTo(Vector3.zero);
            GameBootstrap.Instance.RecenterBanner();
            Assert.Less(math.distance(new float2(rig.Focus.x, rig.Focus.z), focus), 2f);
            int3 spot = default;
            bool found = false;
            var refusals = new System.Collections.Generic.Dictionary<string, int>();
            for (int r = 6; r <= 30 && !found; r++)
            for (int dz = -r; dz <= r && !found; dz++)
            for (int dx = -r; dx <= r && !found; dx++)
            {
                if (math.max(math.abs(dx), math.abs(dz)) != r) continue;
                int2 c = focus + new int2(dx, dz);
                var feet = new int3(c.x, TerrainGenerator.SurfaceHeight(c.x, c.y, ctx) + 1, c.y);
                if (GameBootstrap.CanPlant(em, feet, out string refused)) { spot = feet; found = true; }
                else refusals[refused] = refusals.TryGetValue(refused, out int n) ? n + 1 : 1;
            }
            foreach (var pair in refusals) Debug.Log($"[BannerStartTests] refused {pair.Value}×: {pair.Key}");
            Assert.IsTrue(found, "firm ground near the camera");
            Assert.IsFalse(GameBootstrap.CanPlant(em, spot + new int3(0, 6, 0), out string why), "not in mid-air");
            Assert.IsNotEmpty(why);
            Assert.IsFalse(GameBootstrap.CanPlant(em, spot - new int3(0, 1, 0), out _), "not inside the ground");

            Assert.IsTrue(GameBootstrap.Instance.Plant(spot));
            Assert.IsFalse(GameBootstrap.Instance.Plant(spot), "only one banner");
            for (int i = 0; i < 2000 && !GameBootstrap.Playing; i++) yield return null;
            Assert.IsTrue(GameBootstrap.Playing, "the game started at the banner");
            Assert.IsFalse(GameBootstrap.Choosing);
            Assert.IsFalse(GameUI.Instance.ChoosingBanner, "the game's interface took over");

            em = World.DefaultGameObjectInjectionWorld.EntityManager;
            Assert.AreEqual(spot, GameBootstrap.Instance.Banner);
            using (var q = em.CreateEntityQuery(typeof(ColonyBanner)))
                Assert.AreEqual(spot, q.GetSingleton<ColonyBanner>().Cell, "the colony's banner is where it was planted (and is saved from there)");
            VoxelReader reader = VoxelReader.Create(em);
            using (var q = em.CreateEntityQuery(typeof(Villager), typeof(VillagerBody)))
            using (var bodies = q.ToComponentDataArray<VillagerBody>(Allocator.Temp))
            {
                Assert.AreEqual(4, bodies.Length, "the settlers arrived");
                foreach (VillagerBody b in bodies)
                {
                    Assert.LessOrEqual(math.cmax(math.abs(b.Feet.xz - spot.xz)), 12, $"settler at {b.Feet} near the banner {spot}");
                    Assert.IsTrue(Nav.IsStandable(ref reader, b.Feet), $"settler at {b.Feet} stands on firm ground");
                }
            }
            using (var q = em.CreateEntityQuery(typeof(Stockpile)))
            {
                Assert.AreEqual(1, q.CalculateEntityCount(), "the starting kit's stockpile");
                Stockpile pile = q.GetSingleton<Stockpile>();
                Assert.LessOrEqual(math.cmax(math.abs(pile.Min.xz - spot.xz)), 16, "the kit is by the banner");
            }
            for (int i = 0; i < 60; i++) yield return null;
        }
    }
}
