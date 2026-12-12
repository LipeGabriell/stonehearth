using Hearth.Voxels.Construction;
using Unity.Entities;

namespace Hearth.Village
{
    /// <summary>A cold: caught out in the rain with nothing overhead. It only slows (work and step),
    /// never stops anyone working and never hurts; it passes in about two days, or at once with tea.</summary>
    public struct Illness : IComponentData
    {
        public float Severity;
        /// <summary>World seconds when it passes on its own.</summary>
        public double Until;
    }

    /// <summary>A bed set aside for the sick and the weak (a green cross on it). The healthy never
    /// use it: without a common bed they sleep on the floor.</summary>
    public struct BedUse : IComponentData
    {
        public bool Infirmary;
    }

    public static class Colds
    {
        /// <summary>Chance an hour of catching a cold, out in the rain uncovered (tests set it to 1).</summary>
        public static float ChancePerHour = 0.03f;
        public const float WorkFactor = 0.85f, WalkFactor = 0.9f;
        public const float Days = 2f;
        /// <summary>In an infirmary bed: the cold passes twice as fast, health mends half as fast again.</summary>
        public const float InfirmaryCure = 2f, InfirmaryMend = 1.5f;

        public static bool IsSick(EntityManager em, Entity v) => em.HasComponent<Illness>(v);

        public static bool IsInfirmary(EntityManager em, Entity bed) => em.HasComponent<BedUse>(bed) && em.GetComponentData<BedUse>(bed).Infirmary;

        public static void SetInfirmary(EntityManager em, Entity bed, bool on)
        {
            if (em.HasComponent<BedUse>(bed)) em.SetComponentData(bed, new BedUse { Infirmary = on });
            else em.AddComponentData(bed, new BedUse { Infirmary = on });
        }
    }
}
