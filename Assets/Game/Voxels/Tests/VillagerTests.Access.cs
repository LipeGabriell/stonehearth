using Hearth.Village;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Voxels.Tests
{
    /// <summary>O que a madeira ancestral abre (H4-5): a porta e o portão, pedidos, pagos e montados.</summary>
    public partial class VillagerTests
    {
        /// <summary>No estoque, no chão ou na mão de alguém.</summary>
        int Around(Item item)
        {
            int n = InStock(item);
            using (var q = _em.CreateEntityQuery(typeof(GroundItem)))
            using (var all = q.ToComponentDataArray<GroundItem>(Allocator.Temp))
                foreach (GroundItem g in all) if (g.Item == item) n += g.Count;
            using (var q = _em.CreateEntityQuery(typeof(Carrying)))
            using (var all = q.ToComponentDataArray<Carrying>(Allocator.Temp))
                foreach (Carrying c in all) if (c.Item == item) n += c.Count;
            return n;
        }

        /// <summary>Pedidos no menu, a porta na parede e o portão no chão, de madeira ancestral, só ficam
        /// prontos com as 2 toras de cada um; aguentam o dobro e a lava não os queima.</summary>
        [Test]
        public void Access_AnAncientDoorAndGate_TakeTheirLogs_AndHoldTwiceAsLong()
        {
            Stock(Item.Log, 300);
            Stock(Item.Stone, 150);
            var spec = RoomSpec.Cottage(new int3(26, Floor, 20));
            spec.Size = new int2(7, 7);
            Entity owner = Colony.Ensure(_em);
            ColonyRules rules = _em.GetComponentData<ColonyRules>(owner);
            _em.SetComponentData(owner, new ColonyRules { VillagersDoTheWork = false });
            Assert.IsTrue(ConstructionApi.SubmitRoom(_em, spec, out Entity site, builders: 4).Ok);
            for (int tick = 0; tick < 6000 && _em.GetComponentData<ConstructionSite>(site).Status != SiteStatus.Complete; tick++) Tick();
            _em.SetComponentData(owner, rules);
            Tick(2);
            RoomSpec house = _em.GetComponentData<BuildingSpec>(site).Room;
            // A porta de frente sai; no lugar da parede de trás, sem janela, entra a ancestral.
            byte style = PartStyles.Ancient(PartStyles.Door(1, 2));
            Entity opening = Entity.Null;
            int3 wall = default;
            for (int side = 0; side < 3 && opening == Entity.Null; side++)
            {
                wall = side == 0 ? new int3(house.Corner.x + house.Size.x - 1, house.Corner.y + 1, house.Corner.z + house.Size.y / 2)
                    : side == 1 ? new int3(house.Corner.x, house.Corner.y + 1, house.Corner.z + house.Size.y / 2)
                    : new int3(house.Corner.x + house.Size.x / 2, house.Corner.y + 1, house.Corner.z + house.Size.y - 1);
                ConstructionApi.SubmitOpening(_em, house, wall, true, out opening, style);
            }
            Assert.AreNotEqual(Entity.Null, opening, "cabe uma porta numa das paredes");
            Entity v = Villager(new int3(36, Floor, 28));
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(_em, PartKind.Gate, new int3(40, Floor, 20), 0, out Entity gate, built: false, style: PartStyles.Ancient(0)));
            for (int tick = 0; tick < 3000 && _em.Exists(opening) && _em.GetComponentData<ConstructionSite>(opening).Status != SiteStatus.Complete; tick++) { FeedAndRest(v); Tick(); }
            Tick(2);
            Entity door = Entity.Null;
            using (var q = _em.CreateEntityQuery(typeof(MechanicalPart)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity e in all)
                {
                    MechanicalPart p = _em.GetComponentData<MechanicalPart>(e);
                    if (p.Kind == PartKind.Door && p.OpeningStyle == style) door = e;
                }
            Assert.AreNotEqual(Entity.Null, door, "a porta no vão, no estilo pedido");
            for (int i = 0; i < 200; i++) { FeedAndRest(v); Tick(); }
            Assert.IsFalse(MechanicsSystem.IsBuilt(_em, door), "sem as toras, por montar");
            Assert.IsFalse(MechanicsSystem.IsBuilt(_em, gate));
            Stock(Item.AncientLog, 4);
            for (int i = 0; i < 2000 && !(MechanicsSystem.IsBuilt(_em, door) && MechanicsSystem.IsBuilt(_em, gate)); i++) { FeedAndRest(v); Tick(); }
            Assert.IsTrue(MechanicsSystem.IsBuilt(_em, door) && MechanicsSystem.IsBuilt(_em, gate), "montados");
            Assert.AreEqual(0, Around(Item.AncientLog), "2 toras cada");
            Assert.AreEqual(PartCatalog.ForceSeconds(PartKind.Gate) * 2f, PartCatalog.ForceSeconds(PartKind.Gate, PartStyles.Ancient(0)), 1e-4f, "aguenta o dobro");
            Assert.IsTrue(Fire.Wooden(PartKind.Gate));
            Assert.IsFalse(Fire.Wooden(_em.GetComponentData<MechanicalPart>(gate)) || Fire.Wooden(_em.GetComponentData<MechanicalPart>(door)), "a lava não queima");
        }
    }
}
