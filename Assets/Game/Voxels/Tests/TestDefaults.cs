using Hearth.Village;
using NUnit.Framework;

namespace Hearth.Voxels.Tests
{
    /// <summary>For every logic test: the neighbouring towns are met from the start (in a game they
    /// are found by expeditions; ExpeditionTests turn this off for themselves).</summary>
    [SetUpFixture]
    public class TestDefaults
    {
        [OneTimeSetUp]
        public void MeetTowns() => TownSystem.MeetAtStart = true;

        [OneTimeTearDown]
        public void Reset() => TownSystem.MeetAtStart = false;
    }
}
