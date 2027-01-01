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
        /// <summary>Longer than the 125 bytes the log used to keep: it must arrive whole, end included.</summary>
        const string LongWarning = "Mariana está na jaula do acampamento orc! Pague o resgate (120 moedas) ou mande lutadores. Quem não for salvo em 24 horas morre, e o prazo já está correndo.";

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
            string root = Path.Combine(Path.GetTempPath(), "aconchego-slots-" + System.Guid.NewGuid().ToString("N"));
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
                string riverAuto = SaveSlots.SaveAuto(em, root, "Vila do Rio");
                Assert.AreEqual(2, SaveSlots.Versions(root, "Vila do Rio").Count);
                Assert.AreEqual(3, SaveSlots.Versions(root, "Vila do Morro").Count);
                Assert.AreEqual(hill, SaveSlots.FindName(root, "VÍLA DO MORRO").Value.Folder);
#if UNITY_EDITOR_WIN
                // Allow the listing to read the slot index, but block replacement during commit.
                using (File.Open(Path.Combine(root, SaveSlots.SlotsFile), FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    Assert.Throws<IOException>(() => SaveSlots.Save(em, root, "Vila do Vale", "Vila do Rio"));
                    Assert.Throws<IOException>(() => SaveSlots.DeleteVillage(root, "Vila do Rio"));
                }
                Assert.AreEqual("Vila do Rio", SaveSlots.Slots(root)[1]);
                Assert.IsFalse(GameSave.Exists(SaveSlots.FolderFor(root, "Vila do Vale")));
                Assert.IsTrue(GameSave.Exists(river));
                Assert.IsTrue(GameSave.Exists(riverAuto));
#endif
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
            em.SetComponentData(v, new CraftBag { A = Item.Wool, NA = 3, B = Item.Stone, NB = 2 });
            em.SetComponentData(v, new Carrying { Item = Item.Log, Count = 1 });
            GameSave.ColonyDto dto = GameSave.Capture(em);
            int wool = 0, stone = 0, logs = 0;
            foreach (GameSave.VillagerDto vd in dto.villagers)
            {
                if (vd.carryItem == (int)Item.Wool) wool += vd.carryCount;
                if (vd.carryItem == (int)Item.Stone) stone += vd.carryCount;
                if (vd.carryItem == (int)Item.Log) logs += vd.carryCount;
            }
            foreach (GameSave.GroundDto g in dto.ground)
            {
                if (g.item == (int)Item.Wool) wool += g.count;
                if (g.item == (int)Item.Stone) stone += g.count;
            }
            Assert.AreEqual(1, logs, "what was in the hands stays");
            Assert.GreaterOrEqual(wool, 3, "the first material comes back");
            Assert.GreaterOrEqual(stone, 2, "and the second");
        }

        /// <summary>Um passo em pausa: o estoque é recontado e ninguém trabalha. Andando, a conta é feita antes de os
        /// aldeões agirem, e quem pega uma carga naquele mesmo quadro a deixa atrasada.</summary>
        static void CountStill(Game game)
        {
            Entity colony = Colony.Ensure(game.Em);
            ColonyClock running = game.Em.GetComponentData<ColonyClock>(colony), still = running;
            still.TimeScale = 0f;
            game.Em.SetComponentData(colony, still);
            game.Tick();
            game.Em.SetComponentData(colony, running);
        }

        [Test]
        public void AGame_SavesAndLoads_WithItsVillageIntact()
        {
            string folder = Path.Combine(Path.GetTempPath(), "aconchego-save-" + System.Guid.NewGuid().ToString("N"));
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
            int3 banner;
            ColonyStock stockBefore;
            int coins, sites, parts, orders, whoId, felledBeforeSave;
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
                ColonyLog.Post(em, LongWarning, MessageKind.Danger);
                ColonyLog.Post(em, "Falta lenha no estoque.", MessageKind.Danger, banner + new int3(2, 0, 3));
                using (var vq = em.CreateEntityQuery(typeof(Hearth.Village.Villager)))
                using (var vs = vq.ToEntityArray(Allocator.Temp))
                {
                    whoId = em.GetComponentData<Hearth.Village.Villager>(vs[0]).Id;
                    Hearth.Village.Villager styled = em.GetComponentData<Hearth.Village.Villager>(vs[0]);
                    styled.Face = Appearance.Make(2, Appearance.Hairs - 1, 3, true, 4);
                    em.SetComponentData(vs[0], styled);
                    TradeExperience kept = em.GetComponentData<TradeExperience>(vs[0]);
                    kept.Set(Profession.Weaver, 33);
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

                CountStill(game);
                stockBefore = Colony.Stock(em);
                coins = em.GetComponentData<Treasury>(Colony.Ensure(em)).Coins;
                time = em.GetComponentData<WorldTime>(Colony.Ensure(em)).Seconds;
                sites = Count(em, typeof(ConstructionSite));
                parts = Count(em, typeof(MechanicalPart));
                orders = Count(em, typeof(ProductionOrder));
                felledBeforeSave = Deeds.Count(em, ColonyLog.Find(em, whoId), DeedKind.Felled);
                var wolf = em.CreateEntity(typeof(WildAnimal));
                em.SetComponentData(wolf, new WildAnimal { Kind = WildAnimalKind.Wolf, Tamed = true, Health = 10, MaxHealth = 10, Position = banner, Den = banner });
                var goods = em.CreateEntity(typeof(GroundItem));
                em.SetComponentData(goods, new GroundItem { Item = Item.Stone, Count = 1, Cell = banner });
                WorkPriority.Mark(em, goods);
                Patrols.Toggle(em,3,banner + new int3(5,0,0));
                Entity arriving = ColonyLog.Find(em, whoId);
                var patroller = em.GetComponentData<Hearth.Village.Villager>(arriving);
                patroller.PatrolGroup = 3;
                patroller.NightDuty = true;
                em.SetComponentData(arriving,patroller);
                Trade.WalkIn(em, arriving, new System.Collections.Generic.List<int3> { banner + new int3(1,0,0), banner });
                em.SetComponentData(arriving, new PathState { Active = true, Next = 1 });
                using (var tq = em.CreateEntityQuery(typeof(Town)))
                using (var destinations = tq.ToEntityArray(Allocator.Temp))
                {
                    var town = em.GetComponentData<Town>(destinations[0]);
                    var road = em.GetBuffer<OutpostRoad>(destinations[0]);
                    road.Clear();
                    for (int i=0;i<=4;i++) road.Add(new OutpostRoad { Cell = banner + new int3(i,0,0) });
                    // H2-3: a caravana vizinha na estrada é um grupo de viagem (o save dela: AmbushTests).
                    town.RouteReady = true;
                    town.Known = true;
                    town.RequestCount = 4;
                    em.SetComponentData(destinations[0], town);
                }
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
                using (var q = em.CreateEntityQuery(typeof(WildAnimal)))
                using (var fauna = q.ToComponentDataArray<WildAnimal>(Unity.Collections.Allocator.Temp))
                {
                    bool found = false;
                    foreach (var a in fauna)
                        if (a.Tamed && a.Kind == WildAnimalKind.Wolf && a.Den.Equals((float3)banner)) found = true;
                    Assert.IsTrue(found);
                }
                Assert.AreEqual(1, Count(em, typeof(HaulFirst)));
                CountStill(game);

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
                using (var tq = em.CreateEntityQuery(typeof(Town)))
                using (var destinations = tq.ToComponentDataArray<Town>(Allocator.Temp))
                {
                    // H2-2: a entrega na estrada é um grupo com carroça (CartTests); aqui, a rota aberta.
                    int at = destinations[0].RouteReady ? 0 : 1;
                    var delivery = destinations[at];
                    Assert.IsTrue(delivery.RouteReady);
                    using var entities = tq.ToEntityArray(Allocator.Temp);
                    var restored = em.GetBuffer<OutpostRoad>(entities[at]);
                    Assert.AreEqual(5,restored.Length);
                    Assert.AreEqual(banner + new int3(3,0,0),restored[3].Cell);
                }
                Assert.AreEqual(2, Count(em, typeof(Town)), "the neighbouring towns are remembered, not made again");
                Assert.IsTrue(VoxelWorldBootstrap.TryGetBlock(em, banner + new int3(-6, -1, -6), out ushort dug));
                Assert.AreEqual(BlockIds.Air, dug, "voxel edits are restored");
                DynamicBuffer<ColonyMessage> log = em.GetBuffer<ColonyMessage>(Colony.Ensure(em));
                bool danger = false, lost = false, whole = false;
                foreach (ColonyMessage m in log)
                {
                    if (m.Text.ToString() == LongWarning) whole = true;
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
                Assert.IsTrue(whole, "a long warning is kept to the end");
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
                Assert.AreEqual(33, em.GetComponentData<TradeExperience>(ColonyLog.Find(em, whoId)).Get(Profession.Weaver), "experience kept in another trade survives");
                Assert.AreEqual(felledBeforeSave, Deeds.Count(em, ColonyLog.Find(em, whoId), DeedKind.Felled), "deeds are kept");
                Assert.AreEqual("Lenhador de mão cheia", Deeds.TitleOf(em, ColonyLog.Find(em, whoId)), "and so the title");
                Assert.IsTrue((em.GetComponentData<ColonyUnlocks>(Colony.Ensure(em)).Flags & Deeds.BeekeeperFlag) != 0, "what the village learned stays learned");
                Entity styledAfter = ColonyLog.Find(em, whoId);
                Assert.AreEqual(3,em.GetComponentData<Hearth.Village.Villager>(styledAfter).PatrolGroup);
                Assert.IsTrue(em.GetComponentData<Hearth.Village.Villager>(styledAfter).NightDuty);
                Assert.AreEqual(banner + new int3(5,0,0), Patrols.Points(em)[0].Cell);
                Assert.IsTrue(em.GetComponentData<VillagerTask>(styledAfter).IsArrival);
                Assert.IsTrue(em.GetComponentData<PathState>(styledAfter).Active);
                Assert.AreEqual(1, em.GetBuffer<PathStep>(styledAfter).Length);
                Assert.AreEqual(banner, em.GetBuffer<PathStep>(styledAfter)[0].Cell);
                Assert.AreEqual(Appearance.Make(2, Appearance.Hairs - 1, 3, true, 4), em.GetComponentData<Hearth.Village.Villager>(styledAfter).Face, "the chosen looks come back");
                game.Tick(100); // and the colony keeps running
            }
            Directory.Delete(folder, true);
        }

        [Test]
        public void ActiveRaidAndCamp_RoundTrip_WithLootAndCaptives()
        {
            string folder = Path.Combine(Path.GetTempPath(), "aconchego-raid-" + System.Guid.NewGuid().ToString("N"));
            int carriedId, heldId, woundedId;
            int3 banner, ladder;
            int2 campAt;
            float3 captorAt;
            const double now = 300;
            try
            {
                using (var game = new Game("Before raid save"))
                {
                    EntityManager em = game.Em;
                    VoxelWorldConfig config = VoxelWorldBootstrap.DefaultConfig(12345);
                    VoxelWorldBootstrap.CreateWorld(em, config);
                    TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(em);
                    banner = new int3(192, TerrainGenerator.SurfaceHeight(192, 368, ctx) + 1, 368);
                    VoxelWorldBootstrap.RequestLoadAroundSurface(em, config, banner.xz / 16 - 1, banner.xz / 16 + 1, 1);
                    game.Tick();
                    ladder = banner + new int3(1, 1, 1);
                    VoxelWorldBootstrap.RequestEdit(em, ladder, BlockIds.Ladder);
                    game.Tick();

                    Entity colony = Colony.Ensure(em);
                    em.AddComponentData(colony, new ColonyBanner { Cell = banner });
                    em.SetComponentData(colony, new WorldTime { Seconds = now });
                    em.AddComponentData(colony, new HuntingArea { Min = banner, Max = banner + new int3(6, 0, 7) });
                    Colony.SetClock(em, new ColonyClock { TimeScale = 1f, CalendarRate = WorldTime.DefaultCalendarRate });
                    campAt = banner.xz + new int2(18, -12);
                    OrcCamps.Put(em, new OrcCamp
                    {
                        Location = campAt, Built = true, RequestedLoad = true, Raids = 3, Center = new int3(campAt.x, banner.y, campAt.y),
                        Warriors = 5, Supply = 42.5f, Alert = 81f, Started = true, ChiefBackAt = now + 400, GrowAt = now + 300,
                        Band = BandPhase.Out, DepartAt = now + 10, BandArrived = true, RetryAt = now + 7, SeenAt = now - 3, SeenWarriors = 4,
                    });
                    em.AddComponentData(colony, new RaidWarning { Strength = 5, Chief = true, ArriveAt = now + 250 });
                    em.AddBuffer<RaidEdit>(colony).Add(new RaidEdit { Voxel = ladder });

                    Entity carried = ColonySetup.SpawnVillager(em, "Carried", banner, Profession.Worker, 10u);
                    Entity held = ColonySetup.SpawnVillager(em, "Held", banner, Profession.Worker, 11u);
                    Entity wounded = ColonySetup.SpawnVillager(em, "Wounded", banner, Profession.Guard, 12u);
                    carriedId = em.GetComponentData<Villager>(carried).Id;
                    heldId = em.GetComponentData<Villager>(held).Id;
                    woundedId = em.GetComponentData<Villager>(wounded).Id;
                    em.AddComponentData(held, new Captive { AtCamp = true, KillAt = now + 105, Warned = true });
                    em.AddComponentData(wounded, new KnockedOut { DiesAt = now + 42, Finishing = 1.5f });

                    Entity captor = em.CreateEntity(typeof(Raider), typeof(RaiderStep));
                    captorAt = (float3)banner + new float3(2.5f, 0f, 1.25f);
                    em.SetComponentData(captor, new Raider
                    {
                        Kind = RaiderKind.Captor, State = RaiderState.Flee, Position = captorAt, Home = banner,
                        Carrying = carried, StruckBy = wounded, Health = 2f, MaxHealth = 4f, Heading = 0.8f,
                        Loot = Item.Bread, LootCount = 3, StunnedUntil = now + 2, StrikeUntil = now + 0.25,
                        HasPath = true, Next = 1,
                    });
                    em.GetBuffer<RaiderStep>(captor).Add(new RaiderStep { Cell = banner + new int3(3, 0, 1) });
                    em.AddComponentData(carried, new Captive { Carrier = captor });

                    Entity chief = em.CreateEntity(typeof(Raider), typeof(RaiderStep));
                    em.SetComponentData(chief, new Raider
                    {
                        Kind = RaiderKind.Chief, Position = VillagerBody.Centre(banner), Home = banner,
                        Health = 8f, MaxHealth = 8f, CaptureSeconds = 0.75f,
                    });
                    for (int i = 0; i < 2; i++)
                    {
                        Entity patrol = em.CreateEntity(typeof(Raider), typeof(RaiderStep), typeof(OrcPatrol));
                        em.SetComponentData(patrol, new Raider { Position = captorAt, Home = banner, Health = 3f, MaxHealth = 3f });
                        em.SetComponentData(patrol, new OrcPatrol { Home = campAt, Duty = i == 0 ? PatrolDuty.Carrying : PatrolDuty.Stealing, Catch = i == 0, Pile = banner + new int3(i, 0, 2) });
                    }

                    GameSave.Save(em, folder);
                }

                using var loaded = new Game("After raid save");
                EntityManager restored = loaded.Em;
                GameSave.ColonyDto dto = GameSave.BeginLoad(restored, folder);
                using (var q = restored.CreateEntityQuery(typeof(VoxelWorldConfig)))
                    VoxelWorldBootstrap.RequestLoadAroundSurface(restored, q.GetSingleton<VoxelWorldConfig>(), banner.xz / 16 - 1, banner.xz / 16 + 1, 1);
                loaded.Tick();
                GameSave.RestoreColony(restored, dto);

                Entity restoredColony = Colony.Ensure(restored);
                HuntingArea hunt = restored.GetComponentData<HuntingArea>(restoredColony);
                Assert.AreEqual(banner, hunt.Min);
                Assert.AreEqual(banner + new int3(6, 0, 7), hunt.Max);
                Assert.AreEqual(WorldTime.DefaultCalendarRate, restored.GetComponentData<ColonyClock>(restoredColony).EffectiveCalendarRate);
                OrcCamp camp = OrcCamps.FrontCamp(restored);
                Assert.IsTrue(camp.Built && camp.Started && !camp.ChiefAlive && camp.BandArrived);
                Assert.IsFalse(camp.RequestedLoad);
                Assert.AreEqual(campAt, camp.Location);
                Assert.AreEqual(3, camp.Raids);
                Assert.AreEqual(new int3(campAt.x, banner.y, campAt.y), camp.Center);
                Assert.AreEqual(5, camp.Warriors);
                Assert.AreEqual(42.5f, camp.Supply);
                Assert.AreEqual(81f, camp.Alert);
                Assert.AreEqual(now + 400, camp.ChiefBackAt);
                Assert.AreEqual(now + 300, camp.GrowAt);
                Assert.AreEqual(BandPhase.Out, camp.Band);
                Assert.AreEqual(now + 10, camp.DepartAt);
                Assert.AreEqual(now + 7, camp.RetryAt);
                Assert.AreEqual(now - 3, camp.SeenAt);
                Assert.AreEqual(4, camp.SeenWarriors);
                RaidWarning warning = restored.GetComponentData<RaidWarning>(restoredColony);
                Assert.AreEqual(now + 250, warning.ArriveAt);
                Assert.AreEqual(5, warning.Strength);
                Assert.IsTrue(warning.Chief);
                DynamicBuffer<RaidEdit> edits = restored.GetBuffer<RaidEdit>(restoredColony);
                Assert.AreEqual(1, edits.Length);
                Assert.AreEqual(ladder, edits[0].Voxel);
                Assert.IsTrue(VoxelWorldBootstrap.TryGetBlock(restored, ladder, out ushort block));
                Assert.AreEqual(BlockIds.Ladder, block);

                Entity carriedAfter = ColonyLog.Find(restored, carriedId);
                Entity heldAfter = ColonyLog.Find(restored, heldId);
                Entity woundedAfter = ColonyLog.Find(restored, woundedId);
                Captive onTheWay = restored.GetComponentData<Captive>(carriedAfter);
                Assert.IsFalse(onTheWay.AtCamp);
                Raider captorAfter = restored.GetComponentData<Raider>(onTheWay.Carrier);
                Assert.AreEqual(carriedAfter, captorAfter.Carrying);
                Assert.AreEqual(woundedAfter, captorAfter.StruckBy);
                Assert.AreEqual(RaiderKind.Captor, captorAfter.Kind);
                Assert.AreEqual(RaiderState.Flee, captorAfter.State);
                Assert.AreEqual(captorAt, captorAfter.Position);
                Assert.AreEqual(2f, captorAfter.Health);
                Assert.AreEqual(Item.Bread, captorAfter.Loot);
                Assert.AreEqual(3, captorAfter.LootCount);
                Assert.AreEqual(now + 2, captorAfter.StunnedUntil);
                Assert.AreEqual(now + 0.25, captorAfter.StrikeUntil);
                Assert.IsFalse(captorAfter.HasPath);
                Assert.AreEqual(0, restored.GetBuffer<RaiderStep>(onTheWay.Carrier).Length);

                Captive atCamp = restored.GetComponentData<Captive>(heldAfter);
                Assert.IsTrue(atCamp.AtCamp && atCamp.Warned);
                Assert.AreEqual(Entity.Null, atCamp.Carrier);
                Assert.AreEqual(now + 105, atCamp.KillAt);
                KnockedOut knocked = restored.GetComponentData<KnockedOut>(woundedAfter);
                Assert.AreEqual(now + 42, knocked.DiesAt);
                Assert.AreEqual(1.5f, knocked.Finishing);
                Assert.AreEqual(4, Count(restored, typeof(Raider)));
                Assert.AreEqual(2, Count(restored, typeof(OrcPatrol)));
                int carrying = 0, stealing = 0;
                using (var pq = restored.CreateEntityQuery(typeof(OrcPatrol)))
                using (var patrols = pq.ToComponentDataArray<OrcPatrol>(Unity.Collections.Allocator.Temp))
                    foreach (OrcPatrol o in patrols)
                    {
                        Assert.AreEqual(campAt, o.Home);
                        if (o.Duty == PatrolDuty.Carrying && o.Catch) carrying++;
                        if (o.Duty == PatrolDuty.Stealing && o.Pile.Equals(banner + new int3(1, 0, 2))) stealing++;
                    }
                Assert.AreEqual(1, carrying, "the patrol orc carrying a catch");
                Assert.AreEqual(1, stealing, "and the one going for a pile");
                Assert.AreEqual(0, Count(restored, typeof(GroundItem)), "carried loot was not also restored to the ground");

                GameSave.ColonyDto roundTrip = GameSave.Capture(restored);
                Assert.AreEqual(0.75f, roundTrip.raiders.Find(r => r.kind == (int)RaiderKind.Chief).captureSeconds);
                Assert.IsTrue(roundTrip.raiders.Exists(r => r.patrol && r.patrolDuty == (int)PatrolDuty.Carrying && r.patrolCatch && r.patrolX == campAt.x && r.patrolZ == campAt.y));
                Assert.IsTrue(roundTrip.raiders.Exists(r => r.patrol && r.patrolDuty == (int)PatrolDuty.Stealing && r.patrolX == campAt.x && r.patrolZ == campAt.y));
            }
            finally
            {
                if (Directory.Exists(folder)) Directory.Delete(folder, true);
            }
        }

        /// <summary>Drought and illness round trip (H2-5): a drought half way, a fever after its
        /// first treatment (the second still to come), a cold slept on, someone immune, a pen on
        /// its third day sick.</summary>
        [Test]
        public void ADrought_AFever_AColdAndASickPen_RoundTrip()
        {
            string folder = Path.Combine(Path.GetTempPath(), "aconchego-illness-" + System.Guid.NewGuid().ToString("N"));
            int3 banner;
            int feverId, coldId, immuneId;
            const int day = 6;
            double now = (day - 1) * (double)WorldTime.DayLength + 600;
            try
            {
                using (var game = new Game("Before illness save"))
                {
                    EntityManager em = game.Em;
                    VoxelWorldConfig config = VoxelWorldBootstrap.DefaultConfig(12345);
                    VoxelWorldBootstrap.CreateWorld(em, config);
                    TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(em);
                    banner = new int3(192, TerrainGenerator.SurfaceHeight(192, 368, ctx) + 1, 368);
                    VoxelWorldBootstrap.RequestLoadAroundSurface(em, config, banner.xz / 16 - 1, banner.xz / 16 + 1, 1);
                    game.Tick();
                    Entity colony = Colony.Ensure(em);
                    em.AddComponentData(colony, new ColonyBanner { Cell = banner });
                    em.SetComponentData(colony, new WorldTime { Seconds = now });
                    Colony.SetClock(em, new ColonyClock { TimeScale = 1f, CalendarRate = WorldTime.DefaultCalendarRate });
                    em.AddComponentData(colony, new Weather { Seed = 3u, Until = now + 100, Dryness = 75f, Drought = true, WetToday = WeatherRules.Rainy, DayCounted = day });

                    Entity fever = ColonySetup.SpawnVillager(em, "Febre", banner, Profession.Worker, 21u);
                    Illness ill = Colds.Fever(day - 1);
                    ill.HalfTreatments = 2;
                    ill.TreatedDay = day - 1;
                    em.AddComponentData(fever, ill);
                    Entity cold = ColonySetup.SpawnVillager(em, "Resfriado", banner, Profession.Worker, 22u);
                    Illness c = Colds.Cold(now);
                    c.SleptInBed = true;
                    em.AddComponentData(cold, c);
                    Entity immune = ColonySetup.SpawnVillager(em, "Imune", banner, Profession.Worker, 23u);
                    em.AddComponentData(immune, new Immunity { Until = now + 3 * WorldTime.DayLength });
                    feverId = em.GetComponentData<Villager>(fever).Id;
                    coldId = em.GetComponentData<Villager>(cold).Id;
                    immuneId = em.GetComponentData<Villager>(immune).Id;

                    Entity pen = Pens.Create(em, banner + new int3(4, 0, 4), new int2(3, 3), AnimalKind.Hen);
                    Pens.Add(em, pen, AnimalKind.Hen, 1);
                    Pens.Add(em, pen, AnimalKind.Hen, 2);
                    Pen p = em.GetComponentData<Pen>(pen);
                    p.Sick = true; p.Cause = PenCause.Crowding; p.SickSince = day - 2; p.WellMornings = 1;
                    em.SetComponentData(pen, p);
                    GameSave.Save(em, folder);
                }

                using var loaded = new Game("After illness save");
                EntityManager restored = loaded.Em;
                GameSave.ColonyDto dto = GameSave.BeginLoad(restored, folder);
                using (var q = restored.CreateEntityQuery(typeof(VoxelWorldConfig)))
                    VoxelWorldBootstrap.RequestLoadAroundSurface(restored, q.GetSingleton<VoxelWorldConfig>(), banner.xz / 16 - 1, banner.xz / 16 + 1, 1);
                loaded.Tick();
                GameSave.RestoreColony(restored, dto);

                Weather w = restored.GetComponentData<Weather>(Colony.Ensure(restored));
                Assert.AreEqual(75f, w.Dryness);
                Assert.IsTrue(w.Drought);
                Assert.AreEqual(WeatherRules.Rainy, w.WetToday);
                Assert.AreEqual(day, w.DayCounted);

                Illness f = restored.GetComponentData<Illness>(ColonyLog.Find(restored, feverId));
                Assert.AreEqual(IllnessKind.Fever, f.Kind);
                Assert.AreEqual(2, f.HalfTreatments, "one treatment given, two to go");
                Assert.AreEqual(day - 1, f.TreatedDay);
                Assert.AreEqual(day - 1, f.CountedDay);
                Assert.AreEqual(2, Colds.TreatmentsLeft(f, false));
                Illness k = restored.GetComponentData<Illness>(ColonyLog.Find(restored, coldId));
                Assert.AreEqual(IllnessKind.Cold, k.Kind);
                Assert.IsTrue(k.SleptInBed);
                Assert.IsFalse(k.HadTea);
                Assert.AreEqual(now + Colds.Days * WorldTime.DayLength, k.Until, 1e-6);
                Assert.AreEqual(now + 3 * WorldTime.DayLength, restored.GetComponentData<Immunity>(ColonyLog.Find(restored, immuneId)).Until, 1e-6);

                using (var q = restored.CreateEntityQuery(typeof(Pen)))
                {
                    Pen pen = q.GetSingleton<Pen>();
                    Assert.IsTrue(pen.Sick);
                    Assert.AreEqual(PenCause.Crowding, pen.Cause);
                    Assert.AreEqual(3, pen.DaysSick(day), "the third day sick");
                    Assert.AreEqual(0, pen.TreatedDay, "not treated");
                    Assert.AreEqual(1, pen.WellMornings);
                }
            }
            finally
            {
                if (Directory.Exists(folder)) Directory.Delete(folder, true);
            }
        }

        /// <summary>Dens round trip: a hungry pack out of its territory, an empty den waiting for a
        /// new pack, a bear; and the wolves keep the den they belong to.</summary>
        [Test]
        public void Dens_RoundTrip_AHungryPackAwayAndAnEmptyDen()
        {
            string folder = Path.Combine(Path.GetTempPath(), "aconchego-dens-" + System.Guid.NewGuid().ToString("N"));
            int3 banner;
            const double now = 900;
            int pack, empty, bear;
            float3 away;
            try
            {
                using (var game = new Game("Before dens save"))
                {
                    EntityManager em = game.Em;
                    VoxelWorldConfig config = VoxelWorldBootstrap.DefaultConfig(12345);
                    VoxelWorldBootstrap.CreateWorld(em, config);
                    TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(em);
                    banner = new int3(192, TerrainGenerator.SurfaceHeight(192, 368, ctx) + 1, 368);
                    VoxelWorldBootstrap.RequestLoadAroundSurface(em, config, banner.xz / 16 - 1, banner.xz / 16 + 1, 1);
                    game.Tick();
                    Entity colony = Colony.Ensure(em);
                    em.AddComponentData(colony, new ColonyBanner { Cell = banner });
                    em.SetComponentData(colony, new WorldTime { Seconds = now });
                    Colony.SetClock(em, new ColonyClock { TimeScale = 1f, CalendarRate = WorldTime.DefaultCalendarRate });
                    ColonySetup.SpawnVillager(em, "Pastora", banner, Profession.Shepherd, 21u);

                    pack = Lairs.Add(em, colony, WildAnimalKind.Wolf, banner + new int3(80, 0, 0), 4, now);
                    Assert.IsTrue(Lairs.Find(em, colony, pack, out PredatorLair hungry));
                    hungry.Hungry = true; hungry.DaysUnfed = 2; hungry.NextGrowth = now + 777; hungry.HowlNight = 3; hungry.Found = true; hungry.Marked = true; hungry.IdleHungryDays = 2; hungry.QuarrySeen = true; hungry.AteStock = true;
                    Lairs.Set(em, colony, hungry);
                    empty = Lairs.Add(em, colony, WildAnimalKind.Wolf, banner + new int3(-70, 0, 10), 0, now);
                    Assert.IsTrue(Lairs.Find(em, colony, empty, out PredatorLair waiting));
                    waiting.ReturnAt = now + 12 * WorldTime.DayLength;
                    Lairs.Set(em, colony, waiting);
                    bear = Lairs.Add(em, colony, WildAnimalKind.Bear, banner + new int3(0, 0, -90), 1, now);

                    away = VillagerBody.Centre(banner + new int3(3, 0, 0)); // 77 blocks from its den: out of its territory
                    Entity wolf = em.CreateEntity(typeof(WildAnimal));
                    em.SetComponentData(wolf, new WildAnimal { Kind = WildAnimalKind.Wolf, Health = 7, MaxHealth = 10, Lair = pack,
                        Position = away, State = WildAnimalState.Hunt, Den = VillagerBody.Centre(banner + new int3(80, 0, 0)) });
                    GameSave.Save(em, folder);
                }

                using var loaded = new Game("After dens save");
                EntityManager restored = loaded.Em;
                GameSave.ColonyDto dto = GameSave.BeginLoad(restored, folder);
                using (var q = restored.CreateEntityQuery(typeof(VoxelWorldConfig)))
                    VoxelWorldBootstrap.RequestLoadAroundSurface(restored, q.GetSingleton<VoxelWorldConfig>(), banner.xz / 16 - 1, banner.xz / 16 + 1, 1);
                loaded.Tick();
                GameSave.RestoreColony(restored, dto);
                Entity c = Colony.Ensure(restored);
                Assert.AreEqual(3, restored.GetBuffer<PredatorLair>(c).Length);

                Assert.IsTrue(Lairs.Find(restored, c, pack, out PredatorLair p));
                Assert.AreEqual(WildAnimalKind.Wolf, p.Kind);
                Assert.AreEqual(banner + new int3(80, 0, 0), p.At);
                Assert.AreEqual(4, p.Count);
                Assert.IsTrue(p.Hungry && p.Found && p.Marked);
                Assert.AreEqual(2, p.DaysUnfed);
                Assert.AreEqual(now + 777, p.NextGrowth);
                Assert.AreEqual(3, p.HowlNight);
                Assert.AreEqual(2, p.IdleHungryDays);
                Assert.IsTrue(p.QuarrySeen && p.AteStock);
                Assert.AreEqual(0, p.ReturnAt);

                Assert.IsTrue(Lairs.Find(restored, c, empty, out PredatorLair e));
                Assert.AreEqual(0, e.Count);
                Assert.AreEqual(now + 12 * WorldTime.DayLength, e.ReturnAt);
                Assert.IsTrue(Lairs.Find(restored, c, bear, out PredatorLair b));
                Assert.AreEqual(WildAnimalKind.Bear, b.Kind);
                Assert.AreEqual(1, b.Count);

                using (var q = restored.CreateEntityQuery(typeof(WildAnimal)))
                using (var fauna = q.ToComponentDataArray<WildAnimal>(Allocator.Temp))
                {
                    Assert.AreEqual(1, fauna.Length);
                    Assert.AreEqual(pack, fauna[0].Lair, "the wolf still belongs to its pack");
                    Assert.AreEqual(away, fauna[0].Position);
                    Assert.AreEqual(7f, fauna[0].Health);
                }
            }
            finally
            {
                if (Directory.Exists(folder)) Directory.Delete(folder, true);
            }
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
