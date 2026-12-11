using System.Collections;
using Hearth.Client;
using Hearth.Village;
using NUnit.Framework;
using Unity.Entities;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Hearth.Voxels.Tests
{
    /// <summary>The real game flow: start a village, go back to the menu, start another.</summary>
    public class GameFlowTests
    {
        [UnityTearDown]
        public IEnumerator TearDown()
        {
            // Leave a clean world and scene for the tests that follow.
            GameBootstrap.AutoStartSeed = null;
            foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects())
                Object.Destroy(root);
            yield return null;
            GameBootstrap.ResetWorld();
            yield return null;
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator ReturnToMenu_ThenANewVillage_StartsClean()
        {
            GameBootstrap.AutoStartSeed = 12345;
            SceneManager.LoadScene("Game");
            for (int i = 0; i < 4000 && !GameBootstrap.Playing; i++) yield return null;
            Assert.IsTrue(GameBootstrap.Playing);
            for (int i = 0; i < 30; i++) yield return null;

            GameBootstrap.ReturnToMenu();
            for (int i = 0; i < 10; i++) yield return null;
            Assert.IsFalse(GameBootstrap.Playing, "back at the menu");
            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            using (var q = em.CreateEntityQuery(typeof(VoxelWorldConfig)))
                Assert.IsTrue(q.IsEmpty, "the old world is gone");

            GameBootstrap.AutoStartSeed = 777;
            SceneManager.LoadScene("Game");
            for (int i = 0; i < 4000 && !GameBootstrap.Playing; i++) yield return null;
            Assert.IsTrue(GameBootstrap.Playing, "a second village starts");
            em = World.DefaultGameObjectInjectionWorld.EntityManager;
            using (var q = em.CreateEntityQuery(typeof(VoxelWorldConfig)))
                Assert.AreEqual(777ul, q.GetSingleton<VoxelWorldConfig>().Seed);
            using (var q = em.CreateEntityQuery(typeof(Hearth.Village.Villager)))
                Assert.AreEqual(4, q.CalculateEntityCount(), "four new villagers, none left over");
            for (int i = 0; i < 60; i++) yield return null;
        }
    }
}
