using Unity.Entities;

namespace Hearth.Voxels
{
    /// <summary>Whether a world has roads: only then does the pathfinder weaken its estimate (so a
    /// road can be worth a longer way); without roads every search stays as quick as before.</summary>
    public static class RoadIndex
    {
        static ulong s_world = ulong.MaxValue;
        static bool s_roads;

        public static void Mark(EntityManager em)
        {
            s_world = em.WorldUnmanaged.SequenceNumber;
            s_roads = true;
        }

        public static bool Has(EntityManager em) => s_roads && s_world == em.WorldUnmanaged.SequenceNumber;
    }
}
