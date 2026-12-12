using Hearth.Voxels;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>A cave the village has found (by its feature cell): announced once.</summary>
    [InternalBufferCapacity(0)]
    public struct CaveFound : IBufferElementData
    {
        public int2 Cell;
    }

    /// <summary>Finding the caverns: the first time a villager's sight reaches a cave's chamber, the
    /// village hears of it, once.</summary>
    public static class CaveDiscovery
    {
        /// <summary>The cave chamber (its feature cell) whose room this point sees into, if any.</summary>
        public static bool TryChamberAt(int3 at, in TerrainContext ctx, out int2 cell, out float2 centre)
        {
            var home = (int2)math.floor((float2)at.xz / TerrainGenerator.FeatureCellSize);
            for (int dz = -1; dz <= 1; dz++)
            for (int dx = -1; dx <= 1; dx++)
            {
                int2 c = home + new int2(dx, dz);
                if (!TerrainGenerator.TryGetFeatureSite(c, ctx, out FeatureSite site)) continue;
                if (site.Kind != FeatureKind.Cavern && site.Kind != FeatureKind.CaveMouth) continue;
                if (math.distance(site.ChamberCentre, (float2)at.xz) > site.ChamberRadius + Exploration.SightSteps) continue;
                cell = c;
                centre = site.ChamberCentre;
                return true;
            }
            cell = default;
            centre = default;
            return false;
        }

        /// <summary>Someone underground saw new ground from here: a new cave is told once.</summary>
        public static bool Discover(EntityManager em, Entity colony, int3 eyes)
        {
            TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(em);
            if (!TryChamberAt(eyes, ctx, out int2 cell, out _)) return false;
            if (!em.HasBuffer<CaveFound>(colony)) em.AddBuffer<CaveFound>(colony);
            DynamicBuffer<CaveFound> found = em.GetBuffer<CaveFound>(colony);
            for (int i = 0; i < found.Length; i++)
                if (found[i].Cell.Equals(cell)) return false;
            found.Add(new CaveFound { Cell = cell });
            ColonyLog.Post(em, "Caverna descoberta! Há cogumelos e minério à vista.", MessageKind.Work, eyes);
            return true;
        }

        public static int Count(EntityManager em, Entity colony) =>
            em.HasBuffer<CaveFound>(colony) ? em.GetBuffer<CaveFound>(colony).Length : 0;
    }
}
