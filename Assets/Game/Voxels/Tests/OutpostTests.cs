using System.Collections.Generic;
using Hearth.Village;
using Hearth.Voxels.Construction;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Voxels.Tests
{
    public class OutpostTests
    {
        [TestCase(1, 0, 0, true)]
        [TestCase(1, 1, 0, true)]
        [TestCase(0, -1, 1, true)]
        [TestCase(1, 2, 0, false)]
        [TestCase(1, -2, 0, false)]
        [TestCase(1, 0, 1, false)]
        public void CartRequiresAdjacentColumnsWithAtMostOneVoxelOfClimb(int x, int y, int z, bool valid)
        {
            int3 from = new int3(15, 24, 15);
            Assert.AreEqual(valid, Outposts.CanCartStep(from, from + new int3(x, y, z)));
        }

        // H2-3: a emboscada é um encontro de verdade na estrada (AmbushTests); o RoadFight saiu.
    }
}
