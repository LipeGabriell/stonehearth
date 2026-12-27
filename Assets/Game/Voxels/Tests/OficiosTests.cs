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
    /// <summary>
    /// Lote 1 de specs/MECANICAS-APROVADAS-ASTRA.md (Ofícios e fabricação): os cinco níveis,
    /// a qualidade separada do material, a autoria da peça e o pedido Automático ou de um artesão.
    /// Num salão cavado na rocha (x 16..47, z 16..31, y -124..-113), como os da alquimia.
    /// </summary>
    public class OficiosTests
    {
        const int Floor = -124;
        static readonly int3 HallMin = new int3(16, Floor, 16);
        static readonly int3 HallMax = new int3(47, -113, 31);
        const float Dt = 0.25f;

        sealed class Hall : System.IDisposable
        {
            public readonly Unity.Entities.World World;
            public EntityManager Em => World.EntityManager;
            readonly SystemHandle _streaming, _edit;
            readonly ConstructionSystem _construction;
            readonly StockSystem _stock;
            public readonly VillagerSystem Villagers;
            readonly MechanicsSystem _mechanics;
            public Entity Pile;

            public Hall(string name)
            {
                World = new Unity.Entities.World(name);
                World.CreateSystem<BlockRegistrySystem>();
                _streaming = World.CreateSystem<SubchunkStreamingSystem>();
                _construction = World.CreateSystemManaged<ConstructionSystem>();
                _stock = World.CreateSystemManaged<StockSystem>();
                Villagers = World.CreateSystemManaged<VillagerSystem>();
                _edit = World.CreateSystem<VoxelEditSystem>();
                _mechanics = World.CreateSystemManaged<MechanicsSystem>();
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
                Pile = StockpileOps.Create(Em, new int3(17, Floor, 17), new int2(6, 4));
                Em.SetComponentData(colony, new WorldTime { Seconds = 2 * (double)WorldTime.DayLength + 10f * WorldTime.DayLength / 24f });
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
                }
            }

            public void Stock(Item item, int count) => StockpileOps.Deposit(Em.GetBuffer<StockpileSlot>(Pile), item, count);
            public int InStock(Item item) => StockpileOps.Count(Em.GetBuffer<StockpileSlot>(Pile), item);
            public double Now => Em.GetComponentData<WorldTime>(Colony.Ensure(Em)).Seconds;

            public Entity Villager(int3 feet, Profession p = Profession.Worker, string name = "Teste") => ColonySetup.SpawnVillager(Em, name, feet, p, 7);

            public void SetXp(Entity v, int xp)
            {
                Villager who = Em.GetComponentData<Villager>(v);
                who.Experience = xp;
                Em.SetComponentData(v, who);
            }

            public void Rest(Entity v)
            {
                if (!Em.Exists(v)) return;
                VillagerNeeds n = Em.GetComponentData<VillagerNeeds>(v);
                n.Food = 1f;
                n.Energy = 1f;
                Em.SetComponentData(v, n);
            }

            /// <summary>Itens no chão, nas mãos e no estoque.</summary>
            public int Anywhere(Item item)
            {
                int n = InStock(item);
                using var q = Em.CreateEntityQuery(typeof(GroundItem));
                using var all = q.ToComponentDataArray<GroundItem>(Allocator.Temp);
                foreach (GroundItem g in all) if (g.Item == item) n += g.Count;
                using var vq = Em.CreateEntityQuery(typeof(Carrying));
                using var hands = vq.ToComponentDataArray<Carrying>(Allocator.Temp);
                foreach (Carrying c in hands) if (c.Item == item) n += c.Count;
                return n;
            }

            public void Dispose() { if (World.IsCreated) World.Dispose(); }
        }

        static int RecipeOf(Item out_) => System.Array.FindIndex(Recipes.All, r => r.Out == out_);

        // ------------------------------------------------------------------ A · cinco níveis

        [Test]
        public void FiveLevels_ForEveryTrade_ByAccumulatedExperience()
        {
            int[] at = { 0, 200, 600, 1500, 3500 };
            string[] names = { "aprendiz", "praticante", "experiente", "especialista", "mestre" };
            for (int level = 0; level < TradeLevels.Count; level++)
            {
                Assert.AreEqual(at[level], TradeLevels.XpAt(level));
                Assert.AreEqual(level, Professions.Level(at[level]), $"{names[level]} começa em {at[level]}");
                if (level > 0) Assert.AreEqual(level - 1, Professions.Level(at[level] - 1), "um ponto antes é o nível de baixo");
                Assert.AreEqual(names[level], TradeLevels.Name(level));
                Assert.AreEqual(level + 1 < TradeLevels.Count ? at[level + 1] : 0, TradeLevels.Next(at[level]));
            }
            Assert.AreEqual(TradeLevels.Master, Professions.Level(60000), "não passa do Mestre");
        }

        [Test]
        public void SwitchingTrade_KeepsTheExperienceOfEachTrade_AndTheLevelComesFromIt()
        {
            var v = new Hearth.Village.Villager { Profession = Profession.Smith, Experience = 1600 };
            var kept = new TradeExperience();
            TradeExperience.Switch(ref v, ref kept, Profession.Guard);
            Assert.AreEqual(0, v.Experience, "começa do zero no ofício novo");
            Assert.AreEqual(TradeLevels.Apprentice, Professions.Level(v.Experience));
            v.Experience = 3600;
            TradeExperience.Switch(ref v, ref kept, Profession.Smith);
            Assert.AreEqual(1600, v.Experience, "a forja volta com o que tinha");
            Assert.AreEqual(TradeLevels.Specialist, Professions.Level(v.Experience));
            Assert.AreEqual(3600, kept.Get(Profession.Guard), "e o que ganhou de guarda fica guardado");
            Assert.AreEqual(TradeLevels.Master, Professions.Level(kept.Get(Profession.Guard)));
        }

        [Test]
        public void MilitaryAndCivilTrades_GoThroughTheFiveLevels_WithTheBenefitsOfBefore()
        {
            // Promoções: os limiares de antes (200 e 600), com o nome novo.
            var guard = new Hearth.Village.Villager { Profession = Profession.Guard, Experience = 599 };
            StringAssert.Contains("guarda experiente", Professions.Requirement(Profession.Knight, guard, default));
            guard.Experience = 600;
            Assert.IsNull(Professions.Requirement(Profession.Knight, guard, default), "cavaleiro: guarda Experiente");
            var farmer = new Hearth.Village.Villager { Profession = Profession.Farmer, Experience = 199 };
            StringAssert.Contains("praticante", Professions.Requirement(Profession.Cook, farmer, default));
            farmer.Experience = 200;
            Assert.IsNull(Professions.Requirement(Profession.Cook, farmer, default), "cozinheiro: fazendeiro Praticante");
            Assert.IsFalse(Professions.BetterWeapon(Profession.Archer, TradeLevels.ExperiencedAt - 1, out _));
            Assert.IsTrue(Professions.BetterWeapon(Profession.Archer, TradeLevels.ExperiencedAt, out _), "a besta do arqueiro Experiente");

            // Degraus que já existiam: nunca baixam e o Mestre fica no melhor de antes.
            // Decisão de 22/12: Especialista e Mestre um e dois degraus acima do Experiente.
            int[] engineer = { 0, 1, 2, 3, 4 };
            int[] militia = { 0, 1, 2, 3, 4 };
            int[] handling = { 0, 1, 2, 3, 4 };
            float[] work = { 1f, 1f, 1f, 1f + TradeLevels.WorkStep, 1f + 2f * TradeLevels.WorkStep };
            for (int level = 0; level < TradeLevels.Count; level++)
            {
                int xp = TradeLevels.XpAt(level);
                Assert.AreEqual(engineer[level], EngineerRules.Rank(xp), $"engenheiro {TradeLevels.Name(level)}");
                Assert.AreEqual(militia[level], Militia.Rank(xp), $"milícia {TradeLevels.Name(level)}");
                Assert.AreEqual(handling[level], TradeLevels.Handling(xp));
                Assert.AreEqual(handling[level], TradeLevels.Archery(xp), "o alcance do arqueiro na balista");
                foreach (Profession p in new[] { Profession.Guard, Profession.Archer, Profession.Knight, Profession.Farmer, Profession.Worker, Profession.Trapper, Profession.Shepherd, Profession.Healer, Profession.Mason })
                    Assert.AreEqual(work[level], TradeLevels.WorkFactor(p, xp), 1e-6f, $"{Professions.Name(p)} {TradeLevels.Name(level)}: o fator de trabalho geral");
                foreach (Profession p in new[] { Profession.Carpenter, Profession.Smith, Profession.Cook, Profession.Weaver, Profession.Tanner, Profession.Alchemist, Profession.Engineer })
                    Assert.AreEqual(1f, TradeLevels.WorkFactor(p, xp), "quem fabrica tem a qualidade, e o engenheiro a tabela dele");
                Assert.AreEqual(math.min(2, level), TradeLevels.Furniture(level), "os móveis seguem a regra de antes");
            }
            // A receita que pedia a faixa 2 pede Experiente; a que pedia a 1, Praticante.
            Assert.AreEqual(TradeLevels.Experienced, Recipes.All[RecipeOf(Item.Sword)].MinLevel);
            Assert.AreEqual(TradeLevels.Practitioner, Recipes.All[RecipeOf(Item.IronPickaxe)].MinLevel);
        }

        [Test]
        public void TheGuardsExperience_FromTheMilitia_ClimbsTheLevels()
        {
            using var hall = new Hall("Milícia");
            EntityManager em = hall.Em;
            Entity v = hall.Villager(new int3(30, Floor, 24));
            int[] ranks = new int[TradeLevels.Count];
            for (int level = 1; level < TradeLevels.Count; level++)
            {
                int need = TradeLevels.XpAt(level) - Militia.GuardExperience(em, v);
                Militia.Practise(em, v, need / MilitiaRules.PracticePerSecond + 0.01f, Entity.Null);
                Assert.AreEqual(level, Professions.Level(Militia.GuardExperience(em, v)), $"guarda {TradeLevels.Name(level)}");
                ranks[level] = Militia.Rank(Militia.GuardExperience(em, v));
            }
            for (int level = 1; level < TradeLevels.Count; level++) Assert.GreaterOrEqual(ranks[level], ranks[level - 1]);
        }

        [Test]
        public void TheLevels_SurviveSavingAndLoading()
        {
            string json;
            int id;
            using (var hall = new Hall("Níveis antes"))
            {
                EntityManager em = hall.Em;
                Entity v = hall.Villager(new int3(30, Floor, 24), Profession.Smith, "Brita");
                id = em.GetComponentData<Hearth.Village.Villager>(v).Id;
                hall.SetXp(v, 3600);
                TradeExperience kept = em.GetComponentData<TradeExperience>(v);
                kept.Set(Profession.Guard, 1500);
                kept.Set(Profession.Carpenter, 250);
                em.SetComponentData(v, kept);
                json = JsonUtility.ToJson(GameSave.Capture(em));
            }
            using var after = new Hall("Níveis depois");
            GameSave.RestoreColony(after.Em, JsonUtility.FromJson<GameSave.ColonyDto>(json));
            Entity back = ColonyLog.Find(after.Em, id);
            Assert.AreNotEqual(Entity.Null, back);
            Hearth.Village.Villager who = after.Em.GetComponentData<Hearth.Village.Villager>(back);
            Assert.AreEqual(Profession.Smith, who.Profession);
            Assert.AreEqual(TradeLevels.Master, Professions.Level(who.Experience));
            TradeExperience restored = after.Em.GetComponentData<TradeExperience>(back);
            Assert.AreEqual(TradeLevels.Specialist, Professions.Level(restored.Get(Profession.Guard)));
            Assert.AreEqual(TradeLevels.Practitioner, Professions.Level(restored.Get(Profession.Carpenter)));
        }

        // ------------------------------------------------------------------ B · qualidade

        [Test]
        public void TheQualityRolled_FollowsTheTableOfEachLevel_AndIsNeverLegendary()
        {
            float[,] table = { { .95f, .05f, 0f, 0f }, { .80f, .18f, .02f, 0f }, { .60f, .30f, .09f, .01f }, { .40f, .35f, .22f, .03f }, { .20f, .40f, .32f, .08f } };
            const int Rolls = 40000;
            for (int level = 0; level < TradeLevels.Count; level++)
            {
                var counts = new int[CraftQualities.Count];
                var countsHash = new int[CraftQualities.Count];
                var random = new Unity.Mathematics.Random(0x51A7u + (uint)level);
                for (int i = 0; i < Rolls; i++)
                {
                    counts[(int)CraftQualities.Roll(level, random.NextFloat())]++;
                    // O sorteio de verdade: hash de quem fez, do dia e da peça.
                    countsHash[(int)CraftQualities.Roll(level, CraftQualities.RollOf(1 + i % 37, 1 + i / 37 % 50, i))]++;
                }
                Assert.AreEqual(0, counts[(int)CraftQuality.Legendary], "lendária não sai da fabricação");
                Assert.AreEqual(0, countsHash[(int)CraftQuality.Legendary]);
                for (int q = 0; q < 4; q++)
                {
                    Assert.AreEqual(table[level, q], CraftQualities.Chance(level, (CraftQuality)q), 1e-6f, "a tabela");
                    Assert.AreEqual(table[level, q], counts[q] / (float)Rolls, 0.01f, $"{TradeLevels.Name(level)} · {CraftQualities.Name((CraftQuality)q)}");
                    Assert.AreEqual(table[level, q], countsHash[q] / (float)Rolls, 0.012f, $"(hash) {TradeLevels.Name(level)} · {CraftQualities.Name((CraftQuality)q)}");
                }
            }
            Assert.AreEqual(0f, CraftQualities.Chance(TradeLevels.Master, CraftQuality.Legendary));
        }

        [Test]
        public void QualityIsForGearPotionsAndMeals_NotForMaterialsNorFurniture()
        {
            Assert.IsTrue(CraftQualities.Applies(Recipes.All[RecipeOf(Item.Sword)]), "uma espada de ferro pode ser épica");
            Assert.IsTrue(CraftQualities.Applies(Recipes.All[RecipeOf(Item.MilitiaSpear)]), "o carpinteiro no que é equipamento");
            Assert.IsTrue(CraftQualities.Applies(Recipes.All[RecipeOf(Item.FurCoat)]), "o curtidor");
            Assert.IsTrue(CraftQualities.Applies(Recipes.All[RecipeOf(Item.Sling)]), "o tecelão");
            Assert.IsTrue(CraftQualities.Applies(Recipes.All[RecipeOf(Item.HealingPotion)]), "o alquimista");
            Assert.IsTrue(CraftQualities.Applies(Recipes.All[RecipeOf(Item.Bread)]), "o cozinheiro");
            Assert.IsFalse(CraftQualities.Applies(Recipes.All[RecipeOf(Item.IronBar)]), "a barra é material");
            Assert.IsFalse(CraftQualities.Applies(Recipes.All[RecipeOf(Item.Table)]), "os móveis seguem a regra de antes");
            Assert.IsFalse(CraftQualities.Applies(Recipes.All[RecipeOf(Item.Cloth)]));
            Assert.IsTrue(CraftQualities.Notable(Item.Sword, CraftQuality.Common), "equipamento guarda autoria mesmo comum");
            Assert.IsFalse(CraftQualities.Notable(Item.Bread, CraftQuality.Common), "pão comum é só contagem");
            Assert.IsTrue(CraftQualities.Notable(Item.Bread, CraftQuality.Uncommon));
            // O efeito é um multiplicador sobre o que o item já dá, crescente.
            for (int q = 1; q < CraftQualities.Count; q++)
            {
                Assert.Greater(CraftQualities.Effect((CraftQuality)q), CraftQualities.Effect((CraftQuality)(q - 1)));
                Assert.Greater(CraftQualities.Price((CraftQuality)q), CraftQualities.Price((CraftQuality)(q - 1)));
            }
            Assert.AreEqual(1f, CraftQualities.Effect(CraftQuality.Common));
        }

        /// <summary>Um carpinteiro com bancada faz lanças de milícia: cada uma vira peça com autoria no estoque da vila.</summary>
        static Entity Carpenter(Hall hall, int xp, string name = "Brita")
        {
            EntityManager em = hall.Em;
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(em, PartKind.Workbench, new int3(30, Floor, 24), 0, out _, built: true, check: false));
            Entity v = hall.Villager(new int3(26, Floor, 24), Profession.Carpenter, name);
            hall.SetXp(v, xp);
            Hearth.Village.Villager who = em.GetComponentData<Hearth.Village.Villager>(v);
            WorkRules.SetOwn(ref who, WorkKind.Chop, false);
            WorkRules.SetOwn(ref who, WorkKind.Mine, false);
            em.SetComponentData(v, who);
            return v;
        }

        static void MakeSpears(Hall hall, Entity carpenter, int n, Entity also = default)
        {
            EntityManager em = hall.Em;
            int before = hall.InStock(Item.MilitiaSpear);
            hall.Stock(Item.Log, n * Recipes.All[Recipes.Making(Item.MilitiaSpear)].N1);
            ProductionApi.AddOrder(em, RecipeOf(Item.MilitiaSpear), OrderMode.Once, n);
            for (int i = 0; i < 6000 && hall.InStock(Item.MilitiaSpear) < before + n; i++)
            {
                hall.Rest(carpenter);
                if (also != Entity.Null) hall.Rest(also);
                hall.Tick();
            }
            Assert.AreEqual(before + n, hall.InStock(Item.MilitiaSpear), "as lanças no estoque");
        }

        /// <summary>Em todas as pilhas (depois do save, as pilhas são as do save).</summary>
        static int InPiles(EntityManager em, Item item)
        {
            int n = 0;
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<Stockpile>(), ComponentType.ReadOnly<StockpileSlot>());
            using var piles = q.ToEntityArray(Allocator.Temp);
            foreach (Entity p in piles) n += StockpileOps.Count(em.GetBuffer<StockpileSlot>(p, true), item);
            return n;
        }

        static int AllRecords(EntityManager em, Item item)
        {
            int n = 0;
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<Piece>());
            using var holders = q.ToEntityArray(Allocator.Temp);
            foreach (Entity h in holders) n += Pieces.Count(em, h, item);
            return n;
        }

        static void AssertNoHolderOverflows(EntityManager em, Item item, string when)
        {
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<Piece>());
            using var holders = q.ToEntityArray(Allocator.Temp);
            foreach (Entity h in holders)
                Assert.LessOrEqual(Pieces.Count(em, h, item), Pieces.Physical(em, h, item), $"{when}: nenhum guardião com mais peças que unidades");
        }

        [Test]
        public void ACraftedPiece_GetsItsQualityAndItsMaker_InTheVillageStock()
        {
            using var hall = new Hall("Peças");
            EntityManager em = hall.Em;
            Entity carpenter = Carpenter(hall, TradeLevels.MasterAt);
            MakeSpears(hall, carpenter, 3);
            Entity village = Settlements.Village(em);
            Assert.AreEqual(3, Pieces.Count(em, village, Item.MilitiaSpear), "equipamento: toda peça vira registro");
            int id = em.GetComponentData<Hearth.Village.Villager>(carpenter).Id;
            foreach (Piece p in Pieces.Of(em, village))
            {
                Assert.AreEqual(Item.MilitiaSpear, p.Item);
                Assert.AreEqual("Brita", p.MakerName.ToString());
                Assert.AreEqual(id, p.MakerId);
                Assert.AreEqual(TradeLevels.Master, p.MakerLevel, "o nível de quem fez, na hora");
                Assert.AreEqual(Profession.Carpenter, p.MakerTrade);
                Assert.AreNotEqual(CraftQuality.Legendary, p.Quality);
                Assert.AreEqual(p.Quality == CraftQuality.Epic ? 1 : 0, p.Signed, "a assinatura do mestre só na épica");
            }
            AssertNoHolderOverflows(em, Item.MilitiaSpear, "depois de fazer");
        }

        [Test]
        public void NoPieceIsDuplicatedNorLost_FromTheBenchToTheCartToTheBuyer_ThroughASave()
        {
            string json;
            int cartId;
            using (var hall = new Hall("Sem duplicar"))
            {
                EntityManager em = hall.Em;
                Entity carpenter = Carpenter(hall, TradeLevels.SpecialistAt);
                MakeSpears(hall, carpenter, 4);
                Entity village = Settlements.Village(em);
                Assert.AreEqual(4, Pieces.Count(em, village, Item.MilitiaSpear), "produzir → guardar");
                // Carregar na carroça: 3 saem do estoque da vila (como a entrega a um vizinho).
                Entity cart = Hearth.Village.Carts.Make(em, new int3(40, Floor, 28));
                cartId = em.GetComponentData<Cart>(cart).Id;
                Assert.IsTrue(Trade.TakeFromStock(em, Item.MilitiaSpear, 3));
                Hearth.Village.Carts.Put(em, cart, Item.MilitiaSpear, 3);
                Assert.AreEqual(1, Pieces.Count(em, village, Item.MilitiaSpear), "a que ficou");
                Assert.AreEqual(3, Pieces.Count(em, cart, Item.MilitiaSpear), "as que foram na carroça");
                Assert.AreEqual(4, AllRecords(em, Item.MilitiaSpear));
                AssertNoHolderOverflows(em, Item.MilitiaSpear, "na carroça");
                json = JsonUtility.ToJson(GameSave.Capture(em));
            }
            using var after = new Hall("Sem duplicar, depois do save");
            EntityManager r = after.Em;
            GameSave.RestoreColony(r, JsonUtility.FromJson<GameSave.ColonyDto>(json));
            after.Tick();
            Entity v2 = Settlements.Village(r);
            Entity cart2 = Entity.Null;
            foreach (Entity c in Hearth.Village.Carts.All(r)) if (r.GetComponentData<Cart>(c).Id == cartId) cart2 = c;
            Assert.AreNotEqual(Entity.Null, cart2, "a carroça volta");
            Assert.AreEqual(1, Pieces.Count(r, v2, Item.MilitiaSpear), "salvar/carregar: a da vila");
            Assert.AreEqual(3, Pieces.Count(r, cart2, Item.MilitiaSpear), "e as da carroça");
            foreach (Piece p in Pieces.Of(r, cart2)) Assert.AreEqual("Brita", p.MakerName.ToString(), "com a autoria");
            // Entregar: o comprador fica com 2 (saem da carga com as peças) e o resto volta à vila.
            Assert.AreEqual(2, Hearth.Village.Carts.Take(r, cart2, Item.MilitiaSpear, 2));
            Assert.AreEqual(1, Pieces.Count(r, cart2, Item.MilitiaSpear), "vendidas, as peças vão com elas");
            Hearth.Village.Carts.Unload(r, cart2, new int3(40, Floor, 28));
            Assert.AreEqual(0, Pieces.Count(r, cart2, Item.MilitiaSpear));
            Assert.AreEqual(2, Pieces.Count(r, v2, Item.MilitiaSpear), "a que voltou desce para a vila");
            after.Tick(40);
            Assert.AreEqual(2, after.Anywhere(Item.MilitiaSpear) - after.InStock(Item.MilitiaSpear) + InPiles(r, Item.MilitiaSpear),
                "as 2 que ficaram na vila (pilha, chão ou mãos)");
            Assert.AreEqual(2, Pieces.Physical(r, v2, Item.MilitiaSpear));
            Assert.AreEqual(0, Pieces.Reconcile(r), "nada sobra para a conferência do dia");
            Assert.AreEqual(2, AllRecords(r, Item.MilitiaSpear), "4 feitas − 2 vendidas");
            AssertNoHolderOverflows(r, Item.MilitiaSpear, "no fim");
        }

        [Test]
        public void ThePieceInUse_ImprovesWhatTheItemGives()
        {
            using var hall = new Hall("Efeito");
            EntityManager em = hall.Em;
            Entity village = Settlements.Village(em);
            var maker = new Hearth.Village.Villager { Id = 77, Profession = Profession.Smith, Experience = TradeLevels.MasterAt };
            maker.Name = "Brita";
            // A arma épica de quem luta.
            Entity guard = hall.Villager(new int3(30, Floor, 24), Profession.Guard);
            hall.Stock(Item.Sword, 1);
            Pieces.Add(em, village, Pieces.Made(maker, Item.Sword, CraftQuality.Epic));
            Hearth.Village.Villager g = em.GetComponentData<Hearth.Village.Villager>(guard);
            g.IronSword = true;
            em.SetComponentData(guard, g);
            Assert.IsTrue(Trade.TakeFromStock(em, Item.Sword, 1));
            Pieces.Equip(em, guard, Item.Sword);
            Assert.AreEqual(1, Pieces.Count(em, guard, Item.Sword), "a espada vai com ele");
            Assert.AreEqual(0, Pieces.Count(em, village, Item.Sword));
            Assert.AreEqual(CraftQualities.Effect(CraftQuality.Epic), Pieces.GearFactor(em, guard, weapon: true), 1e-6f);
            Assert.AreEqual(1f, Pieces.GearFactor(em, guard, weapon: false), "sem armadura de qualidade");
            // A poção rara dura mais.
            hall.Stock(Item.SightElixir, 1);
            Pieces.Add(em, village, Pieces.Made(maker, Item.SightElixir, CraftQuality.Rare));
            double t0 = hall.Now;
            Alchemy.Apply(em, guard, Potion.Sight, t0, new int3(30, Floor, 24));
            Assert.AreEqual(t0 + CraftQualities.Effect(CraftQuality.Rare) * AlchemyRules.SightDays * WorldTime.DayLength,
                em.GetComponentData<PotionEffect>(guard).Until, 1.0, "duração × 1,2");
            Assert.AreEqual(0, Pieces.Count(em, village, Item.SightElixir), "a dose usada sai");
            // Vender ao mercador: a peça melhor sai primeiro e vale mais.
            Assert.Greater(CraftQualities.Price(CraftQuality.Epic), CraftQualities.Price(CraftQuality.Common));
        }

        // ------------------------------------------------------------------ C · autoria

        [Test]
        public void TheAuthorship_StaysReadable_AfterTheMakersDeath_AfterPassingHands_AndAfterASave()
        {
            string json;
            int wearerId;
            using (var hall = new Hall("Autoria"))
            {
                EntityManager em = hall.Em;
                Entity carpenter = Carpenter(hall, TradeLevels.ExperiencedAt, "Iara");
                MakeSpears(hall, carpenter, 1);
                Entity village = Settlements.Village(em);
                Piece made = Pieces.Of(em, village)[0];
                Assert.AreEqual(TradeLevels.Experienced, made.MakerLevel);
                // Quem fez morre: a peça continua dizendo quem a fez e com que nível.
                Defense.Die(em, carpenter, "de velhice");
                Assert.IsFalse(em.Exists(carpenter));
                Piece after = Pieces.Of(em, village)[0];
                Assert.AreEqual("Iara", after.MakerName.ToString());
                Assert.AreEqual(TradeLevels.Experienced, after.MakerLevel);
                StringAssert.Contains("obra de Iara, carpinteiro experiente", Pieces.Describe(after));
            // Toda épica é assinada por quem a fez, mesmo de um aprendiz (decisão de 22/12).
            var apprentice = new Hearth.Village.Villager { Id = 502, Profession = Profession.Carpenter, Experience = 0 };
            apprentice.Name = "Tito";
            Assert.AreEqual(1, Pieces.Made(apprentice, Item.Bow, CraftQuality.Epic).Signed, "épica de um aprendiz: assinada");
            Assert.AreEqual(0, Pieces.Made(apprentice, Item.Bow, CraftQuality.Rare).Signed, "rara: sem assinatura");
            StringAssert.Contains("com assinatura", Pieces.Describe(Pieces.Made(apprentice, Item.Bow, CraftQuality.Epic)));

                // Passa de mão: um machado de ferro épico de uma Mestre vai com quem o usa.
                var smith = new Hearth.Village.Villager { Id = 501, Profession = Profession.Smith, Experience = TradeLevels.MasterAt };
                smith.Name = "Brita";
                hall.Stock(Item.IronAxe, 1);
                Pieces.Add(em, village, Pieces.Made(smith, Item.IronAxe, CraftQuality.Epic));
                Entity wearer = hall.Villager(new int3(36, Floor, 26), Profession.Worker, "Tito");
                wearerId = em.GetComponentData<Hearth.Village.Villager>(wearer).Id;
                Assert.IsTrue(Trade.TakeFromStock(em, Item.IronAxe, 1));
                ToolGrade tools = em.GetComponentData<ToolGrade>(wearer);
                tools.IronAxe = true;
                em.SetComponentData(wearer, tools);
                Pieces.Equip(em, wearer, Item.IronAxe);
                Assert.AreEqual(1, Pieces.Count(em, wearer, Item.IronAxe));
                Piece axe = Pieces.Of(em, wearer)[0];
                Assert.AreEqual(1, axe.Signed, "a épica de um Mestre leva a assinatura");
                json = JsonUtility.ToJson(GameSave.Capture(em));
            }
            using var loaded = new Hall("Autoria, depois do save");
            EntityManager r = loaded.Em;
            GameSave.RestoreColony(r, JsonUtility.FromJson<GameSave.ColonyDto>(json));
            Piece spear = default;
            foreach (Piece p in Pieces.Of(r, Settlements.Village(r))) if (p.Item == Item.MilitiaSpear) spear = p;
            Assert.AreEqual("Iara", spear.MakerName.ToString(), "a autoria de quem já morreu volta do save");
            Assert.AreEqual(TradeLevels.Experienced, spear.MakerLevel);
            Assert.AreEqual(Profession.Carpenter, spear.MakerTrade);
            Entity tito = ColonyLog.Find(r, wearerId);
            Assert.AreNotEqual(Entity.Null, tito);
            List<Piece> worn = Pieces.Of(r, tito);
            Assert.AreEqual(1, worn.Count, "o machado continua com quem o usa");
            Assert.AreEqual(CraftQuality.Epic, worn[0].Quality);
            Assert.AreEqual("Brita", worn[0].MakerName.ToString());
            Assert.AreEqual(TradeLevels.Master, worn[0].MakerLevel);
            Assert.AreEqual(1, worn[0].Signed);
        }

        // ------------------------------------------------------------------ D · pedido Automático ou de um artesão

        static bool Logged(EntityManager em, string text)
        {
            foreach (ColonyMessage m in em.GetBuffer<ColonyMessage>(Colony.Ensure(em))) if (m.Text.ToString().Contains(text)) return true;
            return false;
        }

        /// <summary>Duas bancadas e dois carpinteiros: Ana, aprendiz; Brita, mestre.</summary>
        static (Entity ana, Entity brita) TwoCarpenters(Hall hall)
        {
            EntityManager em = hall.Em;
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(em, PartKind.Workbench, new int3(30, Floor, 24), 0, out _, built: true, check: false));
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(em, PartKind.Workbench, new int3(30, Floor, 19), 0, out _, built: true, check: false));
            Entity ana = hall.Villager(new int3(26, Floor, 24), Profession.Carpenter, "Ana");
            Entity brita = hall.Villager(new int3(26, Floor, 20), Profession.Carpenter, "Brita");
            hall.SetXp(brita, TradeLevels.MasterAt);
            foreach (Entity v in new[] { ana, brita })
            {
                Hearth.Village.Villager who = em.GetComponentData<Hearth.Village.Villager>(v);
                WorkRules.SetOwn(ref who, WorkKind.Chop, false);
                WorkRules.SetOwn(ref who, WorkKind.Mine, false);
                em.SetComponentData(v, who);
            }
            return (ana, brita);
        }

        static int MadeBy(EntityManager em, string name, Item item)
        {
            int n = 0;
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<Piece>());
            using var holders = q.ToEntityArray(Allocator.Temp);
            foreach (Entity h in holders)
                foreach (Piece p in em.GetBuffer<Piece>(h, true)) if (p.Item == item && p.MakerName.ToString() == name) n += p.Count;
            return n;
        }

        [Test]
        public void AReservedOrder_IsMadeOnlyByTheChosen_AndAnAutomaticOneByWhoeverIsAble()
        {
            using var hall = new Hall("Pedido reservado");
            EntityManager em = hall.Em;
            (Entity ana, Entity brita) = TwoCarpenters(hall);
            hall.Stock(Item.Log, 8);
            Entity order = ProductionApi.AddOrder(em, RecipeOf(Item.MilitiaSpear), OrderMode.Once, 3);
            OrderArtisans.Reserve(em, order, em.GetComponentData<Hearth.Village.Villager>(ana).Id);
            Assert.AreEqual("Ana", em.GetComponentData<ProductionOrder>(order).ArtisanName.ToString());
            for (int i = 0; i < 6000 && !em.GetComponentData<ProductionOrder>(order).Finished; i++) { hall.Rest(ana); hall.Rest(brita); hall.Tick(); }
            Assert.IsTrue(em.GetComponentData<ProductionOrder>(order).Finished, em.GetComponentData<ProductionOrder>(order).Blocked.ToString());
            Assert.AreEqual(3, MadeBy(em, "Ana", Item.MilitiaSpear), "só a escolhida fez (mesmo com a mestre livre ao lado)");
            Assert.AreEqual(0, MadeBy(em, "Brita", Item.MilitiaSpear), "a outra não pegou o pedido reservado");
            // Automático: quem estiver disponível e apto.
            Entity auto = ProductionApi.AddOrder(em, RecipeOf(Item.MilitiaSpear), OrderMode.Once, 4);
            for (int i = 0; i < 8000 && !em.GetComponentData<ProductionOrder>(auto).Finished; i++) { hall.Rest(ana); hall.Rest(brita); hall.Tick(); }
            Assert.IsTrue(em.GetComponentData<ProductionOrder>(auto).Finished);
            Assert.AreEqual(7, MadeBy(em, "Ana", Item.MilitiaSpear) + MadeBy(em, "Brita", Item.MilitiaSpear));
        }

        [Test]
        public void WhenTheChosenCanNoLonger_TheOrderStops_WithTheReasonAndAWarning_AndNobodyTakesItOver()
        {
            using var hall = new Hall("Escolhido indisponível");
            EntityManager em = hall.Em;
            (Entity ana, Entity brita) = TwoCarpenters(hall);
            hall.Stock(Item.Log, 4);
            Entity order = ProductionApi.AddOrder(em, RecipeOf(Item.MilitiaSpear), OrderMode.Once, 2);
            OrderArtisans.Reserve(em, order, em.GetComponentData<Hearth.Village.Villager>(ana).Id);
            // Ana troca de ofício: o pedido para, com o motivo e o aviso, e a Brita não o pega.
            Hearth.Village.Villager a = em.GetComponentData<Hearth.Village.Villager>(ana);
            a.Profession = Profession.Worker;
            em.SetComponentData(ana, a);
            for (int i = 0; i < 1200; i++) { hall.Rest(ana); hall.Rest(brita); hall.Tick(); }
            ProductionOrder o = em.GetComponentData<ProductionOrder>(order);
            Assert.AreEqual(0, o.Made, "ninguém o substitui em silêncio");
            StringAssert.Contains("Ana não é mais carpinteiro", o.Blocked.ToString());
            Assert.IsTrue(Logged(em, "parado: Ana não é mais carpinteiro"), "o aviso no diário");
            // Ana morre: o motivo muda, o nome continua.
            Defense.Die(em, ana, "num acidente");
            for (int i = 0; i < 20; i++) { hall.Rest(brita); hall.Tick(); }
            StringAssert.Contains("Ana não está mais na vila", em.GetComponentData<ProductionOrder>(order).Blocked.ToString());
            Assert.AreEqual(0, em.GetComponentData<ProductionOrder>(order).Made);
            // O jogador troca à mão: agora sai.
            OrderArtisans.Reserve(em, order, em.GetComponentData<Hearth.Village.Villager>(brita).Id);
            for (int i = 0; i < 6000 && !em.GetComponentData<ProductionOrder>(order).Finished; i++) { hall.Rest(brita); hall.Tick(); }
            Assert.IsTrue(em.GetComponentData<ProductionOrder>(order).Finished);
            Assert.AreEqual(2, MadeBy(em, "Brita", Item.MilitiaSpear));
        }

        [Test]
        public void EachOrder_ShowsTheChancesOfEachAbleArtisan_TheMissingInputs_AndThePartials()
        {
            using var hall = new Hall("Chances");
            EntityManager em = hall.Em;
            (Entity ana, Entity brita) = TwoCarpenters(hall);
            Entity order = ProductionApi.AddOrder(em, RecipeOf(Item.MilitiaSpear), OrderMode.Once, 2);
            var able = OrderArtisans.Candidates(em, order);
            Assert.AreEqual(2, able.Count);
            Assert.AreEqual("Brita", able[0].Name, "do maior nível para o menor");
            Assert.AreEqual(TradeLevels.Master, able[0].Level);
            Assert.AreEqual(0.08f, able[0].Chances[(int)CraftQuality.Epic], 1e-6f);
            Assert.AreEqual(0.95f, able[1].Chances[(int)CraftQuality.Common], 1e-6f);
            // Uma receita sem qualidade (o suporte de armas): sem chances; dois insumos de 2, com 1 no estoque: "1/2".
            Entity rack = ProductionApi.AddOrder(em, RecipeOf(Item.WeaponRack), OrderMode.Once, 1);
            Assert.AreEqual(0, OrderArtisans.Candidates(em, rack)[0].Chances.Length);
            hall.Stock(Item.Log, 1);
            hall.Tick();
            var inputs = OrderArtisans.Inputs(em, rack);
            Assert.AreEqual(Item.Log, inputs[0].item);
            Assert.AreEqual(1, inputs[0].have);
            Assert.AreEqual(2, inputs[0].need, "1/2: falta, em vermelho na tela");
        }

        [Test]
        public void AReservedOrder_StaysReserved_AfterASave_WithItsOtherSettings()
        {
            string json;
            int anaId;
            using (var hall = new Hall("Reserva no save"))
            {
                EntityManager em = hall.Em;
                (Entity ana, Entity _) = TwoCarpenters(hall);
                anaId = em.GetComponentData<Hearth.Village.Villager>(ana).Id;
                Entity order = ProductionApi.AddOrder(em, RecipeOf(Item.MilitiaSpear), OrderMode.KeepStock, 5);
                OrderArtisans.Reserve(em, order, anaId);
                ProductionApi.SetUrgent(em, order, true);
                ProductionApi.SetPaused(em, order, true);
                json = JsonUtility.ToJson(GameSave.Capture(em));
            }
            using var after = new Hall("Reserva depois do save");
            EntityManager r = after.Em;
            GameSave.RestoreColony(r, JsonUtility.FromJson<GameSave.ColonyDto>(json));
            using var q = r.CreateEntityQuery(typeof(ProductionOrder));
            using var orders = q.ToComponentDataArray<ProductionOrder>(Allocator.Temp);
            Assert.AreEqual(1, orders.Length);
            ProductionOrder o = orders[0];
            Assert.AreEqual(anaId, o.ArtisanId, "continua reservado");
            Assert.AreEqual("Ana", o.ArtisanName.ToString());
            Assert.AreEqual(Profession.Carpenter, Recipes.All[o.Recipe].Profession, "na oficina do carpinteiro");
            Assert.AreEqual(OrderMode.KeepStock, o.Mode);
            Assert.AreEqual(5, o.Amount);
            Assert.IsTrue(o.Urgent && o.Paused);
        }

        // ------------------------------------------------------------------ caminhos ligados (lacunas fechadas)

        static Hearth.Village.Villager Maker(string name = "Brita", Profession trade = Profession.Carpenter)
        {
            var maker = new Hearth.Village.Villager { Id = 900, Profession = trade, Experience = TradeLevels.MasterAt };
            maker.Name = name;
            return maker;
        }

        static Entity StallStore(Hall hall, out Entity stall)
        {
            EntityManager em = hall.Em;
            Entity colony = Colony.Ensure(em);
            if (!em.HasComponent<ColonyBanner>(colony)) em.AddComponentData(colony, new ColonyBanner { Cell = new int3(30, Floor, 24) });
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(em, PartKind.MarketStall, new int3(40, Floor, 26), 0, out stall, built: true));
            hall.Tick();
            using var q = em.CreateEntityQuery(typeof(Stockpile));
            using var piles = q.ToEntityArray(Allocator.Temp);
            foreach (Entity p in piles) if (em.GetComponentData<Stockpile>(p).Container == stall) return p;
            Assert.Fail("a barraca sem prateleira");
            return Entity.Null;
        }

        [Test]
        public void TheStall_SellsTheBestPieceFirst_AtTheQualitysPrice()
        {
            int Sell(bool epic, out int left, out CraftQuality kept)
            {
                using var hall = new Hall(epic ? "Barraca épica" : "Barraca comum");
                EntityManager em = hall.Em;
                Entity store = StallStore(hall, out _);
                Entity village = Settlements.Village(em);
                StockpileOps.Deposit(em.GetBuffer<StockpileSlot>(store), Item.MilitiaSpear, 1);
                hall.Stock(Item.MilitiaSpear, 1);
                if (epic)
                {
                    Pieces.Add(em, village, Pieces.Made(Maker(), Item.MilitiaSpear, CraftQuality.Common));
                    Pieces.Add(em, village, Pieces.Made(Maker(), Item.MilitiaSpear, CraftQuality.Epic));
                }
                hall.Tick();
                int paid = Travellers.Buy(em, store, out _);
                left = Pieces.Count(em, village, Item.MilitiaSpear);
                kept = left > 0 ? Pieces.Of(em, village)[0].Quality : CraftQuality.Common;
                Assert.AreEqual(0, Pieces.Reconcile(em), "a conferência do dia não tem o que apagar");
                return paid;
            }
            int plain = Sell(false, out _, out _);
            int fine = Sell(true, out int left, out CraftQuality kept);
            Assert.Greater(plain, 0);
            Assert.AreEqual(1, left, "sai uma peça");
            Assert.AreEqual(CraftQuality.Common, kept, "a melhor foi vendida");
            Assert.AreEqual(math.max(1, (int)math.round(plain * CraftQualities.Price(CraftQuality.Epic))), fine, "pelo preço da qualidade");
        }

        static Entity CampWithOrc(Hall hall, Item item, int count)
        {
            EntityManager em = hall.Em;
            OrcCamp camp = OrcCamps.Founded(new int2(44, 30), hall.Now);
            camp.Built = true;
            camp.Center = new int3(44, Floor, 30);
            em.AddComponentData(Colony.Ensure(em), camp);
            Entity orc = em.CreateEntity(typeof(Raider), typeof(RaiderStep));
            em.SetComponentData(orc, new Raider { Kind = RaiderKind.Raider, Health = 24f, MaxHealth = 24f, Position = new float3(44.5f, Floor, 30.5f), Loot = item, LootCount = count });
            return orc;
        }

        [Test]
        public void ThePieceGoesWithTheOrcsLoot_AndComesBackWhenTheLootIsRecovered()
        {
            using var hall = new Hall("Saque");
            EntityManager em = hall.Em;
            Entity village = Settlements.Village(em);
            hall.Stock(Item.MilitiaSpear, 2);
            Pieces.Add(em, village, Pieces.Made(Maker("Iara"), Item.MilitiaSpear, CraftQuality.Rare));
            Pieces.Add(em, village, Pieces.Made(Maker("Iara"), Item.MilitiaSpear, CraftQuality.Epic));
            // O orc pega a pilha (o mesmo caminho do roubo na vila: tira da pilha e a peça vai com o saque).
            int took = StockpileOps.Withdraw(em.GetBuffer<StockpileSlot>(hall.Pile), Item.MilitiaSpear, 6);
            Assert.AreEqual(2, took);
            Entity orc = CampWithOrc(hall, Item.MilitiaSpear, took);
            Pieces.Stolen(em, village, Item.MilitiaSpear, took);
            Entity orcs = Pieces.Orcs(em);
            Assert.AreEqual(0, Pieces.Count(em, village, Item.MilitiaSpear));
            Assert.AreEqual(2, Pieces.Count(em, orcs, Item.MilitiaSpear), "as duas com o orc");
            // Chega ao acampamento: o saque vai ao depósito, as peças continuam com os orcs.
            OrcCamps.Enter(em, orc, hall.Now);
            Assert.AreEqual(2, OrcCamps.LootOf(em, Item.MilitiaSpear));
            Assert.AreEqual(2, Pieces.Count(em, orcs, Item.MilitiaSpear));
            Assert.AreEqual(0, Pieces.Reconcile(em), "nada sem unidade");
            // Recuperado: o lutador pega o saque do depósito e as peças voltam com ele, com a autoria.
            // Cada lutador leva uma carga (a lança vai uma por mão).
            foreach (int x in new[] { 30, 32 })
                Assert.IsTrue(CampAssaults.TakePile(em, hall.Villager(new int3(x, Floor, 24), Profession.Guard)));
            Assert.AreEqual(2, Pieces.Count(em, village, Item.MilitiaSpear), "voltaram para a vila");
            Assert.AreEqual(0, Pieces.Count(em, orcs, Item.MilitiaSpear));
            foreach (Piece p in Pieces.Of(em, village)) Assert.AreEqual("Iara", p.MakerName.ToString());
            Assert.AreEqual(0, Pieces.Reconcile(em));
        }

        [Test]
        public void TheWorstFoodSpoilsFirst_AndTheBurnedPieceGoesWithItsRecord()
        {
            using var hall = new Hall("Estrago e fogo");
            EntityManager em = hall.Em;
            Entity village = Settlements.Village(em);
            // Dois pães numa pilha que estraga e um noutra (um baú, que guarda).
            hall.Stock(Item.Bread, 2);
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(em, PartKind.Chest, new int3(40, Floor, 28), 0, out Entity chest, built: true, check: false));
            hall.Tick();
            Entity chestStore = Entity.Null;
            using (var q = em.CreateEntityQuery(typeof(Stockpile)))
            using (var piles = q.ToEntityArray(Allocator.Temp))
                foreach (Entity p in piles) if (em.GetComponentData<Stockpile>(p).Container == chest) chestStore = p;
            Assert.AreNotEqual(Entity.Null, chestStore);
            StockpileOps.Deposit(em.GetBuffer<StockpileSlot>(chestStore), Item.Bread, 1);
            Pieces.Add(em, village, Pieces.Made(Maker("Lia", Profession.Cook), Item.Bread, CraftQuality.Uncommon));
            Pieces.Add(em, village, Pieces.Made(Maker("Lia", Profession.Cook), Item.Bread, CraftQuality.Rare));
            DynamicBuffer<StockpileSlot> slots = em.GetBuffer<StockpileSlot>(hall.Pile);
            for (int i = 0; i < slots.Length; i++)
                if (slots[i].Item == Item.Bread && slots[i].Count > 0) { StockpileSlot s = slots[i]; s.Spoil = 0.999f; slots[i] = s; }
            Spoilage.Day(em, 1f);
            Assert.AreEqual(0, hall.InStock(Item.Bread), "os da pilha estragaram");
            Assert.AreEqual(1, Pieces.Count(em, village, Item.Bread), "sobra uma peça para o pão do baú");
            Assert.AreEqual(CraftQuality.Rare, Pieces.Of(em, village)[0].Quality, "estragou a pior");
            // O baú queima com o pão: a peça vai junto (pelo ponto único do fogo).
            LavaFireSystem.BurnPart(em, chest, em.GetComponentData<MechanicalPart>(chest));
            Assert.AreEqual(0, Pieces.Count(em, village, Item.Bread), "queimou com o registro");
            Assert.AreEqual(0, Pieces.Reconcile(em));
        }

        [Test]
        public void TheLunchCarriesItsQuality_AndItCountsWhenEaten()
        {
            using var hall = new Hall("Farnel");
            EntityManager em = hall.Em;
            Entity village = Settlements.Village(em);
            Entity v = hall.Villager(new int3(30, Floor, 24));
            hall.Stock(Item.Bread, 3);
            Pieces.Add(em, village, Pieces.Made(Maker("Lia", Profession.Cook), Item.Bread, CraftQuality.Epic));
            // Leva 1 pão no farnel (o mesmo que faz a partida da expedição e o lanche da obra).
            Assert.IsTrue(Trade.TakeFromStock(em, Item.Bread, 1));
            em.SetComponentData(v, new Lunch { Food = Item.Bread, Count = 1 });
            Pieces.Pack(em, v, Item.Bread, 1);
            Assert.AreEqual(1, Pieces.Count(em, v, Item.Bread), "a peça épica vai com quem leva");
            Assert.AreEqual(0, Pieces.Count(em, village, Item.Bread));
            Assert.AreEqual(0, Pieces.Reconcile(em), "o farnel conta como unidade dele");
            // Come: o efeito vale (a peça sai do farnel).
            Assert.AreEqual(CraftQuality.Epic, Pieces.Use(em, v, Item.Bread));
            Assert.AreEqual(0, Pieces.Count(em, v, Item.Bread));
        }

        [Test]
        public void TheMilitiaWeapon_GoesToTheHandWithItsPiece_CountsInTheFight_AndComesBackTheSame()
        {
            using var hall = new Hall("Arma de milícia");
            EntityManager em = hall.Em;
            Entity colony = Colony.Ensure(em);
            Entity village = Settlements.Village(em);
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(em, PartKind.WeaponRack, new int3(36, Floor, 20), 0, out Entity rack, built: true));
            Militia.SetRack(em, rack, new WeaponRack { Spears = 1 });
            Pieces.Add(em, village, Pieces.Made(Maker("Iara"), Item.MilitiaSpear, CraftQuality.Epic));
            Entity man = hall.Villager(new int3(40, Floor, 26));
            Assert.IsTrue(Militia.Mark(em, man, true, out string why), why);
            Assert.AreEqual(0, Pieces.Reconcile(em), "a lança no suporte conta na vila");
            Assert.IsTrue(Militia.Call(em, colony, out why), why);
            for (int i = 0; i < 1500 && !Militia.Fights(em, man); i++) { hall.Rest(man); hall.Tick(); }
            Assert.IsTrue(Militia.Fights(em, man), "armado");
            Assert.AreEqual(1, Pieces.Count(em, man, Item.MilitiaSpear), "a peça foi para a mão dele");
            Assert.AreEqual(CraftQualities.Effect(CraftQuality.Epic), Pieces.GearFactor(em, man, weapon: true), 1e-6f, "e vale na luta");
            Assert.AreEqual(0, Pieces.Reconcile(em));
            Assert.IsTrue(Militia.Dismiss(em, colony));
            for (int i = 0; i < 1500 && Militia.RackOf(em, rack).Spears < 1; i++) { hall.Rest(man); hall.Tick(); }
            Assert.AreEqual(1, Militia.RackOf(em, rack).Spears, "devolvida ao suporte");
            Assert.AreEqual(0, Pieces.Count(em, man, Item.MilitiaSpear));
            Piece back = Pieces.Of(em, village)[0];
            Assert.AreEqual(CraftQuality.Epic, back.Quality, "a mesma peça");
            Assert.AreEqual("Iara", back.MakerName.ToString());
        }

        [Test]
        public void AToolOfQuality_SpeedsUpTheWorkOfItsTask()
        {
            using var hall = new Hall("Ferramenta");
            EntityManager em = hall.Em;
            Entity village = Settlements.Village(em);
            Entity miner = hall.Villager(new int3(30, Floor, 24));
            hall.Stock(Item.IronPickaxe, 1);
            Pieces.Add(em, village, Pieces.Made(Maker("Brita", Profession.Smith), Item.IronPickaxe, CraftQuality.Rare));
            Assert.IsTrue(Trade.TakeFromStock(em, Item.IronPickaxe, 1));
            ToolGrade tools = em.GetComponentData<ToolGrade>(miner);
            tools.IronPickaxe = true;
            em.SetComponentData(miner, tools);
            Pieces.Equip(em, miner, Item.IronPickaxe);
            Assert.AreEqual(1.2f, CraftQualities.ToolEffect(CraftQuality.Rare), 1e-6f, "VALOR DE TESTE");
            Assert.AreEqual(CraftQualities.ToolEffect(CraftQuality.Rare), Pieces.ToolFactor(em, miner, TaskKind.Mine), 1e-6f, "minerando");
            Assert.AreEqual(1f, Pieces.ToolFactor(em, miner, TaskKind.Chop), "a picareta não serve para cortar");
            Assert.AreEqual(1f, Pieces.ToolFactor(em, hall.Villager(new int3(34, Floor, 24)), TaskKind.Mine), "sem a peça, nada muda");
            for (int q = 1; q < CraftQualities.Count; q++)
                Assert.Greater(CraftQualities.ToolEffect((CraftQuality)q), CraftQualities.ToolEffect((CraftQuality)(q - 1)));
        }

        [Test]
        public void TheWorkshopFilter_ShowsAReservedAndAnAutomaticOrderOnlyInTheirWorkshop()
        {
            using var hall = new Hall("Filtro por oficina");
            EntityManager em = hall.Em;
            (Entity ana, Entity _) = TwoCarpenters(hall);
            Entity reserved = ProductionApi.AddOrder(em, RecipeOf(Item.MilitiaSpear), OrderMode.Once, 1);
            OrderArtisans.Reserve(em, reserved, em.GetComponentData<Hearth.Village.Villager>(ana).Id);
            Entity auto = ProductionApi.AddOrder(em, RecipeOf(Item.WeaponRack), OrderMode.Once, 1);
            Entity smith = ProductionApi.AddOrder(em, RecipeOf(Item.Sword), OrderMode.Once, 1);
            var carpentry = new System.Collections.Generic.List<Entity>();
            var forge = new System.Collections.Generic.List<Entity>();
            foreach (Entity e in ProductionApi.InOrder(em))
            {
                RecipeDef r = Recipes.All[em.GetComponentData<ProductionOrder>(e).Recipe];
                if (Recipes.InWorkshop(r, Profession.Carpenter, PartKind.Workbench)) carpentry.Add(e);
                if (Recipes.InWorkshop(r, null, PartKind.Anvil)) forge.Add(e);
            }
            CollectionAssert.AreEquivalent(new[] { reserved, auto }, carpentry, "o reservado e o Automático na bancada do carpinteiro");
            CollectionAssert.AreEquivalent(new[] { smith }, forge, "e não na bigorna");
            Assert.IsTrue(Recipes.InWorkshop(Recipes.All[RecipeOf(Item.Sword)], null, null), "sem filtro, todos");
        }

        [Test]
        public void ASimulatedDay_WithTheLinkedPaths_LeavesNothingForTheDailyCheck()
        {
            using var hall = new Hall("Um dia sem conferência");
            EntityManager em = hall.Em;
            Entity village = Settlements.Village(em);
            Entity carpenter = Carpenter(hall, TradeLevels.MasterAt);
            MakeSpears(hall, carpenter, 3);
            RaidSystem raids = hall.World.CreateSystemManaged<RaidSystem>();
            em.AddComponentData(Colony.Ensure(em), new ColonyBanner { Cell = new int3(30, Floor, 24) });
            OrcCamp camp = OrcCamps.Founded(new int2(44, 30), hall.Now);
            camp.Built = true;
            camp.Center = new int3(44, Floor, 30);
            em.AddComponentData(Colony.Ensure(em), camp);
            hall.Stock(Item.Bread, 3);
            foreach (CraftQuality q in new[] { CraftQuality.Rare, CraftQuality.Uncommon, CraftQuality.Uncommon })
                Pieces.Add(em, village, Pieces.Made(Maker("Lia", Profession.Cook), Item.Bread, q));
            // O farnel, comido de verdade.
            Entity eater = hall.Villager(new int3(36, Floor, 26));
            Assert.IsTrue(Trade.TakeFromStock(em, Item.Bread, 1));
            em.SetComponentData(eater, new Lunch { Food = Item.Bread, Count = 1 });
            Pieces.Pack(em, eater, Item.Bread, 1);
            VillagerNeeds hungry = em.GetComponentData<VillagerNeeds>(eater);
            hungry.Food = 0.05f;
            em.SetComponentData(eater, hungry);
            for (int i = 0; i < 400 && em.GetComponentData<Lunch>(eater).Count > 0; i++) { hall.Rest(carpenter); hall.Tick(); }
            Assert.AreEqual(0, em.GetComponentData<Lunch>(eater).Count, "comeu o farnel");
            Assert.Greater(em.GetComponentData<VillagerNeeds>(eater).Food, 0.05f + ItemCatalog.FoodValue(Item.Bread) * 1.15f, "o pão raro sustenta mais");
            Assert.AreEqual(2, AllRecords(em, Item.Bread));
            // A carroça vai e volta.
            Entity cart = Hearth.Village.Carts.Make(em, new int3(40, Floor, 28));
            Assert.IsTrue(Trade.TakeFromStock(em, Item.MilitiaSpear, 3));
            Hearth.Village.Carts.Put(em, cart, Item.MilitiaSpear, 3);
            Hearth.Village.Carts.Unload(em, cart, new int3(20, Floor, 24));
            for (int i = 0; i < 1500 && hall.InStock(Item.MilitiaSpear) < 3; i++) { hall.Rest(carpenter); hall.Rest(eater); hall.Tick(); }
            Assert.AreEqual(3, hall.InStock(Item.MilitiaSpear), "guardadas outra vez");
            // Um orc rouba da pilha e morre: larga o saque com as peças. Outro rouba e some do mapa com elas.
            for (int turn = 0; turn < 2; turn++)
            {
                Entity orc = raids.Spawn(new int3(20, Floor, 22), RaiderKind.Raider);
                for (int i = 0; i < 1200 && em.Exists(orc) && em.GetComponentData<Raider>(orc).LootCount == 0; i++) { hall.Rest(carpenter); hall.Rest(eater); hall.Tick(); raids.Update(); }
                Assert.IsTrue(em.Exists(orc), "roubou antes de sumir");
                Raider r = em.GetComponentData<Raider>(orc);
                Assert.Greater(r.LootCount, 0);
                Assert.Greater(Pieces.CountAll(em, Pieces.Orcs(em)), 0, "a peça foi com o saque");
                if (turn == 0) r.Health = 0f; else r.State = RaiderState.Gone;
                em.SetComponentData(orc, r);
                for (int i = 0; i < 40 && em.Exists(orc); i++) { hall.Tick(); raids.Update(); }
                Assert.IsFalse(em.Exists(orc));
                Assert.AreEqual(0, Pieces.CountAll(em, Pieces.Orcs(em)), turn == 0 ? "caiu com o saque" : "sumiu com ele");
                AssertNoHolderOverflows(em, Item.MilitiaSpear, "depois do roubo");
                AssertNoHolderOverflows(em, Item.Bread, "depois do roubo");
            }
            // A barraca, o estrago e o fogo, no que sobrou e em mais um pouco.
            Entity store = StallStore(hall, out Entity stall);
            StockpileOps.Deposit(em.GetBuffer<StockpileSlot>(store), Item.Sling, 2);
            Pieces.Add(em, village, Pieces.Made(Maker("Iara", Profession.Weaver), Item.Sling, CraftQuality.Rare));
            Pieces.Add(em, village, Pieces.Made(Maker("Iara", Profession.Weaver), Item.Sling, CraftQuality.Common));
            Assert.Greater(Travellers.Buy(em, store, out _), 0);
            Assert.AreEqual(InPiles(em, Item.Sling), Pieces.Count(em, village, Item.Sling));
            StockpileOps.Deposit(em.GetBuffer<StockpileSlot>(store), Item.Sling, 1);
            Pieces.Add(em, village, Pieces.Made(Maker("Iara", Profession.Weaver), Item.Sling, CraftQuality.Common));
            LavaFireSystem.BurnPart(em, stall, em.GetComponentData<MechanicalPart>(stall));
            Assert.AreEqual(0, Pieces.Count(em, village, Item.Sling), "queimou com a barraca");
            Spoilage.Day(em, 60f);
            Assert.AreEqual(InPiles(em, Item.Bread), 0);
            Assert.AreEqual(0, Pieces.Count(em, village, Item.Bread), "estragou tudo, com os registros");
            int spears = AllRecords(em, Item.MilitiaSpear);
            int before = Pieces.Reconciled;
            // A virada do dia, com todos de pé.
            WorldTime t = em.GetComponentData<WorldTime>(Colony.Ensure(em));
            t.Seconds = (System.Math.Floor(t.Seconds / WorldTime.DayLength) + 1) * WorldTime.DayLength - 20f;
            em.SetComponentData(Colony.Ensure(em), t);
            int today = t.Day;
            for (int i = 0; i < 200; i++) { hall.Rest(carpenter); hall.Rest(eater); hall.Tick(); }
            Assert.Greater(em.GetComponentData<WorldTime>(Colony.Ensure(em)).Day, today, "passou a virada");
            Assert.AreEqual(before, Pieces.Reconciled, "a conferência do dia não apagou nada: ninguém depende dela");
            Assert.AreEqual(spears, AllRecords(em, Item.MilitiaSpear));
        }
    }
}
