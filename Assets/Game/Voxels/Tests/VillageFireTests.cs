using System.Collections.Generic;
using Hearth.Village;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace Hearth.Voxels.Tests
{
    /// <summary>EXTRA-10: a fogueira em quatro níveis, a aliança de casamento e o troféu da galhada branca.</summary>
    public class VillageFireTests
    {
        const int Floor = -124;
        static readonly int3 HallMin = new int3(16, Floor, 16);
        static readonly int3 HallMax = new int3(47, -113, 31);
        static readonly int3 Banner = new int3(33, Floor, 21);
        /// <summary>A célula do meio da fogueira de sempre, ao lado do estandarte.</summary>
        static readonly int3 FireCell = new int3(30, Floor, 24);
        const float Dt = 0.25f;

        /// <summary>Um salão aberto na rocha, com o estandarte e uma pilha.</summary>
        sealed class Hall : System.IDisposable
        {
            public readonly Unity.Entities.World World;
            public EntityManager Em => World.EntityManager;
            readonly SystemHandle _streaming, _edit;
            readonly ConstructionSystem _construction;
            readonly StockSystem _stock;
            public readonly VillagerSystem Villagers;
            readonly MechanicsSystem _mechanics;
            readonly WallPieceSystem _walls;
            public Entity Pile;

            public Hall(string name, bool pile = true)
            {
                World = new Unity.Entities.World(name);
                World.CreateSystem<BlockRegistrySystem>();
                _streaming = World.CreateSystem<SubchunkStreamingSystem>();
                _construction = World.CreateSystemManaged<ConstructionSystem>();
                _stock = World.CreateSystemManaged<StockSystem>();
                Villagers = World.CreateSystemManaged<VillagerSystem>();
                _edit = World.CreateSystem<VoxelEditSystem>();
                _mechanics = World.CreateSystemManaged<MechanicsSystem>();
                _walls = World.CreateSystemManaged<WallPieceSystem>();
                var config = VoxelWorldBootstrap.DefaultConfig(5);
                config.WorldSizeInColumns = new int2(4, 4);
                VoxelWorldBootstrap.CreateWorld(Em, config);
                Entity colony = Colony.Ensure(Em);
                Colony.SetClock(Em, new ColonyClock { FixedDeltaTime = Dt, TimeScale = 1f });
                Em.AddComponentData(colony, new ColonyRules { VillagersDoTheWork = true });
                for (int sx = 1; sx <= 2; sx++) VoxelWorldBootstrap.RequestLoad(Em, new int3(sx, -8, 1));
                Tick();
                for (int x = HallMin.x; x <= HallMax.x; x++)
                for (int y = HallMin.y; y <= HallMax.y; y++)
                for (int z = HallMin.z; z <= HallMax.z; z++)
                    VoxelWorldBootstrap.RequestEdit(Em, new int3(x, y, z), BlockIds.Air);
                Tick();
                if (pile)
                {
                    Pile = StockpileOps.Create(Em, new int3(17, Floor, 17), new int2(6, 4));
                    Em.AddComponentData(colony, new ColonyBanner { Cell = Banner });
                }
                SetHour(9f);
            }

            public void SetHour(float hour)
            {
                Entity colony = Colony.Ensure(Em);
                WorldTime t = Em.GetComponentData<WorldTime>(colony);
                t.Seconds = (t.Day - 1) * (double)WorldTime.DayLength + hour * WorldTime.DayLength / 24.0;
                Em.SetComponentData(colony, t);
            }

            public void Tick(int times = 1)
            {
                for (int i = 0; i < times; i++)
                {
                    _streaming.Update(World.Unmanaged);
                    _construction.Update();
                    _stock.Update();
                    Villagers.Update();
                    _edit.Update(World.Unmanaged);
                    _mechanics.Update();
                    _walls.Update();
                }
            }

            /// <summary>Deixa correr até a condição, com todos alimentados e de dia.</summary>
            public bool Until(System.Func<bool> done, int most = 6000)
            {
                for (int i = 0; i < most; i++)
                {
                    if (done()) return true;
                    using (var q = Em.CreateEntityQuery(typeof(VillagerNeeds)))
                    using (var all = q.ToEntityArray(Allocator.Temp))
                        foreach (Entity v in all)
                        {
                            VillagerNeeds n = Em.GetComponentData<VillagerNeeds>(v);
                            n.Food = n.Energy = 1f;
                            Em.SetComponentData(v, n);
                        }
                    if (i % 200 == 0) SetHour(9f);
                    Tick();
                }
                return done();
            }

            public void Stock(Item item, int count) => StockpileOps.Deposit(Em.GetBuffer<StockpileSlot>(Pile), item, count);
            public int InStock(Item item) => StockpileOps.Count(Em.GetBuffer<StockpileSlot>(Pile), item);

            /// <summary>O que há desse item no estoque, no chão e nas mãos.</summary>
            public int Everywhere(Item item)
            {
                int n = Ground(Em, item);
                using (var q = Em.CreateEntityQuery(typeof(StockpileSlot)))
                using (var piles = q.ToEntityArray(Allocator.Temp))
                    foreach (Entity p in piles) n += StockpileOps.Count(Em.GetBuffer<StockpileSlot>(p), item);
                using (var q = Em.CreateEntityQuery(typeof(Carrying)))
                using (var all = q.ToComponentDataArray<Carrying>(Allocator.Temp))
                    foreach (Carrying c in all) if (c.Item == item) n += c.Count;
                return n;
            }

            public Entity Villager(int3 feet, uint look = 7) => ColonySetup.SpawnVillager(Em, "Teste" + look, feet, Profession.Worker, look);

            public void Dispose() { if (World.IsCreated) World.Dispose(); }
        }

        static int Ground(EntityManager em, Item item)
        {
            int n = 0;
            using var q = em.CreateEntityQuery(typeof(GroundItem));
            using var all = q.ToComponentDataArray<GroundItem>(Allocator.Temp);
            foreach (GroundItem g in all) if (g.Item == item) n += g.Count;
            return n;
        }

        static int Id(EntityManager em, Entity v) => em.GetComponentData<Villager>(v).Id;

        static void Marry(EntityManager em, Entity a, Entity b)
        {
            em.AddComponentData(a, new Family { PartnerId = Id(em, b) });
            em.AddComponentData(b, new Family { PartnerId = Id(em, a) });
        }

        // ------------------------------------------------------------------ a fogueira

        [Test]
        public void EveryLevelsMaterials_CanBeHad_BeforeTheTitleItFrees()
        {
            Assert.AreEqual(12, FireRules.Bill(FireRules.Stone).NeedAt(0), "12 pedras");
            Assert.AreEqual(4, FireRules.Bill(FireRules.Stone).NeedAt(1), "4 toras");
            // O que se tira do mundo (qualquer mundo tem) sem título nenhum.
            var raw = new HashSet<Item> { Item.Stone, Item.Log, Item.CopperOre, Item.TinOre, Item.GoldOre, Item.Coal, Item.Clay, Item.Crystal };
            void Reach(Item item, int depth)
            {
                Assert.Less(depth, 6);
                if (raw.Contains(item)) return;
                int recipe = Recipes.Making(item);
                Assert.GreaterOrEqual(recipe, 0, $"{item} tem receita");
                RecipeDef r = Recipes.All[recipe];
                Assert.AreEqual(Knowledge.None, r.Knowledge, $"{item} não pede tábua de ruína");
                Assert.IsFalse(r.Sky || r.Spirit != 0 || r.Witch != 0 || r.Origin != 0, $"{item} não pede nada que um mundo possa não ter");
                Reach(r.In1, depth + 1);
                if (r.N2 > 0) Reach(r.In2, depth + 1);
            }
            for (int level = FireRules.Stone; level <= FireRules.Top; level++)
                for (int i = 0; i < FireRules.Materials; i++)
                    if (FireRules.Bill(level).NeedAt(i) > 0) Reach(FireRules.Bill(level).ItemAt(i), 0);
            // O ouro fica fundo e o cristal só existe em caverna profunda: uma cidade amiga vende os dois.
            CollectionAssert.Contains(Spending.Rare, Item.GoldOre);
            CollectionAssert.Contains(Spending.Rare, Item.Crystal);
            Assert.GreaterOrEqual(System.Array.IndexOf(Spending.Rare, Item.Crystal), 0);
            Assert.Less(System.Array.IndexOf(Spending.Rare, Item.Crystal), Spending.RareOffers, "e as duas ofertas aparecem juntas");
        }

        [Test]
        public void TheFireOfStone_IsBuiltByHand_WhileTheOldOneBurns_AndFreesTheNextTitle()
        {
            using var hall = new Hall("Fogueira de pedra");
            EntityManager em = hall.Em;
            Assert.AreEqual(FireRules.First, VillageFires.Level(em), "a fogueira já vem com a vila");
            Assert.AreEqual(FireCell, VillageFires.Cell(em));
            Assert.AreEqual(Entity.Null, VillageFires.Part(em), "sem obra, é só o fogo no chão");
            Assert.AreEqual(1, TownRanks.LandmarkLimit(em));
            hall.Stock(Item.Stone, 14);
            hall.Stock(Item.Log, 4);
            Assert.IsTrue(VillageFires.Begin(em, out string why), why);
            Assert.IsFalse(VillageFires.Begin(em, out _), "uma obra por vez");
            Assert.AreEqual(14, hall.InStock(Item.Stone), "nada some do estoque ao pedir");
            hall.Tick(200);
            Assert.AreEqual(14, hall.InStock(Item.Stone), "nem depois, sem ninguém para buscar");
            Assert.AreEqual(0, VillageFires.Of(em).Have1);

            Entity v = hall.Villager(new int3(40, Floor, 26));
            bool walkedWithStone = false, burning = true;
            Assert.IsTrue(hall.Until(() =>
            {
                Carrying c = em.GetComponentData<Carrying>(v);
                walkedWithStone |= c.Item == Item.Stone && c.Count > 0;
                burning &= Frost.HearthLit(em, false, out _);
                VillageFire f = VillageFires.Of(em);
                if (f.Building) Assert.AreEqual(14, hall.Everywhere(Item.Stone) + f.Have1, "a pedra está sempre em algum lugar");
                return f.Level == FireRules.Stone;
            }), $"a obra termina: {em.GetComponentData<VillagerStatus>(v).Text}");
            Assert.IsTrue(walkedWithStone, "a pedra foi na mão de alguém");
            Assert.IsTrue(burning, "e o fogo nunca se apagou");
            Assert.AreEqual(2, hall.Everywhere(Item.Stone), "foram 12 pedras");
            Assert.AreEqual(0, hall.Everywhere(Item.Log), "e 4 toras");
            Assert.AreEqual(2, TownRanks.LandmarkLimit(em), "libera a Vila");
            Entity part = VillageFires.Part(em);
            Assert.AreNotEqual(Entity.Null, part);
            VoxelReader w = VoxelReader.Create(em);
            for (int dz = -1; dz <= 1; dz++)
            for (int dx = -1; dx <= 1; dx++)
                Assert.IsFalse(Nav.IsWalkable(ref w, FireCell + new int3(dx, 0, dz)), "ninguém passa por cima dela");
            Assert.IsNotNull(StockpileOps.RemovePart(em, part, false), "e ela não se desmonta");
        }

        [Test]
        public void TheWork_SurvivesASave_HalfDelivered_AndGoesOn()
        {
            string json;
            VillageFire before;
            using (var hall = new Hall("Obra antes do save"))
            {
                EntityManager em = hall.Em;
                VillageFires.SetLevel(em, FireRules.Stone);
                hall.Stock(Item.Stone, 20);
                hall.Stock(Item.StoneBrick, 16);
                Assert.IsTrue(VillageFires.Begin(em, out string why), why);
                hall.Villager(new int3(40, Floor, 26));
                Assert.IsTrue(hall.Until(() => VillageFires.Of(em).Have1 >= 5), "alguma pedra entregue");
                before = VillageFires.Of(em);
                json = JsonUtility.ToJson(GameSave.Capture(em));
            }
            using var after = new Hall("Obra depois do save", pile: false);
            EntityManager r = after.Em;
            GameSave.RestoreColony(r, JsonUtility.FromJson<GameSave.ColonyDto>(json));
            Colony.SetClock(r, new ColonyClock { FixedDeltaTime = Dt, TimeScale = 1f }); // o save traz o relógio do jogo, sem o passo fixo do teste
            VillageFire f = VillageFires.Of(r);
            Assert.AreEqual(before.Level, f.Level);
            Assert.IsTrue(f.Building);
            Assert.AreEqual(before.Have1, f.Have1);
            Assert.AreEqual(before.Have2, f.Have2);
            Assert.AreEqual(FireCell, VillageFires.Cell(r));
            Entity part = VillageFires.Part(r);
            Assert.AreNotEqual(Entity.Null, part, "o lugar dela volta");
            using (var q = r.CreateEntityQuery(typeof(Stockpile))) after.Pile = q.GetSingletonEntity();
            Assert.IsFalse(after.Until(() => VillageFires.Of(r).Level == FireRules.Square, 2500), "sem bronze, a obra espera");
            Assert.AreEqual(0, VillageFires.Missing(VillageFires.Of(r), 0), "a pedra que faltava foi entregue depois de carregar");
            Assert.AreEqual(4, VillageFires.Missing(VillageFires.Of(r), 2));
            after.Stock(Item.BronzeBar, 4);
            Assert.IsTrue(after.Until(() => VillageFires.Of(r).Level == FireRules.Square), "com o bronze, termina");
            Assert.AreEqual(FireRules.Square, r.GetComponentData<MechanicalPart>(VillageFires.Part(r)).OpeningStyle);
        }

        [Test]
        public void GivingUp_LeavesWhatWasDelivered_OnTheGround_AndTheLevelAsItWas()
        {
            using var hall = new Hall("Desistir");
            EntityManager em = hall.Em;
            hall.Stock(Item.Stone, 12);
            Assert.IsTrue(VillageFires.Begin(em, out string why), why);
            hall.Villager(new int3(40, Floor, 26));
            Assert.IsTrue(hall.Until(() => VillageFires.Of(em).Have1 >= 5));
            VillageFires.Cancel(em);
            Assert.AreEqual(FireRules.First, VillageFires.Level(em));
            Assert.IsFalse(VillageFires.Of(em).Building);
            Assert.AreEqual(12, hall.Everywhere(Item.Stone), "nenhuma pedra se perde");
            Assert.AreEqual(Entity.Null, VillageFires.Part(em));
        }

        [Test]
        public void TheFire_NeedsRoom_AndMovesWithItsPlace()
        {
            using var hall = new Hall("Lugar");
            EntityManager em = hall.Em;
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(em, PartKind.Chest, FireCell + new int3(1, 0, 1), 0, out Entity chest));
            Assert.IsFalse(VillageFires.Begin(em, out string why));
            StringAssert.Contains("objeto", why);
            MechanicsApi.Remove(em, chest);
            VoxelWorldBootstrap.RequestEdit(em, FireCell + new int3(-1, 0, 0), BlockIds.Stone);
            hall.Tick(2);
            Assert.IsFalse(VillageFires.Begin(em, out why));
            StringAssert.Contains("plano", why);
            Assert.IsTrue(VillageFires.Move(em, new int3(40, Floor, 24), out why), why);
            Assert.IsTrue(VillageFires.Begin(em, out why), why);
            Assert.IsFalse(VillageFires.Move(em, FireCell, out _), "com o lugar guardado, também precisa caber");
            Assert.IsTrue(VillageFires.Move(em, new int3(38, Floor, 27), out why), why);
            Assert.AreEqual(new int3(38, Floor, 27), em.GetComponentData<MechanicalPart>(VillageFires.Part(em)).Anchor);
            Assert.AreEqual(new int3(38, Floor, 27), VillageFires.Cell(em));
        }

        [Test]
        public void EachLevel_WarmsAndLightsFarther_AndTheHighOnesHelpPartiesAndArrivals()
        {
            using var hall = new Hall("Alcances");
            EntityManager em = hall.Em;
            Assert.AreEqual(FrostRules.FireReach, FireRules.WarmReach(1), "o nível 1 é o de hoje");
            Assert.AreEqual(Lighting.Reach, FireRules.LightReach(1));
            Assert.AreEqual(CaveRules.FireRadius, FireRules.CaveRadius(1));
            float3 fire = VillageSpots.Campfire(em);
            WorldTime time = em.GetComponentData<WorldTime>(Colony.Ensure(em));
            for (int level = FireRules.First; level <= FireRules.Top; level++)
            {
                VillageFires.SetLevel(em, level);
                FrostWorld f = FrostWorld.Gather(em, time.Seconds, time);
                Assert.IsTrue(f.NearFire(fire + new float3(FireRules.WarmReach(level) - 0.1f, 0f, 0f)), $"nível {level}: aquece até o alcance");
                Assert.IsFalse(f.NearFire(fire + new float3(FireRules.WarmReach(level) + 0.1f, 0f, 0f)), $"nível {level}: e não além");
                if (level > 1)
                {
                    Assert.Greater(FireRules.WarmReach(level), FireRules.WarmReach(level - 1));
                    Assert.Greater(FireRules.LightReach(level), FireRules.LightReach(level - 1));
                }
                int extra = level >= FireRules.Square ? FireRules.FestivalMood : 0;
                Assert.AreEqual(Thoughts.Value(ThoughtKind.Festival) + extra, Spending.FestivalMood(em));
                Assert.AreEqual(GovernmentRules.FeastMood + extra, Governance.FeastMood(em));
                Assert.AreEqual(level == FireRules.Capital ? FireRules.TravellerChance : 0f, VillageFires.TravellerChance(em));
                Assert.AreEqual(level == FireRules.Capital ? FireRules.ImmigrantWait : 1f, VillageFires.ImmigrantWait(em));
            }
            // A festa em curso vale mais junto da Lareira da praça.
            Entity v = hall.Villager(new int3(40, Floor, 26));
            VillageFires.SetLevel(em, FireRules.Square);
            em.AddComponentData(Colony.Ensure(em), new Festival { Until = time.Seconds + WorldTime.DayLength });
            hall.Tick(3);
            int mood = 0;
            foreach (Thought t in em.GetBuffer<Thought>(v)) if (t.Kind == ThoughtKind.Festival) mood = t.Value;
            Assert.AreEqual(Thoughts.Value(ThoughtKind.Festival) + FireRules.FestivalMood, mood);
        }

        // ------------------------------------------------------------------ as alianças

        [Test]
        public void ACouple_FetchesJewels_AndEachPutsARingOnTheOther()
        {
            string json;
            int aId, bId;
            using (var hall = new Hall("Alianças"))
            {
                EntityManager em = hall.Em;
                Entity a = hall.Villager(new int3(40, Floor, 26), 11), b = hall.Villager(new int3(43, Floor, 26), 12), single = hall.Villager(new int3(36, Floor, 28), 13);
                aId = Id(em, a); bId = Id(em, b);
                Marry(em, a, b);
                hall.Tick(200);
                Assert.IsFalse(Rings.Wears(em, a) || Rings.Wears(em, b), "sem joia, casados do mesmo jeito");
                Assert.IsTrue(em.HasComponent<Family>(a));
                hall.Stock(Item.Jewel, 3);
                bool carried = false;
                Assert.IsTrue(hall.Until(() =>
                {
                    foreach (Entity v in new[] { a, b }) carried |= em.GetComponentData<Carrying>(v).Item == Item.Jewel && em.GetComponentData<Carrying>(v).Count > 0;
                    int worn = Rings.Of(em, a).Count + Rings.Of(em, b).Count;
                    Assert.AreEqual(3, hall.Everywhere(Item.Jewel) + worn, "a joia está na pilha, na mão ou no dedo");
                    return Rings.Wears(em, a) && Rings.Wears(em, b);
                }), "os dois usam aliança");
                Assert.IsTrue(carried, "a joia foi na mão");
                hall.Tick(400);
                Assert.AreEqual(1, hall.Everywhere(Item.Jewel), "uma por pessoa; a que sobra fica para vender");
                Assert.IsFalse(em.HasComponent<FamilyRings>(single));
                Assert.IsTrue(Thoughts.Has(em.GetBuffer<Thought>(a), ThoughtKind.WearsAWeddingRing) && Thoughts.Has(em.GetBuffer<Thought>(b), ThoughtKind.WearsAWeddingRing));
                Assert.AreEqual(RingRules.Mood, Thoughts.Value(ThoughtKind.WearsAWeddingRing));
                FamilyRings kept = Rings.Of(em, a);
                kept.Kept = 2;
                Rings.Set(em, a, kept);
                json = JsonUtility.ToJson(GameSave.Capture(em));
            }
            using var after = new Hall("Alianças depois do save", pile: false);
            GameSave.RestoreColony(after.Em, JsonUtility.FromJson<GameSave.ColonyDto>(json));
            Entity ra = ColonyLog.Find(after.Em, aId), rb = ColonyLog.Find(after.Em, bId);
            Assert.IsTrue(Rings.Wears(after.Em, ra) && Rings.Wears(after.Em, rb), "as alianças vão no save");
            Assert.AreEqual(2, Rings.Of(after.Em, ra).Kept, "e as herdadas também");
            Assert.AreEqual(0, Rings.Of(after.Em, rb).Kept);
        }

        [Test]
        public void ADeath_PassesTheRing_ToTheEldestChild_ElseToThePartner_ElseToTheGround()
        {
            using var hall = new Hall("Herança");
            EntityManager em = hall.Em;
            Entity a = hall.Villager(new int3(40, Floor, 26), 21), b = hall.Villager(new int3(43, Floor, 26), 22);
            Entity elder = hall.Villager(new int3(36, Floor, 28), 23), younger = hall.Villager(new int3(36, Floor, 26), 24);
            foreach (Entity c in new[] { elder, younger }) Lives.SetLife(em, c, new VillagerLife { ParentA = Id(em, a), ParentB = Id(em, b) });
            Marry(em, a, b);
            Rings.Set(em, a, new FamilyRings { Wedding = 1 });
            Rings.Set(em, b, new FamilyRings { Wedding = 1 });
            Defense.Die(em, a, "de febre");
            Assert.AreEqual(1, Rings.Of(em, elder).Kept, "ao filho mais velho");
            Assert.AreEqual(0, Rings.Of(em, younger).Count);
            Assert.AreEqual(0, Rings.Of(em, b).Wedding, "quem ficou guarda a sua");
            Assert.AreEqual(1, Rings.Of(em, b).Kept);
            Assert.IsFalse(Rings.Wears(em, b));

            // Sem filho: o par fica com ela.
            Entity c1 = hall.Villager(new int3(30, Floor, 28), 25), c2 = hall.Villager(new int3(28, Floor, 28), 26);
            Marry(em, c1, c2);
            Rings.Set(em, c1, new FamilyRings { Wedding = 1 });
            Rings.Set(em, c2, new FamilyRings { Wedding = 1 });
            Defense.Die(em, c1, "de febre");
            Assert.AreEqual(2, Rings.Of(em, c2).Kept, "a sua e a de quem se foi");
            Assert.AreEqual(0, Ground(em, Item.Jewel));
            // Sem ninguém: no chão, como joia.
            Defense.Die(em, c2, "de febre");
            Assert.AreEqual(2, Ground(em, Item.Jewel), "nenhuma aliança some");
        }

        // ------------------------------------------------------------------ o troféu

        [Test]
        public void TheAntlerTrophy_HangsOnAWall_IsBuiltByHand_AndFallsWithTheWall()
        {
            using var hall = new Hall("Galhada");
            EntityManager em = hall.Em;
            for (int x = 36; x <= 41; x++)
            for (int y = 0; y <= 5; y++)
                VoxelWorldBootstrap.RequestEdit(em, new int3(x, Floor + y, 28), BlockIds.Planks);
            hall.Tick(2);
            byte facing = WallPieces.Facing(new int3(0, 0, -1)); // a face da parede virada para o −z
            var at = new int3(39, Floor + 1, 27);
            Assert.AreEqual(PlaceError.NeedsWall, MechanicsApi.CanPlace(em, PartKind.AntlerTrophy, new int3(26, Floor + 1, 22), 0), "no meio do salão, não");
            Assert.AreEqual(PlaceError.NeedsWall, MechanicsApi.CanPlace(em, PartKind.AntlerTrophy, at, 0), "virada de costas para o ar, não");
            Assert.AreEqual(PlaceError.TooHigh, MechanicsApi.CanPlace(em, PartKind.AntlerTrophy, at + new int3(0, 3, 0), facing), "alto demais para alcançar");
            foreach (int3 n in new[] { new int3(1, 0, 0), new int3(-1, 0, 0), new int3(0, 0, 1), new int3(0, 0, -1) })
                Assert.AreEqual(-n, Directions.RotateOffset(new int3(0, 0, -1), WallPieces.Facing(n)), "as costas na parede");
            Assert.AreEqual(4f, PartCatalog.Beauty(PartKind.AntlerTrophy));

            hall.Stock(Item.WhiteAntler, 1);
            hall.Stock(Item.Log, 1);
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(em, PartKind.AntlerTrophy, at, facing, out Entity trophy, built: false));
            Assert.AreEqual(1, hall.InStock(Item.WhiteAntler));
            hall.Villager(new int3(30, Floor, 20));
            Assert.IsTrue(hall.Until(() => MechanicsSystem.IsBuilt(em, trophy)), "alguém pendura");
            Assert.AreEqual(0, hall.Everywhere(Item.WhiteAntler));
            Assert.AreEqual(0, hall.Everywhere(Item.Log));

            string json = JsonUtility.ToJson(GameSave.Capture(em));
            StringAssert.Contains("\"kind\":65", json, "vai no save, com o número dela");
            // A parede sai: a galhada e a tora caem.
            VoxelWorldBootstrap.RequestEdit(em, new int3(39, Floor + 1, 28), BlockIds.Air);
            hall.Tick(20);
            Assert.IsFalse(em.Exists(trophy));
            Assert.AreEqual(1, hall.Everywhere(Item.WhiteAntler));
            Assert.AreEqual(1, hall.Everywhere(Item.Log));
        }

        [Test]
        public void TheShrinesNumber_StaysReserved()
        {
            Assert.AreEqual(25, (int)PartKind.VillageHearth);
            Assert.AreEqual(27, (int)PartKind.LampPost);
            Assert.IsFalse(System.Enum.IsDefined(typeof(PartKind), (byte)26), "o número do santuário não volta");
        }
    }
}
