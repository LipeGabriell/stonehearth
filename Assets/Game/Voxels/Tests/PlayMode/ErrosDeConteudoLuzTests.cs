using Hearth.Client;
using Hearth.Village;
using Hearth.Voxels.Mechanics;
using NUnit.Framework;
using UnityEngine;

namespace Hearth.Voxels.Tests
{
    /// <summary>O que ilumina o trabalho acende na tela, e cada notícia tem o seu som (sem abrir o jogo).</summary>
    public class ErrosDeConteudoLuzTests
    {
        [Test]
        public void E8_EveryPartThatGivesLight_LightsTheScreen()
        {
            foreach (PartKind kind in System.Enum.GetValues(typeof(PartKind)))
                Assert.AreEqual(Lighting.Gives(kind), Ambience.LampLook(kind, out _, out float range, out _) && range > 0f, kind.ToString());
        }

        [Test]
        public void E12_EachCue_HasItsSound()
        {
            var clips = new System.Collections.Generic.HashSet<string>();
            foreach (MessageCue cue in System.Enum.GetValues(typeof(MessageCue))) Assert.IsTrue(clips.Add(VillageSounds.NewsSound(cue).Clip), cue.ToString());
            Assert.AreEqual("message", VillageSounds.NewsSound(MessageCue.None).Clip);
        }
    }
}
