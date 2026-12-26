using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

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
        /// <summary>The piece's design (PartStyles).</summary>
        public byte Style;

        public static bool Fits(EntityManager em, Entity site, PartKind kind, int3 anchor, byte orientation)
        {
            using var footprint = new NativeList<int3>(32, Allocator.Temp);
            PartCatalog.Footprint(kind, anchor, orientation, footprint);
            using var occupied = new NativeHashSet<int3>(footprint.Length, Allocator.Temp);
            var world = VoxelReader.Create(em);
            var room = em.GetComponentData<BuildingSpec>(site).Room;
            if (room.WallHeight < PartCatalog.Headroom(kind)) return false; // F-003: o suporte com as lanças não cabe sob o teto
            foreach (int3 p in footprint)
            {
                if (math.any(p.xz <= room.Corner.xz) || math.any(p.xz >= room.Corner.xz + room.Size - 1)
                    || world.HasObject(p)) return false;
                occupied.Add(p);
            }
            foreach (var task in em.GetBuffer<BuildTask>(site, true))
                if (task.Block != BlockIds.Air && occupied.Contains(task.Voxel)) return false;
            using var other = new NativeList<int3>(32, Allocator.Temp);
            if (em.HasBuffer<SiteOpening>(site))
                foreach (var opening in em.GetBuffer<SiteOpening>(site, true))
                    PartCatalog.Footprint(opening.Door ? PartKind.Door : PartKind.Window, opening.Cell, opening.Orientation, other);
            if (em.HasBuffer<SiteFixture>(site))
                foreach (var f in em.GetBuffer<SiteFixture>(site, true))
                    PartCatalog.Footprint(f.Kind, f.Anchor, f.Orientation, other);
            foreach (int3 p in other) if (occupied.Contains(p)) return false;
            return true;
        }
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
                        if (MechanicsApi.TryPlace(em, f.Kind, f.Anchor, f.Orientation, out Entity part, built: false, style: f.Style) == PlaceError.None && em.HasComponent<Hearth.Village.WorkFirst>(site))
                            Hearth.Village.WorkPriority.Mark(em, part);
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
                    if (MechanicsApi.TryPlace(em, o.Door ? PartKind.Door : PartKind.Window, o.Cell, o.Orientation, out Entity fitted, built: true, check: false) == PlaceError.None)
                    {
                        var model = em.GetComponentData<MechanicalPart>(fitted);
                        model.OpeningStyle = o.Style;
                        em.SetComponentData(fitted, model);
                        // A reinforced door hangs only once its iron has been brought (H4-5: and an ancient one, its logs).
                        if (o.Door && (PartStyles.Reinforced(PartKind.Door, o.Style) || PartStyles.IsAncient(PartKind.Door, o.Style)))
                            em.AddComponentData(fitted, Hearth.Village.ObjectCosts.For(PartKind.Door, o.Style));
                    }
                openings.Dispose();
            }
        }
    }
}
