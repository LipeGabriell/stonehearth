using System.Collections.Generic;
using Hearth.Client;
using NUnit.Framework;
using UnityEngine;

namespace Hearth.Voxels.Tests
{
    /// <summary>The villagers' writing and voices (the balloons' parts that need no game running).</summary>
    public class BalloonTests
    {
        [Test]
        public void PixelScript_LettersAreSquare_FiveByFive_AndAllDifferent()
        {
            Assert.GreaterOrEqual(PixelScript.Count, PixelScript.Letters + 10, "letters and pictograms");
            var seen = new HashSet<string>();
            for (int g = 0; g < PixelScript.Count; g++)
            {
                string shape = PixelScript.Shape(g);
                string[] rows = shape.Split('|');
                Assert.AreEqual(PixelScript.Size, rows.Length, $"glyph {g}: five rows");
                int on = 0;
                foreach (string row in rows)
                {
                    Assert.AreEqual(PixelScript.Size, row.Length, $"glyph {g}: five pixels a row");
                    foreach (char c in row) { Assert.IsTrue(c == '#' || c == '.'); if (c == '#') on++; }
                }
                Assert.GreaterOrEqual(on, 4, $"glyph {g} shows");
                Assert.IsTrue(seen.Add(shape), $"glyph {g} is not another's");
                Assert.IsNotNull(PixelScript.Glyph(g));
            }
            Assert.AreEqual(PixelScript.LettersIn(42u, 3), PixelScript.LettersIn(42u, 3), "the same seed, the same words");
        }

        [Test]
        public void Voices_AreEachTheirOwn_AndSoundClean()
        {
            var pitches = new HashSet<int>();
            for (uint seed = 1; seed <= 40; seed++)
            {
                VillagerVoice.Voice v = VillagerVoice.Of(seed * 7919u);
                Assert.That(v.Pitch, Is.InRange(200f, 460f));
                Assert.That(v.Syllable, Is.InRange(0.07f, 0.12f));
                pitches.Add((int)v.Pitch);
                for (int s = 0; s < 3; s++)
                {
                    float[] data = VillagerVoice.Syllable(v, seed * 31u + (uint)s, s);
                    Assert.Greater(data.Length, 1000);
                    float peak = 0f;
                    foreach (float x in data) { Assert.IsFalse(float.IsNaN(x)); peak = Mathf.Max(peak, Mathf.Abs(x)); }
                    Assert.That(peak, Is.InRange(0.05f, 1f), "audible, never clipping");
                    Assert.Less(Mathf.Abs(data[data.Length - 1]), 0.05f, "ends softly (no click)");
                }
            }
            Assert.Greater(pitches.Count, 25, "forty villagers, many voices");
            Assert.Greater(VillagerVoice.Of(5u, child: true).Pitch, VillagerVoice.Of(5u).Pitch, "a child speaks higher");
        }
    }
}
