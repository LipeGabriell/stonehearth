using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;

namespace Hearth.Voxels.Mechanics
{
    /// <summary>
    /// When a room is finished, its door and windows go in: a <see cref="PartKind.Door"/> or
    /// <see cref="PartKind.Window"/> in each opening its plan left (<see cref="SiteOpening"/>),
    /// shut. Villagers open and shut the windows from then on (morning, evening, rain); the door
    /// swings open as someone comes to it.
    /// </summary>
    /// <summary>Furniture drawn inside a house still on paper or going up (Stonehearth's
    /// fixtures): put in, to be made and brought by the villagers, once the house is finished.</summary>
    [InternalBufferCapacity(0)]
    public struct SiteFixture : IBufferElementData
    {
        public PartKind Kind;
        public Unity.Mathematics.int3 Anchor;
        public byte Orientation;
    }

    [UpdateInGroup(typeof(SimulationSystemGroup))]
    public partial class WindowFittingSystem : SystemBase
    {
        EntityQuery _sites, _furnished;

        protected override void OnCreate()
        {
            _sites = GetEntityQuery(typeof(ConstructionSite), typeof(SiteOpening));
            _furnished = GetEntityQuery(typeof(ConstructionSite), typeof(SiteFixture));
            RequireForUpdate<MechanicsState>();
        }

        protected override void OnUpdate()
        {
            EntityManager em = EntityManager;
            using (NativeArray<Entity> furnished = _furnished.ToEntityArray(Allocator.Temp))
                foreach (Entity site in furnished)
                {
                    if (em.GetComponentData<ConstructionSite>(site).Status != SiteStatus.Complete) continue;
                    var fixtures = em.GetBuffer<SiteFixture>(site).ToNativeArray(Allocator.Temp);
                    em.RemoveComponent<SiteFixture>(site);
                    foreach (SiteFixture f in fixtures)
                        MechanicsApi.TryPlace(em, f.Kind, f.Anchor, f.Orientation, out _, built: false);
                    fixtures.Dispose();
                }
            if (_sites.IsEmpty) return;
            using NativeArray<Entity> sites = _sites.ToEntityArray(Allocator.Temp);
            foreach (Entity site in sites)
            {
                if (em.GetComponentData<ConstructionSite>(site).Status != SiteStatus.Complete) continue;
                var openings = em.GetBuffer<SiteOpening>(site).ToNativeArray(Allocator.Temp);
                em.RemoveComponent<SiteOpening>(site);
                foreach (SiteOpening o in openings)
                    MechanicsApi.TryPlace(em, o.Door ? PartKind.Door : PartKind.Window, o.Cell, o.Orientation, out _, built: true, check: false);
                openings.Dispose();
            }
        }
    }
}
