using System.IO;
using Hearth.Village;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Voxels.Tests
{
    public class GameSaveTests
    {
        sealed class Game : System.IDisposable
        {
            public readonly Unity.Entities.World World;
            public EntityManager Em => World.EntityManager;
            readonly SystemHandle _streaming, _edit;
            readonly SystemBase[] _managed;

            public Game(string name)
            {
                World = new Unity.Entities.World(name);
                World.CreateSystem<BlockRegistrySystem>();
                _streaming = World.CreateSystem<SubchunkStreamingSystem>();
                var construction = World.CreateSystemManaged<ConstructionSystem>();
                var stock = World.CreateSystemManaged<StockSystem>();
                var villagers = World.CreateSystemManaged<VillagerSystem>();
                _edit = World.CreateSystem<VoxelEditSystem>();
                var towns = World.CreateSystemManaged<TownSystem>();
                var mechanics = World.CreateSystemManaged<MechanicsSystem>();
                _managed = new SystemBase[] { construction, stock, villagers, towns, mechanics };
            }

            public void Tick(int times = 1)
            {
                for (int i = 0; i < times; i++)
                {
                    _streaming.Update(World.Unmanaged);
                    _managed[0].Update();
                    _managed[1].Update();
                    _managed[2].Update();
                    _edit.Update(World.Unmanaged);
                    _managed[3].Update();
                    _managed[4].Update();
                }
            }

            public void Dispose() => World.Dispose();
        }

        static Entity ChestStore(EntityManager em, Entity chest)
        {
            using var q = em.CreateEntityQuery(typeof(Stockpile));
            using var piles = q.ToEntityArray(Allocator.Temp);
            foreach (Entity p in piles)
                if (chest != Entity.Null && em.GetComponentData<Stockpile>(p).Container == chest) return p;
            return Entity.Null;
        }

        static Unity.Collections.NativeArray<Entity> All(EntityManager em)
        {
            using var q = em.CreateEntityQuery(typeof(MechanicalPart));
            return q.ToEntityArray(Allocator.Temp);
        }

        static int Count(EntityManager em, System.Type type)
        {
            using var q = em.CreateEntityQuery(type);
            return q.CalculateEntityCount();
        }

        [Test]
        public void NamedSaves_AreListed_AndTheAutosaveKeepsToItsOwnFolders()
        {
            string root = Path.Combine(Path.GetTempPath(), "aconchego-slots-test");
            if (Directory.Exists(root)) Directory.Delete(root, true);
            try
            {
                using var game = new Game("Slots");
                EntityManager em = game.Em;
                VoxelWorldConfig config = VoxelWorldBootstrap.DefaultConfig(12345);
                VoxelWorldBootstrap.CreateWorld(em, config);
                TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(em);
                var banner = new int3(192, TerrainGenerator.SurfaceHeight(192, 368, ctx) + 1, 368);
                VoxelWorldBootstrap.RequestLoadAroundSurface(em, config, banner.xz / 16 - 1, banner.xz / 16 + 1, 1);
                game.Tick();
                ColonySetup.StartColony(em, banner, 3, villagers: 3);
                game.Tick();

                string river = SaveSlots.Save(em, root, "Vila do Rio");
                ColonySetup.SpawnVillager(em, "Novo", banner + new int3(1, 0, 1), Profession.Worker, 99u);
                string hill = SaveSlots.Save(em, root, "Vila do Morro");
                var list = SaveSlots.List(root);
                Assert.AreEqual(2, list.Count, "two saves with different names");
                SaveInfo r = list.Find(x => x.Name == "Vila do Rio"), h = list.Find(x => x.Name == "Vila do Morro");
                Assert.AreEqual(3, r.People);
                Assert.AreEqual(4, h.People, "each with its own population");
                Assert.AreEqual(r.Day, h.Day);
                Assert.AreNotEqual(r.Folder, h.Folder);

                // Saving one leaves the other as it was.
                string riverColony = File.ReadAllText(Path.Combine(river, "colony.json"));
                SaveSlots.Save(em, root, "Vila do Morro");
                Assert.AreEqual(riverColony, File.ReadAllText(Path.Combine(river, "colony.json")));

                // The autosave takes turns between two folders of its own.
                string a1 = SaveSlots.SaveAuto(em, root, "Vila do Morro");
                string a2 = SaveSlots.SaveAuto(em, root, "Vila do Morro");
                Assert.AreNotEqual(a1, a2);
                Assert.AreNotEqual(hill, a1, "the autosave never overwrites the player's save");
                Assert.AreNotEqual(hill, a2);
                Assert.AreEqual(a1, SaveSlots.SaveAuto(em, root, "Vila do Morro"), "the third goes over the older of the two");
                list = SaveSlots.List(root);
                Assert.AreEqual(4, list.Count);
                SaveInfo auto = list.Find(x => x.Auto);
                Assert.AreEqual("Vila do Morro", auto.Village, "loading an autosave goes back to the village's own name");

                Assert.AreEqual("Vila do Rio 2", SaveSlots.FreeName(root, "Vila do Rio"));
                Assert.AreEqual("acao-agua", SaveSlots.Slug("Ação & Água"));

                // The menu's four worlds: the villages already saved fill them, newest first.
                string[] worlds = SaveSlots.Slots(root);
                Assert.AreEqual(SaveSlots.SlotCount, worlds.Length);
                Assert.AreEqual("Vila do Morro", worlds[0], "the newest village first");
                Assert.AreEqual("Vila do Rio", worlds[1]);
                Assert.AreEqual("", worlds[2], "the rest are free");
                Assert.AreEqual("Vila do Morro", SaveSlots.Latest(root).Value.Village, "Continuar opens the newest");
                Assert.AreEqual("Vila do Rio", SaveSlots.Newest(root, "Vila do Rio").Value.Village);
                // A village made in a free world keeps it once saved.
                SaveSlots.SetSlot(root, 3, "Vila Nova");
                SaveSlots.Save(em, root, "Vila Nova");
                Assert.AreEqual("Vila Nova", SaveSlots.Slots(root)[3]);
                Assert.AreEqual("Vila Nova", SaveSlots.Latest(root).Value.Village);
                // Throwing a world away takes all its saves and frees it.
                SaveSlots.DeleteVillage(root, "Vila do Morro");
                SaveSlots.SetSlot(root, 0, "");
                Assert.IsFalse(Directory.Exists(hill));
                Assert.IsFalse(Directory.Exists(a1) || Directory.Exists(a2), "its autosaves too");
                worlds = SaveSlots.Slots(root);
                Assert.AreEqual("", worlds[0]);
                Assert.AreEqual("Vila do Rio", worlds[1], "the others stay where they were");
                Assert.IsTrue(Directory.Exists(river));
                // A world whose village never got saved (the game closed first) is free again.
                SaveSlots.SetSlot(root, 2, "Vila Perdida");
                Assert.AreEqual("", SaveSlots.Slots(root)[2]);
                // Saving under a new name keeps the village in its world.
                SaveSlots.RenameInSlots(root, "Vila do Rio", "Vila do Vale");
                SaveSlots.Save(em, root, "Vila do Vale");
                Assert.AreEqual("Vila do Vale", SaveSlots.Slots(root)[1]);
            }
            finally
            {
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }
        }

        /// <summary>Materials brought to a workbench and not yet used are never lost on saving:
        /// both of them come back, in the hands if they are free or hold the same, else on the
        /// ground at the villager's feet.</summary>
        [Test]
        public void AWorkbenchsMaterials_ComeBack_InTheHandsOrOnTheGround()
        {
            using var game = new Game("Bench");
            EntityManager em = game.Em;
            VoxelWorldConfig config = VoxelWorldBootstrap.DefaultConfig(12345);
            VoxelWorldBootstrap.CreateWorld(em, config);
            TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(em);
            var banner = new int3(192, TerrainGenerator.SurfaceHeight(192, 368, ctx) + 1, 368);
            VoxelWorldBootstrap.RequestLoadAroundSurface(em, config, banner.xz / 16 - 1, banner.xz / 16 + 1, 1);
            game.Tick();
            ColonySetup.StartColony(em, banner, 3);
            game.Tick();
            Entity v;
            using (var q = em.CreateEntityQuery(typeof(Hearth.Village.Villager)))
            using (var all = q.ToEntityArray(Unity.Collections.Allocator.Temp))
                v = all[0];
            em.SetComponentData(v, new CraftBag { A = Item.Plank, NA = 3, B = Item.Stone, NB = 2 });
            em.SetComponentData(v, new Carrying { Item = Item.Log, Count = 1 });
            GameSave.ColonyDto dto = GameSave.Capture(em);
            int planks = 0, stone = 0, logs = 0;
            foreach (GameSave.VillagerDto vd in dto.villagers)
            {
                if (vd.carryItem == (int)Item.Plank) planks += vd.carryCount;
                if (vd.carryItem == (int)Item.Stone) stone += vd.carryCount;
                if (vd.carryItem == (int)Item.Log) logs += vd.carryCount;
            }
            foreach (GameSave.GroundDto g in dto.ground)
            {
                if (g.item == (int)Item.Plank) planks += g.count;
                if (g.item == (int)Item.Stone) stone += g.count;
            }
            Assert.AreEqual(1, logs, "what was in the hands stays");
            Assert.GreaterOrEqual(planks, 3, "the first material comes back");
            Assert.GreaterOrEqual(stone, 2, "and the second");
        }

        [Test]
        public void AGame_SavesAndLoads_WithItsVillageIntact()
        {
            string folder = Path.Combine(Path.GetTempPath(), "aconchego-save-test");
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
            int3 banner;
            ColonyStock stockBefore;
            int coins, sites, parts, orders, whoId;
            double time;

            using (var game = new Game("Before"))
            {
                EntityManager em = game.Em;
                VoxelWorldConfig config = VoxelWorldBootstrap.DefaultConfig(12345);
                VoxelWorldBootstrap.CreateWorld(em, config);
                TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(em);
                banner = new int3(192, TerrainGenerator.SurfaceHeight(192, 368, ctx) + 1, 368);
                VoxelWorldBootstrap.RequestLoadAroundSurface(em, config, banner.xz / 16 - 2, banner.xz / 16 + 2, 1);
                game.Tick();
                ColonySetup.StartColony(em, banner, 3);
                Colony.SetClock(em, new ColonyClock { FixedDeltaTime = 0.25f, TimeScale = 1f });
                Assert.IsTrue(ConstructionApi.SubmitRoom(em, RoomSpec.Cottage(banner + new int3(4, 0, 4)), out _, builders: 0).Ok);
                ProductionApi.AddOrder(em, 9, OrderMode.KeepStock, 3);
                VoxelWorldBootstrap.RequestEdit(em, banner + new int3(-6, -1, -6), BlockIds.Air);
                game.Tick(400);
                // A gearbox with some sides closed, floating clear of the village.
                MechanicsApi.TryPlace(em, PartKind.Gearbox, banner + new int3(-9, 12, -9), 0, out Entity gearbox, built: true, check: false);
                MechanicsApi.SetClosed(em, gearbox, (1 << 0) | (1 << Directions.Up));
                // Two sprockets up there too, with a chain round them.
                MechanicsApi.TryPlace(em, PartKind.ChainSprocket, banner + new int3(-9, 12, -12), 0, out Entity sprocketA, built: true, check: false);
                MechanicsApi.TryPlace(em, PartKind.ChainSprocket, banner + new int3(-9, 12, -15), 0, out Entity sprocketB, built: true, check: false);
                Assert.AreEqual(ChainError.None, Chains.Link(em, sprocketA, sprocketB, takeChain: false));
                // A chest with a little in it, and a stockpile with a filter.
                MechanicsApi.TryPlace(em, PartKind.Chest, banner + new int3(-12, 12, -12), 0, out Entity chest, built: true, check: false);
                game.Tick();
                Entity chestStore = ChestStore(em, chest);
                Assert.AreNotEqual(Entity.Null, chestStore);
                StockpileOps.Deposit(em.GetBuffer<StockpileSlot>(chestStore), Item.Apple, 5, 16);
                game.Tick(); // the stock counts it

                // Messages of different kinds, one with a place and one about a villager.
                ColonyLog.Post(em, "Falta lenha no estoque.", MessageKind.Danger, banner + new int3(2, 0, 3));
                using (var vq = em.CreateEntityQuery(typeof(Hearth.Village.Villager)))
                using (var vs = vq.ToEntityArray(Allocator.Temp))
                {
                    whoId = em.GetComponentData<Hearth.Village.Villager>(vs[0]).Id;
                    Hearth.Village.Villager styled = em.GetComponentData<Hearth.Village.Villager>(vs[0]);
                    styled.Face = Appearance.Make(2, Appearance.Hairs - 1, 3, true, 4);
                    em.SetComponentData(vs[0], styled);
                    TradeExperience kept = em.GetComponentData<TradeExperience>(vs[0]);
                    kept.Set(Profession.Miner, 33);
                    em.SetComponentData(vs[0], kept);
                    Deeds.Add(em, vs[0], DeedKind.Felled, 150); // well past the woodcutter's title: the one they are known by
                    Deeds.Add(em, vs[0], DeedKind.Foraged, Deeds.BeekeeperForaging);
                    Deeds.Check(em);
                    ColonyLog.Post(em, "Alguém se perdeu e voltou para a vila.", MessageKind.Villager, banner, vs[0]);
                }

                Mayors.Appoint(em, whoId);
                // A bed that belongs to someone.
                MechanicsApi.TryPlace(em, PartKind.Bed, banner + new int3(-16, 12, -16), 0, out Entity ownedBed, built: true, check: false);
                em.AddComponentData(ownedBed, new BedOwner { OwnerId = whoId });

                stockBefore = Colony.Stock(em);
                coins = em.GetComponentData<Treasury>(Colony.Ensure(em)).Coins;
                time = em.GetComponentData<WorldTime>(Colony.Ensure(em)).Seconds;
                sites = Count(em, typeof(ConstructionSite));
                parts = Count(em, typeof(MechanicalPart));
                orders = Count(em, typeof(ProductionOrder));
                GameSave.Save(em, folder);
            }

            Assert.IsTrue(GameSave.Exists(folder));
            using (var game = new Game("After"))
            {
                EntityManager em = game.Em;
                GameSave.ColonyDto dto = GameSave.BeginLoad(em, folder);
                Assert.AreEqual(banner, dto.banner.I);
                using (var q = em.CreateEntityQuery(typeof(VoxelWorldConfig)))
                    VoxelWorldBootstrap.RequestLoadAroundSurface(em, q.GetSingleton<VoxelWorldConfig>(), banner.xz / 16 - 2, banner.xz / 16 + 2, 1);
                game.Tick(2);
                GameSave.RestoreColony(em, dto);
                game.Tick();

                Assert.AreEqual(4, Count(em, typeof(Hearth.Village.Villager)), "the four villagers are back");
                Assert.AreEqual(stockBefore.Total, Colony.Stock(em).Total, "the stockpile holds what it held");
                Assert.AreEqual(coins, em.GetComponentData<Treasury>(Colony.Ensure(em)).Coins);
                Assert.AreEqual(time, em.GetComponentData<WorldTime>(Colony.Ensure(em)).Seconds, 0.5);
                Assert.AreEqual(sites, Count(em, typeof(ConstructionSite)));
                Assert.AreEqual(parts, Count(em, typeof(MechanicalPart)));
                Assert.AreEqual(orders, Count(em, typeof(ProductionOrder)));
                using (var gq = em.CreateEntityQuery(typeof(MechanicalPart)))
                using (var all = gq.ToComponentDataArray<MechanicalPart>(Unity.Collections.Allocator.Temp))
                {
                    bool found = false;
                    foreach (MechanicalPart p in all)
                        if (p.Kind == PartKind.Gearbox && p.Anchor.Equals(banner + new int3(-9, 12, -9)))
                        {
                            found = true;
                            Assert.AreEqual((1 << 0) | (1 << Directions.Up), p.Closed, "a gearbox keeps its closed sides");
                        }
                    Assert.IsTrue(found, "the gearbox is back");
                }
                Assert.IsTrue(Chains.Partner(em, banner + new int3(-9, 12, -12), out int3 chained) && chained.Equals(banner + new int3(-9, 12, -15)),
                    "the chain is back round its two sprockets");
                Assert.AreEqual(2, Count(em, typeof(Town)), "the neighbouring towns are remembered, not made again");
                Assert.IsTrue(VoxelWorldBootstrap.TryGetBlock(em, banner + new int3(-6, -1, -6), out ushort dug));
                Assert.AreEqual(BlockIds.Air, dug, "voxel edits are restored");
                DynamicBuffer<ColonyMessage> log = em.GetBuffer<ColonyMessage>(Colony.Ensure(em));
                bool danger = false, lost = false;
                foreach (ColonyMessage m in log)
                {
                    if (m.Text.ToString() == "Falta lenha no estoque.")
                    {
                        danger = true;
                        Assert.AreEqual(MessageKind.Danger, m.Kind);
                        Assert.IsTrue(m.HasAt);
                        Assert.AreEqual(banner + new int3(2, 0, 3), m.At, "the message keeps its place");
                    }
                    if (m.Text.ToString() == "Alguém se perdeu e voltou para a vila.")
                    {
                        lost = true;
                        Assert.AreEqual(MessageKind.Villager, m.Kind);
                        Assert.AreEqual(whoId, m.Who);
                        Assert.AreNotEqual(Entity.Null, ColonyLog.Find(em, m.Who), "and leads to the villager it is about");
                    }
                }
                Assert.IsTrue(danger && lost, "the log comes back with its messages");
                Entity chestAfter = Entity.Null;
                foreach (Entity e in All(em))
                    if (em.GetComponentData<MechanicalPart>(e).Kind == PartKind.Chest) chestAfter = e;
                Entity storeAfter = ChestStore(em, chestAfter);
                Assert.AreNotEqual(Entity.Null, storeAfter, "the chest gets its storage back");
                Assert.AreEqual(5, StockpileOps.Count(em.GetBuffer<StockpileSlot>(storeAfter), Item.Apple), "with what was in it");
                Assert.AreEqual(16, em.GetComponentData<Stockpile>(storeAfter).PerSlot);
                bool bedKept = false;
                foreach (Entity e in All(em))
                {
                    MechanicalPart p = em.GetComponentData<MechanicalPart>(e);
                    if (p.Kind == PartKind.Bed && p.Anchor.Equals(banner + new int3(-16, 12, -16)))
                        bedKept = em.HasComponent<BedOwner>(e) && em.GetComponentData<BedOwner>(e).OwnerId == whoId;
                }
                Assert.IsTrue(bedKept, "the bed is still theirs after loading");
                Assert.AreEqual(whoId, Mayors.MayorId(em), "the mayor is still the mayor");
                Assert.AreEqual(33, em.GetComponentData<TradeExperience>(ColonyLog.Find(em, whoId)).Get(Profession.Miner), "experience kept in another trade survives");
                Assert.AreEqual(150, Deeds.Count(em, ColonyLog.Find(em, whoId), DeedKind.Felled), "deeds are kept");
                Assert.AreEqual("Lenhador de mão cheia", Deeds.TitleOf(em, ColonyLog.Find(em, whoId)), "and so the title");
                Assert.IsTrue(Deeds.Known(em, Profession.Beekeeper), "a hidden trade once found stays found");
                Entity styledAfter = ColonyLog.Find(em, whoId);
                Assert.AreEqual(Appearance.Make(2, Appearance.Hairs - 1, 3, true, 4), em.GetComponentData<Hearth.Village.Villager>(styledAfter).Face, "the chosen looks come back");
                game.Tick(100); // and the colony keeps running
            }
            Directory.Delete(folder, true);
        }

        /// <summary>Saves made before messages had kinds hold the log as plain lines: they still
        /// read, and come back as general messages.</summary>
        [Test]
        public void AnOldSave_KeepsItsPlainLog()
        {
            GameSave.ColonyDto dto = UnityEngine.JsonUtility.FromJson<GameSave.ColonyDto>("{\"version\":1,\"log\":[\"Os primeiros moradores chegaram.\"]}");
            Assert.AreEqual(1, dto.log.Count);
            Assert.IsTrue(dto.messages == null || dto.messages.Count == 0, "no kinds in an old save: the plain lines are used");
        }
    }
}
