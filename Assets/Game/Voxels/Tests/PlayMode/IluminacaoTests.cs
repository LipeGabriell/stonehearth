using Hearth.Client;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools.Constraints;
using Is = UnityEngine.TestTools.Constraints.Is;

namespace Hearth.Voxels.Tests
{
    /// <summary>As luzes do fogo (specs/ILUMINACAO.md): tetos, focos juntos, sem piscar, sem alocar, e o dia intacto.</summary>
    public class IluminacaoTests
    {
        [SetUp]
        public void SetUp()
        {
            FireLights.Reset();
            FireLights.Active = true;
            FireLights.Night = 1f;
        }

        [TearDown]
        public void TearDown()
        {
            FireLights.Active = false;
            FireLights.Reset();
        }

        static void Frame() => FireLights.Flush(null, Vector3.zero, 0.05f);

        [Test]
        public void Caps_LightsMagicAndShadows()
        {
            for (int f = 0; f < 30; f++)
            {
                for (int i = 0; i < 60; i++) FireLights.Add(i + 1, new Vector3(i % 10 * 3f, 1f, i / 10 * 3f), FireLights.Ember, 1f, 6f);
                for (int i = 0; i < 9; i++) FireLights.Magic(1000 + i, new Vector3(i, 2f, 0f), FireLights.Phoenix, 2f + i, 8f);
                Frame();
            }
            Assert.LessOrEqual(FireLights.Lit, FireLights.Cap);
            Assert.LessOrEqual(FireLights.WithShadow, FireLights.Shadowed);
            Assert.AreEqual(FireLights.MagicCap, FireLights.LitMagic, "só as quatro magias mais fortes");
            Assert.IsTrue(FireLights.LitNear(new Vector3(8f, 2f, 0f), 0.1f), "a mais forte ficou");
        }

        [Test]
        public void FireOnTheGround_CloseTogether_IsOneLight()
        {
            for (int f = 0; f < 20; f++)
            {
                for (int x = 0; x < 4; x++) for (int z = 0; z < 4; z++) FireLights.Patch(1, new Vector3(x + 0.5f, 1f, z + 0.5f), FireLights.Blaze, 1f, 6f);
                Frame();
            }
            Assert.AreEqual(1, FireLights.Lit);
            Assert.IsTrue(FireLights.LitNear(new Vector3(2f, 1f, 2f), 0.3f), "no meio dos focos");
        }

        [Test]
        public void ALightThatGoesOut_FadesInsteadOfBlinking()
        {
            for (int f = 0; f < 20; f++) { FireLights.Add(1, Vector3.up, FireLights.Ember, 1f, 6f); Frame(); }
            Frame();
            Assert.AreEqual(1, FireLights.Lit, "ainda apagando no quadro seguinte");
            for (int f = 0; f < 20; f++) Frame();
            Assert.AreEqual(0, FireLights.Lit);
        }

        [Test]
        public void ByDay_OnlyTheCaveIsLit()
        {
            FireLights.Night = 0f;
            for (int f = 0; f < 20; f++)
            {
                FireLights.Add(1, Vector3.up, FireLights.Ember, 2f, 9f);
                FireLights.Patch(1, new Vector3(9f, 1f, 9f), FireLights.Blaze, 1f, 6f);
                Frame();
            }
            Assert.AreEqual(0, FireLights.Lit, "o dia fica como era");
            for (int f = 0; f < 20; f++) { FireLights.Add(2, Vector3.up, FireLights.Phoenix, 1f, 7f, always: true); Frame(); }
            Assert.AreEqual(1, FireLights.Lit, "na caverna o lampião ilumina sempre");
        }

        [Test]
        public void AFrame_AllocatesNothing()
        {
            void All()
            {
                for (int i = 0; i < 40; i++) FireLights.Add(i + 1, new Vector3(i, 1f, 0f), FireLights.Ember, 1f, 6f);
                for (int i = 0; i < 40; i++) FireLights.Patch(2, new Vector3(i, 1f, 9f), FireLights.Blaze, 1f, 6f);
                Frame();
            }
            for (int f = 0; f < 10; f++) All();
            Assert.That(All, Is.Not.AllocatingGCMemory());
        }

        [Test]
        public void Night_ComesAndGoesWithoutASteep()
        {
            foreach (float h in new[] { 7f, 10f, 12f, 17f, 19f, 19.5f }) Assert.AreEqual(0f, DayNight.NightAt(h), 1e-4f, $"{h}h é dia");
            foreach (float h in new[] { 21.5f, 23f, 0f, 3f, 5f }) Assert.AreEqual(1f, DayNight.NightAt(h), 1e-4f, $"{h}h é noite");
            for (float h = 0f; h < 24f; h += 0.05f)
                Assert.Less(Mathf.Abs(DayNight.NightAt(h) - DayNight.NightAt((h + 0.05f) % 24f)), 0.05f, $"{h}h");
        }
    }
}
